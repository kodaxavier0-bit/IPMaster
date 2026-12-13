using System.Security.Claims;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages.Compte;

public class ConnexionModel : PageModel
{
    private readonly AuthService _auth;
    private readonly IConfiguration _config;

    public ConnexionModel(AuthService auth, IConfiguration config)
    {
        _auth = auth;
        _config = config;
    }

    [BindProperty] public string? Email { get; set; }
    [BindProperty] public string? Password { get; set; }
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public string? Error { get; private set; }
    public bool ShowSeedHint { get; private set; }
    public string SeedEmail { get; private set; } = "";
    public string SeedPassword { get; private set; } = "";
    public string SeedOwnerEmail { get; private set; } = "";
    public string SeedOwnerPassword { get; private set; } = "";

    public IActionResult OnGet(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToPage("/Index");

        ReturnUrl = returnUrl;
        LoadSeedHint();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var (user, error) = await _auth.AuthenticateAsync(Email, Password);
        if (user == null)
        {
            Error = error ?? "Identifiants incorrects.";
            LoadSeedHint();
            return Page();
        }

        var principal = AuthService.CreatePrincipal(user);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties
            {
                IsPersistent = false,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8),
                IssuedUtc = DateTimeOffset.UtcNow
            });

        if (user.MustChangePassword)
            return RedirectToPage("/Compte/Index", new { mustChange = true });

        if (!string.IsNullOrWhiteSpace(ReturnUrl) && Url.IsLocalUrl(ReturnUrl))
            return LocalRedirect(ReturnUrl);

        return RedirectToPage("/Index");
    }

    private void LoadSeedHint()
    {
        SeedEmail = _config["Seed:AdminEmail"] ?? "admin@ipmaster.local";
        SeedPassword = _config["Seed:AdminPassword"] ?? "Admin12345";
        SeedOwnerEmail = _config["Seed:OwnerEmail"] ?? "";
        SeedOwnerPassword = _config["Seed:OwnerPassword"] ?? "";
        ShowSeedHint = bool.TryParse(_config["Seed:ShowHint"], out var show) ? show : true;
    }
}
