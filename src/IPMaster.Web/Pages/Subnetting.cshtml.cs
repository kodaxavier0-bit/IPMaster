using System.Globalization;
using IPMaster.Web.Core;
using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages;

public class SubnettingModel : PageModel
{
    private readonly ProjectService _projects;
    public SubnettingModel(ProjectService projects) => _projects = projects;

    [BindProperty] public string Mode { get; set; } = "VLSM";
    [BindProperty] public string? NetworkAddress { get; set; } = "192.168.10.0";
    [BindProperty] public int? Prefix { get; set; } = 24;
    [BindProperty] public int? Count { get; set; } = 4;
    [BindProperty] public string? ServicesText { get; set; } =
        "Administration;50\nEnseignement;25\nInformatique;100\nServeurs;10";
    [BindProperty] public int? ProjectId { get; set; }

    public List<SubnetPlan>? Result { get; private set; }
    public string? Error { get; private set; }
    public List<Project> Projects { get; private set; } = new();

    public async Task OnGetAsync() => Projects = await _projects.ListAsync();

    public async Task<IActionResult> OnPostComputeAsync()
    {
        Projects = await _projects.ListAsync();
        Compute();
        return Page();
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        Projects = await _projects.ListAsync();
        if (!Compute()) return Page();

        if (ProjectId == null)
        {
            Error = "Sélectionnez un projet.";
            return Page();
        }

        Validators.TryParseIPv4(NetworkAddress, out var ip);
        var main = $"{Validators.ToIPString(ip)}/{Prefix}";
        var res = await _projects.ReplaceSubnetsAsync(ProjectId.Value, main, Result!);
        if (!res.Ok)
        {
            Error = res.Error;
            return Page();
        }

        TempData["Msg"] = $"{Result!.Count} sous-réseaux enregistrés dans le projet.";
        return Page();
    }

    private bool Compute()
    {
        Mode = Mode == "FLSM" ? "FLSM" : "VLSM";
        if (Prefix == null)
        {
            Error = "Le préfixe initial est obligatoire (0 à 32).";
            return false;
        }

        PlanResult plan;
        if (Mode == "FLSM")
        {
            plan = SubnetPlanner.Flsm(NetworkAddress, Prefix.Value, Count ?? 0);
        }
        else
        {
            var (needs, parseError) = ParseServices(ServicesText);
            if (needs == null)
            {
                Error = parseError;
                return false;
            }
            plan = SubnetPlanner.Vlsm(NetworkAddress, Prefix.Value, needs);
        }

        if (!plan.Ok)
        {
            Error = plan.Error;
            return false;
        }

        Result = plan.Subnets;
        return true;
    }

    private static (List<ServiceNeed>? Needs, string? Error) ParseServices(string? text)
    {
        var needs = new List<ServiceNeed>();
        var lines = (text ?? "").Replace("\r", "").Split('\n');
        int lineNo = 0;
        foreach (var raw in lines)
        {
            lineNo++;
            var line = raw.Trim();
            if (line.Length == 0) continue;

            int idx = line.LastIndexOfAny(new[] { ';', ',', ':', '\t' });
            if (idx <= 0 || idx == line.Length - 1)
                return (null, $"Ligne {lineNo} invalide : utilisez le format « Nom;nombre d'hôtes ».");

            var name = line[..idx].Trim();
            var hostsText = line[(idx + 1)..].Trim();
            if (!long.TryParse(hostsText, NumberStyles.None, CultureInfo.InvariantCulture, out var hosts) || hosts < 1)
                return (null, $"Ligne {lineNo} : le besoin en hôtes doit être un entier positif.");

            needs.Add(new ServiceNeed(name, hosts));
        }
        return (needs, null);
    }
}
