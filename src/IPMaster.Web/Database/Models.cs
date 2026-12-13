namespace IPMaster.Web.Database;

// ---------------------------------------------------------------------------
// IP MASTER 2.1 – modèle aligné sur le cahier des charges v1.3 (périmètre v1.2)
// Neuf tables : USERS, PROJECTS, PROJECT_ACCESS, ACCESS_CODES, SUBNETS,
//               DEVICES, CALCULATIONS, AUDIT_LOG, WORK_JOURNAL
// ---------------------------------------------------------------------------

public class User
{
    public int Id { get; set; }
    /// <summary>Email normalisé en minuscules, unique.</summary>
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string DisplayName { get; set; } = "";
    /// <summary>ADMIN ou USER.</summary>
    public string GlobalRole { get; set; } = UserRoles.User;
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? LastLoginAt { get; set; }

    public List<Project> OwnedProjects { get; set; } = new();
    public List<ProjectAccess> Accesses { get; set; } = new();
}

public class Project
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    /// <summary>Réseau principal au format CIDR (ex. 192.168.10.0/24). Nullable en reprise.</summary>
    public string? MainNetwork { get; set; }
    public int? OwnerId { get; set; }
    public User? Owner { get; set; }
    /// <summary>GREENFIELD ou BROWNFIELD.</summary>
    public string Mode { get; set; } = ProjectModes.Greenfield;
    /// <summary>BROUILLON, INVENTAIRE, ACTIF ou ARCHIVE.</summary>
    public string Status { get; set; } = ProjectStatuses.Actif;
    public int Version { get; set; } = 1;
    public bool ReserveGateway { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public List<Subnet> Subnets { get; set; } = new();
    public List<Device> Devices { get; set; } = new();
    public List<SavedCalculation> Calculations { get; set; } = new();
    public List<ProjectAccess> Accesses { get; set; } = new();
    public List<AccessCode> AccessCodes { get; set; } = new();
    public List<WorkJournalEntry> Journal { get; set; } = new();
}

public class ProjectAccess
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project? Project { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    /// <summary>OWNER, EDITOR ou VIEWER.</summary>
    public string Role { get; set; } = AccessRoles.Viewer;
    public int? GrantedBy { get; set; }
    public DateTime GrantedAt { get; set; } = DateTime.Now;
    public DateTime? RevokedAt { get; set; }
}

public class AccessCode
{
    public int Id { get; set; }
    /// <summary>4 caractères publics, stockés en clair pour retrouver la ligne.</summary>
    public string PublicId { get; set; } = "";
    public int ProjectId { get; set; }
    public Project? Project { get; set; }
    /// <summary>Hachage PBKDF2 de la partie secrète (12 caractères). Aucun code en clair n'est conservé.</summary>
    public string CodeHash { get; set; } = "";
    /// <summary>VIEWER (défaut) ou EDITOR.</summary>
    public string Role { get; set; } = AccessRoles.Viewer;
    public string? BoundEmail { get; set; }
    public int? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime ExpiresAt { get; set; } = DateTime.Now.AddDays(7);
    public int MaxUses { get; set; } = 1;
    public int UsedCount { get; set; }
    public DateTime? RevokedAt { get; set; }
    public DateTime? LastUsedAt { get; set; }
}

public class Subnet
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project? Project { get; set; }
    public string Name { get; set; } = "";
    public string NetworkAddress { get; set; } = "";
    public int Prefix { get; set; }
    public string Netmask { get; set; } = "";
    public string Broadcast { get; set; } = "";
    public long HostsRequired { get; set; }
    /// <summary>FLSM, VLSM, GENERATED ou MANUEL.</summary>
    public string Source { get; set; } = "MANUEL";
    /// <summary>GENERATED, IMPORTED, DECLARED ou VERIFIED.</summary>
    public string Provenance { get; set; } = Provenances.Declared;
    public bool IsLegacy { get; set; }
    public bool IsArchived { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public class Device
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project? Project { get; set; }
    public int? SubnetId { get; set; }
    public Subnet? Subnet { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Chaîne vide autorisée pour une donnée partielle.</summary>
    public string IpAddress { get; set; } = "";
    public string? MacAddress { get; set; }
    public string DeviceType { get; set; } = "Autre équipement";
    public string? Department { get; set; }
    public string? Location { get; set; }
    public string Status { get; set; } = "Affectée";
    public string? Description { get; set; }
    /// <summary>COMPLET, PARTIEL ou INCONNU.</summary>
    public string DataStatus { get; set; } = DeviceDataStatuses.Complet;
    /// <summary>GENERATED, IMPORTED, DECLARED ou VERIFIED.</summary>
    public string Provenance { get; set; } = Provenances.Declared;
    public string? AssetTag { get; set; }
    public DateTime? LastVerifiedAt { get; set; }
    public bool IsArchived { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

public class SavedCalculation
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project? Project { get; set; }
    public string? Label { get; set; }
    public string InputAddress { get; set; } = "";
    public int Prefix { get; set; }
    public string Mask { get; set; } = "";
    public string Network { get; set; } = "";
    public string Broadcast { get; set; } = "";
    public string FirstUsable { get; set; } = "";
    public string LastUsable { get; set; } = "";
    public long TotalAddresses { get; set; }
    public long UsableHosts { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public class ActivityLog
{
    public int Id { get; set; }
    public string Message { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Journal de sécurité (AUDIT_LOG) : qui a fait quoi, du point de vue sécurité.</summary>
public class AuditLogEntry
{
    public int Id { get; set; }
    public int? UserId { get; set; }
    public User? User { get; set; }
    public int? ProjectId { get; set; }
    public Project? Project { get; set; }
    public string Action { get; set; } = "";
    public string? Details { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Journal de travaux (WORK_JOURNAL) : qu'est-il arrivé au réseau ?</summary>
public class WorkJournalEntry
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project? Project { get; set; }
    public int? UserId { get; set; }
    public User? User { get; set; }
    public string Category { get; set; } = JournalCategories.Note;
    public string Source { get; set; } = "MANUAL";
    public string? EntityType { get; set; }
    public int? EntityId { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? BeforeState { get; set; }
    public string? AfterState { get; set; }
    public string Status { get; set; } = "RESOLU";
    public string? SessionLabel { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public static class UserRoles
{
    public const string Admin = "ADMIN";
    public const string User = "USER";
}

public static class AccessRoles
{
    public const string Owner = "OWNER";
    public const string Editor = "EDITOR";
    public const string Viewer = "VIEWER";

    public static string Label(string? role) => role switch
    {
        Owner => "Propriétaire",
        Editor => "Éditeur",
        Viewer => "Lecteur",
        _ => "Aucun accès"
    };
}

public static class ProjectModes
{
    public const string Greenfield = "GREENFIELD";
    public const string Brownfield = "BROWNFIELD";
    public static string Label(string? mode) => mode == Brownfield ? "Reprise" : "Conception";
}

public static class ProjectStatuses
{
    public const string Brouillon = "BROUILLON";
    public const string Inventaire = "INVENTAIRE";
    public const string Actif = "ACTIF";
    public const string Archive = "ARCHIVE";

    public static readonly string[] All = { Brouillon, Inventaire, Actif, Archive };

    public static string Label(string? status) => status switch
    {
        Brouillon => "Brouillon",
        Inventaire => "Inventaire",
        Archive => "Archivé",
        _ => "Actif"
    };
}

public static class DeviceDataStatuses
{
    public const string Complet = "COMPLET";
    public const string Partiel = "PARTIEL";
    public const string Inconnu = "INCONNU";
    public static readonly string[] All = { Complet, Partiel, Inconnu };
}

public static class Provenances
{
    public const string Generated = "GENERATED";
    public const string Imported = "IMPORTED";
    public const string Declared = "DECLARED";
    public const string Verified = "VERIFIED";
    public static readonly string[] All = { Generated, Imported, Declared, Verified };

    public static string Label(string? provenance) => provenance switch
    {
        Generated => "Généré",
        Imported => "Importé",
        Verified => "Vérifié",
        _ => "Déclaré"
    };
}

public static class JournalCategories
{
    public const string Generation = "GENERATION";
    public const string Creation = "CREATION";
    public const string Modification = "MODIFICATION";
    public const string Suppression = "SUPPRESSION";
    public const string Import = "IMPORT";
    public const string Archivage = "ARCHIVAGE";
    public const string Intervention = "INTERVENTION";
    public const string Incident = "INCIDENT";
    public const string Maintenance = "MAINTENANCE";
    public const string Verification = "VERIFICATION";
    public const string Note = "NOTE";

    public static readonly string[] All =
    {
        Generation, Creation, Modification, Suppression, Import, Archivage,
        Intervention, Incident, Maintenance, Verification, Note
    };

    public static readonly string[] Manual = { Intervention, Incident, Maintenance, Verification, Note };

    public static string Label(string? category) => category switch
    {
        Generation => "Génération",
        Creation => "Création",
        Modification => "Modification",
        Suppression => "Suppression",
        Import => "Import",
        Archivage => "Archivage",
        Intervention => "Intervention",
        Incident => "Incident",
        Maintenance => "Maintenance",
        Verification => "Vérification",
        _ => "Note"
    };
}

public static class DeviceCatalog
{
    public static readonly string[] Types =
    {
        "Routeur", "Commutateur", "Serveur", "Ordinateur",
        "Imprimante réseau", "Point d'accès Wi-Fi", "Autre équipement"
    };

    public static readonly string[] ShortTypes = { "PC", "SRV", "GW", "SW", "AP", "PRN", "AUT" };

    public static readonly string[] Statuses = { "Affectée", "Réservée", "Disponible", "Hors service" };

    public static string FromShortCode(string? code) => (code ?? "").Trim().ToUpperInvariant() switch
    {
        "PC" => "Ordinateur",
        "SRV" => "Serveur",
        "GW" => "Routeur",
        "SW" => "Commutateur",
        "AP" => "Point d'accès Wi-Fi",
        "PRN" => "Imprimante réseau",
        _ => "Autre équipement"
    };

    public static string ToShortCode(string? type) => type switch
    {
        "Ordinateur" => "PC",
        "Serveur" => "SRV",
        "Routeur" => "GW",
        "Commutateur" => "SW",
        "Point d'accès Wi-Fi" => "AP",
        "Imprimante réseau" => "PRN",
        _ => "AUT"
    };
}
