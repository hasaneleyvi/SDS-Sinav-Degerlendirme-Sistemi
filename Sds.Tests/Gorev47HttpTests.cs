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
/// Görev 47-B: /saglik (giriş gerektirmez) ve ters vekil arkasında HTTPS (Render). Gerçek HTTP isteği (test sunucusu),
/// ortam "Testing", geçici veritabanı. Ters vekil ayarı canlıdaki gibi: FORWARDEDHEADERS_ENABLED=true (Dockerfile'da
/// ASPNETCORE_FORWARDEDHEADERS_ENABLED).
/// </summary>
public sealed class Gorev47HttpTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"sds-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;

    public Gorev47HttpTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}");
            builder.UseSetting("FORWARDEDHEADERS_ENABLED", "true");
        });
    }

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
    }

    [Fact]
    public async Task Health_endpoint_is_anonymous_and_reports_healthy()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/saglik");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Sağlıklı", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_page_opens_without_redirect()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/giris");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>Render HTTPS'i kendisi sonlandırır ve uygulamaya http + X-Forwarded-Proto: https gönderir. Ayar açıkken istek https
    /// sayılır: oturum çerezi "secure" olur (vekil başlığı olmadan değil).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Auth_cookie_is_secure_behind_https_proxy(bool forwardedHttps)
    {
        const string email = "test-vekil@selcuk.edu.tr", password = "Gecici-Sifre-123";
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = new User { Email = email, FullName = "Test", EmployeeNumber = "99998", Role = UserRole.OgretimUyesi };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        if (forwardedHttps)
        {
            client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
            client.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.5");
        }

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
        var authCookie = signIn.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("Sds.Auth=", StringComparison.Ordinal));
        Assert.Equal(forwardedHttps, authCookie.Contains("secure", StringComparison.OrdinalIgnoreCase));
    }
}
