using IPMaster.Web.Database;
using Microsoft.EntityFrameworkCore;

namespace IPMaster.Web.Services;

public class ActivityService
{
    private readonly AppDbContext _db;
    public ActivityService(AppDbContext db) => _db = db;

    public async Task LogAsync(string message)
    {
        _db.Activities.Add(new ActivityLog { Message = message, CreatedAt = DateTime.Now });
        await _db.SaveChangesAsync();
    }

    public Task<List<ActivityLog>> LatestAsync(int count = 10) =>
        _db.Activities.AsNoTracking().OrderByDescending(a => a.Id).Take(count).ToListAsync();
}
