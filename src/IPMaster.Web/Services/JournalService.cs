using System.Text;
using IPMaster.Web.Database;
using Microsoft.EntityFrameworkCore;

namespace IPMaster.Web.Services;

public record JournalFilter(
    string? Category = null,
    string? Status = null,
    string? Text = null,
    DateTime? From = null,
    DateTime? To = null,
    int? UserId = null);

/// <summary>Journal de travaux : mémoire des interventions et des changements du réseau.</summary>
public class JournalService
{
    private readonly AppDbContext _db;
    private readonly CurrentUserService _current;

    public JournalService(AppDbContext db, CurrentUserService current)
    {
        _db = db;
        _current = current;
    }

    public async Task LogAsync(
        int projectId,
        string category,
        string title,
        string? description = null,
        string source = "AUTO",
        string? entityType = null,
        int? entityId = null,
        string status = "RESOLU",
        string? sessionLabel = null,
        string? beforeState = null,
        string? afterState = null,
        int? userId = null)
    {
        _db.WorkJournal.Add(new WorkJournalEntry
        {
            ProjectId = projectId,
            UserId = userId ?? _current.UserId,
            Category = category,
            Source = source,
            EntityType = entityType,
            EntityId = entityId,
            Title = title.Length > 200 ? title[..200] : title,
            Description = description,
            BeforeState = beforeState,
            AfterState = afterState,
            Status = status,
            SessionLabel = sessionLabel,
            CreatedAt = DateTime.Now
        });
        await _db.SaveChangesAsync();
    }

    public async Task<List<WorkJournalEntry>> QueryAsync(int projectId, JournalFilter filter)
    {
        var q = _db.WorkJournal.AsNoTracking()
            .Include(w => w.User)
            .Where(w => w.ProjectId == projectId);

        if (!string.IsNullOrWhiteSpace(filter.Category))
            q = q.Where(w => w.Category == filter.Category);
        if (!string.IsNullOrWhiteSpace(filter.Status))
            q = q.Where(w => w.Status == filter.Status);
        if (filter.UserId.HasValue)
            q = q.Where(w => w.UserId == filter.UserId.Value);
        if (filter.From.HasValue)
            q = q.Where(w => w.CreatedAt >= filter.From.Value.Date);
        if (filter.To.HasValue)
            q = q.Where(w => w.CreatedAt < filter.To.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(filter.Text))
        {
            var t = filter.Text.Trim();
            q = q.Where(w => EF.Functions.Like(w.Title, $"%{t}%")
                          || (w.Description != null && EF.Functions.Like(w.Description, $"%{t}%"))
                          || (w.SessionLabel != null && EF.Functions.Like(w.SessionLabel, $"%{t}%")));
        }

        return await q.OrderByDescending(w => w.CreatedAt).Take(2000).ToListAsync();
    }

    public async Task<OpResult> AddManualAsync(
        int projectId, int userId, string? category, string? title, string? description,
        string? status, string? sessionLabel)
    {
        if (!JournalCategories.Manual.Contains(category ?? ""))
            return OpResult.Fail("Catégorie manuelle invalide.");
        var titleError = Core.Validators.ValidateName(title, "Le titre", 200);
        if (titleError != null) return OpResult.Fail(titleError);
        if (description?.Length > 4000)
            return OpResult.Fail("La description ne doit pas dépasser 4000 caractères.");

        status = status is "OUVERT" or "EN_COURS" or "RESOLU" ? status : "OUVERT";

        await LogAsync(projectId, category!, title!.Trim(),
            string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            source: "MANUAL", entityType: "PROJECT", entityId: projectId,
            status: status, sessionLabel: string.IsNullOrWhiteSpace(sessionLabel) ? null : sessionLabel.Trim(),
            userId: userId);
        return OpResult.Success();
    }

    public async Task<byte[]> ExportCsvAsync(int projectId, JournalFilter filter)
    {
        var entries = await QueryAsync(projectId, filter);
        var sb = new StringBuilder();
        sb.AppendLine("Date;Categorie;Source;Statut;Auteur;Titre;Description;Entite;Session");
        foreach (var e in entries)
        {
            sb.Append(Csv(e.CreatedAt.ToString("dd/MM/yyyy HH:mm"))).Append(';');
            sb.Append(Csv(JournalCategories.Label(e.Category))).Append(';');
            sb.Append(Csv(e.Source)).Append(';');
            sb.Append(Csv(e.Status)).Append(';');
            sb.Append(Csv(e.User?.DisplayName ?? "Système")).Append(';');
            sb.Append(Csv(e.Title)).Append(';');
            sb.Append(Csv(e.Description ?? "")).Append(';');
            sb.Append(Csv($"{e.EntityType ?? ""} {e.EntityId?.ToString() ?? ""}".Trim())).Append(';');
            sb.AppendLine(Csv(e.SessionLabel ?? ""));
        }
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    private static string Csv(string value)
    {
        var v = value ?? "";
        // Neutralise les formules dans les exports CSV.
        if (v.Length > 0 && (v[0] == '=' || v[0] == '+' || v[0] == '-' || v[0] == '@')) v = "'" + v;
        v = v.Replace("\"", "\"\"");
        return v.Contains(';') || v.Contains('"') || v.Contains('\n') || v.Contains('\r') ? $"\"{v}\"" : v;
    }
}
