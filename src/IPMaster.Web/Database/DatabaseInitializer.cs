using System.Data.Common;
using IPMaster.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace IPMaster.Web.Database;

/// <summary>
/// Initialise la base (SQLite ou PostgreSQL) et applique les évolutions de schéma
/// sans perdre les données existantes. SQLite conserve la compatibilité avec les
/// versions précédentes qui n'utilisaient pas de migrations EF.
/// </summary>
public static class DatabaseInitializer
{
    public static void Initialize(AppDbContext db, string adminEmail, string adminPassword, string adminName)
    {
        // EF Core crée la base et le schéma complet si nécessaire (SQLite ou PostgreSQL).
        db.Database.EnsureCreated();

        // SQLite : les versions précédentes n'utilisaient pas de migrations EF ;
        // on complète donc le schéma existant sans perdre les données.
        // PostgreSQL : la base est neuve, EnsureCreated a créé toutes les tables.
        if (db.Database.IsSqlite())
        {
            var conn = db.Database.GetDbConnection();
            var wasClosed = conn.State != System.Data.ConnectionState.Open;
            if (wasClosed) conn.Open();

            try
            {
                CreateNewTables(conn);
                UpgradeExistingTables(conn);
                CreateIndexes(conn);
            }
            finally
            {
                if (wasClosed) conn.Close();
            }
        }

        SeedAdministrator(db, adminEmail, adminPassword, adminName);
    }

    // -----------------------------------------------------------------------
    // Tables ajoutées par la version 1.2 du cahier des charges.
    // -----------------------------------------------------------------------
    private static void CreateNewTables(DbConnection conn)
    {
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS "USERS" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_USERS" PRIMARY KEY AUTOINCREMENT,
                "Email" TEXT NOT NULL,
                "PasswordHash" TEXT NOT NULL,
                "DisplayName" TEXT NOT NULL,
                "GlobalRole" TEXT NOT NULL,
                "IsActive" INTEGER NOT NULL,
                "MustChangePassword" INTEGER NOT NULL,
                "CreatedAt" TEXT NOT NULL,
                "LastLoginAt" TEXT NULL
            );
            """);

        Exec(conn, """
            CREATE TABLE IF NOT EXISTS "PROJECT_ACCESS" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_PROJECT_ACCESS" PRIMARY KEY AUTOINCREMENT,
                "ProjectId" INTEGER NOT NULL,
                "UserId" INTEGER NOT NULL,
                "Role" TEXT NOT NULL,
                "GrantedBy" INTEGER NULL,
                "GrantedAt" TEXT NOT NULL,
                "RevokedAt" TEXT NULL
            );
            """);

        Exec(conn, """
            CREATE TABLE IF NOT EXISTS "ACCESS_CODES" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_ACCESS_CODES" PRIMARY KEY AUTOINCREMENT,
                "PublicId" TEXT NOT NULL,
                "ProjectId" INTEGER NOT NULL,
                "CodeHash" TEXT NOT NULL,
                "Role" TEXT NOT NULL,
                "BoundEmail" TEXT NULL,
                "CreatedBy" INTEGER NULL,
                "CreatedAt" TEXT NOT NULL,
                "ExpiresAt" TEXT NOT NULL,
                "MaxUses" INTEGER NOT NULL,
                "UsedCount" INTEGER NOT NULL,
                "RevokedAt" TEXT NULL,
                "LastUsedAt" TEXT NULL
            );
            """);

        Exec(conn, """
            CREATE TABLE IF NOT EXISTS "AUDIT_LOG" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_AUDIT_LOG" PRIMARY KEY AUTOINCREMENT,
                "UserId" INTEGER NULL,
                "ProjectId" INTEGER NULL,
                "Action" TEXT NOT NULL,
                "Details" TEXT NULL,
                "IpAddress" TEXT NULL,
                "CreatedAt" TEXT NOT NULL
            );
            """);

        Exec(conn, """
            CREATE TABLE IF NOT EXISTS "WORK_JOURNAL" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_WORK_JOURNAL" PRIMARY KEY AUTOINCREMENT,
                "ProjectId" INTEGER NOT NULL,
                "UserId" INTEGER NULL,
                "Category" TEXT NOT NULL,
                "Source" TEXT NOT NULL,
                "EntityType" TEXT NULL,
                "EntityId" INTEGER NULL,
                "Title" TEXT NOT NULL,
                "Description" TEXT NULL,
                "BeforeState" TEXT NULL,
                "AfterState" TEXT NULL,
                "Status" TEXT NOT NULL,
                "SessionLabel" TEXT NULL,
                "CreatedAt" TEXT NOT NULL
            );
            """);
    }

    // -----------------------------------------------------------------------
    // Colonnes ajoutées aux tables existantes.
    // -----------------------------------------------------------------------
    private static void UpgradeExistingTables(DbConnection conn)
    {
        AddColumn(conn, "PROJECTS", "OwnerId", "INTEGER NULL");
        AddColumn(conn, "PROJECTS", "Mode", "TEXT NOT NULL DEFAULT 'GREENFIELD'");
        AddColumn(conn, "PROJECTS", "Status", "TEXT NOT NULL DEFAULT 'ACTIF'");
        AddColumn(conn, "PROJECTS", "Version", "INTEGER NOT NULL DEFAULT 1");
        AddColumn(conn, "PROJECTS", "ReserveGateway", "INTEGER NOT NULL DEFAULT 1");

        AddColumn(conn, "SUBNETS", "Source", "TEXT NOT NULL DEFAULT 'MANUEL'");
        AddColumn(conn, "SUBNETS", "Provenance", "TEXT NOT NULL DEFAULT 'DECLARED'");
        AddColumn(conn, "SUBNETS", "IsLegacy", "INTEGER NOT NULL DEFAULT 0");
        AddColumn(conn, "SUBNETS", "IsArchived", "INTEGER NOT NULL DEFAULT 0");
        AddColumn(conn, "SUBNETS", "CreatedAt", "TEXT NOT NULL DEFAULT '2026-01-01 00:00:00'");

        AddColumn(conn, "DEVICES", "DataStatus", "TEXT NOT NULL DEFAULT 'COMPLET'");
        AddColumn(conn, "DEVICES", "Provenance", "TEXT NOT NULL DEFAULT 'DECLARED'");
        AddColumn(conn, "DEVICES", "AssetTag", "TEXT NULL");
        AddColumn(conn, "DEVICES", "LastVerifiedAt", "TEXT NULL");
        AddColumn(conn, "DEVICES", "IsArchived", "INTEGER NOT NULL DEFAULT 0");
        AddColumn(conn, "DEVICES", "CreatedAt", "TEXT NOT NULL DEFAULT '2026-01-01 00:00:00'");
        AddColumn(conn, "DEVICES", "UpdatedAt", "TEXT NOT NULL DEFAULT '2026-01-01 00:00:00'");

        AddColumn(conn, "CALCULATIONS", "Label", "TEXT NULL");
    }

    private static void CreateIndexes(DbConnection conn)
    {
        // L'ancienne version imposait l'unicité de toutes les IP, y compris les lignes
        // sans adresse. On la remplace par un index partiel sur les lignes actives.
        DropUniqueIndex(conn, "DEVICES", "ProjectId", "IpAddress");

        TryExec(conn, """CREATE UNIQUE INDEX IF NOT EXISTS "IX_DEVICES_ProjectId_IpAddress" ON "DEVICES" ("ProjectId", "IpAddress") WHERE "IpAddress" IS NOT NULL AND "IpAddress" <> '' AND "IsArchived" = 0;""");
        TryExec(conn, """CREATE UNIQUE INDEX IF NOT EXISTS "IX_DEVICES_ProjectId_AssetTag" ON "DEVICES" ("ProjectId", "AssetTag") WHERE "AssetTag" IS NOT NULL AND "AssetTag" <> '' AND "IsArchived" = 0;""");

        TryExec(conn, """CREATE UNIQUE INDEX IF NOT EXISTS "IX_USERS_Email" ON "USERS" ("Email");""");
        TryExec(conn, """CREATE INDEX IF NOT EXISTS "IX_PROJECTS_Name" ON "PROJECTS" ("Name");""");
        TryExec(conn, """CREATE INDEX IF NOT EXISTS "IX_PROJECTS_OwnerId" ON "PROJECTS" ("OwnerId");""");
        TryExec(conn, """CREATE UNIQUE INDEX IF NOT EXISTS "IX_PROJECT_ACCESS_ProjectId_UserId" ON "PROJECT_ACCESS" ("ProjectId", "UserId");""");
        TryExec(conn, """CREATE INDEX IF NOT EXISTS "IX_PROJECT_ACCESS_UserId" ON "PROJECT_ACCESS" ("UserId");""");
        TryExec(conn, """CREATE UNIQUE INDEX IF NOT EXISTS "IX_ACCESS_CODES_PublicId" ON "ACCESS_CODES" ("PublicId");""");
        TryExec(conn, """CREATE INDEX IF NOT EXISTS "IX_ACCESS_CODES_ProjectId" ON "ACCESS_CODES" ("ProjectId");""");
        TryExec(conn, """CREATE INDEX IF NOT EXISTS "IX_AUDIT_LOG_CreatedAt" ON "AUDIT_LOG" ("CreatedAt");""");
        TryExec(conn, """CREATE INDEX IF NOT EXISTS "IX_WORK_JOURNAL_ProjectId_CreatedAt" ON "WORK_JOURNAL" ("ProjectId", "CreatedAt" DESC);""");
    }

    // -----------------------------------------------------------------------
    // Comptes administrateurs supplémentaires (compte personnel du propriétaire).
    // Le compte est créé uniquement s'il n'existe pas ; son mot de passe n'est
    // jamais écrasé lors des démarrages suivants.
    // -----------------------------------------------------------------------
    public static void EnsureAdministrator(AppDbContext db, string? email, string? password, string? displayName)
    {
        email = (email ?? "").Trim().ToLowerInvariant();
        if (email.Length == 0 || string.IsNullOrWhiteSpace(password)) return;

        if (db.Users.Any(u => u.Email == email)) return;

        var user = new User
        {
            Email = email,
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Administrateur" : displayName.Trim(),
            PasswordHash = PasswordHasher.Hash(password),
            GlobalRole = UserRoles.Admin,
            IsActive = true,
            MustChangePassword = true,
            CreatedAt = DateTime.Now
        };
        db.Users.Add(user);
        db.SaveChanges();

        // Tracer la création : l'auteur est le système (aucun utilisateur connecté).
        db.AuditLogs.Add(new AuditLogEntry
        {
            UserId = null,
            Action = "USER_SEED",
            Details = $"Compte administrateur créé automatiquement au démarrage (système) : {email}",
            IpAddress = "localhost",
            CreatedAt = DateTime.Now
        });
        db.SaveChanges();
    }

    private static void SeedAdministrator(AppDbContext db, string email, string password, string displayName)
    {
        email = (email ?? "").Trim().ToLowerInvariant();
        if (email.Length == 0) email = "admin@ipmaster.local";
        if (string.IsNullOrWhiteSpace(password)) password = "Admin12345";
        if (string.IsNullOrWhiteSpace(displayName)) displayName = "Administrateur";

        var admin = db.Users.FirstOrDefault(u => u.Email == email);
        if (admin == null)
        {
            // Aucun compte : on amorce l'administrateur initial.
            if (!db.Users.Any())
            {
                admin = new User
                {
                    Email = email,
                    DisplayName = displayName,
                    PasswordHash = PasswordHasher.Hash(password),
                    GlobalRole = UserRoles.Admin,
                    IsActive = true,
                    MustChangePassword = false,
                    CreatedAt = DateTime.Now
                };
                db.Users.Add(admin);
                db.SaveChanges();
            }
        }

        if (admin == null) return;

        // Les projets créés avant l'arrivée des comptes n'ont pas de propriétaire :
        // on les attribue à l'administrateur d'amorçage pour ne rien perdre.
        var orphans = db.Projects.Where(p => p.OwnerId == null).ToList();
        if (orphans.Count > 0)
        {
            foreach (var p in orphans)
            {
                p.OwnerId = admin.Id;
                UpsertAccess(db, p.Id, admin.Id, AccessRoles.Owner, admin.Id);
            }
            db.SaveChanges();
        }
        else
        {
            var owned = db.Projects.Where(p => p.OwnerId == admin.Id).Select(p => p.Id).ToList();
            foreach (var id in owned) UpsertAccess(db, id, admin.Id, AccessRoles.Owner, admin.Id);
            db.SaveChanges();
        }
    }

    private static void UpsertAccess(AppDbContext db, int projectId, int userId, string role, int grantedBy)
    {
        var access = db.ProjectAccesses.FirstOrDefault(a => a.ProjectId == projectId && a.UserId == userId);
        if (access == null)
        {
            db.ProjectAccesses.Add(new ProjectAccess
            {
                ProjectId = projectId,
                UserId = userId,
                Role = role,
                GrantedBy = grantedBy,
                GrantedAt = DateTime.Now
            });
        }
        else
        {
            access.Role = role;
            access.RevokedAt = null;
            access.GrantedBy = grantedBy;
            access.GrantedAt = DateTime.Now;
        }
    }

    // -----------------------------------------------------------------------
    // Utilitaires SQLite.
    // -----------------------------------------------------------------------
    private static void AddColumn(DbConnection conn, string table, string column, string definition)
    {
        if (ColumnExists(conn, table, column)) return;
        TryExec(conn, $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {definition};");
    }

    private static bool ColumnExists(DbConnection conn, string table, string column)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info(\"{table}\");";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static void DropUniqueIndex(DbConnection conn, string table, params string[] columns)
    {
        var indexes = new List<string>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = $"PRAGMA index_list(\"{table}\");";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                // colonnes : seq, name, unique, origin, partial
                if (reader.FieldCount > 2 && Convert.ToInt32(reader.GetValue(2)) == 1)
                    indexes.Add(reader.GetString(1));
            }
        }

        foreach (var index in indexes)
        {
            var cols = new List<string>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $"PRAGMA index_info(\"{index}\");";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    if (reader.FieldCount > 2) cols.Add(reader.GetString(2));
                }
            }

            if (cols.Count == columns.Length &&
                cols.Select(c => c.ToLowerInvariant()).SequenceEqual(columns.Select(c => c.ToLowerInvariant())))
            {
                TryExec(conn, $"DROP INDEX IF EXISTS \"{index}\";");
            }
        }
    }

    private static void Exec(DbConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static void TryExec(DbConnection conn, string sql)
    {
        try { Exec(conn, sql); }
        catch (DbException) { /* index déjà présent ou données existantes incompatibles */ }
    }
}
