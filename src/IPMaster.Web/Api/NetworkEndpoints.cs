using IPMaster.Protocol;
using IPMaster.Web.Core;
using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace IPMaster.Web.Api;

/// <summary>
/// API REST utilisée par les clients mobiles, le navigateur et les outils réseau.
/// Les points d'entrée de découverte (/ping, /info, /help) et le calcul (/calc) restent
/// publics ; les données de projet exigent une session web ou une clé X-Api-Key.
/// </summary>
public static class NetworkEndpoints
{
    public static IEndpointRouteBuilder MapIpMasterApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/ping", (NetworkInfoService info, NetworkOptions options) => Results.Ok(new
        {
            ok = true,
            message = "PONG – API IP MASTER disponible.",
            application = info.ApplicationName,
            version = info.Version,
            serverTime = DateTime.Now,
            httpPort = options.HttpPort,
            tcpPort = options.TcpPort,
            connectedClients = info.ConnectedClients
        }));

        api.MapGet("/info", (NetworkInfoService info, NetworkOptions options) =>
            Results.Ok(ApiMapper.ToInfoDto(info, options)));

        api.MapGet("/help", (NetworkOptions options) => Results.Ok(new
        {
            transport = "TCP – une requête JSON par ligne",
            commands = NetCommands.All.Select(c => new { name = c, description = NetCommands.Describe(c) }),
            authentication = new
            {
                publicEndpoints = new[] { "/api/ping", "/api/info", "/api/help", "/api/calc" },
                protectedEndpoints = new[] { "/api/stats", "/api/projects", "/api/projects/{id}", "/api/projects/{id}/subnets", "/api/projects/{id}/devices" },
                methods = new[]
                {
                    "Session web authentifiée (cookie IPMaster.Auth)",
                    "En-tête X-Api-Key: <clé> ou paramètre ?apiKey=<clé>"
                },
                apiKeyConfigured = !string.IsNullOrWhiteSpace(
                    string.IsNullOrWhiteSpace(options.ApiKey) ? options.AccessKey : options.ApiKey)
            }
        }));

        api.MapGet("/stats", async (HttpContext http, NetworkOptions options, ProjectService projects, CurrentUserService current) =>
        {
            if (HasServerKey(http, options))
                return Results.Ok(await projects.StatsAsync());

            if (!IsUser(http)) return Unauthorized();
            if (current.UserId is not int userId) return Unauthorized();

            return Results.Ok(await projects.StatsForUserAsync(userId));
        });

        api.MapGet("/projects", async (HttpContext http, NetworkOptions options, ProjectService projects, CurrentUserService current) =>
        {
            if (HasServerKey(http, options))
                return Results.Ok(new { projects = await projects.ListOverviewAsync() });

            if (!IsUser(http)) return Unauthorized();
            if (current.UserId is not int userId) return Unauthorized();

            return Results.Ok(new { projects = await projects.ListAccessibleOverviewAsync(userId) });
        });

        api.MapGet("/projects/{id:int}", async (int id, HttpContext http, NetworkOptions options,
            ProjectService projects, AccessService access, CurrentUserService current) =>
        {
            var role = await ResolveRoleAsync(http, options, access, current, id);
            if (role == null) return NotFoundOrForbidden(http);

            var project = await projects.GetFullAsync(id);
            return project is null
                ? Results.NotFound(new { error = $"Projet {id} introuvable." })
                : Results.Ok(project.ToDetailsDto());
        });

        api.MapGet("/projects/{id:int}/subnets", async (int id, HttpContext http, NetworkOptions options,
            ProjectService projects, AccessService access, CurrentUserService current) =>
        {
            var role = await ResolveRoleAsync(http, options, access, current, id);
            if (role == null) return NotFoundOrForbidden(http);

            var project = await projects.GetFullAsync(id);
            return project is null
                ? Results.NotFound(new { error = $"Projet {id} introuvable." })
                : Results.Ok(project.Subnets.Select(s => s.ToDto()).ToList());
        });

        api.MapGet("/projects/{id:int}/devices", async (int id, HttpContext http, NetworkOptions options,
            ProjectService projects, AccessService access, CurrentUserService current) =>
        {
            var role = await ResolveRoleAsync(http, options, access, current, id);
            if (role == null) return NotFoundOrForbidden(http);

            var project = await projects.GetFullAsync(id);
            return project is null
                ? Results.NotFound(new { error = $"Projet {id} introuvable." })
                : Results.Ok(project.Devices.Select(d => d.ToDto(project)).ToList());
        });

        api.MapPost("/calc", (CalcApiRequest request) =>
        {
            var maskOrPrefix = !string.IsNullOrWhiteSpace(request.Mask)
                ? request.Mask
                : request.Prefix?.ToString();

            if (!IpCalculator.TryCalculate(request.Ip, maskOrPrefix, out var result, out var error))
                return Results.BadRequest(new { error });

            return Results.Ok(result);
        });

        // -------------------------------------------------------------------
        // Authentification des clients de bureau (WPF) : cookie de session.
        // -------------------------------------------------------------------
        api.MapPost("/auth/login", async (LoginApiRequest request, HttpContext http, AuthService auth) =>
        {
            var (user, error) = await auth.AuthenticateAsync(request.Email, request.Password);
            if (user == null)
                return Results.Json(new { error = error ?? "Identifiants incorrects." },
                    statusCode: StatusCodes.Status401Unauthorized);

            await http.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                AuthService.CreatePrincipal(user),
                new AuthenticationProperties
                {
                    IsPersistent = false,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8),
                    IssuedUtc = DateTimeOffset.UtcNow
                });

            return Results.Ok(new { user = user.ToDto() });
        });

        api.MapPost("/auth/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Ok(new { ok = true });
        });

        api.MapGet("/auth/me", async (HttpContext http, AppDbContext db, CurrentUserService current) =>
        {
            if (!IsUser(http) || current.UserId is not int userId) return Unauthorized();
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.IsActive);
            return user == null
                ? Unauthorized()
                : Results.Ok(new { user = user.ToDto() });
        });

        api.MapPost("/auth/change-password", async (ChangePasswordApiRequest request, HttpContext http,
            CurrentUserService current, AuthService auth) =>
        {
            if (!IsUser(http) || current.UserId is not int userId) return Unauthorized();
            var result = await auth.ChangePasswordAsync(userId, request.CurrentPassword, request.NewPassword);
            return result.Ok
                ? Results.Ok(new { ok = true })
                : Results.BadRequest(new { error = result.Error });
        });

        // -------------------------------------------------------------------
        // Administration : comptes et journal d'audit (administrateur seul).
        // -------------------------------------------------------------------
        api.MapGet("/users", async (HttpContext http, NetworkOptions options, AuthService auth) =>
        {
            if (!HasServerKey(http, options) && !IsAdmin(http))
                return IsUser(http) ? Forbidden("Réservé aux administrateurs.") : Unauthorized();

            var users = await auth.ListAsync();
            return Results.Ok(new { users = users.Select(u => u.ToDto()).ToList() });
        });

        api.MapGet("/audit", async (HttpContext http, NetworkOptions options, AppDbContext db,
            string? action, string? search, DateTime? from, DateTime? to, int? take) =>
        {
            if (!HasServerKey(http, options) && !IsAdmin(http))
                return IsUser(http) ? Forbidden("Réservé aux administrateurs.") : Unauthorized();

            var q = db.AuditLogs.AsNoTracking()
                .Include(a => a.User)
                .Include(a => a.Project)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(action)) q = q.Where(a => a.Action == action);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var t = search.Trim();
                q = q.Where(a => EF.Functions.Like(a.Action, $"%{t}%")
                              || (a.Details != null && EF.Functions.Like(a.Details, $"%{t}%"))
                              || (a.IpAddress != null && EF.Functions.Like(a.IpAddress, $"%{t}%"))
                              || (a.User != null && (EF.Functions.Like(a.User.Email, $"%{t}%")
                                                     || EF.Functions.Like(a.User.DisplayName, $"%{t}%"))));
            }
            if (from.HasValue) q = q.Where(a => a.CreatedAt >= from.Value.Date);
            if (to.HasValue) q = q.Where(a => a.CreatedAt < to.Value.Date.AddDays(1));

            var limit = Math.Clamp(take ?? 1000, 1, 5000);
            var entries = await q.OrderByDescending(a => a.CreatedAt).Take(limit).ToListAsync();
            return Results.Ok(new { entries = entries.Select(a => a.ToDto()).ToList() });
        });

        // -------------------------------------------------------------------
        // Journal de travaux d'un projet (accessible aux membres).
        // -------------------------------------------------------------------
        api.MapGet("/projects/{id:int}/journal", async (int id, HttpContext http, NetworkOptions options,
            AccessService access, CurrentUserService current, JournalService journal,
            string? category, string? status, string? text, DateTime? from, DateTime? to) =>
        {
            var role = await ResolveRoleAsync(http, options, access, current, id);
            if (role == null) return NotFoundOrForbidden(http);

            var entries = await journal.QueryAsync(id, new JournalFilter(category, status, text, from, to));
            return Results.Ok(new { entries = entries.Select(w => w.ToDto()).ToList() });
        });

        // -------------------------------------------------------------------
        // Création d'un projet depuis le client de bureau.
        // -------------------------------------------------------------------
        api.MapPost("/projects", async (CreateProjectApiRequest request, HttpContext http, NetworkOptions options,
            ProjectService projects, CurrentUserService current, AuditService audit) =>
        {
            if (HasServerKey(http, options))
            {
                var (legacyResult, legacyId) = await projects.CreateAsync(
                    request.Name, request.Description, request.MainNetwork);
                if (!legacyResult.Ok) return Results.BadRequest(new { error = legacyResult.Error });
                await audit.LogAsync("PROJECT_CREATE", legacyId, $"Projet créé : {request.Name}");
                return Results.Ok(new { id = legacyId });
            }

            if (!IsUser(http) || current.UserId is not int userId) return Unauthorized();

            var (result, projectId) = await projects.CreateForUserAsync(
                userId, request.Name, request.Description, request.MainNetwork, request.Mode, request.Status);
            if (!result.Ok) return Results.BadRequest(new { error = result.Error });

            await audit.LogAsync("PROJECT_CREATE", projectId, $"Projet créé : {request.Name}", userId);
            return Results.Ok(new { id = projectId });
        });

        return app;
    }

    // -----------------------------------------------------------------------
    // Authentification et autorisations de l'API de données.
    // -----------------------------------------------------------------------
    private static bool IsUser(HttpContext http) => http.User.Identity?.IsAuthenticated == true;

    private static bool IsAdmin(HttpContext http) => http.User.IsInRole(UserRoles.Admin);

    private static bool HasServerKey(HttpContext http, NetworkOptions options)
    {
        var configured = string.IsNullOrWhiteSpace(options.ApiKey) ? options.AccessKey : options.ApiKey;
        if (string.IsNullOrWhiteSpace(configured)) return false;

        var provided = http.Request.Headers["X-Api-Key"].ToString();
        if (string.IsNullOrWhiteSpace(provided))
            provided = http.Request.Query["apiKey"].ToString();

        return !string.IsNullOrWhiteSpace(provided) &&
               string.Equals(provided, configured, StringComparison.Ordinal);
    }

    private static string? ResolveRole(string? role) => AccessService.CanRead(role) ? role : null;

    private static async Task<string?> ResolveRoleAsync(HttpContext http, NetworkOptions options,
        AccessService access, CurrentUserService current, int projectId)
    {
        if (HasServerKey(http, options)) return AccessRoles.Owner;
        if (!IsUser(http) || current.UserId is not int userId) return null;
        return ResolveRole(await access.GetRoleAsync(projectId, userId));
    }

    private static IResult Unauthorized() => Results.Json(
        new { error = "Authentification requise : connectez-vous ou fournissez l'en-tête X-Api-Key." },
        statusCode: StatusCodes.Status401Unauthorized);

    private static IResult Forbidden(string message) => Results.Json(
        new { error = message },
        statusCode: StatusCodes.Status403Forbidden);

    private static IResult NotFoundOrForbidden(HttpContext http) => IsUser(http) || HasAnyKey(http)
        ? Results.Json(new { error = "Projet introuvable ou accès refusé." }, statusCode: StatusCodes.Status403Forbidden)
        : Unauthorized();

    private static bool HasAnyKey(HttpContext http) =>
        !string.IsNullOrWhiteSpace(http.Request.Headers["X-Api-Key"].ToString()) ||
        !string.IsNullOrWhiteSpace(http.Request.Query["apiKey"].ToString());
}
