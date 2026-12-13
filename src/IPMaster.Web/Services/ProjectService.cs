using IPMaster.Web.Core;
using IPMaster.Web.Database;
using Microsoft.EntityFrameworkCore;

namespace IPMaster.Web.Services;

public class ProjectService
{
    private readonly AppDbContext _db;
    private readonly ActivityService _activity;
    private readonly JournalService? _journal;

    public ProjectService(AppDbContext db, ActivityService activity) : this(db, activity, null) { }

    public ProjectService(AppDbContext db, ActivityService activity, JournalService? journal)
    {
        _db = db;
        _activity = activity;
        _journal = journal;
    }

    // -----------------------------------------------------------------------
    // Lecture
    // -----------------------------------------------------------------------
    public Task<List<Project>> ListAsync() =>
        _db.Projects.AsNoTracking().OrderBy(p => p.Name).ToListAsync();

    /// <summary>Liste compacte avec les compteurs, utilisée par l'API et le client TCP.</summary>
    public Task<List<ProjectOverview>> ListOverviewAsync() =>
        _db.Projects.AsNoTracking()
            .OrderBy(p => p.Name)
            .Select(p => new ProjectOverview(
                p.Id, p.Name, p.Description, p.MainNetwork,
                p.Subnets.Count(s => !s.IsArchived),
                p.Devices.Count(d => !d.IsArchived),
                p.CreatedAt, p.UpdatedAt,
                p.Mode, p.Status, p.Version,
                p.Owner != null ? p.Owner.DisplayName : null))
            .ToListAsync();

    /// <summary>Liste compacte des seuls projets accessibles à un utilisateur.</summary>
    public Task<List<ProjectOverview>> ListAccessibleOverviewAsync(int userId) =>
        _db.Projects.AsNoTracking()
            .Where(p => p.OwnerId == userId || p.Accesses.Any(a => a.UserId == userId && a.RevokedAt == null))
            .OrderBy(p => p.Name)
            .Select(p => new ProjectOverview(
                p.Id, p.Name, p.Description, p.MainNetwork,
                p.Subnets.Count(s => !s.IsArchived),
                p.Devices.Count(d => !d.IsArchived),
                p.CreatedAt, p.UpdatedAt,
                p.Mode, p.Status, p.Version,
                p.Owner != null ? p.Owner.DisplayName : null))
            .ToListAsync();

    public Task<Project?> GetAsync(int id) =>
        _db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);

    /// <summary>Projet avec sous-réseaux, équipements et calculs.</summary>
    public Task<Project?> GetFullAsync(int id) =>
        _db.Projects.AsNoTracking()
            .Include(p => p.Subnets)
            .Include(p => p.Devices)
            .Include(p => p.Calculations)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id);

    // -----------------------------------------------------------------------
    // Validation
    // -----------------------------------------------------------------------
    private static OpResult Validate(string? name, string? description, string? mainNetwork, out string? normalizedNetwork)
    {
        normalizedNetwork = null;
        var nameError = Validators.ValidateName(name, "Le nom du projet");
        if (nameError != null) return OpResult.Fail(nameError);
        if (description != null && description.Length > 500)
            return OpResult.Fail("La description ne doit pas dépasser 500 caractères.");

        if (!string.IsNullOrWhiteSpace(mainNetwork))
        {
            if (!Validators.TryParseCidr(mainNetwork, out var net, out var prefix))
                return OpResult.Fail("Réseau principal invalide : utilisez le format CIDR (ex. 192.168.10.0/24).");
            normalizedNetwork = $"{Validators.ToIPString(net)}/{prefix}";
        }
        return OpResult.Success();
    }

    private static string NormalizeMode(string? mode) =>
        mode == ProjectModes.Brownfield ? ProjectModes.Brownfield : ProjectModes.Greenfield;

    private static string NormalizeStatus(string? status) =>
        ProjectStatuses.All.Contains(status ?? "") ? status! : ProjectStatuses.Actif;

    // -----------------------------------------------------------------------
    // Création / modification
    // -----------------------------------------------------------------------
    /// <summary>Création historique (sans propriétaire), conservée pour l'API et les tests.</summary>
    public async Task<(OpResult Result, int? Id)> CreateAsync(string? name, string? description, string? mainNetwork)
    {
        var check = Validate(name, description, mainNetwork, out var net);
        if (!check.Ok) return (check, null);

        var project = new Project
        {
            Name = name!.Trim(),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            MainNetwork = net,
            Mode = ProjectModes.Greenfield,
            Status = ProjectStatuses.Actif,
            Version = 1,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        };
        _db.Projects.Add(project);
        await _db.SaveChangesAsync();
        await _activity.LogAsync($"Projet créé : {project.Name}");
        return (OpResult.Success(), project.Id);
    }

    /// <summary>Création par un compte : le créateur devient propriétaire et reçoit un accès OWNER.</summary>
    public async Task<(OpResult Result, int? Id)> CreateForUserAsync(
        int ownerId, string? name, string? description, string? mainNetwork,
        string? mode = null, string? status = null)
    {
        var check = Validate(name, description, mainNetwork, out var net);
        if (!check.Ok) return (check, null);

        var project = new Project
        {
            Name = name!.Trim(),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            MainNetwork = net,
            OwnerId = ownerId,
            Mode = NormalizeMode(mode),
            Status = NormalizeStatus(status),
            Version = 1,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        };
        _db.Projects.Add(project);
        await _db.SaveChangesAsync();

        _db.ProjectAccesses.Add(new ProjectAccess
        {
            ProjectId = project.Id,
            UserId = ownerId,
            Role = AccessRoles.Owner,
            GrantedBy = ownerId,
            GrantedAt = DateTime.Now
        });
        await _db.SaveChangesAsync();

        await _activity.LogAsync($"Projet créé : {project.Name}");
        if (_journal != null)
            await _journal.LogAsync(project.Id, JournalCategories.Creation, "Création du projet",
                $"Projet « {project.Name} » créé en mode {ProjectModes.Label(project.Mode)}.",
                entityType: "PROJECT", entityId: project.Id, userId: ownerId);
        return (OpResult.Success(), project.Id);
    }

    public async Task<OpResult> UpdateAsync(int id, string? name, string? description, string? mainNetwork)
    {
        var check = Validate(name, description, mainNetwork, out var net);
        if (!check.Ok) return check;

        var project = await _db.Projects.FindAsync(id);
        if (project == null) return OpResult.Fail("Projet introuvable.");

        var structural = project.MainNetwork != net;
        project.Name = name!.Trim();
        project.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        project.MainNetwork = net;
        project.UpdatedAt = DateTime.Now;
        if (structural) project.Version++;
        await _db.SaveChangesAsync();
        await _activity.LogAsync($"Projet modifié : {project.Name}");
        return OpResult.Success();
    }

    /// <summary>Modification complète depuis l'interface (mode, statut, version, journal).</summary>
    public async Task<OpResult> UpdateForUserAsync(
        int id, int userId, string? name, string? description, string? mainNetwork,
        string? mode, string? status)
    {
        var check = Validate(name, description, mainNetwork, out var net);
        if (!check.Ok) return check;

        var project = await _db.Projects.Include(p => p.Subnets).FirstOrDefaultAsync(p => p.Id == id);
        if (project == null) return OpResult.Fail("Projet introuvable.");

        var newMode = NormalizeMode(mode);
        var newStatus = NormalizeStatus(status);
        var structural = project.MainNetwork != net || project.Mode != newMode;

        project.Name = name!.Trim();
        project.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        project.MainNetwork = net;
        project.Mode = newMode;
        project.Status = newStatus;
        project.UpdatedAt = DateTime.Now;
        if (structural) project.Version++;
        await _db.SaveChangesAsync();

        await _activity.LogAsync($"Projet modifié : {project.Name}");
        if (_journal != null)
            await _journal.LogAsync(project.Id, JournalCategories.Modification, "Projet modifié",
                structural
                    ? $"Modification structurelle (version {project.Version})."
                    : "Mise à jour des informations du projet.",
                entityType: "PROJECT", entityId: project.Id, userId: userId);
        return OpResult.Success();
    }

    public async Task<OpResult> SetStatusAsync(int projectId, string? status, int userId)
    {
        if (!ProjectStatuses.All.Contains(status ?? ""))
            return OpResult.Fail("Statut invalide.");
        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId);
        if (project == null) return OpResult.Fail("Projet introuvable.");

        project.Status = status!;
        project.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        if (_journal != null)
            await _journal.LogAsync(projectId, JournalCategories.Modification, "Statut du projet modifié",
                $"Nouveau statut : {ProjectStatuses.Label(status)}.",
                entityType: "PROJECT", entityId: projectId, userId: userId);
        return OpResult.Success();
    }

    public async Task<OpResult> ArchiveAsync(int projectId, int userId)
    {
        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId);
        if (project == null) return OpResult.Fail("Projet introuvable.");
        if (project.Status == ProjectStatuses.Archive) return OpResult.Fail("Ce projet est déjà archivé.");

        project.Status = ProjectStatuses.Archive;
        project.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        if (_journal != null)
            await _journal.LogAsync(projectId, JournalCategories.Archivage, "Projet archivé",
                "Le projet passe en lecture seule (statut ARCHIVE).",
                entityType: "PROJECT", entityId: projectId, userId: userId);
        return OpResult.Success();
    }

    public async Task<OpResult> DeleteAsync(int id)
    {
        var project = await _db.Projects.FindAsync(id);
        if (project == null) return OpResult.Fail("Projet introuvable.");
        var name = project.Name;
        _db.Projects.Remove(project);
        await _db.SaveChangesAsync();
        await _activity.LogAsync($"Projet supprimé : {name}");
        return OpResult.Success();
    }

    // -----------------------------------------------------------------------
    // Calculs et sous-réseaux
    // -----------------------------------------------------------------------
    public async Task<OpResult> SaveCalculationAsync(int projectId, IpCalcResult r)
    {
        var project = await _db.Projects.FindAsync(projectId);
        if (project == null) return OpResult.Fail("Projet introuvable.");

        _db.Calculations.Add(new SavedCalculation
        {
            ProjectId = projectId,
            InputAddress = r.InputAddress,
            Prefix = r.Prefix,
            Mask = r.Mask,
            Network = r.Network,
            Broadcast = r.Broadcast,
            FirstUsable = r.FirstUsable,
            LastUsable = r.LastUsable,
            TotalAddresses = r.TotalAddresses,
            UsableHosts = r.UsableHosts,
            CreatedAt = DateTime.Now
        });
        project.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        await _activity.LogAsync($"Calcul {r.Network}/{r.Prefix} enregistré dans le projet {project.Name}");
        return OpResult.Success();
    }

    /// <summary>Remplace le plan de sous-réseaux du projet par le plan fourni.</summary>
    public async Task<OpResult> ReplaceSubnetsAsync(
        int projectId, string mainNetworkCidr, IEnumerable<SubnetPlan> plans, int? userId = null)
    {
        var project = await _db.Projects.Include(p => p.Subnets).FirstOrDefaultAsync(p => p.Id == projectId);
        if (project == null) return OpResult.Fail("Projet introuvable.");

        var list = plans.ToList();
        var blocks = list.Select(p =>
        {
            Validators.TryParseIPv4(p.NetworkAddress, out var n);
            return (n, p.Prefix);
        }).ToList();
        if (SubnetPlanner.HasOverlap(blocks))
            return OpResult.Fail("Les sous-réseaux se chevauchent : enregistrement refusé.");

        _db.Subnets.RemoveRange(project.Subnets);
        foreach (var p in list)
        {
            _db.Subnets.Add(new Subnet
            {
                ProjectId = projectId,
                Name = p.Name,
                NetworkAddress = p.NetworkAddress,
                Prefix = p.Prefix,
                Netmask = p.Mask,
                Broadcast = p.Broadcast,
                HostsRequired = p.HostsRequired,
                Source = "PLANNER",
                Provenance = Provenances.Generated,
                CreatedAt = DateTime.Now
            });
        }
        project.MainNetwork = mainNetworkCidr;
        project.UpdatedAt = DateTime.Now;
        project.Version++;
        await _db.SaveChangesAsync();
        await _activity.LogAsync($"{list.Count} sous-réseaux enregistrés dans le projet {project.Name}");

        if (_journal != null && userId != null)
            await _journal.LogAsync(projectId, JournalCategories.Generation, "Plan de sous-réseaux enregistré",
                $"{list.Count} sous-réseau(x) enregistrés depuis {mainNetworkCidr} (version {project.Version}).",
                entityType: "SUBNET", userId: userId);
        return OpResult.Success();
    }

    // -----------------------------------------------------------------------
    // Statistiques
    // -----------------------------------------------------------------------
    public async Task<DashboardStats> StatsAsync() => new(
        await _db.Projects.CountAsync(),
        await _db.Subnets.CountAsync(s => !s.IsArchived),
        await _db.Devices.CountAsync(d => !d.IsArchived),
        await _db.Devices.Where(d => !d.IsArchived).Select(d => d.IpAddress).Distinct().CountAsync());

    /// <summary>Compteurs limités aux projets accessibles à l'utilisateur.</summary>
    public async Task<DashboardStats> StatsForUserAsync(int userId)
    {
        var projectIds = _db.Projects
            .Where(p => p.OwnerId == userId || p.Accesses.Any(a => a.UserId == userId && a.RevokedAt == null))
            .Select(p => p.Id);

        return new DashboardStats(
            await projectIds.CountAsync(),
            await _db.Subnets.CountAsync(s => !s.IsArchived && projectIds.Contains(s.ProjectId)),
            await _db.Devices.CountAsync(d => !d.IsArchived && projectIds.Contains(d.ProjectId)),
            await _db.Devices.Where(d => !d.IsArchived && projectIds.Contains(d.ProjectId))
                .Select(d => d.IpAddress).Distinct().CountAsync());
    }
}

public record DashboardStats(int Projects, int Subnets, int Devices, int DistinctIps);

public record ProjectOverview(
    int Id,
    string Name,
    string? Description,
    string? MainNetwork,
    int SubnetCount,
    int DeviceCount,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? Mode = null,
    string? Status = null,
    int Version = 1,
    string? OwnerName = null);
