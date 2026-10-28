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

    // Girişten sonra açılacak ana sayfa
    public static string GetHomeUrl(this UserRole role) =>
        role == UserRole.Admin ? "/yonetim" : "/derslerim";
}
