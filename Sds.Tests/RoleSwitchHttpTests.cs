using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Tests;

/// <summary>
/// Görev 35: rol değiştirme gerçek HTTP isteğiyle (test sunucusu, ortam "Testing", geçici veritabanı; asıl sds.db'ye dokunulmaz).
/// Giriş → üst çubukta [Yönetim | Derslerim] anahtarı (Görev 31; önce "Rol: Bölüm Başkanı ▾") → POST /rol-degistir → Derslerim; tekrar giriş yok, yetki aynı, işlem kaydı yazılır.
/// </summary>
public sealed class RoleSwitchHttpTests : IDisposable
{
    private const string Password = "Test-Sifre-12345";
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"sds-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;

    public RoleSwitchHttpTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}");
        });
    }

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
    }

    private static string? PathOf(HttpResponseMessage response) =>
        response.Headers.Location is { } location ? (location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString.Split('?')[0]) : null;

    private static string TokenOf(string html) =>
        Regex.Match(html, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"").Groups[1].Value;

    /// <summary>BM bölümü + başkan (head@) + öğretim elemanı (hoca@).</summary>
    private async Task SeedAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Açılış seed'i fakülte/bölüm ekleyebilir: mevcut fakülte kullanılır, bölüm kodu benzersiz
        var department = TestDepartments.New("Test Bölümü", "TST", await db.Faculties.FirstOrDefaultAsync());
        User Create(string email, string number, UserRole role)
        {
            var user = new User
            {
                Email = email, FullName = email, EmployeeNumber = number, Role = role, MustChangePassword = false, Department = department
            };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, Password);
            return user;
        }
        var head = Create("head@selcuk.edu.tr", "90001", UserRole.BolumBaskani);
        db.Users.AddRange(head, Create("hoca@selcuk.edu.tr", "90002", UserRole.OgretimUyesi));
        await db.SaveChangesAsync();
        department.HeadUserId = head.Id;
        await db.SaveChangesAsync();
    }

    private async Task<(HttpClient Client, HttpResponseMessage SignIn)> LoginAsync(string email)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var token = TokenOf(await client.GetStringAsync("/giris"));
        var signIn = await client.PostAsync("/giris", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["_handler"] = "login",
            ["Input.Email"] = email,
            ["Input.Password"] = Password
        }));
        return (client, signIn);
    }

    /// <summary>Sayfa HTML'i (Türkçe karakterler &#x..; olarak kodlanır → çözülür).</summary>
    private static async Task<string> PageAsync(HttpClient client, string url) =>
        WebUtility.HtmlDecode(await client.GetStringAsync(url));

    private static Task<HttpResponseMessage> SwitchAsync(HttpClient client, string token, string role) =>
        client.PostAsync("/rol-degistir", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["rol"] = role
        }));

    [Fact]
    public async Task Head_switches_view_without_new_login_and_keeps_authorization()
    {
        await SeedAsync();
        var (client, signIn) = await LoginAsync("head@selcuk.edu.tr");
        Assert.Equal("/yonetim", PathOf(signIn));                      // varsayılan görünüm: Bölüm Başkanı

        var management = await PageAsync(client, "/yonetim");
        // Görev 31 (Not 18): iki parçalı anahtar; aktif parça "Yönetim"
        Assert.Contains("sds-role-switch", management);
        Assert.Contains("title=\"Şu an: Yönetim\"", management);
        Assert.Contains("Değerlendirme Durumu", management);

        // Rol değiştir → Öğretim Elemanı görünümü, ana sayfa Derslerim
        var switched = await SwitchAsync(client, TokenOf(management), "OgretimUyesi");
        Assert.Equal(HttpStatusCode.Redirect, switched.StatusCode);
        Assert.Equal("/derslerim", PathOf(switched));
        var courses = await PageAsync(client, "/derslerim");
        Assert.Contains("title=\"Şu an: Derslerim\"", courses);
        Assert.DoesNotContain("href=\"/yonetim/kullanicilar\"", courses);     // menüde yönetim sayfaları yok
        Assert.DoesNotContain("href=\"/yonetim/degerlendirme-durumu\"", courses);

        // Yetki değişmez: yönetim sayfası adresle açılır (sunucu asıl rolü kullanır)
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/yonetim/degerlendirme-durumu")).StatusCode);

        // Geri dön
        var back = await SwitchAsync(client, TokenOf(courses), "BolumBaskani");
        Assert.Equal("/yonetim", PathOf(back));
        Assert.Contains("href=\"/yonetim/kullanicilar\"", await PageAsync(client, "/yonetim"));

        // Geçersiz rol ve belirteçsiz istek reddedilir
        Assert.Equal(HttpStatusCode.BadRequest, (await SwitchAsync(client, TokenOf(courses), "Admin")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SwitchAsync(client, "gecersiz", "OgretimUyesi")).StatusCode);

        // İşlem kaydı: iki geçiş
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logs = await db.AuditLogs.Where(a => a.Action == AuditAction.RoleViewSwitched).OrderBy(a => a.Id).Select(a => a.Description).ToListAsync();
        Assert.Equal(
            ["Rol değiştirildi: Bölüm Başkanı → Öğretim Elemanı (yetki değişmez).", "Rol değiştirildi: Öğretim Elemanı → Bölüm Başkanı (yetki değişmez)."],
            logs);
    }

    [Fact]
    public async Task Single_role_user_has_no_role_menu_and_cannot_switch()
    {
        await SeedAsync();
        var (client, signIn) = await LoginAsync("hoca@selcuk.edu.tr");
        Assert.Equal("/derslerim", PathOf(signIn));
        var page = await PageAsync(client, "/derslerim");
        Assert.DoesNotContain("sds-role-switch", page);
        Assert.DoesNotContain("/rol-degistir", page);
        Assert.Equal(HttpStatusCode.BadRequest, (await SwitchAsync(client, TokenOf(page), "BolumBaskani")).StatusCode);
        // Değerlendirme Durumu sayfası öğretim elemanına kapalı (sayfa yetkisi)
        Assert.Equal("/erisim-yok", PathOf(await client.GetAsync("/yonetim/degerlendirme-durumu")));
    }

    [Fact]
    public async Task Anonymous_role_switch_is_redirected_to_login()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var response = await SwitchAsync(client, TokenOf(await client.GetStringAsync("/giris")), "OgretimUyesi");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/giris", PathOf(response));
    }
}
