using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages.Compte;

public class IndexModel : PageModel
{
    private readonly AuthService _auth;
    private readonly CurrentUserService _current;

    public IndexModel(AuthService auth, CurrentUserService current)
    {
        _auth = auth;
        _current = current;
    }

    [BindProperty] public string? CurrentPassword { get; set; }
    [BindProperty] public string? NewPassword { get; set; }
    [BindProperty] public string? ConfirmPassword { get; set; }
    [BindProperty(SupportsGet = true)] public bool MustChange { get; set; }

    public string DisplayName { get; private set; } = "";
    public string Email { get; private set; } = "";
    public string GlobalRole { get; private set; } = "";
    public string? Error { get; private set; }

    public void OnGet()
    {
        DisplayName = _current.DisplayName;
        Email = _current.Email;
        GlobalRole = _current.IsAdmin ? "Administrateur" : "Utilisateur";
    }

    public async Task<IActionResult> OnPostAsync()
    {
        DisplayName = _current.DisplayName;
        Email = _current.Email;
        GlobalRole = _current.IsAdmin ? "Administrateur" : "Utilisateur";

        if (NewPassword != ConfirmPassword)
        {
            Error = "La confirmation ne correspond pas au nouveau mot de passe.";
            return Page();
        }

        var userId = _current.UserId;
        if (userId == null) return RedirectToPage("/Compte/Connexion");

        var result = await _auth.ChangePasswordAsync(userId.Value, CurrentPassword, NewPassword);
        if (!result.Ok)
        {
            Error = result.Error;
            return Page();
        }

        TempData["Msg"] = "Mot de passe mis à jour.";
        return RedirectToPage();
    }
}
