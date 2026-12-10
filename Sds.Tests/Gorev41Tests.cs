using System.Net;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 41 (BMU Proje Son Kontroller): GERÇEK açılış verisi (ortam "Testing", geçici veritabanı) + gerçek HTTP istekleri.
/// 41-B: İşlem Kayıtları görünürlüğü (Öğretim Elemanı = kendi + dersindeki Yardımcı'nın o derse ait işlemleri), ders filtresi, Excel.
/// </summary>
public sealed partial class Gorev41Tests : IDisposable
{
    private const string Password = "Test-Sifre-12345";
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"sds-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;

    public Gorev41Tests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}");
        });
        _scope = _factory.Services.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
    }

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    private Task<User> UserAsync(string login) => _db.Users.AsNoTracking().SingleAsync(u => u.Email == login + "@selcuk.edu.tr");

    private Task<int> CourseAsync(string code, bool active = true, string? year = null) =>
        _db.Courses.Where(c => c.Code == code && (year == null ? c.AcademicTerm.IsActive == active : c.AcademicTerm.Year == year))
            .Select(c => c.Id).SingleAsync();

    private async Task SetPasswordsAsync(params string[] logins)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var emails = logins.Select(l => l + "@selcuk.edu.tr").ToList();
        foreach (var user in await db.Users.Where(u => emails.Contains(u.Email)).ToListAsync())
        {
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, Password);
            user.MustChangePassword = false;
        }
        await db.SaveChangesAsync();
    }

    private async Task<HttpClient> LoginAsync(string login)
    {
        await SetPasswordsAsync(login);
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var html = await client.GetStringAsync("/giris");
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"").Groups[1].Value;
        var signIn = await client.PostAsync("/giris", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["_handler"] = "login",
            ["Input.Email"] = login + "@selcuk.edu.tr",
            ["Input.Password"] = Password
        }));
        Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);
        return client;
    }

    // ---------- 41-B: İşlem Kayıtları ----------

    /// <summary>oinan@ zacar@'ı Bulut Bilişim'e yardımcı ekler; zacar@ Bulut Bilişim'de ve kendi dersi Veri Bilimi'nde sınav oluşturur.</summary>
    private async Task<(User Oinan, User Zacar, int Cloud, int DataScience)> AssistantScenarioAsync()
    {
        var oinan = await UserAsync("oinan");
        var zacar = await UserAsync("zacar");
        var cloud = await CourseAsync("3301767");
        var dataScience = await CourseAsync("3301753");
        Assert.True((await Get<CourseService>().AddAssistantAsync(cloud, zacar.Id, oinan.Id, UserRole.OgretimUyesi)).Ok);
        var exams = Get<IExamService>();
        Assert.Equal(CreateExamStatus.Created, (await exams.CreateExamAsync(cloud, ExamType.Vize, ExamFormat.CoktanSecmeli, zacar.Id, UserRole.OgretimUyesi)).Status);
        Assert.Equal(CreateExamStatus.Created, (await exams.CreateExamAsync(dataScience, ExamType.Vize, ExamFormat.CoktanSecmeli, zacar.Id, UserRole.OgretimUyesi)).Status);
        return (oinan, zacar, cloud, dataScience);
    }

    [Fact]
    public async Task Gorev41B_instructor_sees_own_and_assistant_course_actions_only()
    {
        var (oinan, zacar, cloud, dataScience) = await AssistantScenarioAsync();
        var audit = Get<IAuditService>();

        // Yardımcının işlemi KENDİ kimliğiyle yazıldı
        var created = await _db.AuditLogs.AsNoTracking().Where(a => a.Action == AuditAction.ExamCreated).OrderByDescending(a => a.Id).Take(2).ToListAsync();
        Assert.All(created, a => Assert.Equal(zacar.Id, a.UserId));
        Assert.All(created, a => Assert.Contains("YILMAZ ACAR", a.UserName));

        // Sorumlu: kendi işlemi (yardımcı atama) + yardımcının Bulut Bilişim sınavı; yardımcının KENDİ dersindeki (Veri Bilimi) işlemi YOK
        var forOinan = (await audit.SearchAsync(new AuditLogFilter(PageSize: 200), UserRole.OgretimUyesi, oinan.Id))!.Rows;
        Assert.Contains(forOinan, r => r.Action == AuditAction.AssistantAssigned && r.UserId == oinan.Id);
        Assert.Contains(forOinan, r => r.Action == AuditAction.ExamCreated && r.UserId == zacar.Id && r.Description.Contains("Bulut Bilişim"));
        Assert.DoesNotContain(forOinan, r => r.Description.Contains("Veri Bilimi"));
        Assert.All(forOinan, r => Assert.True(r.UserId == oinan.Id || r.UserId == zacar.Id));

        // Yardımcı: sadece kendi işlemleri (sorumlunun yardımcı ataması görünmez)
        var forZacar = (await audit.SearchAsync(new AuditLogFilter(PageSize: 200), UserRole.OgretimUyesi, zacar.Id))!.Rows;
        Assert.All(forZacar, r => Assert.Equal(zacar.Id, r.UserId));
        Assert.Equal(2, forZacar.Count(r => r.Action == AuditAction.ExamCreated));

        // Başka öğretim elemanı hiçbirini görmez; bölüm/fakülte filtresiyle kapsam genişlemez
        var icinar = await UserAsync("icinar");
        var other = (await audit.SearchAsync(new AuditLogFilter(DepartmentId: 1, FacultyId: 1, PageSize: 200), UserRole.OgretimUyesi, icinar.Id))!.Rows;
        Assert.All(other, r => Assert.Equal(icinar.Id, r.UserId));

        // Kullanıcı ve ders filtresi seçenekleri aynı kapsam
        Assert.Equal(new[] { oinan.Id, zacar.Id }.Order(), (await audit.GetUserOptionsAsync(UserRole.OgretimUyesi, oinan.Id))!.Select(u => u.Id).Order());
        var courseOptions = (await audit.GetCourseOptionsAsync(UserRole.OgretimUyesi, oinan.Id))!;
        Assert.Contains(courseOptions, c => c.Id == cloud);
        Assert.DoesNotContain(courseOptions, c => c.Id == dataScience);

        // Bölüm Başkanı (BM): ikisini de görür
        var head = await UserAsync("fbasciftci");
        var forHead = (await audit.SearchAsync(new AuditLogFilter(UserId: zacar.Id, Action: AuditAction.ExamCreated), UserRole.BolumBaskani, head.Id))!;
        Assert.Equal(2, forHead.TotalCount);
    }

    [Fact]
    public async Task Gorev41B_course_filter_and_excel_follow_same_scope()
    {
        var (oinan, zacar, cloud, dataScience) = await AssistantScenarioAsync();
        var audit = Get<IAuditService>();
        var head = await UserAsync("fbasciftci");

        var cloudRows = (await audit.SearchAsync(new AuditLogFilter(CourseId: cloud, PageSize: 200), UserRole.BolumBaskani, head.Id))!.Rows;
        Assert.Contains(cloudRows, r => r.Action == AuditAction.AssistantAssigned);
        Assert.Contains(cloudRows, r => r.Action == AuditAction.ExamCreated);
        Assert.DoesNotContain(cloudRows, r => r.Description.Contains("Veri Bilimi"));
        Assert.Single((await audit.SearchAsync(new AuditLogFilter(CourseId: dataScience), UserRole.BolumBaskani, head.Id))!.Rows);

        // Excel = ekrandaki kapsam (öğretim elemanı)
        var screen = (await audit.SearchAsync(new AuditLogFilter(PageSize: 200), UserRole.OgretimUyesi, oinan.Id))!;
        var export = (await audit.ExportRowsAsync(new AuditLogFilter(), UserRole.OgretimUyesi, oinan.Id))!;
        Assert.Equal(screen.Rows.Select(r => r.Id), export.Select(r => r.Id));
        using var workbook = new XLWorkbook(new MemoryStream(AuditLogExcel.Create(export, "Filtre: yok")));
        var ws = workbook.Worksheet(1);
        Assert.Equal(AuditLogExcel.Headers, Enumerable.Range(1, 6).Select(c => ws.Cell(5, c).GetString()));
        Assert.Equal(export.Count, ws.RowsUsed().Count() - 4);

        // Adres ↔ filtre gidiş-dönüş
        var filter = new AuditLogFilter(new DateTime(2026, 12, 1), new DateTime(2026, 12, 9), zacar.Id, AuditAction.ExamCreated, CourseId: cloud);
        var url = AuditLogExcel.Url(filter);
        var parsed = AuditLogExcel.ParseFilter(new Microsoft.AspNetCore.Http.QueryCollection(
            Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(url[url.IndexOf('?')..])));
        Assert.Equal(filter with { Page = 0, PageSize = 25 }, parsed);
    }

    [Fact]
    public async Task Gorev41B_excel_endpoint_checks_scope_on_server()
    {
        var (oinan, zacar, cloud, _) = await AssistantScenarioAsync();

        // Giriş yapmamış: girişe yönlenir
        var anonymous = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync("/yonetim/islem-kayitlari/excel")).StatusCode);

        // Öğretim elemanı: indirir; dosyada sadece kendi + yardımcının ders kayıtları; indirme işlem kaydına yazılır
        var client = await LoginAsync("oinan");
        var response = await client.GetAsync($"/yonetim/islem-kayitlari/excel?ders={cloud}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using (var workbook = new XLWorkbook(new MemoryStream(await response.Content.ReadAsByteArrayAsync())))
        {
            var users = workbook.Worksheet(1).Column(2).CellsUsed().Skip(1).Select(c => c.GetString()).Distinct().ToList();
            Assert.Contains(users, u => u.Contains("YILMAZ ACAR"));
            Assert.Contains(users, u => u.Contains("İNAN"));
            Assert.DoesNotContain(users, u => u.Contains("BAŞÇİFTÇİ") || u.Contains("ÖRNEK"));
        }
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == AuditAction.AuditLogExported && a.UserId == oinan.Id));

        // Sayfa artık öğretim elemanına açık (menüde de var)
        var page = await client.GetAsync("/yonetim/islem-kayitlari");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("Excel indir", WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync()));
    }
}
