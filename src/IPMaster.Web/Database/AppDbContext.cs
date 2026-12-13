using Microsoft.EntityFrameworkCore;

namespace IPMaster.Web.Database;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Subnet> Subnets => Set<Subnet>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<SavedCalculation> Calculations => Set<SavedCalculation>();
    public DbSet<ActivityLog> Activities => Set<ActivityLog>();
    public DbSet<User> Users => Set<User>();
    public DbSet<ProjectAccess> ProjectAccesses => Set<ProjectAccess>();
    public DbSet<AccessCode> AccessCodes => Set<AccessCode>();
    public DbSet<AuditLogEntry> AuditLogs => Set<AuditLogEntry>();
    public DbSet<WorkJournalEntry> WorkJournal => Set<WorkJournalEntry>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>().ToTable("USERS");
        b.Entity<Project>().ToTable("PROJECTS");
        b.Entity<ProjectAccess>().ToTable("PROJECT_ACCESS");
        b.Entity<AccessCode>().ToTable("ACCESS_CODES");
        b.Entity<Subnet>().ToTable("SUBNETS");
        b.Entity<Device>().ToTable("DEVICES");
        b.Entity<SavedCalculation>().ToTable("CALCULATIONS");
        b.Entity<ActivityLog>().ToTable("ACTIVITIES");
        b.Entity<AuditLogEntry>().ToTable("AUDIT_LOG");
        b.Entity<WorkJournalEntry>().ToTable("WORK_JOURNAL");

        b.Entity<User>().Property(u => u.Email).HasMaxLength(200).IsRequired();
        b.Entity<User>().Property(u => u.DisplayName).HasMaxLength(120).IsRequired();
        b.Entity<User>().Property(u => u.PasswordHash).HasMaxLength(400).IsRequired();
        b.Entity<User>().HasIndex(u => u.Email).IsUnique().HasDatabaseName("IX_USERS_Email");

        b.Entity<Project>().Property(p => p.Name).HasMaxLength(100).IsRequired();
        b.Entity<Project>().HasIndex(p => p.Name).HasDatabaseName("IX_PROJECTS_Name");
        b.Entity<Project>().HasIndex(p => p.OwnerId).HasDatabaseName("IX_PROJECTS_OwnerId");
        b.Entity<Project>()
            .HasOne(p => p.Owner).WithMany(u => u.OwnedProjects)
            .HasForeignKey(p => p.OwnerId).OnDelete(DeleteBehavior.SetNull);

        b.Entity<ProjectAccess>().HasIndex(a => new { a.ProjectId, a.UserId })
            .IsUnique().HasDatabaseName("IX_PROJECT_ACCESS_ProjectId_UserId");
        b.Entity<ProjectAccess>().HasIndex(a => a.UserId).HasDatabaseName("IX_PROJECT_ACCESS_UserId");
        b.Entity<ProjectAccess>()
            .HasOne(a => a.Project).WithMany(p => p.Accesses)
            .HasForeignKey(a => a.ProjectId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ProjectAccess>()
            .HasOne(a => a.User).WithMany(u => u.Accesses)
            .HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<AccessCode>().Property(c => c.PublicId).HasMaxLength(8).IsRequired();
        b.Entity<AccessCode>().HasIndex(c => c.PublicId).IsUnique().HasDatabaseName("IX_ACCESS_CODES_PublicId");
        b.Entity<AccessCode>().HasIndex(c => c.ProjectId).HasDatabaseName("IX_ACCESS_CODES_ProjectId");
        b.Entity<AccessCode>()
            .HasOne(c => c.Project).WithMany(p => p.AccessCodes)
            .HasForeignKey(c => c.ProjectId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<Subnet>()
            .HasOne(s => s.Project).WithMany(p => p.Subnets)
            .HasForeignKey(s => s.ProjectId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<Device>()
            .HasOne(d => d.Project).WithMany(p => p.Devices)
            .HasForeignKey(d => d.ProjectId).OnDelete(DeleteBehavior.Cascade);

        // Un sous-réseau supprimé ne supprime pas ses équipements : ils deviennent non rattachés.
        b.Entity<Device>()
            .HasOne(d => d.Subnet).WithMany()
            .HasForeignKey(d => d.SubnetId).OnDelete(DeleteBehavior.SetNull);

        // Unicité de l'adresse IP sur les lignes actives uniquement (index partiel).
        // Le filtre diffère selon le fournisseur : booléen natif en PostgreSQL,
        // entier 0/1 en SQLite.
        var isPostgres = Database.IsNpgsql();
        var falseLiteral = isPostgres ? "false" : "0";

        b.Entity<Device>().HasIndex(d => new { d.ProjectId, d.IpAddress })
            .IsUnique()
            .HasFilter($"\"IpAddress\" IS NOT NULL AND \"IpAddress\" <> '' AND \"IsArchived\" = {falseLiteral}")
            .HasDatabaseName("IX_DEVICES_ProjectId_IpAddress");

        // Unicité de l'identifiant d'actif sur les lignes actives.
        b.Entity<Device>().HasIndex(d => new { d.ProjectId, d.AssetTag })
            .IsUnique()
            .HasFilter($"\"AssetTag\" IS NOT NULL AND \"AssetTag\" <> '' AND \"IsArchived\" = {falseLiteral}")
            .HasDatabaseName("IX_DEVICES_ProjectId_AssetTag");

        b.Entity<SavedCalculation>()
            .HasOne(c => c.Project).WithMany(p => p.Calculations)
            .HasForeignKey(c => c.ProjectId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<WorkJournalEntry>().HasIndex(w => new { w.ProjectId, w.CreatedAt })
            .HasDatabaseName("IX_WORK_JOURNAL_ProjectId_CreatedAt");
        b.Entity<WorkJournalEntry>()
            .HasOne(w => w.Project).WithMany(p => p.Journal)
            .HasForeignKey(w => w.ProjectId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<WorkJournalEntry>()
            .HasOne(w => w.User).WithMany()
            .HasForeignKey(w => w.UserId).OnDelete(DeleteBehavior.SetNull);

        b.Entity<AuditLogEntry>().HasIndex(a => a.CreatedAt).HasDatabaseName("IX_AUDIT_LOG_CreatedAt");
        b.Entity<AuditLogEntry>()
            .HasOne(a => a.User).WithMany()
            .HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<AuditLogEntry>()
            .HasOne(a => a.Project).WithMany()
            .HasForeignKey(a => a.ProjectId).OnDelete(DeleteBehavior.SetNull);

        // PostgreSQL : l'application manipule des dates locales (DateTime.Now).
        // On utilise donc "timestamp without time zone" pour éviter que Npgsql
        // refuse les DateTime de type Local/Unspecified. SQLite n'est pas concerné.
        if (isPostgres)
        {
            foreach (var entityType in b.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    if (property.ClrType == typeof(DateTime) || property.ClrType == typeof(DateTime?))
                        property.SetColumnType("timestamp without time zone");
                }
            }
        }
    }
}
