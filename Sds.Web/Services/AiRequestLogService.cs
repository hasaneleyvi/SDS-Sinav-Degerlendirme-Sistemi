using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public record AiRequestLogRow(
    int Id, DateTime CreatedAt, string UserName, string? ExamLabel, string? DepartmentName, string Purpose, string Provider,
    string ModelName, string ModelVersion, bool Anonymized, int MaskedCount, string? MaskedSummary, int InputLength,
    int ItemCount, long DurationMs, AiRequestStatus Status, string? ErrorMessage);

public class AiRequestLogPage
{
    public List<AiRequestLogRow> Rows { get; init; } = [];
    public int TotalCount { get; init; }
}

/// <summary>
/// Yapay zekâ istek kaydı — yazma ve Dekanlık için listeleme (Yönerge §4: model ve sürüm kaydedilir). Kayıtlar sadece eklenir.
/// Gönderilen metnin kendisi yazılmaz; sadece uzunluğu ve kaç öğenin maskelendiği.
/// </summary>
public class AiRequestLogService(AppDbContext db)
{
    public async Task<AiRequestLog> AddAsync(AiRequestLog entry)
    {
        if (string.IsNullOrEmpty(entry.UserName) && entry.UserId is int userId)
            entry.UserName = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync() ?? string.Empty;
        entry.ErrorMessage = entry.ErrorMessage is { Length: > 1000 } message ? message[..1000] : entry.ErrorMessage;
        db.AiRequestLogs.Add(entry);
        await db.SaveChangesAsync();
        return entry;
    }

    /// <summary>
    /// Kayıtlar (yeni en üstte). Sadece Dekanlık ve sadece kendi fakültesinin bölümlerindeki sınavlar (Görev 36); diğer rollere null.
    /// status null: hepsi.
    /// </summary>
    public async Task<AiRequestLogPage?> SearchAsync(int page, int pageSize, AiRequestStatus? status, UserRole role, int? actorUserId = null)
    {
        if (role != UserRole.Admin)
            return null;
        var scope = await FacultyScope.DeanAsync(db, actorUserId, role);
        if (!scope.Allowed)
            return null;

        pageSize = Math.Clamp(pageSize, 1, 200);
        var query = db.AiRequestLogs.AsNoTracking();
        if (!scope.Unrestricted)
            query = query.Where(l => l.DepartmentId != null && db.Departments.Any(d => d.Id == l.DepartmentId && d.FacultyId == scope.FacultyId));
        if (status is { } s)
            query = query.Where(l => l.Status == s);
        var total = await query.CountAsync();
        var logs = await query
            .OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id)
            .Skip(Math.Max(page, 0) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        var departmentIds = logs.Where(l => l.DepartmentId != null).Select(l => l.DepartmentId!.Value).Distinct().ToList();
        var departments = await db.Departments.AsNoTracking()
            .Where(d => departmentIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, d => d.Name);

        return new AiRequestLogPage
        {
            TotalCount = total,
            Rows = logs.Select(l => new AiRequestLogRow(l.Id, l.CreatedAt, l.UserName, l.ExamLabel,
                l.DepartmentId is int d ? departments.GetValueOrDefault(d) : null, l.Purpose, l.Provider, l.ModelName,
                l.ModelVersion, l.Anonymized, l.MaskedCount, l.MaskedSummary, l.InputLength, l.ItemCount, l.DurationMs,
                l.Status, l.ErrorMessage)).ToList()
        };
    }
}
