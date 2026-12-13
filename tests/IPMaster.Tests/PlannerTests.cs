using IPMaster.Web.Core;
using Xunit;

namespace IPMaster.Tests;

/// <summary>Tests du planificateur FLSM / VLSM (plan de test §10.2).</summary>
public class PlannerTests
{
    private static List<ServiceNeed> Scenario() => new()
    {
        new("Administration", 50),
        new("Enseignement", 25),
        new("Informatique", 100),
        new("Serveurs", 10)
    };

    [Fact]
    public void Vlsm_scenario_du_cahier_des_charges()
    {
        var res = SubnetPlanner.Vlsm("192.168.10.0", 24, Scenario());
        Assert.True(res.Ok, res.Error);
        Assert.Equal(4, res.Subnets.Count);

        // Classement par ordre décroissant des besoins
        Assert.Equal(new[] { "Informatique", "Administration", "Enseignement", "Serveurs" },
            res.Subnets.Select(s => s.Name).ToArray());

        Assert.Equal(("192.168.10.0", 25), (res.Subnets[0].NetworkAddress, res.Subnets[0].Prefix));
        Assert.Equal(("192.168.10.128", 26), (res.Subnets[1].NetworkAddress, res.Subnets[1].Prefix));
        Assert.Equal(("192.168.10.192", 27), (res.Subnets[2].NetworkAddress, res.Subnets[2].Prefix));
        Assert.Equal(("192.168.10.224", 28), (res.Subnets[3].NetworkAddress, res.Subnets[3].Prefix));

        Assert.Equal("192.168.10.127", res.Subnets[0].Broadcast);
        Assert.Equal("192.168.10.239", res.Subnets[3].Broadcast);
    }

    [Fact]
    public void Vlsm_capacite_suffisante_et_capacite_restante()
    {
        var res = SubnetPlanner.Vlsm("192.168.10.0", 24, Scenario());
        foreach (var s in res.Subnets)
        {
            Assert.True(s.HostsAvailable >= s.HostsRequired);
            Assert.Equal(s.HostsAvailable - s.HostsRequired, s.Remaining);
        }
        Assert.Equal(126, res.Subnets[0].HostsAvailable);
        Assert.Equal(26, res.Subnets[0].Remaining);
    }

    [Fact]
    public void Vlsm_sans_chevauchement_et_aligne_sur_les_blocs_CIDR()
    {
        var res = SubnetPlanner.Vlsm("10.0.0.0", 16, new List<ServiceNeed>
        {
            new("A", 1000), new("B", 500), new("C", 60), new("D", 2), new("E", 2), new("F", 30), new("G", 700)
        });
        Assert.True(res.Ok, res.Error);

        var blocks = res.Subnets.Select(s =>
        {
            Validators.TryParseIPv4(s.NetworkAddress, out var n);
            return (n, s.Prefix);
        }).ToList();

        Assert.False(SubnetPlanner.HasOverlap(blocks));
        foreach (var (n, p) in blocks)
            Assert.Equal(0u, n & ~IpCalculator.PrefixToMask(p)); // adresse réseau alignée
    }

    [Fact]
    public void Vlsm_reseau_insuffisant_est_signale()
    {
        var res = SubnetPlanner.Vlsm("192.168.10.0", 24, new List<ServiceNeed> { new("A", 200), new("B", 100) });
        Assert.False(res.Ok);
        Assert.Contains("Capacité insuffisante", res.Error);
    }

    [Fact]
    public void Vlsm_besoin_plus_grand_que_le_reseau()
    {
        var res = SubnetPlanner.Vlsm("10.0.0.0", 30, new List<ServiceNeed> { new("A", 10) });
        Assert.False(res.Ok);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Vlsm_besoins_non_positifs_refuses(long hosts)
    {
        var res = SubnetPlanner.Vlsm("192.168.10.0", 24, new List<ServiceNeed> { new("A", hosts) });
        Assert.False(res.Ok);
    }

    [Fact]
    public void Vlsm_reseau_principal_invalide_refuse()
    {
        Assert.False(SubnetPlanner.Vlsm("300.1.1.0", 24, Scenario()).Ok);
        Assert.False(SubnetPlanner.Vlsm("192.168.10.0", 40, Scenario()).Ok);
        Assert.False(SubnetPlanner.Vlsm("192.168.10.5", 24, Scenario()).Ok); // pas une adresse réseau
    }

    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 30)]
    [InlineData(3, 29)]
    [InlineData(6, 29)]
    [InlineData(7, 28)]
    [InlineData(10, 28)]
    [InlineData(25, 27)]
    [InlineData(50, 26)]
    [InlineData(100, 25)]
    [InlineData(254, 24)]
    [InlineData(255, 23)]
    public void Prefixe_pour_un_nombre_d_hotes(long hosts, int expected)
    {
        Assert.Equal(expected, SubnetPlanner.PrefixForHosts(hosts));
    }

    [Fact]
    public void Flsm_quatre_sous_reseaux()
    {
        var res = SubnetPlanner.Flsm("192.168.1.0", 24, 4);
        Assert.True(res.Ok, res.Error);
        Assert.Equal(4, res.Subnets.Count);
        Assert.All(res.Subnets, s => Assert.Equal(26, s.Prefix));
        Assert.Equal("192.168.1.0", res.Subnets[0].NetworkAddress);
        Assert.Equal("192.168.1.64", res.Subnets[1].NetworkAddress);
        Assert.Equal("192.168.1.128", res.Subnets[2].NetworkAddress);
        Assert.Equal("192.168.1.192", res.Subnets[3].NetworkAddress);
        Assert.Equal(62, res.Subnets[0].HostsAvailable);
    }

    [Fact]
    public void Flsm_trois_sous_reseaux_arrondit_a_la_puissance_de_deux()
    {
        var res = SubnetPlanner.Flsm("10.0.0.0", 24, 3);
        Assert.True(res.Ok, res.Error);
        Assert.Equal(3, res.Subnets.Count);
        Assert.All(res.Subnets, s => Assert.Equal(26, s.Prefix));
    }

    [Fact]
    public void Flsm_trop_de_sous_reseaux_refuse()
    {
        Assert.False(SubnetPlanner.Flsm("192.168.1.0", 30, 100).Ok);
        Assert.False(SubnetPlanner.Flsm("192.168.1.0", 24, 0).Ok);
    }

    [Fact]
    public void Plages_libres_du_reseau_principal()
    {
        var res = SubnetPlanner.Vlsm("192.168.10.0", 24, Scenario());
        var blocks = res.Subnets.Select(s =>
        {
            Validators.TryParseIPv4(s.NetworkAddress, out var n);
            return (n, s.Prefix);
        }).ToList();

        var free = SubnetPlanner.FreeRanges(0xC0A80A00, 24, blocks);
        Assert.Single(free);
        Assert.Equal("192.168.10.240", Validators.ToIPString(free[0].Start));
        Assert.Equal("192.168.10.255", Validators.ToIPString(free[0].End));
    }

    [Fact]
    public void Detection_de_chevauchement()
    {
        Assert.True(SubnetPlanner.HasOverlap(new List<(uint, int)> { (0xC0A80A00, 24), (0xC0A80A80, 25) }));
        Assert.False(SubnetPlanner.HasOverlap(new List<(uint, int)> { (0xC0A80A00, 25), (0xC0A80A80, 25) }));
    }
}
