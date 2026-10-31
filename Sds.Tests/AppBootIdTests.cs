using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Uygulama yeniden başlatılınca eski oturum cookie'sinin reddedilmesi.</summary>
public sealed class AppBootIdTests
{
    private static readonly AuthenticatedUser User =
        new(1, "ekaratas@selcuk.edu.tr", "Elif Karataş", UserRole.OgretimUyesi, false);

    private static CookieValidatePrincipalContext CreateContext(AppBootId current, AppBootId cookieBootId)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(current);
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie();
        var httpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };

        var principal = UserClaims.CreatePrincipal(User, cookieBootId);
        var scheme = new AuthenticationScheme(CookieAuthenticationDefaults.AuthenticationScheme, null,
            typeof(CookieAuthenticationHandler));
        var ticket = new AuthenticationTicket(principal, CookieAuthenticationDefaults.AuthenticationScheme);
        return new CookieValidatePrincipalContext(httpContext, scheme, new CookieAuthenticationOptions(), ticket);
    }

    [Fact]
    public void CreatePrincipal_WritesBootIdClaim()
    {
        var bootId = new AppBootId();
        var principal = UserClaims.CreatePrincipal(User, bootId);

        Assert.True(bootId.IsCurrent(principal));
        Assert.False(new AppBootId().IsCurrent(principal));
    }

    [Fact]
    public async Task ValidatePrincipal_CurrentBootId_Accepted()
    {
        var bootId = new AppBootId();
        var context = CreateContext(bootId, bootId);

        await AppBootId.ValidatePrincipalAsync(context);

        Assert.NotNull(context.Principal);
    }

    [Fact]
    public async Task ValidatePrincipal_OldBootId_Rejected()
    {
        // Eski cookie önceki başlatılışın kimliğini taşır
        var context = CreateContext(current: new AppBootId(), cookieBootId: new AppBootId());

        await AppBootId.ValidatePrincipalAsync(context);

        Assert.Null(context.Principal);
    }

    [Fact]
    public void IsCurrent_PrincipalWithoutBootId_Rejected()
    {
        Assert.False(new AppBootId().IsCurrent(new System.Security.Claims.ClaimsPrincipal()));
    }
}
