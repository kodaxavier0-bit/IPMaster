using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages;

/// <summary>
/// Assistant de conception greenfield : décrit un réseau neuf (services, volumes,
/// convention de nommage), affiche un aperçu VLSM puis génère le projet complet.
/// </summary>
public class AssistantModel : PageModel
{
    private readonly GreenfieldService _greenfield;
    private readonly CurrentUserService _current;

    public AssistantModel(GreenfieldService greenfield, CurrentUserService current)
    {
        _greenfield = greenfield;
        _current = current;
    }

    [BindProperty] public string? ProjectName { get; set; }
    [BindProperty] public string? Description { get; set; }
    [BindProperty] public string? NetworkAddress { get; set; } = "192.168.0.0";
    [BindProperty] public int Prefix { get; set; } = 24;
    [BindProperty] public bool ReserveGateway { get; set; } = true;
    [BindProperty] public bool SkeletonOnly { get; set; }
    [BindProperty] public string? NamingPattern { get; set; } = "{SERVICE}-{TYPE}-{NNN}";
    [BindProperty] public int StartOffset { get; set; }
    [BindProperty] public List<GreenfieldServiceInput> Services { get; set; } = new();

    public List<SectorTemplate> Templates => GreenfieldService.Templates;
    public string? SelectedTemplate { get; private set; }
    public GreenfieldPreview? Preview { get; private set; }
    public string? Error { get; private set; }

    public void OnGet(string? template)
    {
        var selected = GreenfieldService.FindTemplate(template) ?? GreenfieldService.Templates[0];
        SelectedTemplate = selected.Key;
        if (string.IsNullOrWhiteSpace(ProjectName))
            ProjectName = selected.Name == "PME" ? "Nouveau reseau PME" : $"Nouveau reseau {selected.Name}";
        Services = selected.Services.Select(Clone).ToList();
    }

    public IActionResult OnPostPreview()
    {
        var request = BuildRequest();
        Preview = _greenfield.Preview(request);
        if (!Preview.Ok) Error = Preview.Error;
        return Page();
    }

    public async Task<IActionResult> OnPostGenerateAsync()
    {
        var userId = _current.UserId;
        if (userId == null) return RedirectToPage("/Compte/Connexion");

        Services ??= new List<GreenfieldServiceInput>();
        var (result, projectId) = await _greenfield.GenerateAsync(BuildRequest(), userId.Value);
        if (!result.Ok)
        {
            Error = result.Error;
            Preview = _greenfield.Preview(BuildRequest());
            return Page();
        }

        TempData["Msg"] = "Réseau généré : sous-réseaux et équipements ont été créés.";
        return RedirectToPage("/Projets/Details", new { id = projectId });
    }

    private GreenfieldRequest BuildRequest() => new(
        ProjectName,
        Description,
        NetworkAddress,
        Prefix,
        ReserveGateway,
        SkeletonOnly,
        NamingPattern,
        (Services ?? new List<GreenfieldServiceInput>())
            .Where(s => !string.IsNullOrWhiteSpace(s.Name))
            .ToList(),
        StartOffset);

    private static GreenfieldServiceInput Clone(GreenfieldServiceInput s) => new()
    {
        Name = s.Name,
        Code = s.Code,
        Desktops = s.Desktops,
        Servers = s.Servers,
        Printers = s.Printers,
        AccessPoints = s.AccessPoints,
        NeedGateway = s.NeedGateway
    };
}
