using IPMaster.Web.Api;
using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;

QuestPDF.Settings.License = LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// Configuration réseau : un seul serveur, deux points d'entrée.
//   - port HTTP 5080 : interface web + API REST (navigateur, téléphone, PWA)
//   - port TCP  9000 : protocole JSON pour l'application cliente C#
// ---------------------------------------------------------------------------
var networkOptions = builder.Configuration.GetSection("Network").Get<NetworkOptions>() ?? new NetworkOptions();

// Les données sont conservées localement (fichier SQLite dans App_Data) ou dans
// PostgreSQL selon la section "Database" de appsettings.json.
var dataDir = Path.Combine(builder.Environment.ContentRootPath, "App_Data");
Directory.CreateDirectory(dataDir);
Directory.CreateDirectory(Path.Combine(builder.Environment.ContentRootPath, "reports"));
var dbPath = Path.Combine(dataDir, "ipmaster.db");

var databaseSection = builder.Configuration.GetSection("Database");
var databaseProvider = (databaseSection["Provider"] ?? "Sqlite").Trim();
var usePostgres = databaseProvider.Equals("Postgres", StringComparison.OrdinalIgnoreCase)
               || databaseProvider.Equals("PostgreSQL", StringComparison.OrdinalIgnoreCase);
var postgresConnection = databaseSection.GetConnectionString("Postgres")
    ?? databaseSection["ConnectionString"]
    ?? "Host=localhost;Port=5433;Database=ipmaster;Username=koda;Password=KODA";

builder.Services.AddRazorPages(options =>
{
    // Toutes les pages exigent un compte, sauf l'entrée et les pages d'aide.
    options.Conventions.AuthorizeFolder("/");
    options.Conventions.AllowAnonymousToPage("/Compte/Connexion");
    options.Conventions.AllowAnonymousToPage("/Connexion");
    options.Conventions.AllowAnonymousToPage("/About");
    options.Conventions.AllowAnonymousToPage("/Error");
});

builder.Services.AddDbContext<AppDbContext>(o =>
{
    if (usePostgres)
    {
        o.UseNpgsql(postgresConnection, npgsql =>
        {
            npgsql.EnableRetryOnFailure(3);
            npgsql.CommandTimeout(30);
        });
    }
    else
    {
        o.UseSqlite($"Data Source={dbPath}");
    }
});

// ---------------------------------------------------------------------------
// Authentification par cookie signé (8 h, HttpOnly, SameSite=Lax).
// ---------------------------------------------------------------------------
builder.Services.AddHttpContextAccessor();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "IPMaster.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = false;
        options.LoginPath = "/Compte/Connexion";
        options.LogoutPath = "/Compte/Deconnexion";
        options.AccessDeniedPath = "/Compte/Connexion";
    });
builder.Services.AddAuthorization();

builder.Services.AddScoped<ActivityService>();
builder.Services.AddScoped<CurrentUserService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<JournalService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<AccessService>();
builder.Services.AddScoped<CompletenessService>();
builder.Services.AddScoped<GreenfieldService>();
builder.Services.AddScoped<CsvImportService>();
builder.Services.AddScoped<ProjectService>();
builder.Services.AddScoped<DeviceService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddSingleton<LoginThrottle>();
builder.Services.AddSingleton<ImportSessionStore>();

// Réseau : état partagé, traitement des commandes TCP, serveur TCP en arrière-plan.
builder.Services.AddSingleton(networkOptions);
builder.Services.AddSingleton<NetworkInfoService>();
builder.Services.AddSingleton<TcpCommandProcessor>();
builder.Services.AddSingleton<TcpServerService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<TcpServerService>());

// L'API peut être appelée depuis un autre poste (client mobile, outil externe).
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

// Écoute sur toutes les cartes réseau : un autre PC ou un téléphone peut se connecter.
if (string.IsNullOrWhiteSpace(builder.Configuration["urls"]) &&
    string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{networkOptions.HttpPort}");
}

var app = builder.Build();

app.Logger.LogInformation("Base de données : {Database}",
    usePostgres ? "PostgreSQL (ipmaster)" : "SQLite (" + dbPath + ")");

// Création de la base, évolution du schéma sans perte de données et amorçage du compte admin.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
    var adminEmail = configuration["Seed:AdminEmail"] ?? "admin@ipmaster.local";
    var adminPassword = configuration["Seed:AdminPassword"] ?? "Admin12345";
    var adminName = configuration["Seed:AdminDisplayName"] ?? "Administrateur";
    DatabaseInitializer.Initialize(db, adminEmail, adminPassword, adminName);

    // Compte personnel du propriétaire (administrateur) : créé au premier démarrage
    // s'il n'existe pas encore. Il permet de se connecter avec son propre email.
    DatabaseInitializer.EnsureAdministrator(db,
        configuration["Seed:OwnerEmail"],
        configuration["Seed:OwnerPassword"],
        configuration["Seed:OwnerDisplayName"]);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

app.UseStaticFiles();
app.UseRouting();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();
app.MapIpMasterApi();

var info = app.Services.GetRequiredService<NetworkInfoService>();
info.Log("ok", $"Interface web démarrée sur le port {networkOptions.HttpPort}");

PrintStartupBanner(info, networkOptions);

app.Run();

static void PrintStartupBanner(NetworkInfoService info, NetworkOptions options)
{
    Console.WriteLine();
    Console.WriteLine("============================================================");
    Console.WriteLine("  IP MASTER 2.1  –  serveur C# prêt");
    Console.WriteLine("============================================================");
    Console.WriteLine($"  Machine serveur : {info.MachineName}");
    Console.WriteLine($"  Interface web   : http://localhost:{options.HttpPort}");
    foreach (var address in info.LocalAddresses)
        Console.WriteLine($"                    http://{address}:{options.HttpPort}   (autre poste / téléphone)");
    Console.WriteLine($"  API REST        : http://localhost:{options.HttpPort}/api/ping");
    Console.WriteLine($"  Serveur TCP     : 0.0.0.0:{options.TcpPort}   (client C# : IP + port)");
    if (!string.IsNullOrWhiteSpace(options.AccessKey))
        Console.WriteLine("  Clé d'accès TCP : activée");
    Console.WriteLine("============================================================");
    Console.WriteLine();
}
