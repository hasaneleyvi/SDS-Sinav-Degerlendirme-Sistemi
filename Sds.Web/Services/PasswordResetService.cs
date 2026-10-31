using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// "Şifremi Unuttum" talepleri. Talebi herkes açabilir; listeleme, onay ve red
/// sadece bölüm başkanınındır ve yetki her işlemde kontrol edilir.
/// Sistem e-posta göndermez: onayda oluşan geçici şifreyi başkan hocaya iletir.
/// </summary>
public class PasswordResetService(AppDbContext db) : IPasswordResetService
{
    private readonly PasswordHasher<User> _hasher = new();

    public static bool CanManage(UserRole role) => role == UserRole.BolumBaskani;

    // Hocanın önerdiği kural: e-postada "@" öncesi + sicil no + "*" (örn. saydogan12345*)
    public static string BuildTemporaryPassword(User user) =>
        user.Email.Split('@')[0] + user.EmployeeNumber + "*";

    public async Task CreateRequestAsync(string email)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);
        if (user is null || !user.IsActive)
            return;

        var hasPending = await db.PasswordResetRequests
            .AnyAsync(r => r.UserId == user.Id && r.Status == PasswordResetStatus.Bekliyor);
        if (hasPending)
            return;

        db.PasswordResetRequests.Add(new PasswordResetRequest { UserId = user.Id });
        await db.SaveChangesAsync();
    }

    public async Task<int> CountPendingAsync(UserRole role)
    {
        if (!CanManage(role))
            return 0;
        return await db.PasswordResetRequests.CountAsync(r => r.Status == PasswordResetStatus.Bekliyor);
    }

    public async Task<List<PasswordResetRow>?> GetRequestsAsync(PasswordResetStatus status, int actorUserId, UserRole role)
    {
        if (!CanManage(role))
            return null;

        // En yeni önce: bekleyenlerde talep tarihine, diğerlerinde işlem tarihine göre
        return await db.PasswordResetRequests.AsNoTracking()
            .Where(r => r.Status == status)
            .OrderByDescending(r => r.ProcessedAt ?? r.RequestedAt)
            .Select(r => new PasswordResetRow(
                r.Id, r.User.FullName, r.User.Email, r.RequestedAt,
                r.ProcessedAt, r.ProcessedBy != null ? r.ProcessedBy.FullName : null,
                r.UserId == actorUserId))
            .ToListAsync();
    }

    public async Task<PasswordResetActionResult> ApproveAsync(int requestId, int actorUserId, UserRole role)
    {
        var (request, error) = await FindPendingAsync(requestId, role);
        if (request is null)
            return new PasswordResetActionResult { Status = error };

        if (request.UserId == actorUserId)
            return new PasswordResetActionResult { Status = PasswordResetActionStatus.OwnRequest };

        var temporaryPassword = BuildTemporaryPassword(request.User);
        request.User.PasswordHash = _hasher.HashPassword(request.User, temporaryPassword);
        request.User.MustChangePassword = true;
        MarkProcessed(request, PasswordResetStatus.Onaylandi, actorUserId);
        await db.SaveChangesAsync();

        return new PasswordResetActionResult { Status = PasswordResetActionStatus.Ok, TemporaryPassword = temporaryPassword };
    }

    public async Task<PasswordResetActionResult> RejectAsync(int requestId, int actorUserId, UserRole role)
    {
        var (request, error) = await FindPendingAsync(requestId, role);
        if (request is null)
            return new PasswordResetActionResult { Status = error };

        MarkProcessed(request, PasswordResetStatus.Reddedildi, actorUserId);
        await db.SaveChangesAsync();
        return new PasswordResetActionResult { Status = PasswordResetActionStatus.Ok };
    }

    private async Task<(PasswordResetRequest? Request, PasswordResetActionStatus Error)> FindPendingAsync(int requestId, UserRole role)
    {
        if (!CanManage(role))
            return (null, PasswordResetActionStatus.Forbidden);

        var request = await db.PasswordResetRequests.Include(r => r.User).FirstOrDefaultAsync(r => r.Id == requestId);
        if (request is null)
            return (null, PasswordResetActionStatus.NotFound);
        if (request.Status != PasswordResetStatus.Bekliyor)
            return (null, PasswordResetActionStatus.AlreadyProcessed);
        return (request, PasswordResetActionStatus.Ok);
    }

    private static void MarkProcessed(PasswordResetRequest request, PasswordResetStatus status, int actorUserId)
    {
        request.Status = status;
        request.ProcessedAt = DateTime.UtcNow;
        request.ProcessedByUserId = actorUserId;
    }
}
