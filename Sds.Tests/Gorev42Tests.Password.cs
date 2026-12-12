using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Görev 42-F: şifre politikası, ilk girişte zorunlu değişim (tüm roller), sıfırlama sonrası zorunlu değişim.</summary>
public sealed partial class Gorev42Tests
{
    private const string DemoPassword = "Sds12345*";

    [Theory]
    [InlineData("Sds12345*", true)]
    [InlineData("Sds123456*", true)]
    [InlineData("Ab1*", false)]           // kısa
    [InlineData("sds12345*", false)]      // büyük harf yok
    [InlineData("SDS12345*", false)]      // küçük harf yok
    [InlineData("Sdsabcde*", false)]      // rakam yok
    [InlineData("Sds123456", false)]      // özel karakter yok
    [InlineData("Şifre2026!", true)]      // Türkçe harfler de harf sayılır
    public void Gorev42F_password_policy_rules(string password, bool valid)
    {
        Assert.Equal(valid, PasswordPolicy.IsValid(password));
        Assert.Equal(valid, PasswordPolicy.Validate(password).Count == 0);
    }

    [Fact]
    public void Gorev42F_policy_lists_five_rules_and_reports_each_missing_one()
    {
        Assert.Equal(5, PasswordPolicy.Rules.Count);
        Assert.Equal(5, PasswordPolicy.Validate("").Count);
        var errors = AuthService.ValidateNewPassword("Eski-Sifre-1", "sds123456");
        Assert.Equal(2, errors.Count); // büyük harf + özel karakter
        Assert.Contains(errors, e => e.Contains("büyük harf"));
        Assert.Contains(errors, e => e.Contains("özel karakter"));
        Assert.Contains("aynı olamaz", string.Join(" ", AuthService.ValidateNewPassword("Sds12345*", "Sds12345*")));
    }

    [Fact]
    public void Gorev42F_temporary_passwords_satisfy_policy()
    {
        for (var i = 0; i < 300; i++)
            Assert.True(PasswordPolicy.IsValid(TemporaryPasswordGenerator.Generate()));
    }

    [Fact]
    public async Task Gorev42F_weak_new_password_is_rejected_on_server()
    {
        var user = await UserAsync("oinan");
        await SetPasswordsAsync(DemoPassword, true, "oinan");
        var auth = new AuthService(_db);
        var weak = await auth.ChangePasswordAsync(user.Id, DemoPassword, "sifre1234");
        Assert.False(weak.Succeeded);
        _db.ChangeTracker.Clear();
        Assert.True((await _db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id)).MustChangePassword);

        var ok = await auth.ChangePasswordAsync(user.Id, DemoPassword, "Sds123456*");
        Assert.True(ok.Succeeded, string.Join("; ", ok.Errors));
        _db.ChangeTracker.Clear();
        Assert.False((await _db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id)).MustChangePassword);
    }

    /// <summary>Her rol: ilk girişte /sifre-degistir; rol kısıtlı sayfa ve indirme adresi de açılmaz; zayıf şifre reddedilir; kurallar ekranda.</summary>
    [Theory]
    [InlineData("rektorluk", "/yonetim/fakulteler")]
    [InlineData("hornek", "/yonetim/kullanicilar")]
    [InlineData("fbasciftci", "/yonetim/islem-kayitlari")]
    [InlineData("oinan", "/derslerim")]
    [InlineData("zacar", "/yonetim/islem-kayitlari/excel")]
    public async Task Gorev42F_first_login_forces_password_change_for_every_role(string login, string protectedUrl)
    {
        await SetPasswordsAsync(DemoPassword, true, login);
        var client = NewClient();
        Assert.Equal("/sifre-degistir", Local(await SignInAsync(client, login + "@selcuk.edu.tr", DemoPassword)));

        // Rol kısıtlı sayfa / indirme adresi de şifre değişimine yönlenir
        Assert.Equal("/sifre-degistir", PathOf(await client.GetAsync(protectedUrl)));

        var page = await client.GetStringAsync("/sifre-degistir");
        foreach (var rule in PasswordPolicy.Rules)
            Assert.Contains(rule.Text, WebUtility.HtmlDecode(page));

        // Zayıf şifre: sayfa hata ile kalır, değişim yapılmaz
        var weak = await PostChangeAsync(client, page, DemoPassword, "sds123456");
        Assert.Equal(HttpStatusCode.OK, weak.StatusCode);
        Assert.Contains("Şifre kuralı sağlanmadı", WebUtility.HtmlDecode(await weak.Content.ReadAsStringAsync()));

        // Kurala uyan şifre: başlangıç sayfasına yönlenir, korumalı adres açılır
        page = await client.GetStringAsync("/sifre-degistir");
        var ok = await PostChangeAsync(client, page, DemoPassword, "Sds123456*");
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.NotEqual("/sifre-degistir", PathOf(ok));
        Assert.NotEqual("/sifre-degistir", PathOf(await client.GetAsync(protectedUrl)));
    }

    [Fact]
    public async Task Gorev42F_password_reset_forces_change_on_next_login()
    {
        var head = await UserAsync("fbasciftci");
        var oinan = await UserAsync("oinan");
        await SetPasswordsAsync(Password, false, "oinan");

        // Bölüm başkanı "Şifreyi Sıfırla"
        var reset = await Get<IUserManagementService>().ResetPasswordAsync(oinan.Id, head.Id, UserRole.BolumBaskani);
        Assert.Equal(UserActionStatus.Ok, reset.Status);
        Assert.True(PasswordPolicy.IsValid(reset.TemporaryPassword));
        var client = NewClient();
        Assert.Equal("/sifre-degistir", Local(await SignInAsync(client, oinan.Email, reset.TemporaryPassword!)));

        // "Şifremi Unuttum" talebi + başkan onayı
        await SetPasswordsAsync(Password, false, "oinan");
        _db.ChangeTracker.Clear(); // başka kapsamda yazılan şifre/bayrak değerleri okunsun
        var resets = Get<IPasswordResetService>();
        await resets.CreateRequestAsync(oinan.Email);
        var requestId = await _db.PasswordResetRequests.Where(r => r.UserId == oinan.Id && r.Status == PasswordResetStatus.Bekliyor)
            .Select(r => r.Id).SingleAsync();
        var approved = await resets.ApproveAsync(requestId, head.Id, UserRole.BolumBaskani);
        Assert.Equal(PasswordResetActionStatus.Ok, approved.Status);
        Assert.True(PasswordPolicy.IsValid(approved.TemporaryPassword));
        Assert.Equal("/sifre-degistir", Local(await SignInAsync(NewClient(), oinan.Email, approved.TemporaryPassword!)));
    }

    private static string? Local(string? location) =>
        location is null ? null : new Uri(new Uri("http://localhost"), location).AbsolutePath;

    private static async Task<HttpResponseMessage> PostChangeAsync(HttpClient client, string page, string current, string next) =>
        await client.PostAsync("/sifre-degistir", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Token(page),
            ["_handler"] = "change-password",
            ["Input.CurrentPassword"] = current,
            ["Input.NewPassword"] = next,
            ["Input.ConfirmPassword"] = next
        }));
}
