using System.Collections.Concurrent;
using System.Text;
using IPMaster.Web.Core;
using IPMaster.Web.Database;
using Microsoft.EntityFrameworkCore;

namespace IPMaster.Web.Services;

public class CsvDocument
{
    public string FileName { get; set; } = "";
    public List<string> Headers { get; set; } = new();
    public List<List<string>> Rows { get; set; } = new();
}

public class ImportRow
{
    public int Line { get; set; }
    public string? Name { get; set; }
    public string? Ip { get; set; }
    public string? Type { get; set; }
    public string? Subnet { get; set; }
    public string? Service { get; set; }
    public string? Location { get; set; }
    public string? AssetTag { get; set; }
    public string? Mac { get; set; }
    public string? Status { get; set; }
    public string? Description { get; set; }
}

public class ImportRowResult
{
    public ImportRow Row { get; set; } = new();
    public string Action { get; set; } = "ERROR"; // CREATE, UPDATE, ERROR
    public string DataStatus { get; set; } = DeviceDataStatuses.Partiel;
    public string? DeviceType { get; set; }
    public string? NormalizedStatus { get; set; }
    public string? NormalizedMac { get; set; }
    public int? SubnetId { get; set; }
    public string? SubnetName { get; set; }
    public List<string> Errors { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public bool IsValid => Errors.Count == 0;
}

public class ImportPreview
{
    public CsvDocument Document { get; set; } = new();
    public Dictionary<string, string> Mapping { get; set; } = new();
    public List<ImportRowResult> Rows { get; set; } = new();
    public List<string> GlobalErrors { get; set; } = new();
    public bool CanApplyAllOrNothing => GlobalErrors.Count == 0 && Rows.All(r => r.IsValid);
    public int ValidCount => Rows.Count(r => r.IsValid);
    public int ErrorCount => Rows.Count(r => !r.IsValid);
    public int WarningCount => Rows.Sum(r => r.Warnings.Count);
    public int CreateCount => Rows.Count(r => r.IsValid && r.Action == "CREATE");
    public int UpdateCount => Rows.Count(r => r.IsValid && r.Action == "UPDATE");
}

public record ImportReport(bool Ok, string? Error, int Created, int Updated, int Skipped, int Errors);

/// <summary>Import CSV du mode reprise : mapping, aperçu, validation et application idempotente.</summary>
public class CsvImportService
{
    public static readonly string[] Fields =
        { "name", "ip", "type", "subnet", "service", "location", "asset_tag", "mac", "status", "description" };

    private static readonly Dictionary<string, string[]> Synonyms = new()
    {
        ["name"] = new[] { "name", "nom", "nom equipement", "nom_equipement", "hostname" },
        ["ip"] = new[] { "ip", "adresse ip", "adresse_ip", "ip_address", "adresse" },
        ["type"] = new[] { "type", "categorie", "catégorie", "device_type" },
        ["subnet"] = new[] { "subnet", "sous reseau", "sous-reseau", "sous_réseau", "sous-reseau", "cidr", "reseau" },
        ["service"] = new[] { "service", "departement", "département", "department" },
        ["location"] = new[] { "location", "emplacement", "site", "salle" },
        ["asset_tag"] = new[] { "asset_tag", "asset", "identifiant", "id actif", "tag" },
        ["mac"] = new[] { "mac", "adresse mac", "mac_address" },
        ["status"] = new[] { "status", "statut", "etat", "état" },
        ["description"] = new[] { "description", "commentaire", "note" }
    };

    private readonly AppDbContext _db;
    private readonly JournalService _journal;
    private readonly AuditService _audit;

    public CsvImportService(AppDbContext db, JournalService journal, AuditService audit)
    {
        _db = db;
        _journal = journal;
        _audit = audit;
    }

    public static (CsvDocument? Document, string? Error) Parse(string fileName, string content)
    {
        if (string.IsNullOrWhiteSpace(content)) return (null, "Le fichier est vide.");
        if (Encoding.UTF8.GetByteCount(content) > 5 * 1024 * 1024) return (null, "Le fichier dépasse la taille maximale de 5 Mo.");

        content = content.TrimStart('\uFEFF');
        var lines = SplitRecords(content);
        if (lines.Count < 2) return (null, "Le fichier doit contenir une ligne d'en-têtes et au moins une ligne de données.");
        if (lines.Count - 1 > 5000) return (null, "Le fichier dépasse la limite de 5000 lignes.");

        var delimiter = DetectDelimiter(lines[0]);
        var headers = ParseLine(lines[0], delimiter).Select(h => h.Trim()).ToList();
        if (headers.Count == 0 || headers.All(string.IsNullOrWhiteSpace))
            return (null, "La première ligne doit contenir les en-têtes de colonnes.");

        var rows = new List<List<string>>();
        for (var i = 1; i < lines.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            var cells = ParseLine(lines[i], delimiter);
            while (cells.Count < headers.Count) cells.Add("");
            rows.Add(cells.Take(headers.Count).ToList());
        }

        if (rows.Count == 0) return (null, "Aucune ligne de données à importer.");
        return (new CsvDocument { FileName = fileName, Headers = headers, Rows = rows }, null);
    }

    public static Dictionary<string, string> AutoMap(List<string> headers)
    {
        var map = new Dictionary<string, string>();
        foreach (var field in Fields)
        {
            var header = headers.FirstOrDefault(h => Synonyms[field].Contains(Normalize(h)));
            if (header != null) map[field] = header;
        }
        return map;
    }

    public async Task<(ImportPreview? Preview, string? Error)> BuildPreviewAsync(
        int projectId, CsvDocument doc, Dictionary<string, string> mapping)
    {
        var project = await _db.Projects.AsNoTracking()
            .Include(p => p.Subnets)
            .Include(p => p.Devices)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == projectId);
        if (project == null) return (null, "Projet introuvable.");

        if (!mapping.ContainsKey("name") || string.IsNullOrWhiteSpace(mapping["name"]))
            return (null, "La colonne « name » est obligatoire.");

        var preview = new ImportPreview { Document = doc, Mapping = mapping };
        var existingDevices = project.Devices.Where(d => !d.IsArchived).ToList();
        var knownIps = new HashSet<string>(existingDevices
            .Where(d => Validators.TryParseIPv4(d.IpAddress, out _))
            .Select(d => ConflictChecker.Normalize(d.IpAddress)!), StringComparer.Ordinal);
        var fileIps = new HashSet<string>(StringComparer.Ordinal);
        var fileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fileAssets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var field in mapping.Keys)
        {
            if (!Fields.Contains(field))
                preview.GlobalErrors.Add($"Champ inconnu ignoré : {field}");
        }
        foreach (var header in doc.Headers)
        {
            if (!mapping.Values.Contains(header))
                preview.GlobalErrors.Add($"Colonne non mappée ignorée : {header}");
        }

        for (var i = 0; i < doc.Rows.Count; i++)
        {
            var cells = doc.Rows[i];
            string Get(string field)
            {
                if (!mapping.TryGetValue(field, out var header)) return "";
                var idx = doc.Headers.FindIndex(h => string.Equals(h, header, StringComparison.OrdinalIgnoreCase));
                return idx >= 0 && idx < cells.Count ? (cells[idx] ?? "").Trim() : "";
            }

            var row = new ImportRow
            {
                Line = i + 2,
                Name = Get("name"),
                Ip = Get("ip"),
                Type = Get("type"),
                Subnet = Get("subnet"),
                Service = Get("service"),
                Location = Get("location"),
                AssetTag = Get("asset_tag"),
                Mac = Get("mac"),
                Status = Get("status"),
                Description = Get("description")
            };
            var result = new ImportRowResult { Row = row };

            if (string.IsNullOrWhiteSpace(row.Name))
                result.Errors.Add("E01 : le nom est vide.");
            else if (!fileNames.Add(row.Name))
                result.Errors.Add($"E01 : nom en doublon dans le fichier ({row.Name}).");

            if (!string.IsNullOrWhiteSpace(row.Ip))
            {
                if (!Validators.TryParseIPv4(row.Ip, out var ip))
                {
                    result.Errors.Add($"E02 : adresse IP invalide ({row.Ip}).");
                }
                else
                {
                    var normalizedIp = Validators.ToIPString(ip);
                    row.Ip = normalizedIp;
                    if (knownIps.Contains(normalizedIp))
                        result.Errors.Add($"E03 : l'adresse {normalizedIp} existe déjà dans le projet.");
                    if (!fileIps.Add(normalizedIp))
                        result.Errors.Add($"E03 : l'adresse {normalizedIp} est répétée dans le fichier.");
                }
            }
            else
            {
                result.DataStatus = DeviceDataStatuses.Partiel;
                result.Warnings.Add("W02 : IP absente, équipement marqué PARTIEL.");
            }

            if (!string.IsNullOrWhiteSpace(row.Type))
            {
                var shortCode = row.Type.Trim().ToUpperInvariant();
                if (DeviceCatalog.ShortTypes.Contains(shortCode))
                {
                    result.DeviceType = DeviceCatalog.FromShortCode(shortCode);
                }
                else if (DeviceCatalog.Types.Contains(row.Type.Trim(), StringComparer.OrdinalIgnoreCase))
                {
                    result.DeviceType = DeviceCatalog.Types.First(t => string.Equals(t, row.Type.Trim(), StringComparison.OrdinalIgnoreCase));
                }
                else
                {
                    result.Errors.Add($"E04 : type inconnu ({row.Type}).");
                }
            }
            else
            {
                result.DeviceType = "Autre équipement";
            }

            if (!string.IsNullOrWhiteSpace(row.Mac))
            {
                if (!Validators.IsValidMac(row.Mac))
                    result.Errors.Add($"E05 : adresse MAC invalide ({row.Mac}).");
                else result.NormalizedMac = Validators.NormalizeMac(row.Mac);
            }

            if (!string.IsNullOrWhiteSpace(row.Subnet))
            {
                var subnet = FindSubnet(project.Subnets, row.Subnet);
                if (subnet == null)
                {
                    result.Warnings.Add($"E06 : sous-réseau introuvable ({row.Subnet}), équipement créé sans sous-réseau.");
                }
                else
                {
                    result.SubnetId = subnet.Id;
                    result.SubnetName = subnet.Name;
                    if (!string.IsNullOrWhiteSpace(row.Ip) && Validators.TryParseIPv4(row.Ip, out var ip) &&
                        Validators.TryParseIPv4(subnet.NetworkAddress, out var sn) &&
                        !IpCalculator.Contains(sn, subnet.Prefix, ip))
                        result.Warnings.Add($"W01 : l'IP {row.Ip} est hors de la plage {subnet.Name} ({subnet.NetworkAddress}/{subnet.Prefix}).");
                }
            }
            else if (Validators.TryParseIPv4(row.Ip, out var rowIp))
            {
                var auto = project.Subnets.FirstOrDefault(s => Validators.TryParseIPv4(s.NetworkAddress, out var sn) &&
                                                               IpCalculator.Contains(sn, s.Prefix, rowIp));
                if (auto != null)
                {
                    result.SubnetId = auto.Id;
                    result.SubnetName = auto.Name;
                }
            }

            if (!string.IsNullOrWhiteSpace(row.AssetTag))
            {
                if (!fileAssets.Add(row.AssetTag))
                    result.Errors.Add($"E07 : identifiant d'actif répété dans le fichier ({row.AssetTag}).");
            }

            result.NormalizedStatus = NormalizeStatus(row.Status);
            result.DataStatus = result.DataStatus == DeviceDataStatuses.Partiel || string.IsNullOrWhiteSpace(row.Ip)
                ? DeviceDataStatuses.Partiel
                : (result.SubnetId == null ? DeviceDataStatuses.Partiel : DeviceDataStatuses.Complet);

            if (string.IsNullOrWhiteSpace(row.Ip) || result.SubnetId == null)
                result.DataStatus = DeviceDataStatuses.Partiel;

            var existing = FindExisting(existingDevices, row.AssetTag, row.Name);
            if (existing != null)
            {
                result.Action = "UPDATE";
                if (!result.IsValid)
                {
                    // Un doublon d'IP sur la ligne existante elle-même n'est pas un conflit.
                    result.Errors.RemoveAll(e => e.StartsWith("E03") && Validators.TryParseIPv4(row.Ip, out var rip) &&
                                                 ConflictChecker.Normalize(existing.IpAddress) == Validators.ToIPString(rip));
                    if (result.IsValid) result.Action = "UPDATE";
                }
            }
            else
            {
                result.Action = "CREATE";
            }

            if (!result.IsValid) result.Action = "ERROR";
            preview.Rows.Add(result);
        }

        return (preview, null);
    }

    public async Task<ImportReport> ApplyAsync(int projectId, ImportPreview preview, bool applyValidOnly, int userId)
    {
        var project = await _db.Projects.Include(p => p.Devices).FirstOrDefaultAsync(p => p.Id == projectId);
        if (project == null) return new ImportReport(false, "Projet introuvable.", 0, 0, 0, 0);
        if (!applyValidOnly && !preview.CanApplyAllOrNothing)
            return new ImportReport(false, "Import annulé : certaines lignes contiennent des erreurs (mode tout ou rien).", 0, 0, 0, preview.ErrorCount);

        var rows = applyValidOnly ? preview.Rows.Where(r => r.IsValid).ToList() : preview.Rows;
        var created = 0;
        var updated = 0;
        var skipped = preview.Rows.Count - rows.Count;

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var existing = await _db.Devices.Where(d => d.ProjectId == projectId && !d.IsArchived).ToListAsync();
            foreach (var r in rows)
            {
                var row = r.Row;
                var device = FindExisting(existing, row.AssetTag, row.Name);
                var isNew = device == null;
                if (isNew)
                {
                    device = new Device
                    {
                        ProjectId = projectId,
                        Name = row.Name!.Trim(),
                        CreatedAt = DateTime.Now,
                        Provenance = Provenances.Imported
                    };
                    _db.Devices.Add(device);
                }

                // Mise à jour prudente : une cellule vide n'écrase jamais une valeur existante.
                if (!string.IsNullOrWhiteSpace(row.Name)) device!.Name = row.Name.Trim();
                if (!string.IsNullOrWhiteSpace(row.Ip)) device!.IpAddress = row.Ip;
                if (r.DeviceType != null) device!.DeviceType = r.DeviceType;
                if (!string.IsNullOrWhiteSpace(row.Service)) device!.Department = row.Service.Trim();
                if (!string.IsNullOrWhiteSpace(row.Location)) device!.Location = row.Location.Trim();
                if (!string.IsNullOrWhiteSpace(row.AssetTag)) device!.AssetTag = row.AssetTag.Trim();
                if (!string.IsNullOrWhiteSpace(r.NormalizedMac)) device!.MacAddress = r.NormalizedMac;
                if (!string.IsNullOrWhiteSpace(r.NormalizedStatus)) device!.Status = r.NormalizedStatus;
                if (!string.IsNullOrWhiteSpace(row.Description)) device!.Description = row.Description.Trim();
                if (r.SubnetId.HasValue) device!.SubnetId = r.SubnetId;
                device!.DataStatus = r.DataStatus;
                device.Provenance = Provenances.Imported;
                device.UpdatedAt = DateTime.Now;

                if (isNew) { created++; existing.Add(device); }
                else updated++;
            }

            project.UpdatedAt = DateTime.Now;
            project.Version++;
            await _db.SaveChangesAsync();

            await _journal.LogAsync(projectId, JournalCategories.Import, "Import CSV",
                $"{preview.Document.FileName} : {preview.Rows.Count} ligne(s) lue(s), {created} créée(s), {updated} mise(s) à jour, {skipped} ignorée(s), {preview.ErrorCount} erreur(s).",
                entityType: "IMPORT", entityId: null, userId: userId);
            await _audit.LogAsync("IMPORT_CSV", projectId,
                $"Import {preview.Document.FileName} : {created} créé(s), {updated} mis à jour, {preview.ErrorCount} erreur(s)", userId);

            await tx.CommitAsync();
            return new ImportReport(true, null, created, updated, skipped, preview.ErrorCount);
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync();
            return new ImportReport(false, "Import annulé : conflit de données (" + ex.InnerException?.Message + ").", 0, 0, 0, 0);
        }
    }

    public static CsvDocument QuickEntryDocument(string text)
    {
        var doc = new CsvDocument { FileName = "saisie-rapide.csv", Headers = new List<string> { "name", "ip", "type", "subnet", "service", "location", "asset_tag", "mac", "status", "description" } };
        var lineNo = 0;
        foreach (var raw in (text ?? "").Replace("\r", "").Split('\n'))
        {
            lineNo++;
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var cells = line.Split(';').Select(c => c.Trim()).ToList();
            while (cells.Count < doc.Headers.Count) cells.Add("");
            doc.Rows.Add(cells.Take(doc.Headers.Count).ToList());
        }
        return doc;
    }

    private static Device? FindExisting(List<Device> devices, string? assetTag, string? name)
    {
        if (!string.IsNullOrWhiteSpace(assetTag))
        {
            var byAsset = devices.FirstOrDefault(d => string.Equals(d.AssetTag, assetTag.Trim(), StringComparison.OrdinalIgnoreCase));
            if (byAsset != null) return byAsset;
        }
        if (!string.IsNullOrWhiteSpace(name))
            return devices.FirstOrDefault(d => string.Equals(d.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        return null;
    }

    private static Subnet? FindSubnet(List<Subnet> subnets, string value)
    {
        var v = value.Trim();
        var byName = subnets.FirstOrDefault(s => string.Equals(s.Name, v, StringComparison.OrdinalIgnoreCase));
        if (byName != null) return byName;
        if (Validators.TryParseCidr(v, out _, out _))
            return subnets.FirstOrDefault(s => string.Equals($"{s.NetworkAddress}/{s.Prefix}", v, StringComparison.OrdinalIgnoreCase));
        return null;
    }

    private static string? NormalizeStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return null;
        var s = status.Trim().ToLowerInvariant();
        if (s is "affecte" or "affecté" or "affectee" or "affectée" or "assigned") return "Affectée";
        if (s is "reserve" or "réservé" or "reservee" or "réservée") return "Réservée";
        if (s is "libre" or "disponible" or "free") return "Disponible";
        if (s is "hors service" or "hs" or "down") return "Hors service";
        return null;
    }

    private static string Normalize(string header) =>
        header.Trim().ToLowerInvariant().Replace("_", " ").Replace("-", " ").Replace("  ", " ");

    private static char DetectDelimiter(string headerLine)
    {
        var candidates = new[] { ';', ',', '\t' };
        return candidates.OrderByDescending(c => headerLine.Count(ch => ch == c)).First();
    }

    private static List<string> ParseLine(string line, char delimiter)
    {
        var cells = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else inQuotes = !inQuotes;
            }
            else if (ch == delimiter && !inQuotes)
            {
                cells.Add(current.ToString());
                current.Clear();
            }
            else current.Append(ch);
        }
        cells.Add(current.ToString());
        return cells;
    }

    private static List<string> SplitRecords(string content)
    {
        var records = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < content.Length; i++)
        {
            var ch = content[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < content.Length && content[i + 1] == '"') { current.Append("\"\""); i++; }
                else { inQuotes = !inQuotes; current.Append(ch); }
            }
            else if ((ch == '\n' || ch == '\r') && !inQuotes)
            {
                if (ch == '\r' && i + 1 < content.Length && content[i + 1] == '\n') i++;
                records.Add(current.ToString());
                current.Clear();
            }
            else current.Append(ch);
        }
        if (current.Length > 0) records.Add(current.ToString());
        return records;
    }
}

/// <summary>Conserve le fichier importé entre l'aperçu et l'application, côté serveur.</summary>
public sealed class ImportSessionStore
{
    private readonly ConcurrentDictionary<string, (CsvDocument Document, DateTime Created)> _items = new();

    public string Store(CsvDocument document)
    {
        Cleanup();
        var id = Guid.NewGuid().ToString("N");
        _items[id] = (document, DateTime.UtcNow);
        return id;
    }

    public CsvDocument? Get(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return _items.TryGetValue(id, out var item) && item.Created > DateTime.UtcNow.AddHours(-1)
            ? item.Document : null;
    }

    private void Cleanup()
    {
        foreach (var pair in _items.Where(p => p.Value.Created < DateTime.UtcNow.AddHours(-1)).ToList())
            _items.TryRemove(pair.Key, out _);
    }
}
