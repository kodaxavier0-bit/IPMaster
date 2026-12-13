using IPMaster.Web.Core;
using IPMaster.Web.Database;

namespace IPMaster.Web.Services;

public record CompletenessPoint(string Priority, string Message);
public record CompletenessReport(
    int Score,
    int ActiveDevices,
    int CompleteDevices,
    int MissingIp,
    int MissingSubnet,
    int OutOfRange,
    int NotVerified,
    List<CompletenessPoint> Points);

/// <summary>Score de complétude des données (mode reprise / brownfield).</summary>
public class CompletenessService
{
    public CompletenessReport Compute(Project project)
    {
        var devices = project.Devices.Where(d => !d.IsArchived).ToList();
        var active = devices.Count;
        var complete = 0;
        var missingIp = 0;
        var missingSubnet = 0;
        var outOfRange = 0;
        var notVerified = 0;
        var points = new List<CompletenessPoint>();

        foreach (var d in devices)
        {
            var hasIp = Validators.TryParseIPv4(d.IpAddress, out var ip);
            var hasSubnet = d.SubnetId != null;
            var hasType = !string.IsNullOrWhiteSpace(d.DeviceType);
            if (hasIp && hasSubnet && hasType) complete++;

            if (!hasIp)
            {
                missingIp++;
                points.Add(new CompletenessPoint("Haute", $"IP manquante : {d.Name}"));
            }

            if (!hasSubnet)
            {
                missingSubnet++;
                points.Add(new CompletenessPoint("Moyenne", $"Sous-réseau manquant : {d.Name}"));
            }

            if (hasIp && hasSubnet)
            {
                var subnet = project.Subnets.FirstOrDefault(s => s.Id == d.SubnetId);
                if (subnet != null && Validators.TryParseIPv4(subnet.NetworkAddress, out var sn) &&
                    !IpCalculator.Contains(sn, subnet.Prefix, ip))
                {
                    outOfRange++;
                    points.Add(new CompletenessPoint("Haute", $"IP hors plage : {d.Name} ({d.IpAddress})"));
                }
            }

            if (d.LastVerifiedAt == null)
            {
                notVerified++;
                points.Add(new CompletenessPoint("Basse", $"Équipement non vérifié : {d.Name}"));
            }
        }

        foreach (var s in project.Subnets.Where(s => !s.IsArchived && s.IsLegacy))
            points.Add(new CompletenessPoint("Moyenne", $"Plage legacy hors réseau principal : {s.Name} ({s.NetworkAddress}/{s.Prefix})"));

        foreach (var g in devices.Where(d => Validators.TryParseIPv4(d.IpAddress, out _))
                     .GroupBy(d => ConflictChecker.Normalize(d.IpAddress) ?? d.IpAddress)
                     .Where(g => g.Count() > 1))
            points.Add(new CompletenessPoint("Haute", $"Adresse IP en doublon : {g.Key}"));

        var score = active == 0 ? 0 : (int)Math.Round(complete * 100.0 / active);

        return new CompletenessReport(score, active, complete, missingIp, missingSubnet, outOfRange, notVerified, points);
    }
}
