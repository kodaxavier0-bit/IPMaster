using System.Globalization;
using System.Text;
using IPMaster.Web.Core;
using IPMaster.Web.Database;

namespace IPMaster.Web.Services;

public class GreenfieldServiceInput
{
    public string? Name { get; set; }
    public string? Code { get; set; }
    public int Desktops { get; set; }
    public int Servers { get; set; }
    public int Printers { get; set; }
    public int AccessPoints { get; set; }
    public bool NeedGateway { get; set; } = true;
}

public record GreenfieldRequest(
    string? ProjectName,
    string? Description,
    string? NetworkAddress,
    int Prefix,
    bool ReserveGateway,
    bool SkeletonOnly,
    string? NamingPattern,
    List<GreenfieldServiceInput> Services,
    int StartOffset = 0);

public record GreenfieldSubnet(
    string Name,
    string Code,
    string NetworkAddress,
    int Prefix,
    string Mask,
    string Broadcast,
    string FirstUsable,
    string LastUsable,
    long HostsRequired,
    long HostsAvailable,
    long Remaining);

public record GreenfieldDevice(
    string Name,
    string IpAddress,
    string DeviceType,
    string ServiceName,
    string SubnetName,
    string Role);

public record GreenfieldPreview(
    bool Ok,
    string? Error,
    string? MainNetwork,
    List<GreenfieldSubnet> Subnets,
    List<GreenfieldDevice> Devices,
    List<string> Warnings,
    long TotalCapacity,
    long UsedAddresses);

public record SectorTemplate(string Key, string Name, string Description, List<GreenfieldServiceInput> Services);

/// <summary>
/// Assistant greenfield : réutilise le moteur VLSM, nomme les équipements et
/// génère le projet en une seule transaction.
/// </summary>
public class GreenfieldService
{
    private readonly AppDbContext _db;
    private readonly JournalService _journal;

    public GreenfieldService(AppDbContext db, JournalService journal)
    {
        _db = db;
        _journal = journal;
    }

    public static readonly List<SectorTemplate> Templates = new()
    {
        new("pme", "PME", "Direction, comptabilité, informatique, serveurs et Wi-Fi.",
            new List<GreenfieldServiceInput>
            {
                new() { Name = "Direction", Code = "DIR", Desktops = 10, Printers = 1 },
                new() { Name = "Comptabilite", Code = "CPT", Desktops = 15, Printers = 2 },
                new() { Name = "Informatique", Code = "INFO", Desktops = 20, Servers = 3, Printers = 1 },
                new() { Name = "Wi-Fi invites", Code = "WIFI", Desktops = 20, AccessPoints = 2 }
            }),
        new("ecole", "École", "Administration, salles de classe, laboratoire et Wi-Fi.",
            new List<GreenfieldServiceInput>
            {
                new() { Name = "Administration", Code = "ADM", Desktops = 15, Printers = 2 },
                new() { Name = "Salle informatique", Code = "INFO", Desktops = 30, Printers = 1 },
                new() { Name = "Laboratoire", Code = "LAB", Desktops = 20, Servers = 1 },
                new() { Name = "Wi-Fi eleves", Code = "WIFI", Desktops = 50, AccessPoints = 4 }
            }),
        new("banque", "Banque", "Agence, guichets, salle serveurs et réseau invités.",
            new List<GreenfieldServiceInput>
            {
                new() { Name = "Guichets", Code = "GUI", Desktops = 12, Printers = 2 },
                new() { Name = "Direction", Code = "DIR", Desktops = 8, Printers = 1 },
                new() { Name = "Salle serveurs", Code = "SRV", Servers = 6, Printers = 1 },
                new() { Name = "Wi-Fi invites", Code = "WIFI", Desktops = 25, AccessPoints = 2 }
            }),
        new("labo", "Laboratoire", "Postes de mesure, serveurs de calcul et imprimantes.",
            new List<GreenfieldServiceInput>
            {
                new() { Name = "Recherche", Code = "RCH", Desktops = 24, Servers = 2, Printers = 2 },
                new() { Name = "Mesures", Code = "MES", Desktops = 16, AccessPoints = 1 },
                new() { Name = "Direction", Code = "DIR", Desktops = 6, Printers = 1 }
            })
    };

    public static SectorTemplate? FindTemplate(string? key) =>
        Templates.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));

    public GreenfieldPreview Preview(GreenfieldRequest request)
    {
        var warnings = new List<string>();
        var nameError = Validators.ValidateName(request.ProjectName, "Le nom du projet");
        if (nameError != null) return Fail(nameError);

        if (!Validators.TryParseIPv4(request.NetworkAddress, out var ip))
            return Fail("Adresse réseau de départ invalide.");
        if (request.Prefix < 0 || request.Prefix > 32)
            return Fail("Le préfixe doit être compris entre /0 et /32.");
        if ((ip & IpCalculator.PrefixToMask(request.Prefix)) != ip)
            return Fail("L'adresse de départ doit être une adresse réseau alignée sur son préfixe.");

        var services = request.Services.Where(s => !string.IsNullOrWhiteSpace(s.Name)).ToList();
        if (services.Count == 0) return Fail("Ajoutez au moins un service.");
        if (services.Count > 100) return Fail("Le nombre de services est limité à 100.");

        var pattern = string.IsNullOrWhiteSpace(request.NamingPattern) ? "{SERVICE}-{TYPE}-{NNN}" : request.NamingPattern.Trim();
        if (!pattern.Contains("{TYPE}") || !pattern.Contains("{NNN}"))
            return Fail("La convention de nommage doit contenir les jetons {TYPE} et {NNN}.");

        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var needs = new List<ServiceNeed>();
        var codesByService = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var s in services)
        {
            if (s.Desktops < 0 || s.Servers < 0 || s.Printers < 0 || s.AccessPoints < 0 || s.Desktops > 10000)
                return Fail($"Volumes invalides pour le service « {s.Name} ».");
            if (s.Desktops + s.Servers + s.Printers + s.AccessPoints == 0)
                return Fail($"Le service « {s.Name} » ne contient aucun équipement.");

            var baseCode = BuildCode(s.Code, s.Name!);
            var code = baseCode;
            var suffix = 2;
            while (!codes.Add(code)) code = baseCode + suffix++;
            codesByService[s.Name!.Trim()] = code;

            var hosts = s.Desktops + s.Servers + s.Printers + s.AccessPoints;
            if (request.ReserveGateway && s.NeedGateway) hosts += 1;
            if (hosts < 1) hosts = 1;
            needs.Add(new ServiceNeed(s.Name!.Trim(), hosts));
        }

        var plan = SubnetPlanner.Vlsm(request.NetworkAddress, request.Prefix, needs);
        if (!plan.Ok) return Fail(plan.Error ?? "Planification impossible.");

        var subnets = new List<GreenfieldSubnet>();
        var devices = new List<GreenfieldDevice>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var used = 0L;

        foreach (var block in plan.Subnets)
        {
            var service = services.First(s => string.Equals(s.Name!.Trim(), block.Name, StringComparison.OrdinalIgnoreCase));
            var code = codesByService[block.Name];
            var subnetDraft = new GreenfieldSubnet(block.Name, code, block.NetworkAddress, block.Prefix, block.Mask,
                block.Broadcast, block.FirstUsable, block.LastUsable, block.HostsRequired, block.HostsAvailable, block.Remaining);
            subnets.Add(subnetDraft);

            if (request.SkeletonOnly)
            {
                if (request.ReserveGateway && service.NeedGateway)
                {
                    var gwName = BuildName(pattern, code, "GW", 1, 2);
                    devices.Add(new GreenfieldDevice(gwName, block.FirstUsable, "Routeur", block.Name, block.Name, "Passerelle"));
                    names.Add(gwName);
                }
                continue;
            }

            Validators.TryParseIPv4(block.FirstUsable, out var first);
            Validators.TryParseIPv4(block.LastUsable, out var last);
            var cursor = (long)first + Math.Max(0, request.StartOffset);
            if (cursor > last)
                return Fail($"L'offset de départ dépasse la plage du service « {block.Name} ».");

            void Add(string type, string deviceType, string role, int number, int width)
            {
                if (cursor > last) return;
                var deviceName = BuildName(pattern, code, type, number, width);
                if (!names.Add(deviceName)) return;
                devices.Add(new GreenfieldDevice(deviceName, Validators.ToIPString((uint)cursor), deviceType, block.Name, block.Name, role));
                cursor++;
                used++;
            }

            if (request.ReserveGateway && service.NeedGateway)
                Add("GW", "Routeur", "Passerelle", 1, 2);

            int Width(int count) => count >= 100 ? 3 : 2;
            var width = (Func<int, int>)Width;
            for (var i = 1; i <= service.Servers; i++) Add("SRV", "Serveur", "Serveur", i, width(service.Servers));
            for (var i = 1; i <= service.Printers; i++) Add("PRN", "Imprimante réseau", "Imprimante", i, width(service.Printers));
            for (var i = 1; i <= service.AccessPoints; i++) Add("AP", "Point d'accès Wi-Fi", "Point d'accès", i, width(service.AccessPoints));
            for (var i = 1; i <= service.Desktops; i++) Add("PC", "Ordinateur", "Poste de travail", i, width(service.Desktops));
        }

        if (devices.Count > 5000) return Fail("La génération est limitée à 5000 équipements par projet.");
        if (!request.SkeletonOnly && devices.Count == 0) return Fail("Aucun équipement à générer.");

        // Détection de collision de noms (convention sans jeton SERVICE par exemple).
        var duplicate = devices.GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null) return Fail($"Collision de nom : « {duplicate.Key} ». Ajoutez {{SERVICE}} à la convention.");

        var totalCapacity = (long)IpCalculator.BlockSize(request.Prefix);
        if (request.Prefix <= 30) totalCapacity -= 2;
        if (totalCapacity < used)
            warnings.Add("La capacité utile du réseau principal est inférieure au nombre d'équipements générés.");

        return new GreenfieldPreview(true, null, $"{Validators.ToIPString(ip)}/{request.Prefix}",
            subnets, devices, warnings, totalCapacity, used);
    }

    public async Task<(OpResult Result, int? ProjectId)> GenerateAsync(GreenfieldRequest request, int ownerId)
    {
        var preview = Preview(request);
        if (!preview.Ok) return (OpResult.Fail(preview.Error ?? "Aperçu invalide."), null);

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var project = new Project
            {
                Name = request.ProjectName!.Trim(),
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                MainNetwork = preview.MainNetwork,
                OwnerId = ownerId,
                Mode = ProjectModes.Greenfield,
                Status = request.SkeletonOnly ? ProjectStatuses.Brouillon : ProjectStatuses.Actif,
                Version = 1,
                ReserveGateway = request.ReserveGateway,
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now
            };
            _db.Projects.Add(project);
            await _db.SaveChangesAsync();

            _db.ProjectAccesses.Add(new ProjectAccess
            {
                ProjectId = project.Id, UserId = ownerId, Role = AccessRoles.Owner,
                GrantedBy = ownerId, GrantedAt = DateTime.Now
            });

            var subnetIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in preview.Subnets)
            {
                var entity = new Subnet
                {
                    ProjectId = project.Id,
                    Name = s.Name,
                    NetworkAddress = s.NetworkAddress,
                    Prefix = s.Prefix,
                    Netmask = s.Mask,
                    Broadcast = s.Broadcast,
                    HostsRequired = s.HostsRequired,
                    Source = "GENERATED",
                    Provenance = Provenances.Generated,
                    CreatedAt = DateTime.Now
                };
                _db.Subnets.Add(entity);
                await _db.SaveChangesAsync();
                subnetIds[s.Name] = entity.Id;
            }

            foreach (var d in preview.Devices)
            {
                _db.Devices.Add(new Device
                {
                    ProjectId = project.Id,
                    SubnetId = subnetIds.TryGetValue(d.SubnetName, out var sid) ? sid : null,
                    Name = d.Name,
                    IpAddress = d.IpAddress,
                    DeviceType = d.DeviceType,
                    Department = d.ServiceName,
                    Status = "Affectée",
                    DataStatus = DeviceDataStatuses.Complet,
                    Provenance = Provenances.Generated,
                    Description = d.Role,
                    CreatedAt = DateTime.Now,
                    UpdatedAt = DateTime.Now
                });
            }
            await _db.SaveChangesAsync();

            await _journal.LogAsync(project.Id, JournalCategories.Generation, "Génération automatique du réseau",
                $"{preview.Subnets.Count} sous-réseau(x) et {preview.Devices.Count} équipement(s) générés depuis {preview.MainNetwork}. Convention : {request.NamingPattern ?? "{SERVICE}-{TYPE}-{NNN}"}.",
                entityType: "PROJECT", entityId: project.Id, userId: ownerId);

            await tx.CommitAsync();
            return (OpResult.Success(), project.Id);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return (OpResult.Fail("Génération annulée : " + ex.Message), null);
        }
    }

    public static string BuildCode(string? requested, string name)
    {
        var source = string.IsNullOrWhiteSpace(requested) ? name : requested!;
        var normalized = source.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToUpperInvariant(ch));
            if (sb.Length >= 6) break;
        }
        var code = sb.Length == 0 ? "SRV" : sb.ToString();
        if (code.Length < 2) code += "X";
        return code;
    }

    private static string BuildName(string pattern, string code, string type, int number, int width) =>
        pattern.Replace("{SERVICE}", code, StringComparison.OrdinalIgnoreCase)
               .Replace("{TYPE}", type, StringComparison.OrdinalIgnoreCase)
               .Replace("{NNN}", number.ToString("D" + Math.Max(1, width), CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);

    private static GreenfieldPreview Fail(string error) =>
        new(false, error, null, new List<GreenfieldSubnet>(), new List<GreenfieldDevice>(), new List<string>(), 0, 0);
}
