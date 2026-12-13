using System.Globalization;

namespace Sds.Web.Services;

/// <summary>
/// Görev 47-A: canlı sürüm (Linux konteyneri, Render.com) için barındırma ayarları — tek yer.
/// Windows'ta sistem kültürü zaten tr-TR olduğu için sayılar "62,74" biçimindeydi; Linux konteynerinde sistem kültürü
/// Türkçe değildir, bu yüzden uygulama kültürü açıkça tr-TR yapılır (yerelde davranış değişmez).
/// </summary>
public static class HostingSettings
{
    public const string CultureName = "tr-TR";

    /// <summary>Render (ve benzeri barındırıcılar) dinlenecek portu PORT ortam değişkeniyle verir.
    /// Geçerli bir port ise "http://0.0.0.0:{port}" döner; yoksa / geçersizse null (ASP.NET varsayılanı kalır).</summary>
    public static string? UrlFromPort(string? port) =>
        int.TryParse(port?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value is > 0 and <= 65535
            ? $"http://0.0.0.0:{value}"
            : null;

    /// <summary>Uygulamanın varsayılan kültürünü tr-TR yapar (tüm iş parçacıkları; Blazor devreleri dahil).
    /// ICU yoksa (globalization-invariant mod) tr-TR oluşturulamaz ve uygulama açılışta açık bir hatayla durur.</summary>
    public static CultureInfo ApplyTurkishCulture()
    {
        var culture = CultureInfo.GetCultureInfo(CultureName);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        return culture;
    }
}
