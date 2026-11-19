using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public static class UserRoleExtensions
{
    public static string ToDisplayName(this UserRole role) => role switch
    {
        UserRole.Admin => "Yönetici",
        UserRole.BolumBaskani => "Bölüm Başkanı",
        UserRole.OgretimUyesi => "Öğretim Üyesi",
        _ => role.ToString()
    };

    /// <summary>
    /// Girişten / rol değiştirmeden sonra açılacak ana sayfa (görünüme göre). Görev 35: Bölüm Başkanı görünümü
    /// bölüm yönetimi sayfalarıyla (/yonetim) açılır; Öğretim Elemanı görünümü Derslerim ile.
    /// </summary>
    public static string GetHomeUrl(this UserRole view) =>
        view is UserRole.Admin or UserRole.BolumBaskani ? "/yonetim" : "/derslerim";
}
