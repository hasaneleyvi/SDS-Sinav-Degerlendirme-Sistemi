using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Bölüm kapsamı (sunucu tarafı). Rol cookie'den gelir ama bölüm bilgisi her istekte veritabanından okunur:
/// başkan değiştirilince eski başkan, tekrar giriş yapmasa bile, bölümün yetkilerini hemen kaybeder.
/// </summary>
public static class DepartmentScope
{
    /// <summary>Kullanıcının başkanı olduğu bölüm. Rol Bölüm Başkanı değilse veya hiçbir bölümün başkanı değilse null.</summary>
    public static async Task<int?> HeadedDepartmentAsync(AppDbContext db, int userId, UserRole role)
    {
        if (role != UserRole.BolumBaskani)
            return null;
        return await db.Departments.AsNoTracking()
            .Where(d => d.HeadUserId == userId)
            .Select(d => (int?)d.Id)
            .FirstOrDefaultAsync();
    }

    /// <summary>Kullanıcının kayıtlı olduğu bölüm (Admin için null).</summary>
    public static Task<int?> UserDepartmentAsync(AppDbContext db, int userId) =>
        db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.DepartmentId).FirstOrDefaultAsync();
}
