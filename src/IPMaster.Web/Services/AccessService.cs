using System.Security.Cryptography;
using IPMaster.Web.Database;
using Microsoft.EntityFrameworkCore;

namespace IPMaster.Web.Services;

public record ProjectMembership(Project Project, string Role);
public record ProjectAccessInfo(ProjectAccess Access, User? User);

/// <summary>
/// Autorisations par projet : propriétaire, éditeur, lecteur.
/// L'administrateur global ne lit pas les projets sans accès explicite (moindre privilège).
/// </summary>
public class AccessService
{
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"; // ni I, L, O, 0, 1

    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    private readonly JournalService _journal;
    private readonly LoginThrottle _throttle;

    public AccessService(AppDbContext db, AuditService audit, JournalService journal, LoginThrottle throttle)
    {
        _db = db;
        _audit = audit;
        _journal = journal;
        _throttle = throttle;
    }

    public static bool CanRead(string? role) => role is AccessRoles.Owner or AccessRoles.Editor or AccessRoles.Viewer;
    public static bool CanEdit(string? role) => role is AccessRoles.Owner or AccessRoles.Editor;
    public static bool CanManage(string? role) => role == AccessRoles.Owner;

    public async Task<string?> GetRoleAsync(int projectId, int? userId)
    {
        if (userId == null) return null;
        var project = await _db.Projects.AsNoTracking()
            .Where(p => p.Id == projectId)
            .Select(p => new { p.OwnerId })
            .FirstOrDefaultAsync();
        if (project == null) return null;
        if (project.OwnerId == userId) return AccessRoles.Owner;

        var access = await _db.ProjectAccesses.AsNoTracking()
            .Where(a => a.ProjectId == projectId && a.UserId == userId && a.RevokedAt == null)
            .Select(a => a.Role)
            .FirstOrDefaultAsync();
        return access;
    }

    public async Task<List<ProjectMembership>> ListAccessibleAsync(int userId)
    {
        var projects = await _db.Projects.AsNoTracking()
            .Where(p => p.OwnerId == userId || p.Accesses.Any(a => a.UserId == userId && a.RevokedAt == null))
            .Include(p => p.Accesses)
            .AsSplitQuery()
            .OrderBy(p => p.Name)
            .ToListAsync();

        return projects.Select(p =>
        {
            var role = p.OwnerId == userId
                ? AccessRoles.Owner
                : p.Accesses.FirstOrDefault(a => a.UserId == userId && a.RevokedAt == null)?.Role ?? AccessRoles.Viewer;
            return new ProjectMembership(p, role);
        }).ToList();
    }

    public async Task<List<Project>> ListReadableProjectsAsync(int userId) =>
        (await ListAccessibleAsync(userId)).Select(m => m.Project).ToList();

    public async Task<List<ProjectAccessInfo>> ListMembersAsync(int projectId)
    {
        var accesses = await _db.ProjectAccesses.AsNoTracking()
            .Where(a => a.ProjectId == projectId)
            .Include(a => a.User)
            .OrderBy(a => a.Role).ThenBy(a => a.User!.DisplayName)
            .ToListAsync();
        return accesses.Select(a => new ProjectAccessInfo(a, a.User)).ToList();
    }

    public async Task<List<User>> ListShareableUsersAsync(int projectId)
    {
        var existing = await _db.ProjectAccesses.AsNoTracking()
            .Where(a => a.ProjectId == projectId && a.RevokedAt == null)
            .Select(a => a.UserId).ToListAsync();
        return await _db.Users.AsNoTracking()
            .Where(u => u.IsActive && !existing.Contains(u.Id))
            .OrderBy(u => u.DisplayName).ToListAsync();
    }

    public async Task<OpResult> GrantAsync(int projectId, int userId, string? role, int actorId)
    {
        if (role != AccessRoles.Editor && role != AccessRoles.Viewer)
            return OpResult.Fail("Rôle invalide : choisissez Lecteur ou Éditeur.");
        if (!await _db.Projects.AnyAsync(p => p.Id == projectId)) return OpResult.Fail("Projet introuvable.");
        if (!await _db.Users.AnyAsync(u => u.Id == userId && u.IsActive)) return OpResult.Fail("Compte introuvable ou désactivé.");

        var access = await _db.ProjectAccesses.FirstOrDefaultAsync(a => a.ProjectId == projectId && a.UserId == userId);
        if (access == null)
        {
            _db.ProjectAccesses.Add(new ProjectAccess
            {
                ProjectId = projectId,
                UserId = userId,
                Role = role,
                GrantedBy = actorId,
                GrantedAt = DateTime.Now
            });
        }
        else
        {
            if (access.Role == AccessRoles.Owner)
                return OpResult.Fail("Cet utilisateur est propriétaire du projet.");
            access.Role = role;
            access.RevokedAt = null;
            access.GrantedBy = actorId;
            access.GrantedAt = DateTime.Now;
        }

        await _db.SaveChangesAsync();
        await _audit.LogAsync("ACCESS_GRANT", projectId, $"Accès {role} accordé à l'utilisateur #{userId}", actorId);
        await _journal.LogAsync(projectId, JournalCategories.Modification, "Accès accordé",
            $"Un accès {AccessRoles.Label(role)} a été accordé.", entityType: "PROJECT", entityId: projectId, userId: actorId);
        return OpResult.Success();
    }

    public async Task<OpResult> RevokeAsync(int projectId, int accessId, int actorId)
    {
        var access = await _db.ProjectAccesses.Include(a => a.User)
            .FirstOrDefaultAsync(a => a.Id == accessId && a.ProjectId == projectId);
        if (access == null) return OpResult.Fail("Accès introuvable.");
        if (access.Role == AccessRoles.Owner) return OpResult.Fail("L'accès du propriétaire ne peut pas être révoqué ; transférez la propriété.");

        access.RevokedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        await _audit.LogAsync("ACCESS_REVOKE", projectId, $"Accès révoqué pour {access.User?.Email}", actorId);
        await _journal.LogAsync(projectId, JournalCategories.Modification, "Accès révoqué",
            $"L'accès de {access.User?.DisplayName ?? "un utilisateur"} a été révoqué.", entityType: "PROJECT", entityId: projectId, userId: actorId);
        return OpResult.Success();
    }

    public async Task<OpResult> TransferOwnershipAsync(int projectId, string? newOwnerEmail, int actorId)
    {
        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId);
        if (project == null) return OpResult.Fail("Projet introuvable.");

        var email = AuthService.NormalizeEmail(newOwnerEmail);
        var newOwner = await _db.Users.FirstOrDefaultAsync(u => u.Email == email && u.IsActive);
        if (newOwner == null) return OpResult.Fail("Aucun compte actif ne correspond à cette adresse email.");
        if (newOwner.Id == project.OwnerId) return OpResult.Fail("Ce compte est déjà propriétaire du projet.");

        var previousOwnerId = project.OwnerId;
        project.OwnerId = newOwner.Id;
        project.UpdatedAt = DateTime.Now;
        project.Version++;

        // Le nouveau propriétaire reçoit une ligne OWNER.
        var newAccess = await _db.ProjectAccesses.FirstOrDefaultAsync(a => a.ProjectId == projectId && a.UserId == newOwner.Id);
        if (newAccess == null)
        {
            _db.ProjectAccesses.Add(new ProjectAccess
            {
                ProjectId = projectId, UserId = newOwner.Id, Role = AccessRoles.Owner,
                GrantedBy = actorId, GrantedAt = DateTime.Now
            });
        }
        else
        {
            newAccess.Role = AccessRoles.Owner;
            newAccess.RevokedAt = null;
            newAccess.GrantedBy = actorId;
            newAccess.GrantedAt = DateTime.Now;
        }

        // L'ancien propriétaire conserve un accès éditeur, révocable par le nouveau propriétaire.
        if (previousOwnerId != null)
        {
            var oldAccess = await _db.ProjectAccesses.FirstOrDefaultAsync(a => a.ProjectId == projectId && a.UserId == previousOwnerId.Value);
            if (oldAccess != null)
            {
                oldAccess.Role = AccessRoles.Editor;
                oldAccess.RevokedAt = null;
            }
        }

        await _db.SaveChangesAsync();
        await _audit.LogAsync("OWNERSHIP_TRANSFER", projectId, $"Propriété transférée à {newOwner.Email}", actorId);
        await _journal.LogAsync(projectId, JournalCategories.Modification, "Transfert de propriété",
            $"La propriété a été transférée à {newOwner.DisplayName}.", entityType: "PROJECT", entityId: projectId, userId: actorId);
        return OpResult.Success();
    }

    // -----------------------------------------------------------------------
    // Codes d'accès
    // -----------------------------------------------------------------------
    public async Task<(OpResult Result, string? PlainCode, AccessCode? Entity)> GenerateCodeAsync(
        int projectId, string? role, int validityDays, int maxUses, string? boundEmail, int actorId)
    {
        if (role != AccessRoles.Editor && role != AccessRoles.Viewer)
            return (OpResult.Fail("Rôle invalide : choisissez Lecteur ou Éditeur."), null, null);
        if (!await _db.Projects.AnyAsync(p => p.Id == projectId))
            return (OpResult.Fail("Projet introuvable."), null, null);

        validityDays = Math.Clamp(validityDays, 1, 365);
        maxUses = Math.Clamp(maxUses, 1, 1000);

        string publicId;
        do { publicId = RandomString(4); }
        while (await _db.AccessCodes.AnyAsync(c => c.PublicId == publicId));

        var secret = RandomString(12);
        var entity = new AccessCode
        {
            PublicId = publicId,
            ProjectId = projectId,
            CodeHash = PasswordHasher.Hash(secret),
            Role = role,
            BoundEmail = string.IsNullOrWhiteSpace(boundEmail) ? null : AuthService.NormalizeEmail(boundEmail),
            CreatedBy = actorId,
            CreatedAt = DateTime.Now,
            ExpiresAt = DateTime.Now.AddDays(validityDays),
            MaxUses = maxUses,
            UsedCount = 0
        };
        _db.AccessCodes.Add(entity);
        await _db.SaveChangesAsync();

        var plain = $"{publicId}-{secret[..4]}-{secret[4..8]}-{secret[8..]}";
        await _audit.LogAsync("CODE_GENERATE", projectId, $"Code {publicId} généré ({role}, {validityDays} j, {maxUses} usage(s))", actorId);
        await _journal.LogAsync(projectId, JournalCategories.Modification, "Code d'accès généré",
            $"Un code {AccessRoles.Label(role)} valable {validityDays} jour(s) a été généré.", entityType: "PROJECT", entityId: projectId, userId: actorId);
        return (OpResult.Success(), plain, entity);
    }

    public async Task<List<AccessCode>> ListCodesAsync(int projectId) =>
        await _db.AccessCodes.AsNoTracking().Where(c => c.ProjectId == projectId)
            .OrderByDescending(c => c.CreatedAt).ToListAsync();

    public async Task<OpResult> RevokeCodeAsync(int projectId, int codeId, int actorId)
    {
        var code = await _db.AccessCodes.FirstOrDefaultAsync(c => c.Id == codeId && c.ProjectId == projectId);
        if (code == null) return OpResult.Fail("Code introuvable.");
        if (code.RevokedAt != null) return OpResult.Fail("Ce code est déjà révoqué.");

        code.RevokedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        await _audit.LogAsync("CODE_REVOKE", projectId, $"Code {code.PublicId} révoqué", actorId);
        return OpResult.Success();
    }

    public async Task<(OpResult Result, int? ProjectId)> RedeemAsync(string? projectName, string? code, User user)
    {
        const string generic = "Nom de projet ou code invalide.";
        var key = "code:" + user.Id;
        if (_throttle.IsLocked(key))
            return (OpResult.Fail("Trop de tentatives. Réessayez dans 15 minutes."), null);

        var name = (projectName ?? "").Trim();
        var normalized = (code ?? "").Trim().ToUpperInvariant().Replace(" ", "");
        var groups = normalized.Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (name.Length == 0 || groups.Length != 4 || groups.Any(g => g.Length != 4))
        {
            _throttle.Fail(key);
            await _audit.LogAsync("CODE_REDEEM_FAIL", details: "Format de code invalide", userId: user.Id);
            return (OpResult.Fail(generic), null);
        }

        var publicId = groups[0];
        var secret = string.Concat(groups.Skip(1));

        var entity = await _db.AccessCodes.Include(c => c.Project)
            .FirstOrDefaultAsync(c => c.PublicId == publicId);
        if (entity?.Project == null || !string.Equals(entity.Project.Name, name, StringComparison.Ordinal))
        {
            _throttle.Fail(key);
            await _audit.LogAsync("CODE_REDEEM_FAIL", details: $"Code {publicId} : projet absent ou nom inexact", userId: user.Id);
            return (OpResult.Fail(generic), null);
        }

        if (entity.RevokedAt != null || entity.ExpiresAt < DateTime.Now || entity.UsedCount >= entity.MaxUses ||
            !PasswordHasher.Verify(entity.CodeHash, secret))
        {
            _throttle.Fail(key);
            await _audit.LogAsync("CODE_REDEEM_FAIL", entity.ProjectId, $"Code {publicId} invalide, expiré ou épuisé", user.Id);
            return (OpResult.Fail(generic), null);
        }

        if (!string.IsNullOrWhiteSpace(entity.BoundEmail) &&
            !string.Equals(entity.BoundEmail, user.Email, StringComparison.OrdinalIgnoreCase))
        {
            _throttle.Fail(key);
            await _audit.LogAsync("CODE_REDEEM_FAIL", entity.ProjectId, $"Code {publicId} réservé à un autre compte", user.Id);
            return (OpResult.Fail(generic), null);
        }

        _throttle.Success(key);
        entity.UsedCount++;
        entity.LastUsedAt = DateTime.Now;

        var access = await _db.ProjectAccesses.FirstOrDefaultAsync(a => a.ProjectId == entity.ProjectId && a.UserId == user.Id);
        if (access == null)
        {
            _db.ProjectAccesses.Add(new ProjectAccess
            {
                ProjectId = entity.ProjectId, UserId = user.Id, Role = entity.Role,
                GrantedBy = entity.CreatedBy, GrantedAt = DateTime.Now
            });
        }
        else if (access.Role != AccessRoles.Owner)
        {
            access.Role = entity.Role;
            access.RevokedAt = null;
            access.GrantedBy = entity.CreatedBy;
            access.GrantedAt = DateTime.Now;
        }

        await _db.SaveChangesAsync();
        await _audit.LogAsync("CODE_REDEEM", entity.ProjectId, $"Code {publicId} utilisé par {user.Email}", user.Id);
        await _journal.LogAsync(entity.ProjectId, JournalCategories.Modification, "Accès accordé par code",
            $"{user.DisplayName} a rejoint le projet avec le rôle {AccessRoles.Label(entity.Role)}.", entityType: "PROJECT", entityId: entity.ProjectId, userId: user.Id);
        return (OpResult.Success(), entity.ProjectId);
    }

    private static string RandomString(int length)
    {
        Span<char> buffer = stackalloc char[length];
        for (var i = 0; i < length; i++)
            buffer[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return new string(buffer);
    }
}
