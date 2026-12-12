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
/// Görev 37: gerçek HTTP isteğiyle (ortam "Testing", geçici veritabanı, gerçek açılış verisi) rol kaldırmaları SUNUCUDA:
/// Hata Kayıtları Rektörlük'ten (Madde 6), Bologna Aktarımı / Değerlendirme Durumu / Sürekli İyileştirme (Fakülte) Dekanlık'tan
/// (Madde 8, 11, 13), Optik Şablonlar bölüm başkanından (Madde 9). Menü ve panel kartları da kontrol edilir. Ayrıca demo bölüm
/// başkanları (Madde 3) ve giriş sayfası (Madde 14).
/// </summary>
public sealed class Gorev37HttpTests : IDisposable
{
    private const string Password = "Test-Sifre-12345";
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"sds-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;

    public Gorev37HttpTests()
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

    private async Task SetPasswordsAsync(params string[] emails)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var user in await db.Users.Where(u => emails.Contains(u.Email)).ToListAsync())
        {
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, Password);
            user.MustChangePassword = false;
        }
        await db.SaveChangesAsync();
    }

    private async Task<HttpClient> LoginAsync(string email)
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
        Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);
        return client;
    }

    private static async Task<string> PageAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Removed_pages_are_closed_on_server_and_hidden_in_menu()
    {
        await SetPasswordsAsync("rektorluk@selcuk.edu.tr", "hornek@selcuk.edu.tr", "fbasciftci@selcuk.edu.tr");

        // Madde 6: Rektörlük Hata Kayıtları'nı göremez (menü, panel, sayfa); Dekanlık görür
        var rector = await LoginAsync("rektorluk@selcuk.edu.tr");
        Assert.DoesNotContain("Hata Kayıtları", await PageAsync(rector, "/rektorluk"));
        Assert.Equal("/erisim-yok", PathOf(await rector.GetAsync("/yonetim/hata-kayitlari")));

        // Madde 8, 11, 13: Dekanlık Bologna / Değerlendirme Durumu / Sürekli İyileştirme (Fakülte) yok; Madde 9: Optik Şablonlar var
        var dean = await LoginAsync("hornek@selcuk.edu.tr");
        var deanHome = await PageAsync(dean, "/yonetim");
        Assert.DoesNotContain("Bologna Aktarımı", deanHome);
        Assert.DoesNotContain("Değerlendirme Durumu", deanHome);
        Assert.DoesNotContain("Sürekli İyileştirme", deanHome);
        Assert.Contains("Optik Şablonlar", deanHome);
        Assert.Contains("Hata Kayıtları", deanHome);
        foreach (var url in new[] { "/yonetim/bologna", "/yonetim/degerlendirme-durumu" })
            Assert.Equal("/erisim-yok", PathOf(await dean.GetAsync(url)));
        // Sayfa silindi: adres hiçbir sayfaya gitmez
        var overview = await dean.GetAsync("/yonetim/surekli-iyilestirme");
        Assert.DoesNotContain("Sürekli İyileştirme (Fakülte)", await overview.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await dean.GetAsync("/yonetim/hata-kayitlari")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await dean.GetAsync("/yonetim/optik-ayarlari")).StatusCode);

        // Madde 9: bölüm başkanı Optik Şablonlar'ı göremez; Bologna ve Değerlendirme Durumu kalır
        var head = await LoginAsync("fbasciftci@selcuk.edu.tr");
        var headHome = await PageAsync(head, "/yonetim");
        Assert.DoesNotContain("Optik Şablonlar", headHome);
        Assert.Contains("Bologna Aktarımı", headHome);
        Assert.Contains("Değerlendirme Durumu", headHome);
        Assert.Equal("/erisim-yok", PathOf(await head.GetAsync("/yonetim/optik-ayarlari")));
        Assert.Equal(HttpStatusCode.OK, (await head.GetAsync("/yonetim/bologna")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await head.GetAsync("/yonetim/degerlendirme-durumu")).StatusCode);
        // Madde 21: görünen rol adı
        Assert.DoesNotContain("· Öğretim Üyesi", headHome);
    }

    /// <summary>
    /// Madde 22: 2026-2027 Güz Bulut Bilişim'e bologna-2026-guz.json uygulandıktan sonra yeni sınavın Adım 5'i dersin ÖÇ'lerini
    /// (ÖÇ1–ÖÇ3) görür; kitapçık eşleştirmesi kaydedilmemişse matris "eşleştirme eksik" der.
    /// </summary>
    [Fact]
    public async Task Bologna_outcomes_are_visible_in_step5_of_a_new_exam()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var head = await db.Users.SingleAsync(u => u.Email == "fbasciftci@selcuk.edu.tr");
        var owner = await db.Users.SingleAsync(u => u.Email == "oinan@selcuk.edu.tr");
        var bologna = sp.GetRequiredService<Sds.Web.Services.BolognaImportService>();
        var comparison = await bologna.CompareAsync(null, "bologna-2026-guz.json", head.Id, UserRole.BolumBaskani);
        Assert.True(comparison.Ok);
        var applied = await bologna.ApplyAsync("bologna-2026-guz.json", comparison.Changes.Select(c => c.Key).ToList(), head.Id, UserRole.BolumBaskani);
        Assert.True(applied.Ok, applied.Message);

        var course = await db.Courses.AsNoTracking().SingleAsync(c => c.Code == "3301767" && c.AcademicTerm.IsActive);
        var created = await sp.GetRequiredService<Sds.Web.Services.IExamService>()
            .CreateExamAsync(course.Id, ExamType.Vize, ExamFormat.CoktanSecmeli, owner.Id, UserRole.OgretimUyesi);
        var outcomes = sp.GetRequiredService<Sds.Web.Services.ILearningOutcomeService>();
        var matrix = await outcomes.GetMatrixAsync(created.Exam!.Id, owner.Id, UserRole.OgretimUyesi);
        Assert.True(matrix.Ok);
        Assert.Equal(["ÖÇ1", "ÖÇ2", "ÖÇ3"], matrix.Outcomes.Select(o => o.Label));
    }

    /// <summary>Madde 16: Bölüm Dersleri kartlarında sorumlu öğretim elemanı ve "Öğretim elemanı" seçimi (Tümü / tek hoca).</summary>
    [Fact]
    public async Task Department_courses_show_instructor_and_filter_by_instructor()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var head = await db.Users.SingleAsync(u => u.Email == "fbasciftci@selcuk.edu.tr");
        var inan = await db.Users.SingleAsync(u => u.Email == "oinan@selcuk.edu.tr");
        var courses = await scope.ServiceProvider.GetRequiredService<Sds.Web.Services.CourseService>()
            .GetTermCoursesAsync(null, head.Id, UserRole.BolumBaskani);

        var cloud = courses.Single(c => c.Code == "3301767");
        Assert.Equal("Doç. Dr. Onur İNAN", cloud.InstructorText);
        var options = Sds.Web.Services.CourseService.InstructorOptions(courses);
        Assert.Contains(options, o => o.UserId == inan.Id);
        Assert.Equal(options.Count, options.DistinctBy(o => o.UserId).Count());
        // Tümü = hepsi; seçilen hoca = sadece onun (sorumlu olduğu) dersleri
        Assert.Equal(courses.Count, Sds.Web.Services.CourseService.FilterByInstructor(courses, null).Count);
        var onlyInan = Sds.Web.Services.CourseService.FilterByInstructor(courses, inan.Id);
        Assert.NotEmpty(onlyInan);
        Assert.All(onlyInan, c => Assert.Contains(c.Instructors!, i => i.UserId == inan.Id));
        Assert.DoesNotContain(onlyInan, c => c.Code == "3301778");
    }

    [Fact]
    public async Task Demo_departments_without_head_get_synthetic_heads()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var heads = await db.Departments.AsNoTracking().Include(d => d.HeadUser)
            .Where(d => d.Code == "MM" || d.Code == "MKT")
            .ToDictionaryAsync(d => d.Code, d => d.HeadUser!.Email);
        Assert.Equal("karslan@selcuk.edu.tr", heads["MM"]);
        Assert.Equal("sucar@selcuk.edu.tr", heads["MKT"]);
        Assert.Equal(2, await db.Users.CountAsync(u => (u.Email == "karslan@selcuk.edu.tr" || u.Email == "sucar@selcuk.edu.tr")
                                                     && u.Role == UserRole.BolumBaskani));
        // Teknoloji Fakültesi'nde başkansız bölüm kalmadı
        Assert.False(await db.Departments.AnyAsync(d => d.Faculty.Name == "Teknoloji Fakültesi" && d.HeadUserId == null));
    }

    // Madde 20 gizlemişti; Görev 42-D (hoca 10-12): kısa sınav, proje vb. öğretim elemanının ders planında → buton yeniden görünür
    [Fact]
    public async Task Course_specific_plan_button_is_visible_again_gorev42d()
    {
        await SetPasswordsAsync("oinan@selcuk.edu.tr");
        int courseId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            courseId = await db.Courses.Where(c => c.Code == "3301767" && c.AcademicTerm.IsActive).Select(c => c.Id).SingleAsync();
        }
        var html = await PageAsync(await LoginAsync("oinan@selcuk.edu.tr"), $"/dersler/{courseId}");
        Assert.Contains("Değerlendirme Planı", html);
        Assert.Contains("Derse özel plan oluştur", html);
    }

    // Madde 14 + Görev 38-B (Tasarım 5) + 38-C: sol yarı fotoğraf (kutusuz logo + tek satır "Selçuk Üniversitesi", telif),
    // sağ yarı "SDS" + sistem adı + aynı form, Şifremi Unuttum ve Giriş Yap tek satırda; fakülte adı yok
    [Fact]
    public async Task Login_page_has_card_with_title_and_footer()
    {
        var html = System.Net.WebUtility.HtmlDecode(await _factory.CreateClient().GetStringAsync("/giris"));
        Assert.Contains("auth-brand", html);
        Assert.Contains(">Selçuk Üniversitesi<", html);
        Assert.DoesNotContain(">SELÇUK<", html);
        Assert.DoesNotContain("auth-brand-box", html);
        Assert.Contains(">SDS<", html);
        Assert.Contains("Sınav Değerlendirme Sistemi", html);
        Assert.Contains("auth-photo", html);
        Assert.Contains("auth-actions", html);
        Assert.DoesNotContain("e-Devlet", html);
        Assert.DoesNotContain("Beni Hatırla", html);
        Assert.Contains("selcuk-logo.png", html);
        Assert.Contains("© 2026 Selçuk Üniversitesi. Tüm hakları saklıdır.", html);
        Assert.DoesNotContain("Teknoloji Fakültesi", html);
        foreach (var part in new[] { "Input.Email", "Input.Password", "Giriş Yap", "Şifremi Unuttum" })
            Assert.Contains(part, html);
        // Görev 38-G: formun üstündeki "Giriş Yap" başlığı ve alt yazısı yok (düğme kalır); başlık Poppins, yerel dosyadan
        Assert.DoesNotContain("Sisteme erişim için bilgilerinizi girin", html);
        Assert.DoesNotContain("auth-heading", html);
        Assert.Contains("auth-title", html);
    }

    [Fact]
    public async Task Login_title_font_is_served_locally()
    {
        var client = _factory.CreateClient();
        var css = await client.GetStringAsync("/app.css");
        Assert.Contains("font-family: \"Poppins\"", css);
        Assert.DoesNotContain("fonts.googleapis.com", css);
        foreach (var file in new[] { "/fonts/Poppins-Regular.ttf", "/fonts/Poppins-SemiBold.ttf", "/fonts/OFL-Poppins.txt" })
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(file)).StatusCode);
    }
}
