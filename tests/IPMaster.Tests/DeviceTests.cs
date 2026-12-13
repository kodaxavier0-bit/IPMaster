using IPMaster.Web.Core;
using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IPMaster.Tests;

/// <summary>Tests du gestionnaire d'équipements (plan de test §10.3) sur une base SQLite en mémoire.</summary>
public class DeviceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly AppDbContext _db;
    private readonly DeviceService _devices;
    private readonly ProjectService _projects;
    private readonly int _projectId;

    public DeviceTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();

        var activity = new ActivityService(_db);
        _projects = new ProjectService(_db, activity);
        _devices = new DeviceService(_db, activity);

        var (res, id) = _projects.CreateAsync("Test", "Projet de test", "192.168.10.0/24").GetAwaiter().GetResult();
        Assert.True(res.Ok);
        _projectId = id!.Value;

        var plan = SubnetPlanner.Vlsm("192.168.10.0", 24, new List<ServiceNeed> { new("Informatique", 100), new("Serveurs", 10) });
        Assert.True(_projects.ReplaceSubnetsAsync(_projectId, "192.168.10.0/24", plan.Subnets).GetAwaiter().GetResult().Ok);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }

    private static DeviceForm Form(string name, string ip, string? mac = null) =>
        new() { Name = name, IpAddress = ip, MacAddress = mac, DeviceType = "Ordinateur", Status = "Affectée" };

    [Fact]
    public async Task Ajouter_un_equipement()
    {
        var res = await _devices.SaveAsync(_projectId, Form("PC-01", "192.168.10.5", "aa-bb-cc-dd-ee-ff"));
        Assert.True(res.Ok, res.Error);

        var list = await _devices.SearchAsync(_projectId, null, null, null);
        var d = Assert.Single(list);
        Assert.Equal("AA:BB:CC:DD:EE:FF", d.MacAddress);
        Assert.NotNull(d.SubnetId); // rattachement automatique
    }

    [Fact]
    public async Task Doublon_d_adresse_IP_refuse()
    {
        Assert.True((await _devices.SaveAsync(_projectId, Form("PC-01", "192.168.10.5"))).Ok);
        var res = await _devices.SaveAsync(_projectId, Form("PC-02", "192.168.10.5"));
        Assert.False(res.Ok);
        Assert.Contains("déjà affectée", res.Error);
        Assert.Single(await _devices.SearchAsync(_projectId, null, null, null));
    }

    [Fact]
    public async Task Modifier_un_equipement_sans_se_declarer_en_doublon()
    {
        await _devices.SaveAsync(_projectId, Form("PC-01", "192.168.10.5"));
        var d = (await _devices.SearchAsync(_projectId, null, null, null)).Single();

        var form = Form("PC-01-renomme", "192.168.10.5");
        form.Id = d.Id;
        Assert.True((await _devices.SaveAsync(_projectId, form)).Ok);

        Assert.Equal("PC-01-renomme", (await _devices.GetAsync(d.Id))!.Name);
    }

    [Fact]
    public async Task Supprimer_un_equipement()
    {
        await _devices.SaveAsync(_projectId, Form("PC-01", "192.168.10.5"));
        var d = (await _devices.SearchAsync(_projectId, null, null, null)).Single();
        Assert.True((await _devices.DeleteAsync(d.Id)).Ok);
        Assert.Empty(await _devices.SearchAsync(_projectId, null, null, null));
    }

    [Fact]
    public async Task Rechercher_un_equipement_inexistant()
    {
        await _devices.SaveAsync(_projectId, Form("PC-01", "192.168.10.5"));
        Assert.Empty(await _devices.SearchAsync(_projectId, "introuvable", null, null));
        Assert.Single(await _devices.SearchAsync(_projectId, "PC-0", null, null));
    }

    [Fact]
    public async Task Filtrer_par_categorie()
    {
        await _devices.SaveAsync(_projectId, Form("PC-01", "192.168.10.5"));
        var srv = Form("SRV-01", "192.168.10.230");
        srv.DeviceType = "Serveur";
        await _devices.SaveAsync(_projectId, srv);

        var servers = await _devices.SearchAsync(_projectId, null, "Serveur", null);
        Assert.Equal("SRV-01", Assert.Single(servers).Name);
    }

    [Theory]
    [InlineData("300.1.1.1")]
    [InlineData("abc")]
    [InlineData("")]
    public async Task Adresse_IP_invalide_refusee(string ip)
    {
        Assert.False((await _devices.SaveAsync(_projectId, Form("X", ip))).Ok);
    }

    [Fact]
    public async Task Adresse_MAC_invalide_refusee()
    {
        Assert.False((await _devices.SaveAsync(_projectId, Form("X", "192.168.10.9", "ZZ:ZZ"))).Ok);
    }

    [Fact]
    public async Task Adresse_reseau_et_broadcast_refusees()
    {
        Assert.False((await _devices.SaveAsync(_projectId, Form("X", "192.168.10.0"))).Ok);    // réseau /25
        Assert.False((await _devices.SaveAsync(_projectId, Form("Y", "192.168.10.127"))).Ok);  // broadcast /25
    }

    [Fact]
    public async Task Equipement_coherent_avec_son_sous_reseau()
    {
        var subnets = await _db.Subnets.Where(s => s.ProjectId == _projectId).ToListAsync();
        var serveurs = subnets.Single(s => s.Name == "Serveurs");

        var form = Form("PC-hors-plage", "192.168.10.5"); // appartient à « Informatique », pas à « Serveurs »
        form.SubnetId = serveurs.Id;
        var res = await _devices.SaveAsync(_projectId, form);
        Assert.False(res.Ok);
        Assert.Contains("n'appartient pas", res.Error);
    }

    [Fact]
    public async Task Les_doublons_sont_independants_entre_projets()
    {
        var (_, other) = await _projects.CreateAsync("Autre", null, null);
        await _devices.SaveAsync(_projectId, Form("PC-01", "192.168.10.5"));
        Assert.True((await _devices.SaveAsync(other!.Value, Form("PC-01", "192.168.10.5"))).Ok);
    }

    [Fact]
    public async Task Anomalies_detectees_dans_l_inventaire()
    {
        await _devices.SaveAsync(_projectId, Form("PC-01", "192.168.10.5"));
        // Insertion directe d'une donnée hors du réseau principal (simule une donnée incohérente)
        _db.Devices.Add(new Device { ProjectId = _projectId, Name = "Intrus", IpAddress = "10.9.9.9" });
        await _db.SaveChangesAsync();

        var project = (await _projects.GetFullAsync(_projectId))!;
        var anomalies = ConflictChecker.FindAnomalies(project);
        Assert.Contains(anomalies, a => a.Contains("Intrus") && a.Contains("hors du réseau principal"));
    }

    [Fact]
    public async Task Supprimer_un_projet_supprime_ses_equipements()
    {
        await _devices.SaveAsync(_projectId, Form("PC-01", "192.168.10.5"));
        Assert.True((await _projects.DeleteAsync(_projectId)).Ok);
        Assert.Empty(await _db.Devices.ToListAsync());
        Assert.Empty(await _db.Subnets.ToListAsync());
    }

    [Fact]
    public void Verificateur_de_doublons_normalise_les_adresses()
    {
        var existing = new[] { new Device { Id = 1, Name = "A", IpAddress = "192.168.10.5" } };
        Assert.True(ConflictChecker.IsDuplicate(existing, "192.168.10.5"));
        Assert.False(ConflictChecker.IsDuplicate(existing, "192.168.10.5", excludeId: 1));
        Assert.False(ConflictChecker.IsDuplicate(existing, "192.168.10.6"));
    }
}
