using System.Security.Claims;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Görev 35: üst çubuktaki "Rol: … ▾" menüsünden görünüm değiştirme. İstenen görünüm kullanıcının rollerinden biri
/// değilse reddedilir. Yeni cookie için aynı claim'ler + yeni görünüm döner (yetki rolü aynı). İşlem kaydına yazılır.
/// Cookie'yi /rol-degistir endpoint'i yazar (interaktif bileşen cookie yazamaz; Çıkış ile aynı yöntem).
/// </summary>
public class RoleSwitchService(AppDbContext db, IAuditService audit)
{
    public async Task<ClaimsPrincipal?> SwitchAsync(ClaimsPrincipal user, string? requested)
    {
        if (user.Identity?.IsAuthenticated != true || user.MustChangePassword()
            || !Enum.TryParse<UserRole>(requested, ignoreCase: false, out var view) || !Enum.IsDefined(view))
            return null;
        var previous = user.GetActiveRole();
        var principal = user.WithActiveRole(view);
        if (principal is null)
            return null;

        if (previous != view)
        {
            var userId = user.GetUserId();
            await audit.LogAsync(AuditAction.RoleViewSwitched, userId,
                $"Rol değiştirildi: {RoleViews.DisplayName(previous)} → {RoleViews.DisplayName(view)} (yetki değişmez).",
                AuditTargets.User, userId, await DepartmentScope.UserDepartmentAsync(db, userId));
        }
        return principal;
    }
}
