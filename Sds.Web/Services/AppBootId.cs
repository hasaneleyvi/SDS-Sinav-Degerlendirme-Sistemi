using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Sds.Web.Services;

// Uygulamanın her başlatılışında üretilen kimlik (singleton).
// Giriş cookie'sine yazılır; uygulama yeniden başlayınca eski cookie'ler geçersiz olur.
public sealed class AppBootId
{
    public string Value { get; private set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// Görev 30-B: yedekten geri yüklemeden sonra TÜM oturumları sonlandırır (yeni kimlik → eski cookie'ler bir sonraki istekte
    /// reddedilir). Böylece eski veritabanı durumunu tutan açık ekranlar/bağlantılar kullanılmaya devam etmez.
    /// </summary>
    public void Rotate() => Value = Guid.NewGuid().ToString("N");

    public bool IsCurrent(ClaimsPrincipal? user) =>
        user?.FindFirstValue(UserClaims.BootIdType) == Value;

    /// <summary>
    /// Görev 48-C: oturum bu yüzden sona erdiyse giriş sayfası nedenini yazar (bir kez). Çerezde sadece "1" vardır (kişisel veri yok).
    /// </summary>
    public const string SessionEndedCookie = "Sds.OturumSonu";

    // CookieAuthenticationEvents.OnValidatePrincipal: başka bir başlatılışa ait cookie reddedilir,
    // kullanıcı LoginPath'e (/giris) yönlenir
    public static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context)
    {
        var bootId = context.HttpContext.RequestServices.GetRequiredService<AppBootId>();
        if (bootId.IsCurrent(context.Principal))
            return;

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        context.HttpContext.Response.Cookies.Append(SessionEndedCookie, "1", new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            Path = "/",
            SameSite = SameSiteMode.Lax,
            Secure = context.HttpContext.Request.IsHttps
        });
    }

    /// <summary>Giriş sayfası: oturum sunucu yeniden başladığı için mi bitti? (Okununca çerez silinir.)</summary>
    public static bool ConsumeSessionEnded(HttpContext context)
    {
        if (!context.Request.Cookies.ContainsKey(SessionEndedCookie))
            return false;
        context.Response.Cookies.Delete(SessionEndedCookie, new CookieOptions { Path = "/" });
        return true;
    }
}
