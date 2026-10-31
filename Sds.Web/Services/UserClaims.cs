using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

// Cookie'deki claim'leri oluşturma ve okuma
public static class UserClaims
{
    public const string MustChangePasswordType = "sds:must_change_password";
    public const string BootIdType = "sds:boot_id";

    public static ClaimsPrincipal CreatePrincipal(AuthenticatedUser user, AppBootId bootId)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Role, user.Role.ToString()),
            new(BootIdType, bootId.Value)
        };
        if (user.MustChangePassword)
            claims.Add(new Claim(MustChangePasswordType, "true"));

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return new ClaimsPrincipal(identity);
    }

    public static int GetUserId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public static UserRole GetRole(this ClaimsPrincipal user) =>
        Enum.Parse<UserRole>(user.FindFirstValue(ClaimTypes.Role)!);

    public static bool MustChangePassword(this ClaimsPrincipal user) =>
        user.HasClaim(MustChangePasswordType, "true");

    // Kullanıcının gitmesi gereken ilk sayfa: önce şifre değişimi, sonra rolüne göre ana sayfa
    public static string GetStartUrl(this ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
            return "/giris";
        if (user.MustChangePassword())
            return "/sifre-degistir";
        return user.GetRole().GetHomeUrl();
    }
}
