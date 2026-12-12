using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public record ErrorLogRow(int Id, DateTime CreatedAt, int? UserId, string? UserName, string? Path, string Message, string? Detail, string Level);

public class ErrorLogPage
{
    public List<ErrorLogRow> Rows { get; init; } = [];
    public int TotalCount { get; init; }
}

/// <summary>
/// Hata kaydı (Yönerge Bölüm 2: Dekanlık hata kayıtlarını izler). Kullanıcıya sadece genel bir Türkçe mesaj
/// gösterilir; ayrıntı buraya yazılır. Her yazma KENDİ veritabanı bağlantısıyla yapılır (hatayı oluşturan
/// bağlantı bozuk olabilir) ve hata kaydı yazılırken hata olursa uygulama çökmez.
/// </summary>
public interface IErrorLogService
{
    /// <summary>Hatayı kaydeder; asla exception fırlatmaz.</summary>
    Task LogAsync(Exception exception, string? path, int? userId, string level = "Error");

    /// <summary>
    /// Kayıtlar (yeni en üstte). Dekanlık: sadece kendi fakültesinin kullanıcılarının hataları; Rektörlük: tümü (facultyId ile
    /// süzülebilir; Görev 36). Diğer rollere null.
    /// </summary>
    Task<ErrorLogPage?> SearchAsync(int page, int pageSize, UserRole role, int? actorUserId = null, int? facultyId = null);
}

public class ErrorLogService(DbContextOptions<AppDbContext> options, ILogger<ErrorLogService>? logger = null) : IErrorLogService
{
    public const int MaxMessageLength = 2000;

    public async Task LogAsync(Exception exception, string? path, int? userId, string level = "Error")
    {
        try
        {
            await using var db = new AppDbContext(options);
            db.ErrorLogs.Add(new ErrorLog
            {
                CreatedAt = DateTime.UtcNow,
                UserId = userId,
                Path = path is { Length: > 500 } ? path[..500] : path,
                Message = exception.Message.Length > MaxMessageLength ? exception.Message[..MaxMessageLength] : exception.Message,
                // ToString(): hata türü + mesaj + iç hatalar + stack trace
                Detail = exception.ToString(),
                Level = level
            });
            await db.SaveChangesAsync();
        }
        catch (Exception writeError)
        {
            // Hata kaydı da yazılamadıysa (ör. veritabanı kilitli) sadece uygulama loguna yazılır
            try
            {
                logger?.LogError(writeError, "Hata kaydı yazılamadı. Asıl hata: {Message}", exception.Message);
            }
            catch
            {
                // Loglama da başarısızsa yapılacak bir şey yok; uygulama çökmesin
            }
        }
    }

    // Görev 37 (Madde 6): Hata Kayıtları Rektörlük'ten kaldırıldı; sadece Dekanlık (kendi fakültesinin kullanıcılarının hataları).
    public static bool CanView(UserRole role) => role == UserRole.Admin;

    public async Task<ErrorLogPage?> SearchAsync(int page, int pageSize, UserRole role, int? actorUserId = null, int? facultyId = null)
    {
        if (!CanView(role))
            return null;

        await using var db = new AppDbContext(options);
        var scope = await FacultyScope.ViewerAsync(db, actorUserId, role);
        if (!scope.Allowed)
            return null;
        // Hata kaydında fakülte sütunu yok: hatanın kullanıcısının (bugünkü) fakültesine göre süzülür — bölümünün fakültesi veya
        // Dekanlığı olduğu fakülte. Kullanıcısı olmayan hatalar sadece süzülmemiş (Rektörlük) listede görünür.
        var filterFaculty = scope.Unrestricted ? facultyId : scope.FacultyId;
        var errors = db.ErrorLogs.AsNoTracking();
        if (!scope.Unrestricted || facultyId is not null)
        {
            var scopedUserIds = db.Users.Where(u => (u.Department != null && u.Department.FacultyId == filterFaculty)
                || db.Faculties.Any(f => f.Id == filterFaculty && f.DeanUserId == u.Id) || u.DeputyFacultyId == filterFaculty).Select(u => u.Id);
            errors = errors.Where(e => e.UserId != null && scopedUserIds.Contains(e.UserId.Value));
        }
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await errors.CountAsync();
        var logs = await errors
            .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
            .Skip(Math.Max(page, 0) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        var userIds = logs.Where(l => l.UserId != null).Select(l => l.UserId!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName);

        return new ErrorLogPage
        {
            TotalCount = total,
            Rows = logs.Select(l => new ErrorLogRow(l.Id, l.CreatedAt, l.UserId,
                l.UserId is int id ? names.GetValueOrDefault(id) : null, l.Path, l.Message, l.Detail, l.Level)).ToList()
        };
    }
}

/// <summary>
/// HTTP isteğinde (sayfa, Excel indirme, giriş) yakalanmayan hata: ErrorLog'a yazılır, sonra kullanıcıya
/// genel Türkçe hata sayfası (/Error) gösterilir. false döner: yanıtı UseExceptionHandler("/Error") üretir.
/// </summary>
public sealed class ErrorLogExceptionHandler(IErrorLogService errors) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        int? userId = null;
        if (httpContext.User.Identity?.IsAuthenticated == true &&
            int.TryParse(httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id))
            userId = id;
        await errors.LogAsync(exception, httpContext.Request.Path, userId);
        return false;
    }
}
