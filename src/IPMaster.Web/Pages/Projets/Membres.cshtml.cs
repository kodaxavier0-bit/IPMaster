using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages.Projets;

public class MembresModel : PageModel
{
    private readonly ProjectService _projects;
    private readonly AccessService _access;
    private readonly CurrentUserService _current;

    public MembresModel(ProjectService projects, AccessService access, CurrentUserService current)
    {
        _projects = projects;
        _access = access;
        _current = current;
    }

    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    [BindProperty] public string? NewRole { get; set; }
    [BindProperty] public int GrantUserId { get; set; }
    [BindProperty] public string? NewOwnerEmail { get; set; }
    [BindProperty] public string? CodeRole { get; set; }
    [BindProperty] public int ValidityDays { get; set; } = 7;
    [BindProperty] public int MaxUses { get; set; } = 1;
    [BindProperty] public string? BoundEmail { get; set; }

    public Project? Project { get; private set; }
    public List<ProjectAccessInfo> Members { get; private set; } = new();
    public List<User> ShareableUsers { get; private set; } = new();
    public List<AccessCode> Codes { get; private set; } = new();
    public bool Denied { get; private set; }
    public string? Error { get; private set; }
    public string? GeneratedCode { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await LoadAsync()) return Page();
        GeneratedCode = TempData["GeneratedCode"] as string;
        return Page();
    }

    public async Task<IActionResult> OnPostGrantAsync()
    {
        if (!await CheckManageAsync()) return RedirectToPage(new { id = Id });

        var res = await _access.GrantAsync(Id, GrantUserId, NewRole, _current.UserId ?? 0);
        SetResult(res, "Accès accordé.");
        return RedirectToPage(new { id = Id });
    }

    public async Task<IActionResult> OnPostRevokeAsync(int accessId)
    {
        if (!await CheckManageAsync()) return RedirectToPage(new { id = Id });

        var res = await _access.RevokeAsync(Id, accessId, _current.UserId ?? 0);
        SetResult(res, "Accès révoqué.");
        return RedirectToPage(new { id = Id });
    }

    public async Task<IActionResult> OnPostTransferAsync()
    {
        if (!await CheckManageAsync()) return RedirectToPage(new { id = Id });

        var res = await _access.TransferOwnershipAsync(Id, NewOwnerEmail, _current.UserId ?? 0);
        SetResult(res, "Propriété transférée. Vous conservez un accès éditeur.");
        return RedirectToPage(new { id = Id });
    }

    public async Task<IActionResult> OnPostGenerateCodeAsync()
    {
        if (!await CheckManageAsync()) return RedirectToPage(new { id = Id });

        var (result, plain, _) = await _access.GenerateCodeAsync(
            Id, CodeRole, ValidityDays, MaxUses, BoundEmail, _current.UserId ?? 0);
        if (!result.Ok)
        {
            TempData["Err"] = result.Error;
        }
        else
        {
            TempData["GeneratedCode"] = plain;
            TempData["Msg"] = "Code d'accès généré. Copiez-le maintenant : il ne sera plus affiché.";
        }
        return RedirectToPage(new { id = Id });
    }

    public async Task<IActionResult> OnPostRevokeCodeAsync(int codeId)
    {
        if (!await CheckManageAsync()) return RedirectToPage(new { id = Id });

        var res = await _access.RevokeCodeAsync(Id, codeId, _current.UserId ?? 0);
        SetResult(res, "Code révoqué.");
        return RedirectToPage(new { id = Id });
    }

    private void SetResult(OpResult res, string success)
    {
        if (res.Ok) TempData["Msg"] = success;
        else TempData["Err"] = res.Error;
    }

    private async Task<bool> CheckManageAsync()
    {
        if (!AccessService.CanManage(await _access.GetRoleAsync(Id, _current.UserId)))
        {
            TempData["Err"] = "Seul le propriétaire peut gérer le partage de ce projet.";
            return false;
        }
        return true;
    }

    private async Task<bool> LoadAsync()
    {
        var userId = _current.UserId;
        if (userId == null) { Denied = true; return false; }

        if (!AccessService.CanManage(await _access.GetRoleAsync(Id, userId)))
        {
            Denied = true;
            return false;
        }

        Project = await _projects.GetAsync(Id);
        if (Project == null) { Denied = true; return false; }

        Members = (await _access.ListMembersAsync(Id)).Where(m => m.Access.RevokedAt == null).ToList();
        ShareableUsers = (await _access.ListShareableUsersAsync(Id))
            .Where(u => u.Id != Project.OwnerId)
            .ToList();
        Codes = await _access.ListCodesAsync(Id);
        return true;
    }
}
