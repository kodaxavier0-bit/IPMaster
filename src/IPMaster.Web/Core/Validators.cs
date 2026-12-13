using System.Numerics;
using System.Text.RegularExpressions;

namespace IPMaster.Web.Core;

/// <summary>Validation des saisies utilisateur (adresse IPv4, préfixe, masque, MAC, noms).</summary>
public static class Validators
{
    private static readonly Regex MacRegex =
        new(@"^([0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}$", RegexOptions.Compiled);

    /// <summary>Analyse stricte d'une adresse IPv4 en notation décimale pointée (a.b.c.d).</summary>
    public static bool TryParseIPv4(string? text, out uint value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var parts = text.Trim().Split('.');
        if (parts.Length != 4) return false;

        uint result = 0;
        foreach (var part in parts)
        {
            if (part.Length == 0 || part.Length > 3) return false;
            if (!part.All(char.IsAsciiDigit)) return false;
            if (part.Length > 1 && part[0] == '0') return false; // pas de zéros non significatifs
            int n = int.Parse(part);
            if (n > 255) return false;
            result = (result << 8) | (uint)n;
        }

        value = result;
        return true;
    }

    public static string ToIPString(uint v) =>
        $"{v >> 24}.{(v >> 16) & 255}.{(v >> 8) & 255}.{v & 255}";

    /// <summary>Masque valide = suite continue de bits à 1 suivie de bits à 0.</summary>
    public static bool IsContiguousMask(uint mask)
    {
        uint inv = ~mask;
        return (inv & (inv + 1)) == 0;
    }

    /// <summary>Accepte « /24 », « 24 » ou un masque « 255.255.255.0 ». Préfixe valide : 0 à 32.</summary>
    public static bool TryParsePrefix(string? text, out int prefix)
    {
        prefix = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();

        if (text.Contains('.'))
        {
            if (!TryParseIPv4(text, out var mask)) return false;
            if (!IsContiguousMask(mask)) return false;
            prefix = BitOperations.PopCount(mask);
            return true;
        }

        if (text.StartsWith('/')) text = text[1..];
        if (text.Length == 0 || text.Length > 2 || !text.All(char.IsAsciiDigit)) return false;
        int p = int.Parse(text);
        if (p < 0 || p > 32) return false;
        prefix = p;
        return true;
    }

    /// <summary>Analyse « a.b.c.d/p » ; renvoie l'adresse réseau normalisée (bits hôtes à 0).</summary>
    public static bool TryParseCidr(string? text, out uint network, out int prefix)
    {
        network = 0;
        prefix = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Trim().Split('/');
        if (parts.Length != 2) return false;
        if (!TryParseIPv4(parts[0], out var ip)) return false;
        if (!TryParsePrefix(parts[1], out prefix)) return false;
        network = ip & IpCalculator.PrefixToMask(prefix);
        return true;
    }

    public static bool IsValidMac(string? mac) => !string.IsNullOrWhiteSpace(mac) && MacRegex.IsMatch(mac.Trim());

    public static string NormalizeMac(string mac) => mac.Trim().Replace('-', ':').ToUpperInvariant();

    /// <summary>Contrôle un nom (projet, équipement, service). Renvoie un message d'erreur ou null.</summary>
    public static string? ValidateName(string? name, string label, int maxLength = 100)
    {
        if (string.IsNullOrWhiteSpace(name)) return $"{label} est obligatoire.";
        if (name.Trim().Length > maxLength) return $"{label} ne doit pas dépasser {maxLength} caractères.";
        return null;
    }
}
