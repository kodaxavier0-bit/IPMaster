using IPMaster.Web.Database;

namespace IPMaster.Web.Services;

/// <summary>Écriture du journal de sécurité (AUDIT_LOG).</summary>
public class AuditService
{
    private readonly AppDbContext _db;
    private readonly CurrentUserService _current;

    public AuditService(AppDbContext db, CurrentUserService current)
    {
        _db = db;
        _current = current;
    }

    public async Task LogAsync(string action, int? projectId = null, string? details = null, int? userId = null, string? ip = null)
    {
        _db.AuditLogs.Add(new AuditLogEntry
        {
            UserId = userId ?? _current.UserId,
            ProjectId = projectId,
            Action = action,
            Details = details,
            IpAddress = ip ?? _current.RemoteIp,
            CreatedAt = DateTime.Now
        });
        await _db.SaveChangesAsync();
    }
}
