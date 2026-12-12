using System.Net;
using System.Text.RegularExpressions;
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
/// Görev 42 (hocanın 10-12 sunum notları + BMU Proje Son Kontroller): GERÇEK açılış verisi (ortam "Testing", geçici veritabanı)
/// + gerçek HTTP istekleri. Alt görevler ayrı partial dosyalarda.
/// </summary>
public sealed partial class Gorev42Tests : IDisposable
{
    private const string Password = "Test-Sifre-12345";
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"sds-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;

    public Gorev42Tests()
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

    private Task<int> CourseAsync(string code, bool active = true) =>
        _db.Courses.Where(c => c.Code == code && c.AcademicTerm.IsActive == active).Select(c => c.Id).SingleAsync();

    private Task<int> DepartmentAsync(string code) => _db.Departments.Where(d => d.Code == code).Select(d => d.Id).SingleAsync();

    private async Task SetPasswordsAsync(string password, bool mustChange, params string[] logins)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var emails = logins.Select(l => l + "@selcuk.edu.tr").ToList();
        foreach (var user in await db.Users.Where(u => emails.Contains(u.Email)).ToListAsync())
        {
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
            user.MustChangePassword = mustChange;
        }
        await db.SaveChangesAsync();
    }

    private HttpClient NewClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static string Token(string html) =>
        Regex.Match(html, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"").Groups[1].Value;

    /// <summary>Giriş formunu gönderir; yönlendirme adresini döndürür.</summary>
    private static async Task<string?> SignInAsync(HttpClient client, string email, string password)
    {
        var html = await client.GetStringAsync("/giris");
        var signIn = await client.PostAsync("/giris", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Token(html),
            ["_handler"] = "login",
            ["Input.Email"] = email,
            ["Input.Password"] = password
        }));
        Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);
        return signIn.Headers.Location?.OriginalString;
    }

    private async Task<HttpClient> LoginAsync(string login)
    {
        await SetPasswordsAsync(Password, false, login);
        var client = NewClient();
        await SignInAsync(client, login + "@selcuk.edu.tr", Password);
        return client;
    }

    private static string? PathOf(HttpResponseMessage response) =>
        response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Found
            ? new Uri(new Uri("http://localhost"), response.Headers.Location!).AbsolutePath
            : response.StatusCode == HttpStatusCode.OK ? "200" : response.StatusCode.ToString();

    // ---------- 42-B: İşlem Kayıtları hiyerarşisi ----------

    /// <summary>
    /// Senaryo: oinan@ (BM) yardımcı ekler, zacar@ (BM, yardımcı) Bulut Bilişim'de sınav oluşturur, hornek@ (Dekanlık, BM'de ders veriyor)
    /// Makine Öğrenmesi'nde sınav oluşturur + BM'de bir yönetim işlemi yapar, coz@ (EEM) kendi dersinde sınav oluşturur, Rektörlük
    /// Teknoloji Fakültesi bölümüne ait bir işlem yapar.
    /// </summary>
    private async Task<Dictionary<string, User>> AuditScenarioAsync()
    {
        var users = new Dictionary<string, User>();
        foreach (var login in new[] { "oinan", "zacar", "hornek", "fbasciftci", "coz", "akurt", "icinar" })
            users[login] = await UserAsync(login);
        users["rektorluk"] = await _db.Users.AsNoTracking().SingleAsync(u => u.Role == UserRole.Rektorluk);

        var cloud = await CourseAsync("3301767");
        var ml = await CourseAsync("3301571");
        var circuits = await _db.Courses.Where(c => c.Code == "3302101").OrderByDescending(c => c.Id).Select(c => c.Id).FirstAsync();
        Assert.True((await Get<CourseService>().AddAssistantAsync(cloud, users["zacar"].Id, users["oinan"].Id, UserRole.OgretimUyesi)).Ok);
        var exams = Get<IExamService>();
        Assert.Equal(CreateExamStatus.Created, (await exams.CreateExamAsync(cloud, ExamType.Vize, ExamFormat.CoktanSecmeli, users["zacar"].Id, UserRole.OgretimUyesi)).Status);
        Assert.Equal(CreateExamStatus.Created, (await exams.CreateExamAsync(ml, ExamType.Vize, ExamFormat.CoktanSecmeli, users["hornek"].Id, UserRole.Admin)).Status);

        var audit = Get<IAuditService>();
        var bm = await DepartmentAsync("BM");
        var eem = await DepartmentAsync("EEM");
        // Dekanlık'ın BM'deki yönetim işlemi ve Rektörlük'ün işlemi (üst kademeler) — başkan / Dekanlık görmemeli
        await audit.LogAsync(AuditAction.DepartmentUpdated, users["hornek"].Id, "42B-dekanlik-yonetim", AuditTargets.Department, bm, bm);
        await audit.LogAsync(AuditAction.UserUpdated, users["rektorluk"].Id, "42B-rektorluk", AuditTargets.Department, bm, bm);
        // EEM öğretim elemanının kendi bölümündeki işlemi
        await audit.LogAsync(AuditAction.ExamCreated, users["coz"].Id, "42B-eem", AuditTargets.Course, circuits, eem);
        return users;
    }

    private async Task<List<AuditLogRow>> RowsAsync(UserRole role, int userId, AuditLogFilter? filter = null) =>
        (await Get<IAuditService>().SearchAsync(filter ?? new AuditLogFilter(PageSize: 200), role, userId))!.Rows;

    [Fact]
    public async Task Gorev42B_department_head_sees_department_users_and_course_instructors_but_not_upper_levels()
    {
        var u = await AuditScenarioAsync();
        var head = u["fbasciftci"];
        var rows = await RowsAsync(UserRole.BolumBaskani, head.Id, new AuditLogFilter(PageSize: 200));

        // Bölüm kullanıcıları (sorumlu + yardımcı; yardımcının işlemi KENDİ kimliğiyle)
        Assert.Contains(rows, r => r.Action == AuditAction.AssistantAssigned && r.UserId == u["oinan"].Id);
        Assert.Contains(rows, r => r.Action == AuditAction.ExamCreated && r.UserId == u["zacar"].Id);
        // Bölüm dersi: Dekanlık hesabının ders verdiği BM dersindeki işlem görünür
        Assert.Contains(rows, r => r.Action == AuditAction.ExamCreated && r.UserId == u["hornek"].Id && r.Description.Contains("Makine Öğrenmesi"));
        // Üst kademeler ve başka bölüm görünmez
        Assert.DoesNotContain(rows, r => r.Description.Contains("42B-dekanlik-yonetim"));
        Assert.DoesNotContain(rows, r => r.Description.Contains("42B-rektorluk"));
        Assert.DoesNotContain(rows, r => r.Description.Contains("42B-eem"));
        Assert.DoesNotContain(rows, r => r.UserId == u["rektorluk"].Id || r.UserId == u["coz"].Id);

        // Bölüm/fakülte filtresiyle kapsam genişlemez; kullanıcı listesi aynı kapsam (Dekanlık hesabı ders verdiği için listede)
        var eem = await DepartmentAsync("EEM");
        var widened = await RowsAsync(UserRole.BolumBaskani, head.Id, new AuditLogFilter(DepartmentId: eem, FacultyId: 1, PageSize: 200));
        Assert.DoesNotContain(widened, r => r.Description.Contains("42B-eem"));
        var options = (await Get<IAuditService>().GetUserOptionsAsync(UserRole.BolumBaskani, head.Id))!.Select(o => o.Id).ToList();
        Assert.Contains(u["hornek"].Id, options);
        Assert.Contains(u["zacar"].Id, options);
        Assert.DoesNotContain(u["coz"].Id, options);
        Assert.DoesNotContain(u["rektorluk"].Id, options);

        // EEM başkanı BM'yi görmez, kendi öğretim elemanını görür
        var eemRows = await RowsAsync(UserRole.BolumBaskani, u["akurt"].Id);
        Assert.Contains(eemRows, r => r.Description.Contains("42B-eem"));
        Assert.DoesNotContain(eemRows, r => r.UserId == u["zacar"].Id || r.UserId == u["oinan"].Id);
    }

    [Fact]
    public async Task Gorev42B_dean_sees_whole_faculty_but_not_rectorate_and_rectorate_sees_all()
    {
        var u = await AuditScenarioAsync();
        var dean = await RowsAsync(UserRole.Admin, u["hornek"].Id);
        foreach (var login in new[] { "oinan", "zacar", "hornek", "coz" })
            Assert.Contains(dean, r => r.UserId == u[login].Id);
        Assert.Contains(dean, r => r.Description.Contains("42B-dekanlik-yonetim"));
        Assert.Contains(dean, r => r.Description.Contains("42B-eem"));
        Assert.DoesNotContain(dean, r => r.UserId == u["rektorluk"].Id);
        Assert.DoesNotContain(u["rektorluk"].Id, (await Get<IAuditService>().GetUserOptionsAsync(UserRole.Admin, u["hornek"].Id))!.Select(o => o.Id));

        var rector = await RowsAsync(UserRole.Rektorluk, u["rektorluk"].Id);
        foreach (var login in new[] { "oinan", "zacar", "hornek", "coz", "rektorluk" })
            Assert.Contains(rector, r => r.UserId == u[login].Id);

        // Öğretim elemanı (mevcut kural): kendi + dersindeki yardımcının o derse ait işlemleri
        var oinan = await RowsAsync(UserRole.OgretimUyesi, u["oinan"].Id);
        Assert.All(oinan, r => Assert.True(r.UserId == u["oinan"].Id || r.UserId == u["zacar"].Id));
        Assert.All(await RowsAsync(UserRole.OgretimUyesi, u["icinar"].Id), r => Assert.Equal(u["icinar"].Id, r.UserId));
    }

    [Fact]
    public async Task Gorev42B_excel_download_has_same_scope_as_screen()
    {
        var u = await AuditScenarioAsync();
        var audit = Get<IAuditService>();
        foreach (var (login, role) in new[] { ("fbasciftci", UserRole.BolumBaskani), ("hornek", UserRole.Admin), ("oinan", UserRole.OgretimUyesi) })
        {
            var screen = (await audit.SearchAsync(new AuditLogFilter(PageSize: 200), role, u[login].Id))!;
            var excel = (await audit.ExportRowsAsync(new AuditLogFilter(), role, u[login].Id))!;
            Assert.Equal(screen.TotalCount, excel.Count);
            Assert.Equal(screen.Rows.Select(r => r.Id), excel.Take(200).Select(r => r.Id));
        }

        // Gerçek HTTP: başkan Excel'i indirir; Excel'de Rektörlük / Dekanlık yönetim satırı yok
        var client = await LoginAsync("fbasciftci");
        var response = await client.GetAsync("/yonetim/islem-kayitlari/excel");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var book = new ClosedXML.Excel.XLWorkbook(await response.Content.ReadAsStreamAsync());
        var text = string.Join("\n", book.Worksheets.First().CellsUsed().Select(c => c.GetString()));
        Assert.DoesNotContain("42B-rektorluk", text);
        Assert.DoesNotContain("42B-dekanlik-yonetim", text);
        Assert.Contains("Makine Öğrenmesi", text);
    }
}
