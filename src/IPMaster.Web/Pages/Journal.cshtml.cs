using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages;

/// <summary>Journal de travaux du projet : historique automatique, notes et export.</summary>
public class JournalModel : PageModel
{
    private readonly JournalService _journal;
    private readonly ProjectService _projects;
    private readonly AccessService _access;
    private readonly CurrentUserService _current;
    private readonly AuditService _audit;

    public JournalModel(JournalService journal, ProjectService projects, AccessService access,
        CurrentUserService current, AuditService audit)
    {
        _journal = journal;
        _projects = projects;
        _access = access;
        _current = current;
        _audit = audit;
    }

    [BindProperty(SupportsGet = true)] public int? ProjectId { get; set; }
    [BindProperty(SupportsGet = true)] public string? Category { get; set; }
    [BindProperty(SupportsGet = true)] public string? Status { get; set; }
    [BindProperty(SupportsGet = true)] public string? Text { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? To { get; set; }

    [BindProperty] public string? AddCategory { get; set; } = JournalCategories.Intervention;
    [BindProperty] public string? AddTitle { get; set; }
    [BindProperty] public string? AddDescription { get; set; }
    [BindProperty] public string? AddStatus { get; set; } = "RESOLU";
    [BindProperty] public string? AddSession { get; set; }

    public List<ProjectOverview> Projects { get; private set; } = new();
    public List<WorkJournalEntry> Entries { get; private set; } = new();
    public string? Role { get; private set; }
    public bool CanEdit => AccessService.CanEdit(Role);
    public string? Error { get; private set; }

    public async Task OnGetAsync() => await LoadAsync();

    public async Task<IActionResult> OnPostAddAsync(int projectId)
    {
        if (!await EnsureEditAsync(projectId)) return RedirectToPage(new { ProjectId = projectId });

        var result = await _journal.AddManualAsync(projectId, _current.UserId ?? 0, AddCategory,
            AddTitle, AddDescription, AddStatus, AddSession);
        if (!result.Ok)
        {
            TempData["Err"] = result.Error;
            return RedirectToPage(new { ProjectId = projectId });
        }

        await _audit.LogAsync("JOURNAL_ADD", projectId, $"Entrée manuelle : {AddTitle}");
        TempData["Msg"] = "Entrée ajoutée au journal.";
        return RedirectToPage(new { ProjectId = projectId });
    }

    public async Task<IActionResult> OnPostExportAsync(int projectId)
    {
        if (!await EnsureReadAsync(projectId)) return RedirectToPage(new { ProjectId = projectId });

        var filter = new JournalFilter(Category, Status, Text, From, To);
        var csv = await _journal.ExportCsvAsync(projectId, filter);
        await _audit.LogAsync("JOURNAL_EXPORT", projectId, "Export CSV du journal de travaux");
        return File(csv, "text/csv", $"journal-projet-{projectId}-{DateTime.Now:yyyyMMdd-HHmm}.csv");
    }

    private async Task<bool> EnsureReadAsync(int projectId)
    {
        if (_current.UserId == null) return false;
        var role = await _access.GetRoleAsync(projectId, _current.UserId);
        if (AccessService.CanRead(role))
        {
            Role = role;
            return true;
        }
        TempData["Err"] = "Vous n'avez pas accès à ce projet.";
        return false;
    }

    private async Task<bool> EnsureEditAsync(int projectId)
    {
        if (_current.UserId == null) return false;
        var role = await _access.GetRoleAsync(projectId, _current.UserId);
        if (AccessService.CanEdit(role))
        {
            Role = role;
            return true;
        }
        TempData["Err"] = "Vous n'avez pas le droit d'ajouter une entrée à ce projet.";
        return false;
    }

    private async Task LoadAsync()
    {
        var userId = _current.UserId;
        if (userId == null) return;

        Projects = await _projects.ListAccessibleOverviewAsync(userId.Value);
        if (ProjectId == null || Projects.All(p => p.Id != ProjectId))
            ProjectId = Projects.FirstOrDefault()?.Id;
        if (ProjectId == null) return;

        Role = await _access.GetRoleAsync(ProjectId.Value, userId);
        if (!AccessService.CanRead(Role))
        {
            Error = "Vous n'avez pas accès à ce projet.";
            ProjectId = null;
            return;
        }

        Entries = await _journal.QueryAsync(ProjectId.Value, new JournalFilter(Category, Status, Text, From, To));
    }
}
