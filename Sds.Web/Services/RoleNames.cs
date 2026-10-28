using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

// [Authorize(Roles = ...)] ve AuthorizeView için rol adları (UserRole enum'u ile aynı)
public static class RoleNames
{
    public const string Admin = nameof(UserRole.Admin);
    public const string BolumBaskani = nameof(UserRole.BolumBaskani);
    public const string OgretimUyesi = nameof(UserRole.OgretimUyesi);

    // Ders veren roller
    public const string Instructors = BolumBaskani + "," + OgretimUyesi;

    // Yönetim paneline girebilen roller (bölüm başkanı = Admin + Öğretim Üyesi)
    public const string Managers = Admin + "," + BolumBaskani;
}
