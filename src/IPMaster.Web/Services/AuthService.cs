using System.Security.Claims;
using IPMaster.Web.Database;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace IPMaster.Web.Services;

/// <summary>Comptes, authentification et politique de mot de passe.</summary>
public class AuthService
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    private readonly LoginThrottle _throttle;

    public AuthService(AppDbContext db, AuditService audit, LoginThrottle throttle)
    {
        _db = db;
        _audit = audit;
        _throttle = throttle;
    }

    public static string NormalizeEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();

    /// <summary>Construit l'identité signée du cookie de session.</summary>
    public static ClaimsPrincipal CreatePrincipal(User user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Email),
            new(ClaimTypes.GivenName, user.DisplayName),
            new(ClaimTypes.Role, user.GlobalRole),
            new("must_change_password", user.MustChangePassword ? "1" : "0")
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return new ClaimsPrincipal(identity);
    }

    public async Task<(User? User, string? Error)> AuthenticateAsync(string? email, string? password)
    {
        email = NormalizeEmail(email);
        var key = "login:" + email;

        // Message volontairement générique : ne pas révéler l'existence d'un compte.
        const string generic = "Identifiants incorrects.";

        if (_throttle.IsLocked(key))
            return (null, "Trop de tentatives. Réessayez dans 15 minutes.");

        if (email.Length == 0 || string.IsNullOrEmpty(password))
            return (null, generic);

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (user == null || !user.IsActive || !PasswordHasher.Verify(user.PasswordHash, password))
        {
            _throttle.Fail(key);
            await _audit.LogAsync("LOGIN_FAIL", details: $"Tentative de connexion pour {email}");
            return (null, generic);
        }

        _throttle.Success(key);
        user.LastLoginAt = DateTime.Now;
        await _db.SaveChangesAsync();
        await _audit.LogAsync("LOGIN_OK", details: $"Connexion réussie de {email}", userId: user.Id);
        return (user, null);
    }

    public async Task<List<User>> ListAsync() =>
        await _db.Users.AsNoTracking().OrderBy(u => u.DisplayName).ThenBy(u => u.Email).ToListAsync();

    public async Task<(OpResult Result, User? User)> CreateAsync(string? email, string? displayName, string? password, string? role, int? actorId = null)
    {
        email = NormalizeEmail(email);
        displayName = (displayName ?? "").Trim();
        role = role == UserRoles.Admin ? UserRoles.Admin : UserRoles.User;

        if (!IsValidEmail(email)) return (OpResult.Fail("Adresse email invalide."), null);
        var nameError = Core.Validators.ValidateName(displayName, "Le nom affiché", 120);
        if (nameError != null) return (OpResult.Fail(nameError), null);

        var passwordError = PasswordHasher.ValidatePassword(password);
        if (passwordError != null) return (OpResult.Fail(passwordError), null);

        if (await _db.Users.AnyAsync(u => u.Email == email))
            return (OpResult.Fail("Un compte utilise déjà cette adresse email."), null);

        var user = new User
        {
            Email = email,
            DisplayName = displayName,
            PasswordHash = PasswordHasher.Hash(password!),
            GlobalRole = role,
            IsActive = true,
            MustChangePassword = true,
            CreatedAt = DateTime.Now
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        await _audit.LogAsync("USER_CREATE",
            details: $"Compte créé : {email} ({role})" + (actorId.HasValue ? $" par l'utilisateur #{actorId}" : ""),
            userId: actorId ?? user.Id);
        return (OpResult.Success(), user);
    }

    public async Task<OpResult> SetActiveAsync(int userId, bool active, int actorId)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return OpResult.Fail("Compte introuvable.");
        if (user.Id == actorId && !active) return OpResult.Fail("Vous ne pouvez pas désactiver votre propre compte.");

        user.IsActive = active;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(active ? "USER_REACTIVATE" : "USER_DEACTIVATE",
            details: $"Compte {user.Email}", userId: actorId);
        return OpResult.Success();
    }

    public async Task<OpResult> ResetPasswordAsync(int userId, string? newPassword, int actorId)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return OpResult.Fail("Compte introuvable.");

        var error = PasswordHasher.ValidatePassword(newPassword);
        if (error != null) return OpResult.Fail(error);

        user.PasswordHash = PasswordHasher.Hash(newPassword!);
        user.MustChangePassword = true;
        await _db.SaveChangesAsync();
        await _audit.LogAsync("USER_RESET_PASSWORD", details: $"Réinitialisation du mot de passe de {user.Email}", userId: actorId);
        return OpResult.Success();
    }

    public async Task<OpResult> ChangePasswordAsync(int userId, string? currentPassword, string? newPassword)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive);
        if (user == null) return OpResult.Fail("Compte introuvable.");
        if (!PasswordHasher.Verify(user.PasswordHash, currentPassword))
            return OpResult.Fail("Le mot de passe actuel est incorrect.");

        var error = PasswordHasher.ValidatePassword(newPassword);
        if (error != null) return OpResult.Fail(error);
        if (currentPassword == newPassword)
            return OpResult.Fail("Le nouveau mot de passe doit être différent de l'ancien.");

        user.PasswordHash = PasswordHasher.Hash(newPassword!);
        user.MustChangePassword = false;
        await _db.SaveChangesAsync();
        await _audit.LogAsync("USER_CHANGE_PASSWORD", details: $"Mot de passe modifié pour {user.Email}", userId: userId);
        return OpResult.Success();
    }

    public async Task<OpResult> UpdateRoleAsync(int userId, string? role, int actorId)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return OpResult.Fail("Compte introuvable.");
        if (user.Id == actorId) return OpResult.Fail("Vous ne pouvez pas modifier votre propre rôle global.");
        if (role != UserRoles.Admin && role != UserRoles.User) return OpResult.Fail("Rôle invalide.");

        user.GlobalRole = role;
        await _db.SaveChangesAsync();
        await _audit.LogAsync("USER_ROLE", details: $"Rôle de {user.Email} : {role}", userId: actorId);
        return OpResult.Success();
    }

    private static bool IsValidEmail(string email)
    {
        if (email.Length < 5 || email.Length > 200) return false;
        if (email.Count(c => c == '@') != 1) return false;
        var parts = email.Split('@');
        return parts[0].Length > 0 && parts[1].Contains('.') && !parts[1].StartsWith('.') && !parts[1].EndsWith('.');
    }
}
