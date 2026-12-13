using System.Security.Claims;
using IPMaster.Web.Database;
using Microsoft.EntityFrameworkCore;

namespace IPMaster.Web.Services;

/// <summary>Identité de l'utilisateur connecté, résolue depuis le cookie de session.</summary>
public class CurrentUserService
{
    private readonly IHttpContextAccessor _http;
    private readonly AppDbContext _db;
    private User? _user;
    private bool _loaded;

    public CurrentUserService(IHttpContextAccessor http, AppDbContext db)
    {
        _http = http;
        _db = db;
    }

    public ClaimsPrincipal? Principal => _http.HttpContext?.User;
    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;
    public int? UserId => int.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    public string DisplayName => Principal?.FindFirstValue(ClaimTypes.GivenName)
        ?? Principal?.FindFirstValue(ClaimTypes.Name)
        ?? "Invité";
    public string Email => Principal?.FindFirstValue(ClaimTypes.Name) ?? "";
    public bool IsAdmin => Principal?.IsInRole(UserRoles.Admin) == true;

    public async Task<User?> GetUserAsync()
    {
        if (_loaded) return _user;
        _loaded = true;
        if (UserId == null) return null;
        _user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == UserId.Value && u.IsActive);
        return _user;
    }

    public string? RemoteIp => _http.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
