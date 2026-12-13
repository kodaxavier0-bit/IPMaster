namespace IPMaster.Web.Core;

/// <summary>Un sous-réseau calculé (FLSM ou VLSM).</summary>
public record SubnetPlan(
    string Name,
    string NetworkAddress,
    int Prefix,
    string Mask,
    string Broadcast,
    string FirstUsable,
    string LastUsable,
    long HostsRequired,
    long HostsAvailable,
    long Remaining);

public record PlanResult(bool Ok, string? Error, List<SubnetPlan> Subnets)
{
    public static PlanResult Fail(string error) => new(false, error, new List<SubnetPlan>());
}

public record ServiceNeed(string Name, long Hosts);

/// <summary>Planification FLSM (taille fixe) et VLSM (taille variable).</summary>
public static class SubnetPlanner
{
    public const int MaxServices = 200;

    /// <summary>Préfixe le plus long permettant de contenir le nombre d'hôtes demandé. Convention : minimum /30.</summary>
    public static int PrefixForHosts(long hosts)
    {
        for (int prefix = 30; prefix >= 0; prefix--)
        {
            if (IpCalculator.UsableHosts(prefix) >= hosts) return prefix;
        }
        return -1; // besoin supérieur à la capacité d'un réseau IPv4
    }

    public static SubnetPlan BuildPlan(string name, uint network, int prefix, long required)
    {
        var c = IpCalculator.Calculate(network, prefix);
        return new SubnetPlan(name, c.Network, prefix, c.Mask, c.Broadcast, c.FirstUsable, c.LastUsable,
            required, c.UsableHosts, c.UsableHosts - required);
    }

    // ---------- Mode A : FLSM ----------
    public static PlanResult Flsm(string? networkAddress, int prefix, int count)
    {
        if (!Validators.TryParseIPv4(networkAddress, out var ip))
            return PlanResult.Fail("Adresse du réseau de départ invalide.");
        if (prefix < 0 || prefix > 32)
            return PlanResult.Fail("Le préfixe initial doit être compris entre /0 et /32.");
        if (count < 1)
            return PlanResult.Fail("Le nombre de sous-réseaux doit être un entier positif.");
        if (count > 4096)
            return PlanResult.Fail("Le nombre de sous-réseaux est limité à 4096.");

        uint network = ip & IpCalculator.PrefixToMask(prefix);
        if (network != ip)
            return PlanResult.Fail($"{networkAddress} n'est pas une adresse réseau pour /{prefix} (adresse réseau attendue : {Validators.ToIPString(network)}).");

        int bits = 0;
        while ((1L << bits) < count) bits++;
        int newPrefix = prefix + bits;
        if (newPrefix > 32)
            return PlanResult.Fail($"Le réseau /{prefix} ne peut pas être découpé en {count} sous-réseaux (préfixe résultant /{newPrefix} > /32).");

        long size = IpCalculator.BlockSize(newPrefix);
        var list = new List<SubnetPlan>();
        for (int i = 0; i < count; i++)
        {
            uint net = (uint)(network + i * size);
            list.Add(BuildPlan($"Sous-réseau {i + 1}", net, newPrefix, 0));
        }
        return new PlanResult(true, null, list);
    }

    // ---------- Mode B : VLSM ----------
    public static PlanResult Vlsm(string? networkAddress, int prefix, IList<ServiceNeed> needs)
    {
        if (!Validators.TryParseIPv4(networkAddress, out var ip))
            return PlanResult.Fail("Adresse du réseau principal invalide.");
        if (prefix < 0 || prefix > 32)
            return PlanResult.Fail("Le préfixe du réseau principal doit être compris entre /0 et /32.");
        if (needs.Count == 0)
            return PlanResult.Fail("Ajoutez au moins un service avec son besoin en hôtes.");
        if (needs.Count > MaxServices)
            return PlanResult.Fail($"Le nombre de services est limité à {MaxServices}.");

        uint network = ip & IpCalculator.PrefixToMask(prefix);
        if (network != ip)
            return PlanResult.Fail($"{networkAddress} n'est pas une adresse réseau pour /{prefix} (adresse réseau attendue : {Validators.ToIPString(network)}).");

        foreach (var n in needs)
        {
            var nameError = Validators.ValidateName(n.Name, "Le nom du service");
            if (nameError != null) return PlanResult.Fail(nameError);
            if (n.Hosts < 1)
                return PlanResult.Fail($"Le besoin du service « {n.Name} » doit être un entier positif.");
        }

        long end = (long)network + IpCalculator.BlockSize(prefix); // borne exclusive
        long cursor = network;
        var plans = new List<SubnetPlan>();

        // Classement par ordre décroissant des besoins
        foreach (var need in needs.OrderByDescending(x => x.Hosts))
        {
            int p = PrefixForHosts(need.Hosts);
            if (p < 0)
                return PlanResult.Fail($"Le service « {need.Name} » ({need.Hosts} hôtes) dépasse la capacité maximale d'un sous-réseau IPv4.");
            if (p < prefix)
                return PlanResult.Fail($"Capacité insuffisante : le service « {need.Name} » nécessite un bloc /{p}, plus grand que le réseau principal /{prefix}.");

            long size = IpCalculator.BlockSize(p);
            // Alignement sur la frontière du bloc CIDR
            if (cursor % size != 0) cursor += size - (cursor % size);

            if (cursor + size > end)
                return PlanResult.Fail($"Capacité insuffisante : le réseau principal {Validators.ToIPString(network)}/{prefix} ne peut pas accueillir le service « {need.Name} » ({need.Hosts} hôtes, bloc /{p}).");

            plans.Add(BuildPlan(need.Name.Trim(), (uint)cursor, p, need.Hosts));
            cursor += size;
        }

        return new PlanResult(true, null, plans);
    }

    // ---------- Plages libres du réseau principal ----------
    public static List<(uint Start, uint End)> FreeRanges(uint network, int prefix, IEnumerable<(uint Network, int Prefix)> subnets)
    {
        long endExclusive = (long)network + IpCalculator.BlockSize(prefix);
        var result = new List<(uint, uint)>();
        long cursor = network;

        foreach (var s in subnets.OrderBy(x => x.Network))
        {
            long sStart = s.Network;
            long sEnd = sStart + IpCalculator.BlockSize(s.Prefix);
            if (sEnd <= cursor) continue;
            if (sStart > cursor) result.Add(((uint)cursor, (uint)(sStart - 1)));
            cursor = Math.Max(cursor, sEnd);
        }
        if (cursor < endExclusive) result.Add(((uint)cursor, (uint)(endExclusive - 1)));
        return result;
    }

    /// <summary>Détecte tout chevauchement entre blocs (réseau, préfixe).</summary>
    public static bool HasOverlap(IEnumerable<(uint Network, int Prefix)> subnets)
    {
        var sorted = subnets.OrderBy(x => x.Network).ToList();
        for (int i = 1; i < sorted.Count; i++)
        {
            long prevEnd = (long)sorted[i - 1].Network + IpCalculator.BlockSize(sorted[i - 1].Prefix);
            if (sorted[i].Network < prevEnd) return true;
        }
        return false;
    }
}
