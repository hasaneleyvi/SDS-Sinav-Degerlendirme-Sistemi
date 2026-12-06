using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public static class UserRoleExtensions
{
    public static string ToDisplayName(this UserRole role) => role switch
    {
        UserRole.Admin => "Dekanlık",
        UserRole.BolumBaskani => "Bölüm Başkanı",
        UserRole.OgretimUyesi => "Öğretim Elemanı", // Görev 37 (Madde 21): görünen ad; enum adı aynı
        UserRole.Rektorluk => "Üniversite Yönetimi (Rektörlük)",
        _ => role.ToString()
    };

    /// <summary>
    /// Girişten / rol değiştirmeden sonra açılacak ana sayfa (görünüme göre). Görev 35: Bölüm Başkanı görünümü
    /// bölüm yönetimi sayfalarıyla (/yonetim) açılır; Öğretim Elemanı görünümü Derslerim ile.
    /// </summary>
    public static string GetHomeUrl(this UserRole view) => view switch
    {
        // Görev 36: Rektörlük kendi paneline gider
        UserRole.Rektorluk => "/rektorluk",
        UserRole.Admin or UserRole.BolumBaskani => "/yonetim",
        _ => "/derslerim"
    };
}
