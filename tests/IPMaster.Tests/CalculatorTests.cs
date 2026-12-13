using IPMaster.Web.Core;
using Xunit;

namespace IPMaster.Tests;

/// <summary>Tests du calculateur IPv4 (plan de test §10.1 du cahier des charges).</summary>
public class CalculatorTests
{
    [Fact] // T01
    public void T01_192_168_1_0_24_est_valide()
    {
        Assert.True(IpCalculator.TryCalculate("192.168.1.0", "/24", out var r, out _));
        Assert.Equal("255.255.255.0", r!.Mask);
        Assert.Equal("192.168.1.0", r.Network);
        Assert.Equal("192.168.1.255", r.Broadcast);
        Assert.Equal("192.168.1.1", r.FirstUsable);
        Assert.Equal("192.168.1.254", r.LastUsable);
        Assert.Equal(256, r.TotalAddresses);
        Assert.Equal(254, r.UsableHosts);
    }

    [Fact] // T02
    public void T02_10_0_0_0_8_est_valide()
    {
        Assert.True(IpCalculator.TryCalculate("10.0.0.0", "/8", out var r, out _));
        Assert.Equal("255.0.0.0", r!.Mask);
        Assert.Equal("10.255.255.255", r.Broadcast);
        Assert.Equal(16_777_216, r.TotalAddresses);
        Assert.Equal(16_777_214, r.UsableHosts);
    }

    [Fact] // T03
    public void T03_172_16_0_0_16_est_valide()
    {
        Assert.True(IpCalculator.TryCalculate("172.16.0.0", "/16", out var r, out _));
        Assert.Equal("255.255.0.0", r!.Mask);
        Assert.Equal("172.16.255.255", r.Broadcast);
        Assert.Equal(65_534, r.UsableHosts);
    }

    [Fact] // T04
    public void T04_adresse_300_168_1_1_refusee()
    {
        Assert.False(IpCalculator.TryCalculate("300.168.1.1", "/24", out var r, out var err));
        Assert.Null(r);
        Assert.False(string.IsNullOrEmpty(err));
    }

    [Fact] // T05
    public void T05_prefixe_33_refuse()
    {
        Assert.False(IpCalculator.TryCalculate("192.168.1.0", "/33", out _, out var err));
        Assert.False(string.IsNullOrEmpty(err));
    }

    [Theory]
    [InlineData("192.168.1")]
    [InlineData("192.168.1.1.1")]
    [InlineData("192.168.1.a")]
    [InlineData("")]
    [InlineData("192.168.01.1")]
    [InlineData("-1.0.0.0")]
    public void Adresses_invalides_refusees(string ip)
    {
        Assert.False(Validators.TryParseIPv4(ip, out _));
    }

    [Theory]
    [InlineData("/0", 0)]
    [InlineData("24", 24)]
    [InlineData("255.255.255.0", 24)]
    [InlineData("255.255.255.252", 30)]
    [InlineData("0.0.0.0", 0)]
    [InlineData("255.255.255.255", 32)]
    public void Prefixes_et_masques_valides(string input, int expected)
    {
        Assert.True(Validators.TryParsePrefix(input, out var p));
        Assert.Equal(expected, p);
    }

    [Theory]
    [InlineData("255.0.255.0")]
    [InlineData("/-1")]
    [InlineData("/abc")]
    [InlineData("/100")]
    public void Masques_invalides_refuses(string input)
    {
        Assert.False(Validators.TryParsePrefix(input, out _));
    }

    [Fact]
    public void Prefixe_31_deux_adresses_utilisables()
    {
        Assert.True(IpCalculator.TryCalculate("10.0.0.0", "/31", out var r, out _));
        Assert.Equal(2, r!.TotalAddresses);
        Assert.Equal(2, r.UsableHosts);
        Assert.Equal("10.0.0.0", r.FirstUsable);
        Assert.Equal("10.0.0.1", r.LastUsable);
    }

    [Fact]
    public void Prefixe_32_hote_unique()
    {
        Assert.True(IpCalculator.TryCalculate("10.0.0.7", "/32", out var r, out _));
        Assert.Equal(1, r!.TotalAddresses);
        Assert.Equal(1, r.UsableHosts);
        Assert.Equal("10.0.0.7", r.FirstUsable);
        Assert.Equal("10.0.0.7", r.LastUsable);
    }

    [Fact]
    public void Prefixe_30_deux_hotes()
    {
        Assert.True(IpCalculator.TryCalculate("192.168.1.5", "/30", out var r, out _));
        Assert.Equal("192.168.1.4", r!.Network);
        Assert.Equal("192.168.1.7", r.Broadcast);
        Assert.Equal(2, r.UsableHosts);
    }

    [Fact]
    public void Prefixe_0_reseau_entier()
    {
        Assert.True(IpCalculator.TryCalculate("8.8.8.8", "/0", out var r, out _));
        Assert.Equal("0.0.0.0", r!.Network);
        Assert.Equal("255.255.255.255", r.Broadcast);
        Assert.Equal(4_294_967_296, r.TotalAddresses);
    }

    [Fact]
    public void Adresse_hote_dans_reseau_est_ramenee_a_l_adresse_reseau()
    {
        Assert.True(IpCalculator.TryCalculate("192.168.1.77", "255.255.255.0", out var r, out _));
        Assert.Equal("192.168.1.0", r!.Network);
        Assert.Equal("192.168.1.77", r.InputAddress);
    }
}
