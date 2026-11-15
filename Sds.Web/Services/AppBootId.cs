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

    // CookieAuthenticationEvents.OnValidatePrincipal: başka bir başlatılışa ait cookie reddedilir,
    // kullanıcı LoginPath'e (/giris) yönlenir
    public static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context)
    {
        var bootId = context.HttpContext.RequestServices.GetRequiredService<AppBootId>();
        if (bootId.IsCurrent(context.Principal))
            return;

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
