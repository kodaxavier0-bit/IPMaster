using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages.Projets;

public class IndexModel : PageModel
{
    private readonly ProjectService _projects;
    private readonly AccessService _access;
    private readonly CurrentUserService _current;
    private readonly AuditService _audit;

    public IndexModel(ProjectService projects, AccessService access, CurrentUserService current,
        AuditService audit)
    {
        _projects = projects;
        _access = access;
        _current = current;
        _audit = audit;
    }

    [BindProperty] public string? Name { get; set; }
    [BindProperty] public string? Description { get; set; }
    [BindProperty] public string? MainNetwork { get; set; }
    [BindProperty] public string? Mode { get; set; }
    [BindProperty] public string? Status { get; set; }

    public List<ProjectOverview> Projects { get; private set; } = new();
    public Dictionary<int, string> Roles { get; private set; } = new();
    public string? Error { get; private set; }

    public async Task OnGetAsync()
    {
        var userId = _current.UserId;
        if (userId == null) return;
        Projects = await _projects.ListAccessibleOverviewAsync(userId.Value);
        foreach (var p in Projects)
            Roles[p.Id] = await _access.GetRoleAsync(p.Id, userId) ?? "";
    }

    public async Task<IActionResult> OnPostCreateAsync()
    {
        var userId = _current.UserId;
        if (userId == null) return RedirectToPage("/Compte/Connexion");

        var (res, id) = await _projects.CreateForUserAsync(
            userId.Value, Name, Description, MainNetwork, Mode, Status);
        if (!res.Ok)
        {
            Error = res.Error;
            await OnGetAsync();
            return Page();
        }

        TempData["Msg"] = "Projet créé.";
        return RedirectToPage("Details", new { id });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var userId = _current.UserId;
        if (userId == null) return RedirectToPage("/Compte/Connexion");

        var role = await _access.GetRoleAsync(id, userId);
        if (!AccessService.CanManage(role))
        {
            TempData["Err"] = "Seul le propriétaire peut supprimer ce projet.";
            return RedirectToPage();
        }

        var res = await _projects.DeleteAsync(id);
        if (res.Ok)
        {
            // Le journal de travaux du projet est supprimé en cascade : on conserve
            // uniquement la trace de sécurité, sans référence au projet supprimé.
            await _audit.LogAsync("PROJECT_DELETE", null, $"Projet #{id} supprimé avec son inventaire", userId);
            TempData["Msg"] = "Projet supprimé.";
        }
        else TempData["Err"] = res.Error;
        return RedirectToPage();
    }
}
