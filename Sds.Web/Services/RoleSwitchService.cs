using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Görev 35: görünüm (rol) değiştirme. Görev 31 (Not 18): üst çubuktaki iki parçalı anahtar [Yönetim | Derslerim]
/// (Bölüm Başkanı ve — Not 15 — kendi bölümü tanımlı Dekanlık hesabı). İstenen görünüm kullanıcının görünümlerinden biri
/// değilse reddedilir. Yeni cookie için aynı claim'ler + yeni görünüm döner (yetki rolü aynı). İşlem kaydına yazılır.
/// Cookie'yi /rol-degistir endpoint'i yazar (interaktif bileşen cookie yazamaz; Çıkış ile aynı yöntem).
/// </summary>
public class RoleSwitchService(AppDbContext db, IAuditService audit)
{
    /// <summary>
    /// Kullanıcının o an geçebileceği görünümler (veritabanından): Bölüm Başkanı → Yönetim + Derslerim; Dekanlık → Yönetim +
    /// (hesabın kendi bölümü tanımlıysa) Derslerim; diğerleri tek görünüm. Yetkiyi DEĞİŞTİRMEZ.
    /// </summary>
    public async Task<IReadOnlyList<UserRole>> ViewsAsync(int userId, UserRole role)
    {
        var views = RoleViews.Available(role);
        if (role == UserRole.Admin && !await CanTeachAsync(userId))
            return [UserRole.Admin];
        return views;
    }

    /// <summary>Dekanlık hesabı ders verebilir mi (Not 15: isteğe bağlı "kendi bölümü" alanı dolu).</summary>
    private Task<bool> CanTeachAsync(int userId) =>
        db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.DepartmentId != null);

    public async Task<ClaimsPrincipal?> SwitchAsync(ClaimsPrincipal user, string? requested)
    {
        if (user.Identity?.IsAuthenticated != true || user.MustChangePassword()
            || !Enum.TryParse<UserRole>(requested, ignoreCase: false, out var view) || !Enum.IsDefined(view))
            return null;
        var userId = user.GetUserId();
        var previous = user.GetActiveRole();
        // Ders görünümüne geçiş veritabanına göre (bölümü olmayan Dekanlık hesabı geçemez); yönetim görünümüne dönüş her zaman serbest
        if (view != user.GetRole() && !(await ViewsAsync(userId, user.GetRole())).Contains(view))
            return null;
        var principal = user.WithActiveRole(view);
        if (principal is null)
            return null;

        if (previous != view)
        {
            await audit.LogAsync(AuditAction.RoleViewSwitched, userId,
                $"Rol değiştirildi: {RoleViews.DisplayName(previous)} → {RoleViews.DisplayName(view)} (yetki değişmez).",
                AuditTargets.User, userId, await DepartmentScope.UserDepartmentAsync(db, userId));
        }
        return principal;
    }
}
