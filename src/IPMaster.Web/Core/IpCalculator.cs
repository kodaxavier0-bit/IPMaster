namespace IPMaster.Web.Core;

/// <summary>Résultat d'un calcul IPv4.</summary>
public record IpCalcResult(
    string InputAddress,
    int Prefix,
    string Mask,
    string Network,
    string Broadcast,
    string FirstUsable,
    string LastUsable,
    long TotalAddresses,
    long UsableHosts,
    string Note);

/// <summary>Moteur de calcul IPv4 (arithmétique sur entiers 32 bits, sans exécution de commande).</summary>
public static class IpCalculator
{
    public static uint PrefixToMask(int prefix) => prefix == 0 ? 0u : uint.MaxValue << (32 - prefix);

    public static long BlockSize(int prefix) => 1L << (32 - prefix);

    public static bool Contains(uint network, int prefix, uint ip) =>
        (ip & PrefixToMask(prefix)) == network;

    /// <summary>Hôtes utilisables d'un bloc : /32 = 1, /31 = 2 (RFC 3021), sinon taille - 2.</summary>
    public static long UsableHosts(int prefix) => prefix switch
    {
        32 => 1,
        31 => 2,
        _ => BlockSize(prefix) - 2
    };

    public static bool TryCalculate(string? ip, string? maskOrPrefix, out IpCalcResult? result, out string? error)
    {
        result = null;
        error = null;

        if (!Validators.TryParseIPv4(ip, out var address))
        {
            error = "Adresse IPv4 invalide : quatre nombres de 0 à 255 séparés par des points sont attendus (ex. 192.168.1.0).";
            return false;
        }

        if (!Validators.TryParsePrefix(maskOrPrefix, out var prefix))
        {
            error = "Masque ou préfixe invalide : indiquez un préfixe CIDR entre /0 et /32 ou un masque contigu (ex. 255.255.255.0).";
            return false;
        }

        result = Calculate(address, prefix);
        return true;
    }

    public static IpCalcResult Calculate(uint address, int prefix)
    {
        uint mask = PrefixToMask(prefix);
        uint network = address & mask;
        uint broadcast = network | ~mask;
        long total = BlockSize(prefix);
        long hosts = UsableHosts(prefix);

        uint first, last;
        string note = "";

        if (prefix == 32)
        {
            first = last = network;
            note = "Préfixe /32 : adresse d'hôte unique (route hôte).";
        }
        else if (prefix == 31)
        {
            first = network;
            last = broadcast;
            note = "Préfixe /31 : liaison point à point (RFC 3021), les deux adresses sont utilisables.";
        }
        else
        {
            first = network + 1;
            last = broadcast - 1;
        }

        return new IpCalcResult(
            Validators.ToIPString(address),
            prefix,
            Validators.ToIPString(mask),
            Validators.ToIPString(network),
            Validators.ToIPString(broadcast),
            Validators.ToIPString(first),
            Validators.ToIPString(last),
            total,
            hosts,
            note);
    }
}
