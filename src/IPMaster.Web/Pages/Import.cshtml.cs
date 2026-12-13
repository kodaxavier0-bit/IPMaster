using System.Text;
using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages;

/// <summary>
/// Reprise d'un réseau existant : import CSV avec mapping et aperçu, ou saisie rapide.
/// L'aperçu est reconstruit au moment de l'application pour éviter toute donnée périmée.
/// </summary>
public class ImportModel : PageModel
{
    private readonly CsvImportService _import;
    private readonly ProjectService _projects;
    private readonly AccessService _access;
    private readonly CurrentUserService _current;
    private readonly ImportSessionStore _sessions;

    public ImportModel(CsvImportService import, ProjectService projects, AccessService access,
        CurrentUserService current, ImportSessionStore sessions)
    {
        _import = import;
        _projects = projects;
        _access = access;
        _current = current;
        _sessions = sessions;
    }

    [BindProperty(SupportsGet = true)] public int? ProjectId { get; set; }
    [BindProperty(SupportsGet = true)] public string? SessionId { get; set; }
    [BindProperty] public string? QuickText { get; set; }
    [BindProperty] public bool ApplyValidOnly { get; set; } = true;

    public List<ProjectOverview> Projects { get; private set; } = new();
    public string? Role { get; private set; }
    public bool CanEdit => AccessService.CanEdit(Role);
    public CsvDocument? Document { get; private set; }
    public Dictionary<string, string> Mapping { get; private set; } = new();
    public ImportPreview? Preview { get; private set; }
    public string? Error { get; private set; }

    public async Task OnGetAsync()
    {
        await LoadAsync();
        if (SessionId != null)
        {
            Document = _sessions.Get(SessionId);
            if (Document == null)
            {
                Error = "Le fichier importé a expiré. Recommencez l'import.";
                SessionId = null;
            }
            else
            {
                Mapping = CsvImportService.AutoMap(Document.Headers);
            }
        }
    }

    public async Task<IActionResult> OnPostUploadAsync(int projectId, IFormFile? file)
    {
        if (!await EnsureEditAsync(projectId)) return RedirectToPage(new { projectId });

        if (file == null || file.Length == 0)
        {
            TempData["Err"] = "Choisissez un fichier CSV non vide.";
            return RedirectToPage(new { projectId });
        }
        if (file.Length > 5 * 1024 * 1024)
        {
            TempData["Err"] = "Le fichier dépasse la taille maximale de 5 Mo.";
            return RedirectToPage(new { projectId });
        }

        string content;
        using (var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            content = await reader.ReadToEndAsync();

        var (document, error) = CsvImportService.Parse(file.FileName, content);
        if (document == null)
        {
            TempData["Err"] = error;
            return RedirectToPage(new { projectId });
        }

        var sessionId = _sessions.Store(document);
        return RedirectToPage(new { projectId, sessionId });
    }

    public async Task<IActionResult> OnPostQuickAsync(int projectId)
    {
        if (!await EnsureEditAsync(projectId)) return RedirectToPage(new { projectId });

        var document = CsvImportService.QuickEntryDocument(QuickText ?? "");
        if (document.Rows.Count == 0)
        {
            TempData["Err"] = "La saisie rapide ne contient aucune ligne.";
            return RedirectToPage(new { projectId });
        }

        var sessionId = _sessions.Store(document);
        TempData["Msg"] = "Saisie rapide importée : vérifiez le mapping puis l'aperçu.";
        return RedirectToPage(new { projectId, sessionId });
    }

    public async Task<IActionResult> OnPostPreviewAsync(int projectId)
    {
        if (!await EnsureEditAsync(projectId)) return RedirectToPage(new { projectId });
        await LoadAsync();

        Document = _sessions.Get(SessionId);
        if (Document == null)
        {
            Error = "Le fichier importé a expiré. Recommencez l'import.";
            return Page();
        }

        Mapping = ReadMapping();
        var (preview, error) = await _import.BuildPreviewAsync(projectId, Document, Mapping);
        if (preview == null)
        {
            Error = error;
            return Page();
        }

        Preview = preview;
        return Page();
    }

    public async Task<IActionResult> OnPostApplyAsync(int projectId)
    {
        if (!await EnsureEditAsync(projectId)) return RedirectToPage(new { projectId });

        var document = _sessions.Get(SessionId);
        if (document == null)
        {
            TempData["Err"] = "Le fichier importé a expiré. Recommencez l'import.";
            return RedirectToPage(new { projectId });
        }

        var mapping = ReadMapping();
        var (preview, error) = await _import.BuildPreviewAsync(projectId, document, mapping);
        if (preview == null)
        {
            TempData["Err"] = error;
            return RedirectToPage(new { projectId });
        }

        var report = await _import.ApplyAsync(projectId, preview, ApplyValidOnly, _current.UserId ?? 0);
        if (!report.Ok)
        {
            TempData["Err"] = report.Error;
            return RedirectToPage(new { projectId });
        }

        TempData["Msg"] = $"Import terminé : {report.Created} créé(s), {report.Updated} mis à jour, " +
                          $"{report.Skipped} ignoré(s), {report.Errors} erreur(s).";
        return RedirectToPage("/Equipements/Index", new { projectId });
    }

    private Dictionary<string, string> ReadMapping()
    {
        var mapping = new Dictionary<string, string>();
        foreach (var field in CsvImportService.Fields)
        {
            var value = Request.Form["map_" + field].ToString();
            if (!string.IsNullOrWhiteSpace(value)) mapping[field] = value;
        }
        return mapping;
    }

    private async Task<bool> EnsureEditAsync(int projectId)
    {
        if (_current.UserId == null) return false;
        var role = await _access.GetRoleAsync(projectId, _current.UserId);
        if (AccessService.CanEdit(role)) return true;
        TempData["Err"] = "Vous n'avez pas le droit de modifier ce projet.";
        return false;
    }

    private async Task LoadAsync()
    {
        var userId = _current.UserId;
        if (userId == null) return;

        var accessible = await _projects.ListAccessibleOverviewAsync(userId.Value);
        foreach (var p in accessible)
        {
            if (AccessService.CanEdit(await _access.GetRoleAsync(p.Id, userId)))
                Projects.Add(p);
        }

        if (ProjectId == null || Projects.All(p => p.Id != ProjectId))
            ProjectId = Projects.FirstOrDefault()?.Id;

        if (ProjectId != null)
            Role = await _access.GetRoleAsync(ProjectId.Value, userId);
    }
}
