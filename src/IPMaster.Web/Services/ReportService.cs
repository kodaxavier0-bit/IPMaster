using IPMaster.Web.Core;
using IPMaster.Web.Database;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace IPMaster.Web.Services;

public record ReportSummary(
    Project Project,
    int SubnetCount,
    int DeviceCount,
    int CalculationCount,
    List<string> Anomalies,
    List<string> FreeRanges,
    CompletenessReport Completeness);

public class ReportService
{
    private readonly ProjectService _projects;
    private readonly ActivityService _activity;
    private readonly CompletenessService _completeness;
    private readonly JournalService _journal;
    private readonly AppDbContext _db;
    private readonly IWebHostEnvironment _env;

    public ReportService(
        ProjectService projects,
        ActivityService activity,
        CompletenessService completeness,
        JournalService journal,
        AppDbContext db,
        IWebHostEnvironment env)
    {
        _projects = projects;
        _activity = activity;
        _completeness = completeness;
        _journal = journal;
        _db = db;
        _env = env;
    }

    /// <summary>Récapitulatif consultable avant la génération du PDF.</summary>
    public async Task<ReportSummary?> SummaryAsync(int projectId)
    {
        var p = await _projects.GetFullAsync(projectId);
        if (p == null) return null;
        return new ReportSummary(p,
            p.Subnets.Count(s => !s.IsArchived),
            p.Devices.Count(d => !d.IsArchived),
            p.Calculations.Count,
            ConflictChecker.FindAnomalies(p),
            ComputeFreeRanges(p),
            _completeness.Compute(p));
    }

    private static List<string> ComputeFreeRanges(Project p)
    {
        if (!Validators.TryParseCidr(p.MainNetwork, out var net, out var prefix)) return new List<string>();
        var blocks = new List<(uint, int)>();
        foreach (var s in p.Subnets.Where(s => !s.IsArchived))
            if (Validators.TryParseIPv4(s.NetworkAddress, out var n)) blocks.Add((n, s.Prefix));

        return SubnetPlanner.FreeRanges(net, prefix, blocks)
            .Select(r => $"{Validators.ToIPString(r.Start)} – {Validators.ToIPString(r.End)}")
            .ToList();
    }

    public async Task<(byte[]? Pdf, string FileName)> GenerateAsync(int projectId)
    {
        var summary = await SummaryAsync(projectId);
        if (summary == null) return (null, "");

        QuestPDF.Settings.License = LicenseType.Community;
        var p = summary.Project;
        var generatedAt = DateTime.Now;
        var activeDevices = p.Devices.Where(d => !d.IsArchived).OrderBy(d => IpSort(d.IpAddress)).ToList();
        var activeSubnets = p.Subnets.Where(s => !s.IsArchived).OrderBy(s => IpSort(s.NetworkAddress)).ToList();

        var pdf = Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(9));

                page.Header().Column(h =>
                {
                    h.Item().Text("IP MASTER – Rapport d'adressage").FontSize(18).Bold().FontColor(Colors.Blue.Darken3);
                    h.Item().Text($"Projet : {p.Name}").FontSize(11).SemiBold();
                });

                page.Content().PaddingVertical(8).Column(col =>
                {
                    col.Spacing(10);

                    // Informations générales
                    col.Item().Element(c => Section(c, "Informations générales")).Column(info =>
                    {
                        info.Item().Text($"Description : {(string.IsNullOrWhiteSpace(p.Description) ? "—" : p.Description)}");
                        info.Item().Text($"Mode : {ProjectModes.Label(p.Mode)}   |   Statut : {ProjectStatuses.Label(p.Status)}   |   Version : {p.Version}");
                        info.Item().Text($"Réseau principal : {(string.IsNullOrWhiteSpace(p.MainNetwork) ? "non défini" : p.MainNetwork)}");
                        info.Item().Text($"Créé le : {p.CreatedAt:dd/MM/yyyy HH:mm}   |   Dernière modification : {p.UpdatedAt:dd/MM/yyyy HH:mm}");
                        info.Item().Text($"Sous-réseaux : {summary.SubnetCount}   |   Équipements : {summary.DeviceCount}   |   Calculs sauvegardés : {summary.CalculationCount}");
                        info.Item().Text($"Complétude des données : {summary.Completeness.Score} % ({summary.Completeness.CompleteDevices}/{summary.Completeness.ActiveDevices} équipements complets)")
                            .SemiBold();
                    });

                    // Sous-réseaux
                    col.Item().Element(c => Section(c, "Sous-réseaux créés")).Element(c =>
                    {
                        if (activeSubnets.Count == 0) { c.Text("Aucun sous-réseau enregistré."); return; }
                        c.Table(t =>
                        {
                            t.ColumnsDefinition(cd =>
                            {
                                cd.RelativeColumn(2.5f); cd.RelativeColumn(2); cd.RelativeColumn(1);
                                cd.RelativeColumn(2); cd.RelativeColumn(2); cd.RelativeColumn(1.2f);
                            });
                            t.Header(h =>
                            {
                                foreach (var title in new[] { "Nom", "Adresse réseau", "CIDR", "Masque", "Broadcast", "Hôtes requis" })
                                    h.Cell().Element(HeaderCell).Text(title).FontColor(Colors.White).SemiBold();
                            });
                            foreach (var s in activeSubnets)
                            {
                                t.Cell().Element(BodyCell).Text(s.Name);
                                t.Cell().Element(BodyCell).Text(s.NetworkAddress);
                                t.Cell().Element(BodyCell).Text($"/{s.Prefix}");
                                t.Cell().Element(BodyCell).Text(s.Netmask);
                                t.Cell().Element(BodyCell).Text(s.Broadcast);
                                t.Cell().Element(BodyCell).Text(s.HostsRequired.ToString());
                            }
                        });
                    });

                    // Plages disponibles
                    col.Item().Element(c => Section(c, "Plages d'adresses disponibles")).Column(r =>
                    {
                        foreach (var s in activeSubnets)
                        {
                            var calc = Validators.TryParseIPv4(s.NetworkAddress, out var n) ? IpCalculator.Calculate(n, s.Prefix) : null;
                            if (calc != null)
                                r.Item().Text($"{s.Name} : {calc.FirstUsable} – {calc.LastUsable} ({calc.UsableHosts} hôtes utilisables)");
                        }
                        if (summary.FreeRanges.Count > 0)
                            r.Item().PaddingTop(4).Text("Espace non alloué du réseau principal : " + string.Join(" ; ", summary.FreeRanges));
                        else if (activeSubnets.Count == 0)
                            r.Item().Text("Aucune plage à afficher.");
                    });

                    // Équipements
                    col.Item().Element(c => Section(c, "Équipements enregistrés")).Element(c =>
                    {
                        if (activeDevices.Count == 0) { c.Text("Aucun équipement enregistré."); return; }
                        c.Table(t =>
                        {
                            t.ColumnsDefinition(cd =>
                            {
                                cd.RelativeColumn(2.1f); cd.RelativeColumn(1.7f); cd.RelativeColumn(1.8f);
                                cd.RelativeColumn(1.6f); cd.RelativeColumn(1.6f); cd.RelativeColumn(1.8f);
                                cd.RelativeColumn(1.4f); cd.RelativeColumn(1.1f); cd.RelativeColumn(1.2f);
                            });
                            t.Header(h =>
                            {
                                foreach (var title in new[] { "Nom", "Adresse IP", "MAC", "Type", "Service", "Sous-réseau", "Emplacement", "Complétude", "Provenance" })
                                    h.Cell().Element(HeaderCell).Text(title).FontColor(Colors.White).SemiBold();
                            });
                            foreach (var d in activeDevices)
                            {
                                var sn = d.SubnetId == null ? "—" : p.Subnets.FirstOrDefault(s => s.Id == d.SubnetId)?.Name ?? "—";
                                t.Cell().Element(BodyCell).Text(d.Name);
                                t.Cell().Element(BodyCell).Text(string.IsNullOrWhiteSpace(d.IpAddress) ? "—" : d.IpAddress);
                                t.Cell().Element(BodyCell).Text(d.MacAddress ?? "—");
                                t.Cell().Element(BodyCell).Text(d.DeviceType);
                                t.Cell().Element(BodyCell).Text(d.Department ?? "—");
                                t.Cell().Element(BodyCell).Text(sn);
                                t.Cell().Element(BodyCell).Text(d.Location ?? "—");
                                t.Cell().Element(BodyCell).Text(d.DataStatus);
                                t.Cell().Element(BodyCell).Text(Provenances.Label(d.Provenance));
                            }
                        });
                    });

                    // Complétude
                    col.Item().Element(c => Section(c, "Complétude et points à traiter")).Column(a =>
                    {
                        a.Item().Text($"Score : {summary.Completeness.Score} %   |   IP manquantes : {summary.Completeness.MissingIp}   |   Sous-réseaux manquants : {summary.Completeness.MissingSubnet}   |   Hors plage : {summary.Completeness.OutOfRange}   |   Non vérifiés : {summary.Completeness.NotVerified}");
                        if (summary.Completeness.Points.Count == 0)
                            a.Item().Text("Aucun point ouvert : les données sont complètes.");
                        else
                            foreach (var point in summary.Completeness.Points.Take(40))
                                a.Item().Text($"• [{point.Priority}] {point.Message}").FontColor(Colors.Orange.Darken2);
                    });

                    // Anomalies
                    col.Item().Element(c => Section(c, "Anomalies détectées dans l'inventaire")).Column(a =>
                    {
                        if (summary.Anomalies.Count == 0)
                            a.Item().Text("Aucune anomalie détectée dans les données enregistrées.");
                        else
                            foreach (var anomaly in summary.Anomalies)
                                a.Item().Text("• " + anomaly).FontColor(Colors.Red.Darken2);
                        a.Item().PaddingTop(4).Text("Cette vérification porte sur les données saisies dans IP MASTER ; elle ne garantit pas l'absence d'un équipement inconnu sur le réseau physique.")
                            .FontSize(8).Italic().FontColor(Colors.Grey.Darken1);
                    });
                });

                page.Footer().Row(r =>
                {
                    r.RelativeItem().Text($"Généré le {generatedAt:dd/MM/yyyy à HH:mm} – IP MASTER").FontSize(8).FontColor(Colors.Grey.Darken1);
                    r.RelativeItem().AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(x => x.FontSize(8));
                        t.Span("Page ");
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            });
        }).GeneratePdf();

        var safeName = new string(p.Name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());
        var fileName = $"rapport_{safeName}_{generatedAt:yyyyMMdd_HHmmss}.pdf";

        // Copie conservée localement dans le dossier reports/
        var dir = Path.Combine(_env.ContentRootPath, "reports");
        Directory.CreateDirectory(dir);
        await File.WriteAllBytesAsync(Path.Combine(dir, fileName), pdf);

        await _activity.LogAsync($"Rapport PDF généré pour le projet {p.Name}");
        return (pdf, fileName);
    }

    // -----------------------------------------------------------------------
    // Dossier de passation (annexe E)
    // -----------------------------------------------------------------------
    public async Task<(byte[]? Pdf, string FileName)> GenerateHandoverAsync(int projectId)
    {
        var summary = await SummaryAsync(projectId);
        if (summary == null) return (null, "");

        var p = summary.Project;
        var owner = p.OwnerId == null ? "—"
            : await _db.Users.AsNoTracking().Where(u => u.Id == p.OwnerId).Select(u => u.DisplayName).FirstOrDefaultAsync() ?? "—";
        var entries = await _journal.QueryAsync(projectId, new JournalFilter());
        var recent = entries.Take(50).ToList();
        var activeDevices = p.Devices.Where(d => !d.IsArchived).OrderBy(d => IpSort(d.IpAddress)).ToList();
        var activeSubnets = p.Subnets.Where(s => !s.IsArchived).OrderBy(s => IpSort(s.NetworkAddress)).ToList();
        var lastCheck = activeDevices.Where(d => d.LastVerifiedAt != null)
            .OrderByDescending(d => d.LastVerifiedAt).FirstOrDefault()?.LastVerifiedAt;
        var generatedAt = DateTime.Now;

        QuestPDF.Settings.License = LicenseType.Community;
        var pdf = Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.DefaultTextStyle(x => x.FontSize(9));

                page.Header().Column(h =>
                {
                    h.Item().Text("IP MASTER – Dossier de passation").FontSize(18).Bold().FontColor(Colors.Blue.Darken3);
                    h.Item().Text(p.Name).FontSize(12).SemiBold();
                });

                page.Content().PaddingVertical(8).Column(col =>
                {
                    col.Spacing(9);

                    col.Item().Element(c => Section(c, "1. Identification")).Column(x =>
                    {
                        x.Item().Text($"Nom : {p.Name}");
                        x.Item().Text($"Description : {(string.IsNullOrWhiteSpace(p.Description) ? "—" : p.Description)}");
                        x.Item().Text($"Mode : {ProjectModes.Label(p.Mode)}   |   Statut : {ProjectStatuses.Label(p.Status)}   |   Version : {p.Version}");
                        x.Item().Text($"Propriétaire : {owner}");
                        x.Item().Text($"Date de génération : {generatedAt:dd/MM/yyyy HH:mm}");
                    });

                    col.Item().Element(c => Section(c, "2. Synthèse")).Column(x =>
                    {
                        x.Item().Text($"Réseau principal : {(string.IsNullOrWhiteSpace(p.MainNetwork) ? "non défini" : p.MainNetwork)}");
                        x.Item().Text($"Sous-réseaux : {summary.SubnetCount}   |   Équipements : {summary.DeviceCount}   |   Blocs libres : {summary.FreeRanges.Count}");
                        x.Item().Text($"Score de complétude : {summary.Completeness.Score} %");
                    });

                    col.Item().Element(c => Section(c, "3. Plan d'adressage")).Element(c =>
                    {
                        if (activeSubnets.Count == 0) { c.Text("Aucun sous-réseau."); return; }
                        c.Table(t =>
                        {
                            t.ColumnsDefinition(cd =>
                            {
                                cd.RelativeColumn(2.4f); cd.RelativeColumn(2.2f); cd.RelativeColumn(1);
                                cd.RelativeColumn(2.2f); cd.RelativeColumn(2.2f); cd.RelativeColumn(1.4f);
                            });
                            t.Header(h =>
                            {
                                foreach (var title in new[] { "Nom", "Réseau", "CIDR", "Masque", "Plage utilisable", "Capacité restante" })
                                    h.Cell().Element(HeaderCell).Text(title).FontColor(Colors.White).SemiBold();
                            });
                            foreach (var s in activeSubnets)
                            {
                                var calc = Validators.TryParseIPv4(s.NetworkAddress, out var n) ? IpCalculator.Calculate(n, s.Prefix) : null;
                                var used = activeDevices.Count(d => d.SubnetId == s.Id && !string.IsNullOrWhiteSpace(d.IpAddress));
                                t.Cell().Element(BodyCell).Text(s.Name);
                                t.Cell().Element(BodyCell).Text(s.NetworkAddress);
                                t.Cell().Element(BodyCell).Text($"/{s.Prefix}");
                                t.Cell().Element(BodyCell).Text(s.Netmask);
                                t.Cell().Element(BodyCell).Text(calc == null ? "—" : $"{calc.FirstUsable} – {calc.LastUsable}");
                                t.Cell().Element(BodyCell).Text(calc == null ? "—" : Math.Max(0, calc.UsableHosts - used).ToString());
                            }
                        });
                        c.Text("Espace non alloué : " + (summary.FreeRanges.Count == 0 ? "—" : string.Join(" ; ", summary.FreeRanges)));
                    });

                    col.Item().Element(c => Section(c, "4. Inventaire des équipements")).Element(c =>
                    {
                        if (activeDevices.Count == 0) { c.Text("Aucun équipement."); return; }
                        c.Table(t =>
                        {
                            t.ColumnsDefinition(cd =>
                            {
                                cd.RelativeColumn(2.2f); cd.RelativeColumn(1.8f); cd.RelativeColumn(1.6f);
                                cd.RelativeColumn(1.7f); cd.RelativeColumn(1.7f); cd.RelativeColumn(1.2f); cd.RelativeColumn(1.2f);
                            });
                            t.Header(h =>
                            {
                                foreach (var title in new[] { "Nom", "IP", "Type", "Service", "Emplacement", "Complétude", "Provenance" })
                                    h.Cell().Element(HeaderCell).Text(title).FontColor(Colors.White).SemiBold();
                            });
                            foreach (var d in activeDevices)
                            {
                                t.Cell().Element(BodyCell).Text(d.Name);
                                t.Cell().Element(BodyCell).Text(string.IsNullOrWhiteSpace(d.IpAddress) ? "—" : d.IpAddress);
                                t.Cell().Element(BodyCell).Text(d.DeviceType);
                                t.Cell().Element(BodyCell).Text(d.Department ?? "—");
                                t.Cell().Element(BodyCell).Text(d.Location ?? "—");
                                t.Cell().Element(BodyCell).Text(d.DataStatus);
                                t.Cell().Element(BodyCell).Text(Provenances.Label(d.Provenance));
                            }
                        });
                    });

                    col.Item().Element(c => Section(c, "5. Points ouverts")).Column(x =>
                    {
                        if (summary.Completeness.Points.Count == 0)
                            x.Item().Text("Aucun point ouvert.");
                        else
                            foreach (var point in summary.Completeness.Points.Take(60))
                                x.Item().Text($"• [{point.Priority}] {point.Message}");
                        foreach (var anomaly in summary.Anomalies)
                            x.Item().Text("• " + anomaly).FontColor(Colors.Red.Darken2);
                    });

                    col.Item().Element(c => Section(c, "6. Dernières interventions")).Column(x =>
                    {
                        if (recent.Count == 0)
                            x.Item().Text("Aucune entrée dans le journal de travaux.");
                        else
                            foreach (var e in recent)
                                x.Item().Text($"{e.CreatedAt:dd/MM/yyyy HH:mm} – {JournalCategories.Label(e.Category)} – {e.Title} [{e.Status}]");
                    });

                    col.Item().Element(c => Section(c, "7. Convention de nommage et règles")).Column(x =>
                    {
                        x.Item().Text("Convention recommandée : SERVICE-TYPE-NNN (ex. INFO-PC-001).");
                        x.Item().Text("Les sous-réseaux générés sont alignés et sans chevauchement ; les adresses réseau et de broadcast restent réservées.");
                        x.Item().Text("Les données partielles sont signalées et jamais masquées.");
                    });

                    col.Item().Element(c => Section(c, "8. Vérification et actions recommandées")).Column(x =>
                    {
                        x.Item().Text($"Dernière vérification connue : {(lastCheck == null ? "aucune" : lastCheck.Value.ToString("dd/MM/yyyy HH:mm"))}");
                        if (summary.Completeness.MissingIp > 0)
                            x.Item().Text($"• Compléter {summary.Completeness.MissingIp} adresse(s) IP manquante(s).");
                        if (summary.Completeness.NotVerified > 0)
                            x.Item().Text($"• Vérifier {summary.Completeness.NotVerified} équipement(s) non vérifié(s).");
                        if (summary.Completeness.OutOfRange > 0)
                            x.Item().Text($"• Corriger {summary.Completeness.OutOfRange} adresse(s) hors plage.");
                    });

                    col.Item().Element(c => Section(c, "9. Validation")).Column(x =>
                    {
                        x.Item().Text("Remettant : ____________________________     Date : ____________");
                        x.Item().PaddingTop(6).Text("Repreneur : ____________________________     Date : ____________");
                        x.Item().PaddingTop(6).Text("Commentaire : ________________________________________________________");
                        x.Item().PaddingTop(8).Text("Ce dossier ne contient aucun mot de passe, code d'accès en clair ni secret d'exploitation.")
                            .Italic().FontColor(Colors.Grey.Darken1);
                    });
                });

                page.Footer().Row(r =>
                {
                    r.RelativeItem().Text($"Dossier de passation – {p.Name} – généré le {generatedAt:dd/MM/yyyy HH:mm}").FontSize(8).FontColor(Colors.Grey.Darken1);
                    r.RelativeItem().AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(x => x.FontSize(8));
                        t.Span("Page ");
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            });
        }).GeneratePdf();

        var safeName = new string(p.Name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());
        var fileName = $"passation_{safeName}_{generatedAt:yyyyMMdd_HHmmss}.pdf";
        var dir = Path.Combine(_env.ContentRootPath, "reports");
        Directory.CreateDirectory(dir);
        await File.WriteAllBytesAsync(Path.Combine(dir, fileName), pdf);
        await _activity.LogAsync($"Dossier de passation généré pour le projet {p.Name}");
        return (pdf, fileName);
    }

    private static uint IpSort(string ip) => Validators.TryParseIPv4(ip, out var v) ? v : uint.MaxValue;

    /// <summary>Titre de section ; renvoie le conteneur dans lequel placer le contenu.</summary>
    private static IContainer Section(IContainer c, string title)
    {
        IContainer body = null!;
        c.Column(col =>
        {
            col.Item().Text(title).FontSize(12).Bold().FontColor(Colors.Blue.Darken3);
            body = col.Item().PaddingTop(3);
        });
        return body;
    }
    private static IContainer HeaderCell(IContainer c) => c.Background(Colors.Blue.Darken3).Padding(4);
    private static IContainer BodyCell(IContainer c) =>
        c.BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(3);
}
