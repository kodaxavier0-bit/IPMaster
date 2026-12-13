using IPMaster.Web.Database;
using IPMaster.Web.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IPMaster.Web.Pages;

public class IndexModel : PageModel
{
    private readonly ProjectService _projects;
    private readonly ActivityService _activity;
    private readonly CurrentUserService _current;

    public IndexModel(ProjectService projects, ActivityService activity, CurrentUserService current)
    {
        _projects = projects;
        _activity = activity;
        _current = current;
    }

    public DashboardStats Stats { get; private set; } = new(0, 0, 0, 0);
    public List<ActivityLog> Activities { get; private set; } = new();

    public async Task OnGetAsync()
    {
        Stats = _current.UserId is int userId
            ? await _projects.StatsForUserAsync(userId)
            : new DashboardStats(0, 0, 0, 0);
        Activities = await _activity.LatestAsync(10);
    }
}
