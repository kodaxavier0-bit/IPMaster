using IPMaster.Web.Core;
using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages;

public class CalculateurModel : PageModel
{
    private readonly ProjectService _projects;
    public CalculateurModel(ProjectService projects) => _projects = projects;

    [BindProperty] public string? Ip { get; set; }
    [BindProperty] public string? Mask { get; set; }
    [BindProperty] public int? ProjectId { get; set; }

    public IpCalcResult? Result { get; private set; }
    public string? Error { get; private set; }
    public List<Project> Projects { get; private set; } = new();

    public async Task OnGetAsync() => Projects = await _projects.ListAsync();

    public async Task<IActionResult> OnPostCalculateAsync()
    {
        Projects = await _projects.ListAsync();
        Compute();
        return Page();
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        Projects = await _projects.ListAsync();
        // Le calcul est refait côté serveur : on ne fait jamais confiance à un résultat envoyé par le navigateur.
        if (!Compute()) return Page();

        if (ProjectId == null)
        {
            Error = "Sélectionnez un projet.";
            return Page();
        }

        var res = await _projects.SaveCalculationAsync(ProjectId.Value, Result!);
        if (!res.Ok)
        {
            Error = res.Error;
            return Page();
        }

        TempData["Msg"] = "Calcul enregistré dans le projet.";
        return Page();
    }

    private bool Compute()
    {
        if (IpCalculator.TryCalculate(Ip, Mask, out var result, out var error))
        {
            Result = result;
            return true;
        }
        Error = error;
        return false;
    }
}
