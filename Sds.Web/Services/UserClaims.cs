using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

// Cookie'deki claim'leri oluşturma ve okuma
public static class UserClaims
{
    public const string MustChangePasswordType = "sds:must_change_password";
    public const string BootIdType = "sds:boot_id";
    /// <summary>Görev 35: çok rollü kullanıcının seçtiği görünüm (rol). Sadece menüyü ve ana sayfayı belirler, yetkiyi DEĞİL.</summary>
    public const string ActiveRoleType = "sds:active_role";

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

    /// <summary>
    /// Görev 35: aynı kullanıcı, aynı claim'ler; sadece seçilen görünüm (<see cref="ActiveRoleType"/>) değişir.
    /// <see cref="ClaimTypes.Role"/> (yetki) DEĞİŞMEZ. Görünüm kullanıcının rollerinden biri değilse null.
    /// </summary>
    public static ClaimsPrincipal? WithActiveRole(this ClaimsPrincipal user, UserRole view)
    {
        if (user.Identity?.IsAuthenticated != true || !RoleViews.Available(user.GetRole()).Contains(view))
            return null;
        var claims = user.Claims.Where(c => c.Type != ActiveRoleType).Select(c => new Claim(c.Type, c.Value)).ToList();
        claims.Add(new Claim(ActiveRoleType, view.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public static int GetUserId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    /// <summary>Yetki rolü (sunucudaki tüm kontroller bunu kullanır). Görünüm değişse de aynı kalır.</summary>
    public static UserRole GetRole(this ClaimsPrincipal user) =>
        Enum.Parse<UserRole>(user.FindFirstValue(ClaimTypes.Role)!);

    /// <summary>
    /// Görev 35: seçili görünüm (menü + ana sayfa). Seçim yoksa veya geçersizse kullanıcının asıl rolü.
    /// Tek rollü kullanıcıda her zaman asıl rol.
    /// </summary>
    public static UserRole GetActiveRole(this ClaimsPrincipal user)
    {
        var role = user.GetRole();
        return Enum.TryParse<UserRole>(user.FindFirstValue(ActiveRoleType), out var view) && RoleViews.Available(role).Contains(view)
            ? view
            : role;
    }

    public static bool MustChangePassword(this ClaimsPrincipal user) =>
        user.HasClaim(MustChangePasswordType, "true");

    // Kullanıcının gitmesi gereken ilk sayfa: önce şifre değişimi, sonra seçili görünüme göre ana sayfa
    public static string GetStartUrl(this ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
            return "/giris";
        if (user.MustChangePassword())
            return "/sifre-degistir";
        return user.GetActiveRole().GetHomeUrl();
    }
}

/// <summary>
/// Görev 35 — rol değiştirme (danışman 18-11: "bölüm başkanı aynı zamanda öğretim elemanı; aynı şifreyle rol değişikliği").
/// Kullanıcının rolleri tek <see cref="User.Role"/> alanından türetilir (veritabanı değişmez): Bölüm Başkanı aynı zamanda
/// ders veren öğretim elemanıdır. Görünüm sadece menüyü ve ana sayfayı belirler; yetki kontrolü sunucuda asıl rolle yapılır.
/// </summary>
public static class RoleViews
{
    /// <summary>
    /// Kullanıcının seçebileceği görünümler (ilk = varsayılan). Tek elemanlıysa rol anahtarı gösterilmez.
    /// Görev 31 (Not 15): Dekanlık hesabı da ders verebilir → Dekanlık + Öğretim Elemanı. Bu liste sadece cookie'deki görünümün
    /// geçerliliği içindir; Dekanlığın "Derslerim"e geçebilmesi için hesabın bir bölümü olmalıdır (veritabanından,
    /// <see cref="RoleSwitchService.ViewsAsync"/>).
    /// </summary>
    public static IReadOnlyList<UserRole> Available(UserRole role) => role switch
    {
        UserRole.BolumBaskani => [UserRole.BolumBaskani, UserRole.OgretimUyesi],
        UserRole.Admin => [UserRole.Admin, UserRole.OgretimUyesi],
        _ => [role]
    };

    public static bool HasMultiple(UserRole role) => Available(role).Count > 1;

    /// <summary>Menüde görünen ad (Yönerge'deki rol adları).</summary>
    public static string DisplayName(UserRole view) => view switch
    {
        UserRole.Admin => "Dekanlık",
        UserRole.Rektorluk => "Rektörlük",
        UserRole.BolumBaskani => "Bölüm Başkanı",
        _ => "Öğretim Elemanı"
    };

    /// <summary>
    /// Derslerim listesi sadece kendi dersleri mi? Öğretim Elemanı görünümündeki bölüm başkanı: evet (kendi + yardımcı olduğu
    /// dersler). Bölüm Başkanı görünümü: bölümün tüm dersleri (eğitmeni olmadıkları salt okunur, Görev 23-D).
    /// </summary>
    public static bool OwnCoursesOnly(UserRole role, UserRole view) =>
        (role is UserRole.BolumBaskani or UserRole.Admin) && view == UserRole.OgretimUyesi;

    /// <summary>Görev 31 (Not 18): üst çubuktaki iki parçalı anahtarın etiketi — yönetim görünümü "Yönetim", ders görünümü "Derslerim".</summary>
    public static string SwitchLabel(UserRole view) => view == UserRole.OgretimUyesi ? "Derslerim" : "Yönetim";
}
