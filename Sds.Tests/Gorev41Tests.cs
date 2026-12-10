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
using Sds.Web.Services.Reports;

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

    // ---------- 41-D: raporların Bölüm Başkanlığına gönderimi ----------

    private Task<ReportResult> DonemReportAsync(int courseId, User user, UserRole role) =>
        Get<ReportService>().BuildAsync(new ReportRequest(ReportKind.Donem, CourseId: courseId), user.Id, role);

    [Fact]
    public async Task Gorev41D_seed_spring_submitted_active_term_draft_and_reference_values_same()
    {
        var spring = await CourseAsync("3301767", year: "2025-2026");
        var active = await CourseAsync("3301767");
        Assert.Equal(ReportSubmissionStatus.Gonderildi, await ReportSubmissionService.StatusAsync(_db, spring));
        Assert.Equal(ReportSubmissionStatus.Taslak, await ReportSubmissionService.StatusAsync(_db, active));
        Assert.False(await _db.ReportSubmissions.AnyAsync(s => s.Course.AcademicTerm.IsActive));

        // Bölüm Raporu: 40 · 63,20 · %82,5 (aynı)
        var head = await UserAsync("fbasciftci");
        var springTerm = await _db.AcademicTerms.Where(t => t.Year == "2025-2026").Select(t => t.Id).SingleAsync();
        var bm = Assert.Single((await Get<Sds.Web.Services.Reports.DepartmentReportService>()
            .GetDepartmentReportAsync(null, springTerm, head.Id, UserRole.BolumBaskani)).Courses);
        Assert.Equal((40, 63.20m, 82.5m, true), (bm.StudentCount, bm.Mean, bm.PassRate, bm.Submitted));

        // Aktif dönemde (taslak) Bölüm Raporu: "Henüz gönderilmedi", sayı yok
        var activeReport = await Get<Sds.Web.Services.Reports.DepartmentReportService>().GetDepartmentReportAsync(null, null, head.Id, UserRole.BolumBaskani);
        Assert.All(activeReport.Courses, c => Assert.Equal(("Henüz gönderilmedi", (decimal?)null), (c.CompletedText, c.Mean)));

        // Taslak dersin raporu: başkan ve Dekanlık göremez; Dönem Değerlendirme açık değilken gönderilemez
        var oinan = await UserAsync("oinan");
        Assert.Equal(ReportStatus.Forbidden, (await DonemReportAsync(active, head, UserRole.BolumBaskani)).Status);
        var submit = await Get<ReportSubmissionService>().SubmitAsync(active, oinan.Id, UserRole.OgretimUyesi);
        Assert.False(submit.Ok);
        Assert.StartsWith("Dönem Değerlendirme henüz açılmadı", submit.Error);
    }

    [Fact]
    public async Task Gorev41D_revision_and_resubmit_flow_with_permissions_and_audit()
    {
        var service = Get<ReportSubmissionService>();
        var spring = await CourseAsync("3301767", year: "2025-2026");
        var oinan = await UserAsync("oinan");
        var zacar = await UserAsync("zacar");
        var head = await UserAsync("fbasciftci");
        var eemHead = await UserAsync("akurt");
        var dean = await UserAsync("hornek");

        // Gönderildi: başkan ve Dekanlık raporu alır (Dekanlık ders sayfası açamasa da Bölüm Raporu'ndan indirir)
        Assert.Equal(ReportStatus.Ok, (await DonemReportAsync(spring, head, UserRole.BolumBaskani)).Status);
        Assert.Equal(ReportStatus.Ok, (await DonemReportAsync(spring, dean, UserRole.Admin)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await DonemReportAsync(spring, eemHead, UserRole.BolumBaskani)).Status);

        // Revizyon: sadece dersin bölüm başkanı, not zorunlu
        Assert.False((await service.RequestRevisionAsync(spring, "Tablo eksik", oinan.Id, UserRole.OgretimUyesi)).Ok);
        Assert.False((await service.RequestRevisionAsync(spring, "Tablo eksik", eemHead.Id, UserRole.BolumBaskani)).Ok);
        Assert.False((await service.RequestRevisionAsync(spring, "  ", head.Id, UserRole.BolumBaskani)).Ok);
        Assert.False((await service.RequestRevisionAsync(spring, "Tablo eksik", dean.Id, UserRole.Admin)).Ok);
        Assert.True((await service.RequestRevisionAsync(spring, "ÖÇ3 yorumu eksik", head.Id, UserRole.BolumBaskani)).Ok);

        // Revizyon İstendi: başkan / Dekanlık artık göremez; Bölüm Raporu saymaz; öğretim elemanı notu görür
        Assert.Equal(ReportStatus.Forbidden, (await DonemReportAsync(spring, head, UserRole.BolumBaskani)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await DonemReportAsync(spring, dean, UserRole.Admin)).Status);
        Assert.Equal(ReportStatus.Ok, (await DonemReportAsync(spring, oinan, UserRole.OgretimUyesi)).Status);
        var view = (await service.GetAsync(spring, oinan.Id, UserRole.OgretimUyesi))!;
        Assert.Equal((ReportSubmissionStatus.RevizyonIstendi, "ÖÇ3 yorumu eksik", true, false), (view.Status, view.RevisionNote, view.CanSubmit, view.CanRequestRevision));
        Assert.Contains("BAŞÇİFTÇİ", view.RevisionBy);

        // Eğitmen olmayan gönderemez; yardımcı gönderebilir (ders + dönem bazında yardımcı)
        Assert.False((await service.SubmitAsync(spring, zacar.Id, UserRole.OgretimUyesi)).Ok);
        Assert.False((await service.SubmitAsync(spring, head.Id, UserRole.BolumBaskani)).Ok);
        _db.CourseInstructors.Add(new CourseInstructor { CourseId = spring, UserId = zacar.Id, Role = InstructorRole.Yardimci });
        await _db.SaveChangesAsync();
        Assert.True((await service.SubmitAsync(spring, zacar.Id, UserRole.OgretimUyesi)).Ok);
        Assert.False((await service.SubmitAsync(spring, oinan.Id, UserRole.OgretimUyesi)).Ok);   // zaten gönderildi

        var row = await _db.ReportSubmissions.AsNoTracking().SingleAsync(s => s.CourseId == spring);
        Assert.Equal((ReportSubmissionStatus.Gonderildi, zacar.Id, 2), (row.Status, row.SubmittedByUserId, row.SubmissionCount));
        Assert.Equal(ReportStatus.Ok, (await DonemReportAsync(spring, head, UserRole.BolumBaskani)).Status);

        // İşlem kayıtları: revizyon (başkan) + yeniden gönderme (yardımcının KENDİ kimliğiyle)
        var logs = await _db.AuditLogs.AsNoTracking().Where(a => a.TargetType == AuditTargets.Course && a.TargetId == spring
            && (a.Action == AuditAction.ReportRevisionRequested || a.Action == AuditAction.ReportResubmitted)).ToListAsync();
        Assert.Contains(logs, a => a.Action == AuditAction.ReportRevisionRequested && a.UserId == head.Id && a.Description.Contains("ÖÇ3 yorumu eksik"));
        Assert.Contains(logs, a => a.Action == AuditAction.ReportResubmitted && a.UserId == zacar.Id);
    }

    [Fact]
    public async Task Gorev41D_download_urls_are_blocked_on_server()
    {
        var spring = await CourseAsync("3301767", year: "2025-2026");
        var active = await CourseAsync("3301767");
        var head = await LoginAsync("fbasciftci");

        Assert.Equal(HttpStatusCode.OK, (await head.GetAsync($"/rapor/donem/pdf?ders={spring}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await head.GetAsync($"/dersler/{spring}/donem-analiz/excel")).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await head.GetAsync($"/rapor/ogrenme-ciktilari/excel?ders={active}")).StatusCode);

        // Revizyon istenince aynı adresler kapanır (URL ile de indirilemez)
        Assert.True((await Get<ReportSubmissionService>().RequestRevisionAsync(spring, "Tekrar kontrol", (await UserAsync("fbasciftci")).Id, UserRole.BolumBaskani)).Ok);
        Assert.NotEqual(HttpStatusCode.OK, (await head.GetAsync($"/rapor/donem/pdf?ders={spring}")).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await head.GetAsync($"/dersler/{spring}/donem-analiz/excel")).StatusCode);
        var exam = await _db.Exams.Where(e => e.CourseId == spring && e.ExamType == ExamType.Vize).Select(e => e.Id).SingleAsync();
        Assert.NotEqual(HttpStatusCode.OK, (await head.GetAsync($"/rapor/sinav/word?sinav={exam}")).StatusCode);

        // Eğitmen her zaman indirir
        var owner = await LoginAsync("oinan");
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/rapor/sinav/word?sinav={exam}")).StatusCode);
    }
}

/// <summary>Görev 41-C (madde 7): grup ağırlığı — saf kurallar (veritabanı yok).</summary>
public sealed class Gorev41PlanGroupTests
{
    private static PlanComponent P(ExamType type, int weight, int sequence = 1) => new(type, sequence, weight);

    [Fact]
    public void Example_plan_from_document_groups_70_20_10_times_40_and_final_60()
    {
        // Ara grubu: sınav %70, proje %20, kısa sınav %10 → grup × %40; Final grubu × %60
        PlanComponent[] plan = [P(ExamType.Vize, 28), P(ExamType.Proje, 8), P(ExamType.KisaSinav, 4), P(ExamType.Final, 60)];
        Assert.Empty(AssessmentPlans.Validate(plan));
        var groups = AssessmentPlans.Groups(plan);
        Assert.Equal([(PlanGroup.AraSinav, 40), (PlanGroup.Final, 60)], groups.Select(g => (g.Group, g.WeightPercent)));
        Assert.Equal([70m, 10m, 20m], groups[0].Shares.Select(s => s.InGroupPercent));     // sıra: Ara Sınav, Kısa Sınav, Proje
        Assert.Equal([100m], groups[1].Shares.Select(s => s.InGroupPercent));
        Assert.Equal("Ara Sınav grubu %40 (Ara Sınav %70 · Kısa Sınav 1 %10 · Proje %20) · Final grubu %60 (Final %100)", AssessmentPlans.DescribeGroups(plan));

        // Grup hesabı = düz hesap: 40 × (0,7×80 + 0,1×50 + 0,2×90) + 60 × 70 → 40 × 0,79 + 42 = 31,6 + 42 = 73,6
        var scores = new Dictionary<ExamSlot, decimal>
        {
            [new(ExamType.Vize, 1)] = 80, [new(ExamType.KisaSinav, 1)] = 50, [new(ExamType.Proje, 1)] = 90, [new(ExamType.Final, 1)] = 70
        };
        Assert.Equal(73.6m, AssessmentPlans.GroupedScore(plan, scores));
        Assert.Equal(plan.Sum(p => p.WeightPercent * scores[p.Slot]) / 100m, AssessmentPlans.GroupedScore(plan, scores));
    }

    public static TheoryData<PlanComponent[]> ExistingPlans => new()
    {
        { [P(ExamType.Vize, 40), P(ExamType.Final, 60)] },                                                   // varsayılan
        { [P(ExamType.Vize, 30), P(ExamType.KisaSinav, 10), P(ExamType.Proje, 20), P(ExamType.Final, 40)] }, // demo Veri Bilimi
        { [P(ExamType.Final, 100)] }                                                                        // demo Devre Analizi
    };

    [Theory]
    [MemberData(nameof(ExistingPlans))]
    public void Existing_plans_convert_without_changing_weights(PlanComponent[] plan)
    {
        Assert.Empty(AssessmentPlans.Validate(plan));
        var groups = AssessmentPlans.Groups(plan);
        Assert.Equal(100, groups.Sum(g => g.WeightPercent));                       // gruplar toplamı %100
        Assert.All(groups, g => Assert.Equal(100m, g.Shares.Sum(s => s.InGroupPercent)));   // grup içi toplam %100
        Assert.All(plan, p => Assert.Equal(p.Component == ExamType.Final ? PlanGroup.Final : PlanGroup.AraSinav, AssessmentPlans.GroupOf(p.Component)));
        // Satırların dönem notuna katkısı aynı (dönüşüm saklanan veriyi değiştirmez)
        Assert.Equal(plan.OrderBy(p => p.Label), groups.SelectMany(g => g.Shares).Select(s => s.Item).OrderBy(p => p.Label));
    }

    [Fact]
    public void Veri_Bilimi_in_group_shares_are_shown_and_sum_to_100()
    {
        var groups = AssessmentPlans.Groups([P(ExamType.Vize, 30), P(ExamType.KisaSinav, 10), P(ExamType.Proje, 20), P(ExamType.Final, 40)]);
        Assert.Equal([50m, 16.67m, 33.33m], groups[0].Shares.Select(s => s.InGroupPercent));
        Assert.Equal(60, groups[0].WeightPercent);
        Assert.Equal(40, groups[1].WeightPercent);
        Assert.Equal(Assert.Single(groups[1].Shares).Item.Component, ExamType.Final);
    }

    [Fact]
    public void Bonus_cap_message_is_explicit() =>
        Assert.Equal("2 öğrencinin notu 100'ü aşacağı için 100 ile sınırlandı (bonus nihai notu 100'ün üstüne çıkaramaz).",
            GradeAdjustmentService.CapMessage(2, 100));
}
