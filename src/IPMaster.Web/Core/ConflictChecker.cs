using IPMaster.Web.Database;

namespace IPMaster.Web.Core;

/// <summary>Détection des doublons et des incohérences dans l'inventaire enregistré.</summary>
public static class ConflictChecker
{
    /// <summary>Forme normalisée d'une adresse IPv4 (ou null si invalide).</summary>
    public static string? Normalize(string? ip) =>
        Validators.TryParseIPv4(ip, out var v) ? Validators.ToIPString(v) : null;

    /// <summary>Vrai si l'adresse est déjà utilisée par un autre équipement (excludeId = équipement en cours de modification).</summary>
    public static bool IsDuplicate(IEnumerable<Device> existing, string ip, int? excludeId = null)
    {
        var norm = Normalize(ip);
        if (norm == null) return false;
        return existing.Any(d => d.Id != excludeId && Normalize(d.IpAddress) == norm);
    }

    /// <summary>Liste les anomalies d'un projet (Subnets et Devices doivent être chargés).</summary>
    public static List<string> FindAnomalies(Project project)
    {
        var anomalies = new List<string>();

        foreach (var g in project.Devices.GroupBy(d => Normalize(d.IpAddress) ?? d.IpAddress).Where(g => g.Count() > 1))
            anomalies.Add($"Adresse IP en doublon {g.Key} : {string.Join(", ", g.Select(d => d.Name))}.");

        foreach (var g in project.Devices.Where(d => !string.IsNullOrWhiteSpace(d.MacAddress))
                     .GroupBy(d => d.MacAddress!.ToUpperInvariant()).Where(g => g.Count() > 1))
            anomalies.Add($"Adresse MAC en doublon {g.Key} : {string.Join(", ", g.Select(d => d.Name))}.");

        bool hasMain = Validators.TryParseCidr(project.MainNetwork, out var mainNet, out var mainPrefix);

        foreach (var d in project.Devices)
        {
            if (!Validators.TryParseIPv4(d.IpAddress, out var ip))
            {
                anomalies.Add($"Équipement « {d.Name} » : adresse IP invalide ({d.IpAddress}).");
                continue;
            }

            if (hasMain && !IpCalculator.Contains(mainNet, mainPrefix, ip))
                anomalies.Add($"Équipement « {d.Name} » ({d.IpAddress}) hors du réseau principal {project.MainNetwork}.");

            var subnet = d.SubnetId == null ? null : project.Subnets.FirstOrDefault(s => s.Id == d.SubnetId);
            if (subnet != null)
            {
                if (Validators.TryParseIPv4(subnet.NetworkAddress, out var sn) && !IpCalculator.Contains(sn, subnet.Prefix, ip))
                    anomalies.Add($"Équipement « {d.Name} » ({d.IpAddress}) hors de son sous-réseau « {subnet.Name} » ({subnet.NetworkAddress}/{subnet.Prefix}).");
            }
            else if (project.Subnets.Count > 0)
            {
                anomalies.Add($"Équipement « {d.Name} » ({d.IpAddress}) non rattaché à un sous-réseau.");
            }
        }

        return anomalies;
    }
}
