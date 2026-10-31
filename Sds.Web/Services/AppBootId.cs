using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Sds.Web.Services;

// Uygulamanın her başlatılışında üretilen kimlik (singleton).
// Giriş cookie'sine yazılır; uygulama yeniden başlayınca eski cookie'ler geçersiz olur.
public sealed class AppBootId
{
    public string Value { get; } = Guid.NewGuid().ToString("N");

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
