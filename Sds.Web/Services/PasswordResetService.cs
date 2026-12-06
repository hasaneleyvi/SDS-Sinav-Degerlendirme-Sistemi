using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// "Şifremi Unuttum" talepleri. Talebi herkes açabilir; listeleme, onay ve red Dekanlık (tüm talepler) ile
/// bölüm başkanının (sadece kendi bölümünün kullanıcıları) işidir. Yetki her işlemde sunucuda kontrol edilir.
/// Onayda oluşan geçici şifre ekranda bir kez gösterilir; Görev 31 (Not 8): yönetici isterse kullanıcının e-posta adresine de gönderilir
/// (TemporaryPasswordMailer; Development'ta .eml). Şifrenin düz hali veritabanına ve işlem kaydına yazılmaz.
/// </summary>
public class PasswordResetService(AppDbContext db, IAuditService? audit = null) : IPasswordResetService
{
    // İşlem kaydı (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    private readonly PasswordHasher<User> _hasher = new();

    public static bool CanManage(UserRole role) => role is UserRole.Admin or UserRole.BolumBaskani or UserRole.Rektorluk;

    /// <summary>
    /// İşlemi yapanın görebileceği talepler. Görev 37 (Madde 2) zinciri: Rektörlük → Dekanlık hesaplarının talepleri; Dekanlık →
    /// SADECE kendi fakültesinin bölüm başkanlarının talepleri (tek fakülte uyumluluğunda tüm bölüm başkanları); bölüm başkanı →
    /// SADECE kendi bölümündeki öğretim elemanlarının (yardımcılar dahil; rol Öğretim Elemanı) talepleri. Öğretim elemanı talebi
    /// Dekanlık'ta görünmez, onaylanamaz. Yetki yoksa null.
    /// </summary>
    private async Task<IQueryable<PasswordResetRequest>?> ScopedRequestsAsync(int actorUserId, UserRole role)
    {
        if (!CanManage(role))
            return null;
        if (role == UserRole.Rektorluk)
            return db.PasswordResetRequests.Where(r => r.User.Role == UserRole.Admin);
        if (role == UserRole.Admin)
        {
            var faculty = await FacultyScope.DeanAsync(db, actorUserId, role);
            if (!faculty.Allowed)
                return null;
            var heads = db.PasswordResetRequests.Where(r => r.User.Role == UserRole.BolumBaskani);
            return faculty.Unrestricted
                ? heads
                : heads.Where(r => r.User.Department != null && r.User.Department.FacultyId == faculty.FacultyId);
        }

        var departmentId = await DepartmentScope.HeadedDepartmentAsync(db, actorUserId, role);
        if (departmentId is null)
            return null;
        return db.PasswordResetRequests.Where(r => r.User.DepartmentId == departmentId && r.User.Role == UserRole.OgretimUyesi);
    }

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

    public async Task<int> CountPendingAsync(int actorUserId, UserRole role)
    {
        var requests = await ScopedRequestsAsync(actorUserId, role);
        if (requests is null)
            return 0;
        return await requests.CountAsync(r => r.Status == PasswordResetStatus.Bekliyor);
    }

    public async Task<List<PasswordResetRow>?> GetRequestsAsync(PasswordResetStatus status, int actorUserId, UserRole role)
    {
        var requests = await ScopedRequestsAsync(actorUserId, role);
        if (requests is null)
            return null;

        // En yeni önce: bekleyenlerde talep tarihine, diğerlerinde işlem tarihine göre
        return await requests.AsNoTracking()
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
        var (request, error) = await FindPendingAsync(requestId, actorUserId, role);
        if (request is null)
            return new PasswordResetActionResult { Status = error };

        if (request.UserId == actorUserId)
            return new PasswordResetActionResult { Status = PasswordResetActionStatus.OwnRequest };

        // Tahmin edilemeyen rastgele geçici şifre (yönerge: e-posta + sicil gibi kurallı şifre yasak)
        var temporaryPassword = TemporaryPasswordGenerator.Generate();
        request.User.PasswordHash = _hasher.HashPassword(request.User, temporaryPassword);
        request.User.MustChangePassword = true;
        MarkProcessed(request, PasswordResetStatus.Onaylandi, actorUserId);
        await db.SaveChangesAsync();
        // Geçici şifre kayda YAZILMAZ
        await _audit.LogAsync(AuditAction.PasswordRequestApproved, actorUserId,
            $"Şifre talebi onaylandı (rastgele geçici şifre verildi): {request.User.FullName} ({request.User.Email}).",
            AuditTargets.PasswordRequest, request.Id, request.User.DepartmentId);

        return new PasswordResetActionResult { Status = PasswordResetActionStatus.Ok, TemporaryPassword = temporaryPassword };
    }

    public async Task<PasswordResetActionResult> RejectAsync(int requestId, int actorUserId, UserRole role)
    {
        var (request, error) = await FindPendingAsync(requestId, actorUserId, role);
        if (request is null)
            return new PasswordResetActionResult { Status = error };

        MarkProcessed(request, PasswordResetStatus.Reddedildi, actorUserId);
        await db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.PasswordRequestRejected, actorUserId,
            $"Şifre talebi reddedildi: {request.User.FullName} ({request.User.Email}).",
            AuditTargets.PasswordRequest, request.Id, request.User.DepartmentId);
        return new PasswordResetActionResult { Status = PasswordResetActionStatus.Ok };
    }

    private async Task<(PasswordResetRequest? Request, PasswordResetActionStatus Error)> FindPendingAsync(int requestId, int actorUserId, UserRole role)
    {
        var scoped = await ScopedRequestsAsync(actorUserId, role);
        if (scoped is null)
            return (null, PasswordResetActionStatus.Forbidden);

        var request = await db.PasswordResetRequests.Include(r => r.User).FirstOrDefaultAsync(r => r.Id == requestId);
        if (request is null)
            return (null, PasswordResetActionStatus.NotFound);
        // Başka bölümün (veya Dekanlığın) talebi: başkan erişemez
        if (!await scoped.AnyAsync(r => r.Id == requestId))
            return (null, PasswordResetActionStatus.Forbidden);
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
