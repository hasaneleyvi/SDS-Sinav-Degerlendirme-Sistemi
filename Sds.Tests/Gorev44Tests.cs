using System.Text.RegularExpressions;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 44 (arayüz düzeltmeleri): 44-B şifre kuralları anlık kontrol (kurallar tek yer PasswordPolicy),
/// 44-C giriş sayfaları tek ekrana sığar. Gerçek HTTP kontrolü <c>Gorev42Tests.Gorev44.cs</c> içinde (aynı açılış verisi).
/// </summary>
public sealed class Gorev44Tests
{
    private static string WebFile(params string[] parts) =>
        File.ReadAllText(Path.GetFullPath(Path.Combine([AppContext.BaseDirectory, "..", "..", "..", "..", "Sds.Web", .. parts])));

    // ---------- 44-B ----------

    /// <summary>Tarayıcıdaki desen (ClientPattern) sunucu kuralıyla (IsMet) her örnekte aynı sonucu verir.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("Sds1234")]        // 7 karakter
    [InlineData("Sds12345")]       // 8 karakter, özel yok
    [InlineData("Sds12345*")]
    [InlineData("sds12345*")]
    [InlineData("SDS12345*")]
    [InlineData("Sdsabcde*")]
    [InlineData("Şifre2026!")]     // Türkçe harfler
    [InlineData("ĞÜŞİÖÇğüşıöç")]
    [InlineData("abc def")]        // boşluk özel karakter değildir
    [InlineData("a-b_c.d@e")]
    [InlineData("١٢٣abcDEF!")]     // başka yazı sistemindeki rakam
    public void Client_patterns_match_server_rules(string password)
    {
        foreach (var rule in PasswordPolicy.Rules)
            Assert.Equal(rule.IsMet(password), Regex.IsMatch(password, rule.ClientPattern));
    }

    [Theory]
    [InlineData("Sds1234", false)]
    [InlineData("Sds1234*", true)]
    public void Length_rule_turns_green_at_eight_characters(string password, bool met)
    {
        var rule = PasswordPolicy.Rules[0];
        Assert.StartsWith("En az 8 karakter", rule.Text);
        Assert.Equal(met, rule.IsMet(password));
        Assert.Equal(met, Regex.IsMatch(password, rule.ClientPattern));
    }

    [Theory]
    [InlineData("Sds12345*", "Sds12345*", true)]
    [InlineData("Sds12345*", "Sds12345", false)]
    [InlineData("Sds12345*", "sds12345*", false)] // büyük/küçük harf duyarlı
    [InlineData("", "", false)]                    // boş tekrar eşleşmiş sayılmaz
    [InlineData(null, null, false)]
    public void Confirm_row_matches_only_identical_non_empty_password(string? password, string? confirm, bool expected) =>
        Assert.Equal(expected, PasswordPolicy.Matches(password, confirm));

    [Fact]
    public void Live_check_script_is_loaded_and_uses_rule_patterns()
    {
        Assert.Contains("js/password-rules.js", WebFile("Components", "App.razor"));
        var js = WebFile("wwwroot", "js", "password-rules.js");
        Assert.Contains("data-password-rule", js);
        Assert.Contains("\"u\"", js); // \p{..} desenleri için unicode bayrağı
        var page = WebFile("Components", "Pages", "Auth", "ChangePassword.razor");
        Assert.Contains("PasswordPolicy.Rules", page);
        Assert.Contains("rule.ClientPattern", page);
        Assert.Contains("PasswordPolicy.MatchText", page);
    }

    // ---------- 44-C ----------

    [Fact]
    public void Auth_pages_fit_one_screen_on_wide_displays()
    {
        var css = WebFile("Components", "Layout", "AuthLayout.razor.css");
        // Geniş ekranda sayfa ekran yüksekliğinde sabit, sayfa kaymaz; gerekirse sadece form tarafı kendi içinde kayar
        var wide = css[css.IndexOf("Görev 44-C", StringComparison.Ordinal)..];
        Assert.Contains("height: 100vh", wide);
        Assert.Contains("overflow: hidden", wide);
        Assert.Contains("overflow-y: auto", wide);
        // Kural listesi kompakt (iki sütun)
        Assert.Contains("grid-template-columns: repeat(2", css);
    }
}
