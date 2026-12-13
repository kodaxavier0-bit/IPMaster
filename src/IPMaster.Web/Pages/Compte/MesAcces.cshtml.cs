using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages.Compte;

public class MesAccesModel : PageModel
{
    private readonly AccessService _access;
    private readonly CurrentUserService _current;

    public MesAccesModel(AccessService access, CurrentUserService current)
    {
        _access = access;
        _current = current;
    }

    [BindProperty] public string? ProjectName { get; set; }
    [BindProperty] public string? Code { get; set; }

    public List<ProjectMembership> Memberships { get; private set; } = new();
    public string? Error { get; private set; }
    public string? Success { get; private set; }

    public async Task OnGetAsync()
    {
        if (_current.UserId is int userId)
            Memberships = await _access.ListAccessibleAsync(userId);
    }

    public async Task<IActionResult> OnPostRedeemAsync()
    {
        var user = await _current.GetUserAsync();
        if (user == null) return RedirectToPage("/Compte/Connexion");

        var (result, projectId) = await _access.RedeemAsync(ProjectName, Code, user);
        if (!result.Ok)
        {
            Error = result.Error;
            await OnGetAsync();
            return Page();
        }

        TempData["Msg"] = "Code accepté : le projet a été ajouté à vos accès.";
        return RedirectToPage("/Projets/Details", new { id = projectId });
    }
}
