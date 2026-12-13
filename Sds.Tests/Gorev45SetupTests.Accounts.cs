using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Görev 45-C (T7): başlangıç hesapları — her rol için bir hesap, şifre kodda yok, ilk girişte değişim zorunlu.</summary>
public sealed partial class Gorev45SetupTests
{
    private const string SharedPassword = "Kurulum-2026!x";

    private static bool Verifies(User user, string password) =>
        new PasswordHasher<User>().VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;

    [Fact]
    public async Task Clean_setup_creates_one_account_per_role()
    {
        var factory = Start(settings: (InitialAccounts.PasswordKey, SharedPassword));

        await WithDbAsync(factory, async db =>
        {
            var users = await db.Users.AsNoTracking().OrderBy(u => u.EmployeeNumber).ToListAsync();
            Assert.Equal(InitialAccounts.All.Select(a => a.Email).Order(), users.Select(u => u.Email).Order());
            Assert.All(users, u => Assert.EndsWith("@selcuk.edu.tr", u.Email));
            Assert.All(users, u => Assert.True(u.MustChangePassword));
            Assert.All(users, u => Assert.True(u.IsActive));

            Assert.Equal(UserRole.Rektorluk, users.Single(u => u.Email == "rektorluk@selcuk.edu.tr").Role);
            var dean = users.Single(u => u.Email == "hornek@selcuk.edu.tr");
            var head = users.Single(u => u.Email == "fbasciftci@selcuk.edu.tr");
            Assert.Equal(UserRole.Admin, dean.Role);
            Assert.Equal(UserRole.BolumBaskani, head.Role);
            Assert.Equal(UserRole.OgretimUyesi, users.Single(u => u.Email == "oinan@selcuk.edu.tr").Role);
            // Yardımcılık ders + dönem bazında: hesap Öğretim Elemanı rolünde (ders yok → hiçbir derste yardımcı değil)
            Assert.Equal(UserRole.OgretimUyesi, users.Single(u => u.Email == "zacar@selcuk.edu.tr").Role);
            Assert.False(await db.CourseInstructors.AnyAsync());

            // Dekanlık fakültenin, Bölüm Başkanı BM'nin görevlisi
            var faculty = await db.Faculties.SingleAsync();
            var bm = await db.Departments.SingleAsync();
            Assert.Equal(dean.Id, faculty.DeanUserId);
            Assert.Equal(head.Id, bm.HeadUserId);
            Assert.All(users.Where(u => u.Role != UserRole.Rektorluk), u => Assert.Equal(bm.Id, u.DepartmentId));

            // Ortak geçici şifre ayardan; kodda/git'te değil
            Assert.All(users, u => Assert.True(Verifies(u, SharedPassword)));
            Assert.Contains(await db.AuditLogs.Select(a => a.Description).ToListAsync(), d => d.Contains("Başlangıç hesabı oluşturuldu: Prof. Dr. Fatih BAŞÇİFTÇİ"));
            return 0;
        });
    }

    [Fact]
    public async Task Without_setting_each_account_gets_its_own_random_password_written_once_to_console()
    {
        var original = Console.Out;
        var captured = new StringWriter();
        Console.SetOut(new TeeWriter(original, captured));
        WebApplicationFactory<Program> factory;
        try
        {
            factory = Start();
        }
        finally
        {
            Console.SetOut(original);
        }

        string lines;
        lock (captured)
            lines = captured.ToString();
        var passwords = new List<string>();
        await WithDbAsync(factory, async db =>
        {
            foreach (var account in InitialAccounts.All)
            {
                var user = await db.Users.AsNoTracking().SingleAsync(u => u.Email == account.Email);
                // Konsolda bu hesabın şifresi var (paralel testlerin satırları da olabilir: doğrulanan şifre aranır)
                var shown = Regex.Matches(lines, Regex.Escape(account.Email) + @" · geçici şifre \(bir kez gösterilir\): (\S+)")
                    .Select(m => m.Groups[1].Value).FirstOrDefault(p => Verifies(user, p));
                Assert.NotNull(shown);
                Assert.True(PasswordPolicy.IsValid(shown));
                Assert.False(Verifies(user, "Sds12345*"));
                passwords.Add(shown);
            }
            return 0;
        });
        Assert.Equal(passwords.Count, passwords.Distinct().Count());
    }

    [Fact]
    public async Task Invalid_shared_password_is_not_used()
    {
        var factory = Start(settings: (InitialAccounts.PasswordKey, "kisasifre"));
        await WithDbAsync(factory, async db =>
        {
            Assert.All(await db.Users.AsNoTracking().ToListAsync(), u => Assert.False(Verifies(u, "kisasifre")));
            return 0;
        });
    }

    [Fact]
    public async Task Existing_accounts_are_not_created_again()
    {
        var factory = Start(settings: (InitialAccounts.PasswordKey, SharedPassword));
        // Hesaplardan biri sonradan değişti (ör. başkan şifresini değiştirdi); yeniden açılış hiçbir hesabı yeniden oluşturmaz/sıfırlamaz
        await WithDbAsync(factory, async db =>
        {
            var head = await db.Users.SingleAsync(u => u.Email == InitialAccounts.Head.Email);
            head.PasswordHash = new PasswordHasher<User>().HashPassword(head, "Yeni-Sifre-1");
            head.MustChangePassword = false;
            return await db.SaveChangesAsync();
        });

        var again = Start(settings: (InitialAccounts.PasswordKey, "Baska-Sifre-9!"));
        await WithDbAsync(again, async db =>
        {
            Assert.Equal(5, await db.Users.CountAsync());
            var head = await db.Users.AsNoTracking().SingleAsync(u => u.Email == InitialAccounts.Head.Email);
            Assert.True(Verifies(head, "Yeni-Sifre-1"));
            Assert.False(head.MustChangePassword);
            return 0;
        });

        // Hesaplar varsa SeedAccountsAsync de tekrar oluşturmaz
        using var scope = again.Services.CreateScope();
        var scopedDb = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await InitialSetupSeeder.SeedAccountsAsync(scope.ServiceProvider, scopedDb, await scopedDb.Faculties.SingleAsync(), await scopedDb.Departments.SingleAsync());
        Assert.Equal(5, await scopedDb.Users.CountAsync());
    }

    [Fact]
    public async Task First_login_requires_password_change_with_policy()
    {
        var factory = Start(settings: (InitialAccounts.PasswordKey, SharedPassword));
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var html = await client.GetStringAsync("/giris");
        var signIn = await client.PostAsync("/giris", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Regex.Match(html, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"").Groups[1].Value,
            ["_handler"] = "login",
            ["Input.Email"] = InitialAccounts.Dean.Email,
            ["Input.Password"] = SharedPassword
        }));
        Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);
        Assert.Equal("/sifre-degistir", new Uri(new Uri("http://localhost"), signIn.Headers.Location!).AbsolutePath);

        // Şifre değiştirilmeden yönetim sayfası açılmaz
        var admin = await client.GetAsync("/yonetim");
        Assert.Equal(HttpStatusCode.Redirect, admin.StatusCode);
        Assert.Equal("/sifre-degistir", new Uri(new Uri("http://localhost"), admin.Headers.Location!).AbsolutePath);
        // Yeni şifre mevcut politikaya göre (sunucu tarafı)
        Assert.NotEmpty(PasswordPolicy.Validate("sadecekucuk"));
    }

    [Fact]
    public void Console_line_never_shows_shared_password()
    {
        Assert.DoesNotContain(SharedPassword, InitialAccounts.ConsoleLine(InitialAccounts.Dean, null));
        Assert.Contains("Abc-123456xyZ", InitialAccounts.ConsoleLine(InitialAccounts.Dean, "Abc-123456xyZ"));
    }

    [Fact]
    public void No_password_in_code_or_production_settings()
    {
        var web = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Sds.Web"));
        var appsettings = File.ReadAllText(Path.Combine(web, "appsettings.json"));
        Assert.DoesNotContain("BaslangicSifresi", appsettings);
        var source = File.ReadAllText(Path.Combine(web, "Data", "InitialAccounts.cs")) + File.ReadAllText(Path.Combine(web, "Data", "InitialSetupSeeder.cs"));
        Assert.DoesNotContain("Sds12345", source);
    }

    /// <summary>Konsol çıktısını hem asıl konsola hem belleğe yazar.</summary>
    private sealed class TeeWriter(TextWriter first, TextWriter second) : TextWriter
    {
        public override System.Text.Encoding Encoding => first.Encoding;
        public override void Write(char value) { first.Write(value); lock (second) second.Write(value); }
        public override void Write(string? value) { first.Write(value); lock (second) second.Write(value); }
        public override void WriteLine(string? value) { first.WriteLine(value); lock (second) second.WriteLine(value); }
    }
}
