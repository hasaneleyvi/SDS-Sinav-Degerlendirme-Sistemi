using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;
using Sds.Web.Services.Reports;

namespace Sds.Tests;

/// <summary>
/// Faz 4: GERÇEK açılış verisi (SeedData; test sunucusu, ortam "Testing", geçici veritabanı, SampleFiles/Demo-Veri dosyaları).
/// Sunum için temiz demo: tek optik şablon (Fakülte Formu), aktif dönemde Bulut Bilişim boş, geçmiş dönem referans değerleri aynı,
/// MÜDEK eyleminin etkisi görünür (%61,8 → %86,8), Fakülte Raporu'nda iki bölüm dolu.
/// </summary>
public sealed class Faz4DemoDataTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"sds-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;

    public Faz4DemoDataTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}");
        });
        _scope = _factory.Services.CreateScope();   // sunucu açılır → migration + SeedData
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

    private Task<int> UserIdAsync(string email) => _db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();

    private Task<int> CourseIdAsync(string code, string year, Semester semester) =>
        _db.Courses.Where(c => c.Code == code && c.AcademicTerm.Year == year && c.AcademicTerm.Semester == semester).Select(c => c.Id).SingleAsync();

    [Fact]
    public async Task Only_faculty_form_template_exists_and_is_default()
    {
        var templates = await _db.OptikTemplates.AsNoTracking().ToListAsync();

        var template = Assert.Single(templates);
        Assert.Equal((OptikTemplateStore.FacultyName, true, true), (template.Name, template.IsDefault, template.IsActive));
        // Geçmiş dönem sınavları da bu şablonla okundu
        Assert.All(await _db.Exams.AsNoTracking().Include(e => e.OptikFormSetting).ToListAsync(),
            e => Assert.Equal(template.Id, e.OptikFormSetting!.OptikTemplateId));
    }

    [Fact]
    public async Task Active_term_cloud_computing_has_no_exam_for_live_demo()
    {
        var activeCloud = await CourseIdAsync("3301767", "2026-2027", Semester.Guz);

        Assert.False(await _db.Exams.AnyAsync(e => e.CourseId == activeCloud));
        // Aktif dönemde hiçbir derste sınav yok (sunumda Hoca dosyalarıyla canlı girilecek)
        Assert.False(await _db.Exams.AnyAsync(e => e.Course.AcademicTerm.IsActive));
    }

    [Fact]
    public async Task Past_term_reference_values_are_unchanged()
    {
        var saydogan = await UserIdAsync("saydogan@selcuk.edu.tr");
        var analysis = Get<TermAnalysisService>();

        var spring = await analysis.GetAnalysisAsync(await CourseIdAsync("3301767", "2025-2026", Semester.Bahar), saydogan, UserRole.OgretimUyesi);
        Assert.Equal((63.20m, 82.5m), (spring.Summary.Mean, spring.Summary.PassRate));
        Assert.Equal([88.2m, 88.2m, 86.8m], spring.Outcomes.Select(o => o.Rate!.Value));

        var autumn = await analysis.GetAnalysisAsync(await CourseIdAsync("3301767", "2024-2025", Semester.Guz), saydogan, UserRole.OgretimUyesi);
        Assert.Equal((62.00m, 85.0m), (autumn.Summary.Mean, autumn.Summary.PassRate));
        // Faz 4: Güz'de ÖÇ3 sadece 17, 20, 23. sorularla ölçüldü (sadece soru ↔ ÖÇ ilişkisi; puanlar aynı)
        Assert.Equal([88.2m, 93.4m, 61.8m], autumn.Outcomes.Select(o => o.Rate!.Value));

        // Bahar Ara Sınav: ortalama 62,74, Ahmet Yılmaz 72, Ayşe Demir 52
        var vize = await _db.Exams.AsNoTracking()
            .SingleAsync(e => e.Course.Code == "3301767" && e.Course.AcademicTerm.Year == "2025-2026" && e.ExamType == ExamType.Vize);
        var scores = await Get<IScoringService>().GetScoresAsync(vize.Id, saydogan, UserRole.OgretimUyesi);
        var rows = scores.Rows.ToDictionary(r => r.StudentNumber);
        Assert.Equal((72m, 52m), (rows["233011001"].DisplayScore, rows["233011002"].DisplayScore));
        Assert.Equal(62.74m, new StatisticsService().Calculate(scores.Rows).Mean);
    }

    [Fact]
    public async Task Improvement_action_effect_is_visible()
    {
        var saydogan = await UserIdAsync("saydogan@selcuk.edu.tr");
        var activeCloud = await CourseIdAsync("3301767", "2026-2027", Semester.Guz);

        var row = Assert.Single((await Get<ContinuousImprovementService>().GetPageAsync(activeCloud, saydogan, UserRole.OgretimUyesi)).Rows);

        Assert.Equal(("2024-2025 Güz", "2025-2026 Bahar", "ÖÇ3", "17, 20, 23"), (row.DecisionTerm, row.ApplyTerm, row.OutcomeCode, row.QuestionNos));
        Assert.Equal(ImprovementActionStatus.Uygulandi, row.Status);
        var e = row.Effect;
        Assert.Equal((61.8m, 47, 76, 86.8m, 66, 76, 25.0m),
            (e.Before, e.BeforeSuccessful, e.BeforeTotal, e.After, e.AfterSuccessful, e.AfterTotal, e.Difference));
    }

    [Fact]
    public async Task Faculty_report_has_two_departments_with_completed_courses_in_spring()
    {
        var dean = await UserIdAsync("hkaplan@selcuk.edu.tr");
        var spring = await _db.AcademicTerms.Where(t => t.Year == "2025-2026" && t.Semester == Semester.Bahar).Select(t => t.Id).SingleAsync();

        var report = await Get<DepartmentReportService>().GetFacultyReportAsync(spring, dean, UserRole.Admin);

        var bm = report.Departments.Single(d => d.Code == "BM");
        var eem = report.Departments.Single(d => d.Code == "EEM");
        Assert.Equal((1, 1, 63.20m, 82.5m), (bm.CourseCount, bm.CompletedCount, bm.Mean, bm.PassRate));
        // Faz 4: EEM Devre Analizi (tek Final %100, optik-final-ornek.txt) — 38 giren, 2 girmedi (0)
        Assert.Equal((1, 1), (eem.CourseCount, eem.CompletedCount));
        Assert.Equal((65.60m, 87.5m), (eem.Mean, eem.PassRate));   // 2624 / 40; FF olmayan 35 / 40
    }

    [Fact]
    public async Task Demo_names_are_clean()
    {
        // Test amaçlı ad ("deneme", "test", "asdf") yok
        var texts = await _db.Users.Select(u => u.FullName).ToListAsync();
        texts.AddRange(await _db.Courses.Select(c => c.Name).ToListAsync());
        texts.AddRange(await _db.Students.Select(s => s.FullName).ToListAsync());
        texts.AddRange(await _db.Departments.Select(d => d.Name).ToListAsync());
        texts.AddRange(await _db.LearningOutcomes.Select(o => o.Text).ToListAsync());
        foreach (var bad in new[] { "deneme", "test", "asdf", "xxx" })
            Assert.DoesNotContain(texts, t => t.Contains(bad, StringComparison.OrdinalIgnoreCase));
        // Tekrar eden öğrenci / ders kaydı yok
        Assert.Equal(await _db.Students.CountAsync(), await _db.Students.Select(s => s.StudentNumber).Distinct().CountAsync());
        Assert.Equal(await _db.Courses.CountAsync(), await _db.Courses.Select(c => new { c.Code, c.AcademicTermId }).Distinct().CountAsync());
    }
}
