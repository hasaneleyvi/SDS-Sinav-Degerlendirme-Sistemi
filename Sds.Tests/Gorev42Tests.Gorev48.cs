using System.Net;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 48-B/C (canlı sürüm): Blazor betiği yayın çıktısında olmalı; yenilemede oturum ve yeni şifre korunur, oturum SADECE sunucu
/// yeniden başlayınca (AppBootId) düşer ve giriş sayfası nedenini bir kez yazar. Gerçek HTTP, Görev 42 fikstürü (demo açılış verisi).
/// </summary>
public sealed partial class Gorev42Tests
{
    private static string RepoText(string name) =>
        File.ReadAllText(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", name)));

    [Fact]
    public void Gorev48B_blazor_script_is_published_even_when_restore_sees_only_the_project_file()
    {
        // SDK, Blazor betiklerinin paketini (Microsoft.AspNetCore.App.Internal.Assets) restore sırasında .razor dosyası görürse indirir;
        // Dockerfile restore'u sadece .csproj ile yapar → özellik açıkça true olmalı
        Assert.Contains("<RequiresAspNetWebAssets>true</RequiresAspNetWebAssets>", RepoText(Path.Combine("Sds.Web", "Sds.Web.csproj")));
        var docker = RepoText("Dockerfile");
        Assert.True(docker.IndexOf("RUN dotnet restore", StringComparison.Ordinal) < docker.IndexOf("COPY Sds.Web/ Sds.Web/", StringComparison.Ordinal));
        // Betik yoksa imaj derlenmez (sessizce eksik kalmaz)
        Assert.Contains("test -f /app/publish/wwwroot/_framework/blazor.web.js", docker);
    }

    [Fact]
    public async Task Gorev48C_refresh_keeps_session_and_new_password_until_server_restarts()
    {
        await SetPasswordsAsync(DemoPassword, true, "oinan");
        var client = NewClient();
        Assert.Equal("/sifre-degistir", Local(await SignInAsync(client, "oinan@selcuk.edu.tr", DemoPassword)));
        var page = await client.GetStringAsync("/sifre-degistir");
        var changed = await PostChangeAsync(client, page, DemoPassword, "Yenile-2026*x");
        Assert.Equal(HttpStatusCode.Redirect, changed.StatusCode);

        // Ctrl+R: aynı sayfa tekrar tekrar istenir → oturum ve yeni şifre korunur (giriş / şifre değişimi istenmez)
        for (var i = 0; i < 3; i++)
        {
            var refresh = await client.GetAsync("/derslerim");
            Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        }

        // Sunucu yeniden başladı (yeni AppBootId): oturum düşer, giriş sayfası nedenini BİR KEZ yazar
        Get<AppBootId>().Rotate();
        var afterRestart = await client.GetAsync("/derslerim");
        Assert.Equal("/giris", PathOf(afterRestart));
        var login = WebUtility.HtmlDecode(await client.GetStringAsync("/giris"));
        Assert.Contains("Sunucu yeniden başlatıldığı için oturumunuz sona erdi", login);
        Assert.DoesNotContain("Sunucu yeniden başlatıldığı için", WebUtility.HtmlDecode(await client.GetStringAsync("/giris")));

        // Bu testte veritabanı kalıcı: yeni şifreyle giriş, şifre değişimi istenmeden başlangıç sayfasına
        Assert.Equal("/derslerim", Local(await SignInAsync(client, "oinan@selcuk.edu.tr", "Yenile-2026*x")));
    }

    [Fact]
    public async Task Gorev48C_plain_login_page_shows_no_session_message()
    {
        var html = WebUtility.HtmlDecode(await NewClient().GetStringAsync("/giris"));
        Assert.DoesNotContain("session-ended", html);
    }
}
