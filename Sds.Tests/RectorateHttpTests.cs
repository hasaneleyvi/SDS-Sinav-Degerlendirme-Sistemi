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
/// Görev 36: gerçek HTTP isteğiyle (test sunucusu, ortam "Testing", geçici veritabanı; migration + açılış verisi çalışır).
/// Rektörlük girişte kendi paneline gider, Yedekleme ve Fakülteler'i açar; Dekanlık (Bölümler, Yönetim) sayfalarına giremez.
/// Dekanlık Yedekleme ve Fakülteler'e giremez.
/// </summary>
public sealed class RectorateHttpTests : IDisposable
{
    private const string Password = "Test-Sifre-12345";
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"sds-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;

    public RectorateHttpTests()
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

    /// <summary>Açılış verisindeki Rektörlük ve Dekanlık hesaplarına bilinen şifre (testte şifre değişimi beklenmez).</summary>
    private async Task SetPasswordsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var user in await db.Users.Where(u => u.Email == "rektorluk@selcuk.edu.tr" || u.Email == "hornek@selcuk.edu.tr").ToListAsync())
        {
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, Password);
            user.MustChangePassword = false;
        }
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

    [Fact]
    public async Task Rectorate_lands_on_own_panel_and_only_reaches_own_pages()
    {
        await SetPasswordsAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Açılış verisi: Rektörlük her ortamda var; Teknoloji Fakültesi'nin Dekanlığı hornek; şablonlar ve kurallar fakülteye bağlı
            Assert.True(await db.Users.AnyAsync(u => u.Role == UserRole.Rektorluk && u.EmployeeNumber == "10011"));
            var tech = await db.Faculties.Include(f => f.DeanUser).SingleAsync(f => f.Name == "Teknoloji Fakültesi");
            Assert.Equal("hornek@selcuk.edu.tr", tech.DeanUser!.Email);
            Assert.False(await db.OptikTemplates.AnyAsync(t => t.FacultyId == null));
            Assert.False(await db.GradingRules.AnyAsync(r => r.FacultyId == null));
        }

        var (rector, signIn) = await LoginAsync("rektorluk@selcuk.edu.tr");
        Assert.Equal("/rektorluk", PathOf(signIn));
        var panel = WebUtility.HtmlDecode(await rector.GetStringAsync("/rektorluk"));
        Assert.Contains("Üniversite Yönetimi (Rektörlük)", panel);
        Assert.Contains("Fakülteler", panel);
        Assert.DoesNotContain("Derslerim", panel);
        Assert.Equal(HttpStatusCode.OK, (await rector.GetAsync("/yonetim/yedekleme")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rector.GetAsync("/yonetim/fakulteler")).StatusCode);
        // Görev 42-A: Fakülte Raporu Rektörlük menüsünde yok; sayfa ve indirme adresi de yetkisiz
        Assert.DoesNotContain("/raporlar/fakulte", panel);
        foreach (var url in new[] { "/yonetim", "/yonetim/bolumler", "/derslerim", "/yonetim/notlandirma", "/raporlar/fakulte" })
            Assert.Equal("/erisim-yok", PathOf(await rector.GetAsync(url)));
        Assert.Equal("/erisim-yok", PathOf(await rector.GetAsync("/rapor/fakulte/pdf")));

        var (dean, deanSignIn) = await LoginAsync("hornek@selcuk.edu.tr");
        Assert.Equal("/yonetim", PathOf(deanSignIn));
        foreach (var url in new[] { "/yonetim/yedekleme", "/yonetim/fakulteler", "/rektorluk" })
            Assert.Equal("/erisim-yok", PathOf(await dean.GetAsync(url)));
        // Yedek indirme adresi de sadece Rektörlük
        Assert.Equal("/erisim-yok", PathOf(await dean.GetAsync("/yonetim/yedekleme/indir/sds-yedek-20260101-000000.db")));
    }
}
