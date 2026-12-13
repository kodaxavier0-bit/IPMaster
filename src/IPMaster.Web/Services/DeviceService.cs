using IPMaster.Web.Core;
using IPMaster.Web.Database;
using Microsoft.EntityFrameworkCore;

namespace IPMaster.Web.Services;

/// <summary>Données saisies pour un équipement (id = 0 pour un ajout).</summary>
public class DeviceForm
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string? Name { get; set; }
    public string? IpAddress { get; set; }
    public string? MacAddress { get; set; }
    public string? DeviceType { get; set; }
    public string? Department { get; set; }
    public int? SubnetId { get; set; }
    public string? Location { get; set; }
    public string? Status { get; set; }
    public string? Description { get; set; }

    // --- v1.2 : données partielles, provenance et identifiant d'actif ---------
    public string? AssetTag { get; set; }
    public string? DataStatus { get; set; }
    public string? Provenance { get; set; }
    /// <summary>Autorise l'absence d'adresse IP (mode reprise / saisie rapide).</summary>
    public bool AllowPartialData { get; set; }
    /// <summary>Marque l'équipement comme vérifié lors de l'enregistrement.</summary>
    public bool VerifyNow { get; set; }
}

public class DeviceService
{
    private readonly AppDbContext _db;
    private readonly ActivityService _activity;
    private readonly JournalService? _journal;

    public DeviceService(AppDbContext db, ActivityService activity) : this(db, activity, null) { }

    public DeviceService(AppDbContext db, ActivityService activity, JournalService? journal)
    {
        _db = db;
        _activity = activity;
        _journal = journal;
    }

    public async Task<List<Device>> SearchAsync(
        int projectId, string? text, string? type, int? subnetId,
        bool includeArchived = false, string? dataStatus = null, string? provenance = null)
    {
        var q = _db.Devices.AsNoTracking().Include(d => d.Subnet)
            .Where(d => d.ProjectId == projectId);

        if (!includeArchived) q = q.Where(d => !d.IsArchived);
        if (!string.IsNullOrWhiteSpace(type)) q = q.Where(d => d.DeviceType == type);
        if (subnetId.HasValue) q = q.Where(d => d.SubnetId == subnetId.Value);
        if (!string.IsNullOrWhiteSpace(dataStatus)) q = q.Where(d => d.DataStatus == dataStatus);
        if (!string.IsNullOrWhiteSpace(provenance)) q = q.Where(d => d.Provenance == provenance);
        if (!string.IsNullOrWhiteSpace(text))
        {
            var t = text.Trim();
            q = q.Where(d => EF.Functions.Like(d.Name, $"%{t}%")
                          || EF.Functions.Like(d.IpAddress, $"%{t}%")
                          || (d.MacAddress != null && EF.Functions.Like(d.MacAddress, $"%{t}%"))
                          || (d.Department != null && EF.Functions.Like(d.Department, $"%{t}%"))
                          || (d.Location != null && EF.Functions.Like(d.Location, $"%{t}%"))
                          || (d.AssetTag != null && EF.Functions.Like(d.AssetTag, $"%{t}%")));
        }

        var list = await q.ToListAsync();
        // Tri par adresse IP numérique, les données partielles en fin de liste.
        return list.OrderBy(d => Validators.TryParseIPv4(d.IpAddress, out var v) ? v : uint.MaxValue)
                   .ThenBy(d => d.Name)
                   .ToList();
    }

    public Task<Device?> GetAsync(int id) =>
        _db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);

    public async Task<OpResult> SaveAsync(int projectId, DeviceForm f)
    {
        var project = await _db.Projects.Include(p => p.Subnets).Include(p => p.Devices)
            .AsSplitQuery().FirstOrDefaultAsync(p => p.Id == projectId);
        if (project == null) return OpResult.Fail("Projet introuvable.");
        if (project.Status == ProjectStatuses.Archive)
            return OpResult.Fail("Le projet est archivé : aucune modification n'est autorisée.");

        // --- Validation des champs ---
        var nameError = Validators.ValidateName(f.Name, "Le nom de l'équipement");
        if (nameError != null) return OpResult.Fail(nameError);

        string? ipText = null;
        uint ip = 0;
        var hasIp = !string.IsNullOrWhiteSpace(f.IpAddress);
        if (hasIp)
        {
            if (!Validators.TryParseIPv4(f.IpAddress, out ip))
                return OpResult.Fail("Adresse IPv4 invalide (ex. 192.168.10.5).");
            ipText = Validators.ToIPString(ip);
        }
        else if (!f.AllowPartialData)
        {
            // Comportement historique : la saisie d'un équipement complet exige une IP.
            return OpResult.Fail("Adresse IPv4 invalide (ex. 192.168.10.5).");
        }

        string? mac = null;
        if (!string.IsNullOrWhiteSpace(f.MacAddress))
        {
            if (!Validators.IsValidMac(f.MacAddress))
                return OpResult.Fail("Adresse MAC invalide (format attendu : AA:BB:CC:DD:EE:FF).");
            mac = Validators.NormalizeMac(f.MacAddress);
        }

        var type = DeviceCatalog.Types.Contains(f.DeviceType ?? "") ? f.DeviceType! : "Autre équipement";
        var status = DeviceCatalog.Statuses.Contains(f.Status ?? "") ? f.Status! : "Affectée";
        if (f.Department?.Length > 100 || f.Location?.Length > 100)
            return OpResult.Fail("Le service et l'emplacement sont limités à 100 caractères.");
        if (f.Description?.Length > 500)
            return OpResult.Fail("La description ne doit pas dépasser 500 caractères.");

        var assetTag = string.IsNullOrWhiteSpace(f.AssetTag) ? null : f.AssetTag.Trim();
        if (assetTag?.Length > 100)
            return OpResult.Fail("L'identifiant d'actif est limité à 100 caractères.");

        int? excludeId = f.Id > 0 ? f.Id : null;

        // --- Détection des conflits ---
        if (ipText != null && ConflictChecker.IsDuplicate(project.Devices.Where(d => !d.IsArchived), ipText, excludeId))
        {
            var other = project.Devices.First(d => d.Id != excludeId && !d.IsArchived &&
                                                   ConflictChecker.Normalize(d.IpAddress) == ipText);
            return OpResult.Fail($"Conflit : l'adresse {ipText} est déjà affectée à « {other.Name} » dans ce projet. Enregistrement refusé.");
        }

        if (assetTag != null && project.Devices.Any(d => d.Id != excludeId && !d.IsArchived &&
                                                         string.Equals(d.AssetTag, assetTag, StringComparison.OrdinalIgnoreCase)))
        {
            return OpResult.Fail($"Conflit : l'identifiant d'actif « {assetTag} » est déjà utilisé dans ce projet.");
        }

        // --- Cohérence avec le sous-réseau ---
        Subnet? subnet = null;
        if (f.SubnetId.HasValue)
        {
            subnet = project.Subnets.FirstOrDefault(s => s.Id == f.SubnetId.Value);
            if (subnet == null) return OpResult.Fail("Sous-réseau introuvable dans ce projet.");
        }
        else if (ipText != null)
        {
            // Rattachement automatique au sous-réseau qui contient l'adresse
            subnet = project.Subnets.FirstOrDefault(s =>
                !s.IsArchived && Validators.TryParseIPv4(s.NetworkAddress, out var sn) && IpCalculator.Contains(sn, s.Prefix, ip));
        }

        if (subnet != null && ipText != null)
        {
            Validators.TryParseIPv4(subnet.NetworkAddress, out var sn);
            if (!IpCalculator.Contains(sn, subnet.Prefix, ip))
                return OpResult.Fail($"L'adresse {ipText} n'appartient pas au sous-réseau « {subnet.Name} » ({subnet.NetworkAddress}/{subnet.Prefix}).");

            if (subnet.Prefix <= 30)
            {
                Validators.TryParseIPv4(subnet.Broadcast, out var bc);
                if (ip == sn) return OpResult.Fail($"{ipText} est l'adresse réseau de « {subnet.Name} » : elle ne peut pas être affectée.");
                if (ip == bc) return OpResult.Fail($"{ipText} est l'adresse de broadcast de « {subnet.Name} » : elle ne peut pas être affectée.");
            }
        }

        // --- Enregistrement ---
        Device device;
        bool isNew = f.Id <= 0;
        if (isNew)
        {
            device = new Device { ProjectId = projectId, CreatedAt = DateTime.Now };
            _db.Devices.Add(device);
        }
        else
        {
            device = project.Devices.FirstOrDefault(d => d.Id == f.Id)!;
            if (device == null) return OpResult.Fail("Équipement introuvable.");
        }

        var before = isNew ? null : Describe(device);
        device.Name = f.Name!.Trim();
        device.IpAddress = ipText ?? "";
        device.MacAddress = mac;
        device.DeviceType = type;
        device.Department = string.IsNullOrWhiteSpace(f.Department) ? null : f.Department.Trim();
        device.Location = string.IsNullOrWhiteSpace(f.Location) ? null : f.Location.Trim();
        device.Status = status;
        device.Description = string.IsNullOrWhiteSpace(f.Description) ? null : f.Description.Trim();
        device.SubnetId = subnet?.Id;
        device.AssetTag = assetTag;
        device.UpdatedAt = DateTime.Now;
        device.IsArchived = false;

        // Statut de complétude : jamais COMPLET sans IP et sans sous-réseau.
        var requestedStatus = f.DataStatus;
        if (requestedStatus == DeviceDataStatuses.Inconnu)
            device.DataStatus = DeviceDataStatuses.Inconnu;
        else if (ipText == null || subnet == null)
            device.DataStatus = DeviceDataStatuses.Partiel;
        else if (DeviceDataStatuses.All.Contains(requestedStatus ?? ""))
            device.DataStatus = requestedStatus!;
        else
            device.DataStatus = DeviceDataStatuses.Complet;

        // Provenance : conservée à la modification sauf demande explicite.
        if (f.VerifyNow)
        {
            device.Provenance = Provenances.Verified;
            device.LastVerifiedAt = DateTime.Now;
        }
        else if (Provenances.All.Contains(f.Provenance ?? ""))
        {
            device.Provenance = f.Provenance!;
        }
        else if (isNew)
        {
            device.Provenance = Provenances.Declared;
        }

        project.UpdatedAt = DateTime.Now;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return OpResult.Fail($"Conflit : l'adresse {(ipText ?? "(vide)")} existe déjà dans ce projet.");
        }

        await _activity.LogAsync($"Équipement {(isNew ? "ajouté" : "modifié")} : {device.Name} ({device.IpAddress}) – projet {project.Name}");
        if (_journal != null)
        {
            await _journal.LogAsync(projectId,
                isNew ? JournalCategories.Creation : JournalCategories.Modification,
                isNew ? "Équipement ajouté" : "Équipement modifié",
                $"{device.Name} ({device.IpAddress}) – {device.DataStatus}.",
                entityType: "DEVICE", entityId: device.Id,
                beforeState: before, afterState: Describe(device));
        }
        return OpResult.Success();
    }

    /// <summary>Archivage logique : l'équipement quitte l'inventaire actif et libère son IP.</summary>
    public async Task<OpResult> ArchiveAsync(int id)
    {
        var device = await _db.Devices.Include(d => d.Project).FirstOrDefaultAsync(d => d.Id == id);
        if (device == null) return OpResult.Fail("Équipement introuvable.");
        if (device.IsArchived) return OpResult.Fail("Cet équipement est déjà archivé.");

        device.IsArchived = true;
        device.UpdatedAt = DateTime.Now;
        if (device.Project != null) device.Project.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        await _activity.LogAsync($"Équipement archivé : {device.Name} ({device.IpAddress})");

        if (_journal != null)
            await _journal.LogAsync(device.ProjectId, JournalCategories.Archivage, "Équipement archivé",
                $"{device.Name} ({device.IpAddress}) – l'adresse est libérée.",
                entityType: "DEVICE", entityId: device.Id);
        return OpResult.Success();
    }

    public async Task<OpResult> RestoreAsync(int id)
    {
        var device = await _db.Devices.Include(d => d.Project).FirstOrDefaultAsync(d => d.Id == id);
        if (device == null) return OpResult.Fail("Équipement introuvable.");
        if (!device.IsArchived) return OpResult.Fail("Cet équipement n'est pas archivé.");

        // Une IP archivée peut avoir été réattribuée : on refuse le retour en conflit.
        var conflict = await _db.Devices.AnyAsync(d => d.ProjectId == device.ProjectId && d.Id != device.Id &&
                                                       !d.IsArchived && d.IpAddress == device.IpAddress && d.IpAddress != "");
        if (conflict)
            return OpResult.Fail("Impossible de restaurer : cette adresse IP a été réattribuée.");

        device.IsArchived = false;
        device.UpdatedAt = DateTime.Now;
        if (device.Project != null) device.Project.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        await _activity.LogAsync($"Équipement restauré : {device.Name} ({device.IpAddress})");

        if (_journal != null)
            await _journal.LogAsync(device.ProjectId, JournalCategories.Modification, "Équipement restauré",
                $"{device.Name} ({device.IpAddress}) réintègre l'inventaire actif.",
                entityType: "DEVICE", entityId: device.Id);
        return OpResult.Success();
    }

    /// <summary>Marque l'équipement comme vérifié sur le terrain.</summary>
    public async Task<OpResult> VerifyAsync(int id)
    {
        var device = await _db.Devices.Include(d => d.Project).FirstOrDefaultAsync(d => d.Id == id);
        if (device == null) return OpResult.Fail("Équipement introuvable.");

        device.LastVerifiedAt = DateTime.Now;
        device.Provenance = Provenances.Verified;
        device.UpdatedAt = DateTime.Now;
        if (Validators.TryParseIPv4(device.IpAddress, out _) && device.SubnetId != null)
            device.DataStatus = DeviceDataStatuses.Complet;
        else
            device.DataStatus = DeviceDataStatuses.Partiel;

        await _db.SaveChangesAsync();
        await _activity.LogAsync($"Équipement vérifié : {device.Name} ({device.IpAddress})");

        if (_journal != null)
            await _journal.LogAsync(device.ProjectId, JournalCategories.Verification, "Vérification d'équipement",
                $"{device.Name} ({device.IpAddress}) vérifié sur le terrain.",
                entityType: "DEVICE", entityId: device.Id);
        return OpResult.Success();
    }

    public async Task<OpResult> DeleteAsync(int id)
    {
        var device = await _db.Devices.Include(d => d.Project).FirstOrDefaultAsync(d => d.Id == id);
        if (device == null) return OpResult.Fail("Équipement introuvable.");
        var label = $"{device.Name} ({device.IpAddress})";
        if (device.Project != null) device.Project.UpdatedAt = DateTime.Now;
        _db.Devices.Remove(device);
        await _db.SaveChangesAsync();
        await _activity.LogAsync($"Équipement supprimé : {label}");
        return OpResult.Success();
    }

    private static string Describe(Device d) =>
        $"{d.Name} | {d.IpAddress} | {d.DeviceType} | {d.DataStatus} | {d.Provenance}";
}
