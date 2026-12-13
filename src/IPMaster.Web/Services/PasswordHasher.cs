using System.Security.Cryptography;

namespace IPMaster.Web.Services;

/// <summary>
/// Hachage PBKDF2-SHA256 des mots de passe et des codes d'accès.
/// Aucun secret n'est stocké en clair.
/// </summary>
public static class PasswordHasher
{
    private const int Iterations = 120_000;
    private const int SaltSize = 16;
    private const int KeySize = 32;

    public static string Hash(string secret)
    {
        if (string.IsNullOrEmpty(secret)) throw new ArgumentException("Le secret est vide.", nameof(secret));

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(secret, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
        return $"PBKDF2${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
    }

    public static bool Verify(string? stored, string? secret)
    {
        if (string.IsNullOrWhiteSpace(stored) || string.IsNullOrEmpty(secret)) return false;
        try
        {
            var parts = stored.Split('$');
            if (parts.Length != 4 || parts[0] != "PBKDF2") return false;
            if (!int.TryParse(parts[1], out var iterations) || iterations < 10_000) return false;

            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(secret, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(expected, actual);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Politique du cahier des charges : 10 caractères, au moins une lettre et un chiffre.</summary>
    public static string? ValidatePassword(string? password)
    {
        if (string.IsNullOrWhiteSpace(password)) return "Le mot de passe est obligatoire.";
        if (password.Length < 10) return "Le mot de passe doit contenir au moins 10 caractères.";
        if (password.Length > 200) return "Le mot de passe ne doit pas dépasser 200 caractères.";
        if (!password.Any(char.IsLetter)) return "Le mot de passe doit contenir au moins une lettre.";
        if (!password.Any(char.IsAsciiDigit)) return "Le mot de passe doit contenir au moins un chiffre.";
        return null;
    }
}
