using System.Net;
using System.Text.RegularExpressions;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Görev 44-B: Şifre Değiştir ekranı (gerçek HTTP, Görev 42 fikstürü) — kurallar ve "Şifreler eşleşiyor" satırı ilk durumuyla gelir.</summary>
public sealed partial class Gorev42Tests
{
    private static int CountClass(string html, string cls) => Regex.Matches(html, $"class=\"sds-rule {cls}\"").Count;

    [Fact]
    public async Task Gorev44B_change_password_page_shows_live_rule_list()
    {
        await SetPasswordsAsync(DemoPassword, true, "oinan");
        var client = NewClient();
        Assert.Equal("/sifre-degistir", Local(await SignInAsync(client, "oinan@selcuk.edu.tr", DemoPassword)));

        var page = WebUtility.HtmlDecode(await client.GetStringAsync("/sifre-degistir"));
        foreach (var rule in PasswordPolicy.Rules)
        {
            Assert.Contains(rule.Text, page);
            Assert.Contains($"data-pattern=\"{rule.ClientPattern}\"", page);
        }
        Assert.Contains(PasswordPolicy.MatchText, page);
        Assert.Contains("js/password-rules.js", page);
        // Boş alanlar: 5 kural + eşleşme satırı kırmızı
        Assert.Equal(6, CountClass(page, "is-unmet"));
        Assert.Equal(0, CountClass(page, "is-met"));

        // Zayıf şifre gönderilince sayfa aynı değerlerle döner: sunucu reddeder, satırlar gönderilen şifreye göre
        var weak = await PostChangeAsync(client, page, DemoPassword, "sds123456");
        var html = WebUtility.HtmlDecode(await weak.Content.ReadAsStringAsync());
        Assert.Contains("Şifre kuralı sağlanmadı", html);
        Assert.Equal(2, CountClass(html, "is-unmet")); // büyük harf + özel karakter
        Assert.Equal(4, CountClass(html, "is-met"));   // 8 karakter, küçük harf, rakam, eşleşme
    }
}
