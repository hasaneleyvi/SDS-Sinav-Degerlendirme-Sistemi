using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Tests;

/// <summary>
/// Görev 23-D: giriş yapmamış biri /sifre-degistir sayfasını açarsa veya formu doğrudan gönderirse 500 değil,
/// giriş sayfasına yönlendirme. Gerçek HTTP isteği (test sunucusu). Ortam "Testing": demo sıfırlama çalışmaz;
/// veritabanı geçici dosyadır (asıl sds.db'ye dokunulmaz).
/// </summary>
public sealed class ChangePasswordAnonymousTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"sds-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;

    public ChangePasswordAnonymousTests()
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

    /// <summary>Yönlendirme adresinin yolu (sunucu mutlak adres döndürebilir: http://localhost/giris?ReturnUrl=...).</summary>
    private static string? PathOf(HttpResponseMessage response) =>
        response.Headers.Location is { } location ? (location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString.Split('?')[0]) : null;

    [Fact]
    public async Task Anonymous_get_and_post_redirect_to_login_instead_of_error()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var get = await client.GetAsync("/sifre-degistir");
        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);
        Assert.Equal("/giris", PathOf(get));

        // Formu doğrudan gönderme (hatanın oluştuğu yol): antiforgery belirteci giriş sayfasından alınır
        var page = await client.GetStringAsync("/giris");
        var token = Regex.Match(page, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(token);

        var post = await client.PostAsync("/sifre-degistir", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["_handler"] = "change-password",
            ["Input.CurrentPassword"] = "Eski-Sifre-123",
            ["Input.NewPassword"] = "Yeni-Sifre-12345",
            ["Input.ConfirmPassword"] = "Yeni-Sifre-12345"
        }));

        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Equal("/giris", PathOf(post));
    }

    [Fact]
    public async Task User_who_must_change_password_can_open_the_page()
    {
        // Gerileme kontrolü: anonim yönlendirme, şifre değişimi bekleyen (giriş yapmış) kullanıcıyı engellememeli
        const string email = "test-sifre@selcuk.edu.tr", password = "Gecici-Sifre-123";
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = new User
            {
                Email = email, FullName = "Test", EmployeeNumber = "99999", Role = UserRole.OgretimUyesi, MustChangePassword = true
            };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var login = await client.GetStringAsync("/giris");
        var token = Regex.Match(login, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"").Groups[1].Value;
        var signIn = await client.PostAsync("/giris", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["_handler"] = "login",
            ["Input.Email"] = email,
            ["Input.Password"] = password
        }));
        Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);

        var page = await client.GetAsync("/sifre-degistir");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("Input.NewPassword", await page.Content.ReadAsStringAsync());
    }
}
