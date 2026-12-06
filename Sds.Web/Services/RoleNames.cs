using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

// [Authorize(Roles = ...)] ve AuthorizeView için rol adları (UserRole enum'u ile aynı)
public static class RoleNames
{
    public const string Admin = nameof(UserRole.Admin);
    public const string BolumBaskani = nameof(UserRole.BolumBaskani);
    public const string OgretimUyesi = nameof(UserRole.OgretimUyesi);
    /// <summary>Görev 36: Üniversite Yönetimi (Rektörlük).</summary>
    public const string Rektorluk = nameof(UserRole.Rektorluk);

    // Görev 36: İşlem/Hata Kayıtları ve Fakülte Raporu (Dekanlık kendi fakültesi, Rektörlük tümü; kapsam serviste)
    public const string Viewers = Admin + "," + Rektorluk;

    // Ders veren roller. Görev 31 (Not 15): Dekanlık hesabı da ders verebilir; ders sayfalarında sadece eğitmeni olduğu dersleri
    // açar (CourseService.GetCourseForUserAsync, sunucuda).
    public const string Instructors = BolumBaskani + "," + OgretimUyesi + "," + Admin;

    // Yönetim paneline girebilen roller (bölüm başkanı = Admin + Öğretim Elemanı)
    public const string Managers = Admin + "," + BolumBaskani;
}
