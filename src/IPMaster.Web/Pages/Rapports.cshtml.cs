using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages;

public class RapportsModel : PageModel
{
    private readonly ProjectService _projects;
    private readonly AccessService _access;
    private readonly ReportService _reports;
    private readonly CurrentUserService _current;
    private readonly AuditService _audit;

    public RapportsModel(ProjectService projects, AccessService access, ReportService reports,
        CurrentUserService current, AuditService audit)
    {
        _projects = projects;
        _access = access;
        _reports = reports;
        _current = current;
        _audit = audit;
    }

    [BindProperty(SupportsGet = true)] public int? ProjectId { get; set; }

    public List<ProjectOverview> Projects { get; private set; } = new();
    public ReportSummary? Summary { get; private set; }
    public string? Error { get; private set; }

    public async Task OnGetAsync()
    {
        var userId = _current.UserId;
        if (userId == null) return;

        Projects = await _projects.ListAccessibleOverviewAsync(userId.Value);
        if (ProjectId == null || Projects.All(p => p.Id != ProjectId))
            ProjectId = Projects.FirstOrDefault()?.Id;
        if (ProjectId == null) return;

        if (!AccessService.CanRead(await _access.GetRoleAsync(ProjectId.Value, userId)))
        {
            Error = "Vous n'avez pas accès à ce projet.";
            ProjectId = null;
            return;
        }
        Summary = await _reports.SummaryAsync(ProjectId.Value);
    }

    public async Task<IActionResult> OnPostGenerateAsync()
    {
        var access = await CheckAccessAsync();
        if (access != null) return access;

        var (pdf, fileName) = await _reports.GenerateAsync(ProjectId!.Value);
        if (pdf == null)
        {
            TempData["Err"] = "Projet introuvable.";
            return RedirectToPage();
        }

        await _audit.LogAsync("REPORT_PDF", ProjectId, $"Rapport PDF généré ({fileName})");
        return File(pdf, "application/pdf", fileName);
    }

    public async Task<IActionResult> OnPostHandoverAsync()
    {
        var access = await CheckAccessAsync();
        if (access != null) return access;

        if (!AccessService.CanManage(await _access.GetRoleAsync(ProjectId!.Value, _current.UserId)))
        {
            TempData["Err"] = "Seul le propriétaire peut générer le dossier de passation.";
            return RedirectToPage(new { ProjectId });
        }

        var (pdf, fileName) = await _reports.GenerateHandoverAsync(ProjectId.Value);
        if (pdf == null)
        {
            TempData["Err"] = "Projet introuvable.";
            return RedirectToPage();
        }

        await _audit.LogAsync("HANDOVER_PDF", ProjectId, $"Dossier de passation généré ({fileName})");
        return File(pdf, "application/pdf", fileName);
    }

    private async Task<IActionResult?> CheckAccessAsync()
    {
        if (ProjectId == null)
        {
            TempData["Err"] = "Sélectionnez un projet.";
            return RedirectToPage();
        }
        if (!AccessService.CanRead(await _access.GetRoleAsync(ProjectId.Value, _current.UserId)))
        {
            TempData["Err"] = "Vous n'avez pas accès à ce projet.";
            return RedirectToPage();
        }
        return null;
    }
}
