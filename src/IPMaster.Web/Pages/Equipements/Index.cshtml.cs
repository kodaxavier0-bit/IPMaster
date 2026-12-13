using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace IPMaster.Web.Pages.Equipements;

public class IndexModel : PageModel
{
    private readonly ProjectService _projects;
    private readonly DeviceService _devices;
    private readonly AccessService _access;
    private readonly CompletenessService _completeness;
    private readonly CurrentUserService _current;
    private readonly AppDbContext _db;

    public IndexModel(ProjectService projects, DeviceService devices, AccessService access,
        CompletenessService completeness, CurrentUserService current, AppDbContext db)
    {
        _projects = projects;
        _devices = devices;
        _access = access;
        _completeness = completeness;
        _current = current;
        _db = db;
    }

    [BindProperty(SupportsGet = true)] public int? ProjectId { get; set; }
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public string? Type { get; set; }
    [BindProperty(SupportsGet = true)] public int? FilterSubnetId { get; set; }
    [BindProperty(SupportsGet = true)] public string? DataStatus { get; set; }
    [BindProperty(SupportsGet = true)] public string? Provenance { get; set; }
    [BindProperty(SupportsGet = true)] public bool IncludeArchived { get; set; }

    [BindProperty] public DeviceForm Input { get; set; } = new() { DeviceType = "Ordinateur", Status = "Affectée" };

    public List<ProjectOverview> Projects { get; private set; } = new();
    public List<Subnet> Subnets { get; private set; } = new();
    public List<Device> Devices { get; private set; } = new();
    public CompletenessReport? Completeness { get; private set; }
    public string? Role { get; private set; }
    public bool CanEditProject => AccessService.CanEdit(Role);
    public string? Error { get; private set; }

    public async Task OnGetAsync(int? editId)
    {
        await LoadAsync();
        if (editId is > 0 && ProjectId != null)
        {
            var d = await _devices.GetAsync(editId.Value);
            if (d != null && d.ProjectId == ProjectId)
            {
                Input = new DeviceForm
                {
                    Id = d.Id, Name = d.Name, IpAddress = d.IpAddress, MacAddress = d.MacAddress,
                    DeviceType = d.DeviceType, Department = d.Department, SubnetId = d.SubnetId,
                    Location = d.Location, Status = d.Status, Description = d.Description,
                    AssetTag = d.AssetTag, DataStatus = d.DataStatus, Provenance = d.Provenance,
                    AllowPartialData = d.DataStatus != DeviceDataStatuses.Complet
                };
            }
        }
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        var projectId = ProjectId ?? (Input.ProjectId > 0 ? Input.ProjectId : (int?)null);
        if (projectId == null)
        {
            TempData["Err"] = "Sélectionnez un projet.";
            return RedirectToPage();
        }
        if (!await CanEditAsync(projectId.Value))
        {
            TempData["Err"] = "Vous n'avez pas le droit de modifier les équipements de ce projet.";
            return RedirectToPage(new { projectId });
        }

        Input.ProjectId = projectId.Value;
        var res = await _devices.SaveAsync(projectId.Value, Input);
        if (!res.Ok)
        {
            Error = res.Error;
            await LoadAsync();
            return Page();
        }

        TempData["Msg"] = Input.Id > 0 ? "Équipement modifié." : "Équipement ajouté.";
        return RedirectToPage(new { projectId });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
        => await DeviceActionAsync(id, d => _devices.DeleteAsync(d), "Équipement supprimé.");

    public async Task<IActionResult> OnPostArchiveAsync(int id)
        => await DeviceActionAsync(id, d => _devices.ArchiveAsync(d), "Équipement archivé : son adresse IP est libérée.");

    public async Task<IActionResult> OnPostRestoreAsync(int id)
        => await DeviceActionAsync(id, d => _devices.RestoreAsync(d), "Équipement restauré.");

    public async Task<IActionResult> OnPostVerifyAsync(int id)
        => await DeviceActionAsync(id, d => _devices.VerifyAsync(d), "Équipement marqué comme vérifié.");

    private async Task<IActionResult> DeviceActionAsync(int id, Func<int, Task<OpResult>> action, string success)
    {
        var device = await _devices.GetAsync(id);
        if (device == null)
        {
            TempData["Err"] = "Équipement introuvable.";
            return RedirectToPage(new { projectId = ProjectId });
        }
        if (!await CanEditAsync(device.ProjectId))
        {
            TempData["Err"] = "Vous n'avez pas le droit de modifier ce projet.";
            return RedirectToPage(new { projectId = device.ProjectId });
        }

        var res = await action(id);
        if (res.Ok) TempData["Msg"] = success;
        else TempData["Err"] = res.Error;
        return RedirectToPage(new { projectId = device.ProjectId });
    }

    private async Task<bool> CanEditAsync(int projectId) =>
        AccessService.CanEdit(await _access.GetRoleAsync(projectId, _current.UserId));

    private async Task LoadAsync()
    {
        var userId = _current.UserId;
        if (userId == null) return;

        Projects = await _projects.ListAccessibleOverviewAsync(userId.Value);
        if (ProjectId == null || Projects.All(p => p.Id != ProjectId))
            ProjectId = Projects.FirstOrDefault()?.Id;

        if (ProjectId == null) return;

        Role = await _access.GetRoleAsync(ProjectId.Value, userId);
        if (!AccessService.CanRead(Role)) { ProjectId = null; Projects.Clear(); return; }

        Subnets = await _db.Subnets.AsNoTracking()
            .Where(s => s.ProjectId == ProjectId && !s.IsArchived)
            .OrderBy(s => s.NetworkAddress).ToListAsync();
        Devices = await _devices.SearchAsync(ProjectId.Value, Q, Type, FilterSubnetId,
            IncludeArchived, DataStatus, Provenance);

        var project = await _db.Projects.AsNoTracking()
            .Include(p => p.Subnets).Include(p => p.Devices)
            .AsSplitQuery().FirstOrDefaultAsync(p => p.Id == ProjectId);
        if (project != null) Completeness = _completeness.Compute(project);
    }
}
