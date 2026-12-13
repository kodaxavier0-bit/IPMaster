using IPMaster.Web.Core;
using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages.Projets;

public class DetailsModel : PageModel
{
    private readonly ProjectService _projects;
    private readonly AccessService _access;
    private readonly CompletenessService _completeness;
    private readonly JournalService _journal;
    private readonly CurrentUserService _current;

    public DetailsModel(ProjectService projects, AccessService access, CompletenessService completeness,
        JournalService journal, CurrentUserService current)
    {
        _projects = projects;
        _access = access;
        _completeness = completeness;
        _journal = journal;
        _current = current;
    }

    [BindProperty] public string? Name { get; set; }
    [BindProperty] public string? Description { get; set; }
    [BindProperty] public string? MainNetwork { get; set; }
    [BindProperty] public string? Mode { get; set; }
    [BindProperty] public string? Status { get; set; }

    public Project? Project { get; private set; }
    public string? Role { get; private set; }
    public bool Denied { get; private set; }
    public List<string> Anomalies { get; private set; } = new();
    public CompletenessReport? Completeness { get; private set; }
    public List<WorkJournalEntry> RecentJournal { get; private set; } = new();
    public string? Error { get; private set; }

    public bool CanEdit => AccessService.CanEdit(Role);
    public bool CanManage => AccessService.CanManage(Role);

    public uint SortKey(string ip) => Validators.TryParseIPv4(ip, out var v) ? v : uint.MaxValue;

    public async Task OnGetAsync(int id)
    {
        await LoadAsync(id);
        if (Project != null)
        {
            Name = Project.Name;
            Description = Project.Description;
            MainNetwork = Project.MainNetwork;
            Mode = Project.Mode;
            Status = Project.Status;
        }
    }

    public async Task<IActionResult> OnPostUpdateAsync(int id)
    {
        var userId = _current.UserId;
        if (userId == null) return RedirectToPage("/Compte/Connexion");

        await LoadAsync(id);
        if (!CanEdit)
        {
            Error = "Vous n'avez pas le droit de modifier ce projet.";
            return Page();
        }

        var res = await _projects.UpdateForUserAsync(id, userId.Value, Name, Description, MainNetwork, Mode, Status);
        if (!res.Ok)
        {
            Error = res.Error;
            await LoadAsync(id);
            return Page();
        }

        TempData["Msg"] = "Projet modifié.";
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostStatusAsync(int id, string? status)
    {
        var userId = _current.UserId;
        if (userId == null) return RedirectToPage("/Compte/Connexion");

        if (!AccessService.CanEdit(await _access.GetRoleAsync(id, userId)))
        {
            TempData["Err"] = "Vous n'avez pas le droit de modifier ce projet.";
            return RedirectToPage(new { id });
        }

        var res = await _projects.SetStatusAsync(id, status, userId.Value);
        if (res.Ok) TempData["Msg"] = "Statut mis à jour.";
        else TempData["Err"] = res.Error;
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostArchiveAsync(int id)
    {
        var userId = _current.UserId;
        if (userId == null) return RedirectToPage("/Compte/Connexion");

        if (!AccessService.CanManage(await _access.GetRoleAsync(id, userId)))
        {
            TempData["Err"] = "Seul le propriétaire peut archiver ce projet.";
            return RedirectToPage(new { id });
        }

        var res = await _projects.ArchiveAsync(id, userId.Value);
        if (res.Ok) TempData["Msg"] = "Projet archivé (lecture seule).";
        else TempData["Err"] = res.Error;
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var userId = _current.UserId;
        if (userId == null) return RedirectToPage("/Compte/Connexion");

        if (!AccessService.CanManage(await _access.GetRoleAsync(id, userId)))
        {
            TempData["Err"] = "Seul le propriétaire peut supprimer ce projet.";
            return RedirectToPage(new { id });
        }

        var res = await _projects.DeleteAsync(id);
        if (res.Ok) TempData["Msg"] = "Projet supprimé.";
        else TempData["Err"] = res.Error;
        return RedirectToPage("Index");
    }

    private async Task LoadAsync(int id)
    {
        var userId = _current.UserId;
        Role = await _access.GetRoleAsync(id, userId);
        if (!AccessService.CanRead(Role))
        {
            Denied = true;
            Project = null;
            return;
        }

        Project = await _projects.GetFullAsync(id);
        if (Project == null) return;
        Anomalies = ConflictChecker.FindAnomalies(Project);
        Completeness = _completeness.Compute(Project);
        RecentJournal = (await _journal.QueryAsync(id, new JournalFilter())).Take(12).ToList();
    }
}
