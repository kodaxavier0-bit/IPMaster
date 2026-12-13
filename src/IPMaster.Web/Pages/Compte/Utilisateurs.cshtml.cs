using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages.Compte;

[Authorize(Roles = UserRoles.Admin)]
public class UtilisateursModel : PageModel
{
    private readonly AuthService _auth;
    private readonly CurrentUserService _current;

    public UtilisateursModel(AuthService auth, CurrentUserService current)
    {
        _auth = auth;
        _current = current;
    }

    [BindProperty] public string? Email { get; set; }
    [BindProperty] public string? DisplayName { get; set; }
    [BindProperty] public string? Password { get; set; }
    [BindProperty] public string? Role { get; set; }

    public List<User> Users { get; private set; } = new();
    public string? Error { get; private set; }

    public async Task OnGetAsync() => Users = await _auth.ListAsync();

    public async Task<IActionResult> OnPostCreateAsync()
    {
        var (result, _) = await _auth.CreateAsync(Email, DisplayName, Password, Role, _current.UserId);
        if (!result.Ok)
        {
            Error = result.Error;
            Users = await _auth.ListAsync();
            return Page();
        }
        TempData["Msg"] = "Compte créé.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleAsync(int id)
    {
        var users = await _auth.ListAsync();
        var user = users.FirstOrDefault(u => u.Id == id);
        if (user == null) { TempData["Err"] = "Compte introuvable."; return RedirectToPage(); }

        var actor = _current.UserId ?? 0;
        var result = await _auth.SetActiveAsync(id, !user.IsActive, actor);
        if (result.Ok) TempData["Msg"] = user.IsActive ? "Compte désactivé." : "Compte réactivé.";
        else TempData["Err"] = result.Error;
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostResetAsync(int id, string? newPassword)
    {
        var actor = _current.UserId ?? 0;
        var result = await _auth.ResetPasswordAsync(id, newPassword, actor);
        if (result.Ok) TempData["Msg"] = "Mot de passe réinitialisé.";
        else TempData["Err"] = result.Error;
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRoleAsync(int id, string? role)
    {
        var actor = _current.UserId ?? 0;
        var result = await _auth.UpdateRoleAsync(id, role, actor);
        if (result.Ok) TempData["Msg"] = "Rôle mis à jour.";
        else TempData["Err"] = result.Error;
        return RedirectToPage();
    }
}
