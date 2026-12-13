using IPMaster.Web.Database;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace IPMaster.Web.Pages;

/// <summary>Journal de sécurité réservé aux administrateurs (connexions, partages, imports…).</summary>
[Authorize(Roles = UserRoles.Admin)]
public class AuditModel : PageModel
{
    private readonly AppDbContext _db;

    public AuditModel(AppDbContext db) => _db = db;

    [BindProperty(SupportsGet = true)] public string? Action { get; set; }
    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? To { get; set; }

    public List<AuditLogEntry> Entries { get; private set; } = new();
    public List<string> Actions { get; private set; } = new();

    public async Task OnGetAsync()
    {
        Actions = await _db.AuditLogs.AsNoTracking()
            .Select(a => a.Action).Distinct().OrderBy(a => a).ToListAsync();

        var q = _db.AuditLogs.AsNoTracking()
            .Include(a => a.User)
            .Include(a => a.Project)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(Action))
            q = q.Where(a => a.Action == Action);
        if (!string.IsNullOrWhiteSpace(Search))
        {
            var t = Search.Trim();
            q = q.Where(a => EF.Functions.Like(a.Action, $"%{t}%")
                          || (a.Details != null && EF.Functions.Like(a.Details, $"%{t}%"))
                          || (a.IpAddress != null && EF.Functions.Like(a.IpAddress, $"%{t}%"))
                          || (a.User != null && (EF.Functions.Like(a.User.Email, $"%{t}%")
                                                 || EF.Functions.Like(a.User.DisplayName, $"%{t}%"))));
        }
        if (From.HasValue) q = q.Where(a => a.CreatedAt >= From.Value.Date);
        if (To.HasValue) q = q.Where(a => a.CreatedAt < To.Value.Date.AddDays(1));

        Entries = await q.OrderByDescending(a => a.CreatedAt).Take(1000).ToListAsync();
    }
}
