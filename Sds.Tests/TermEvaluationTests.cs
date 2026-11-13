using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Dönem değerlendirmesi uçtan uca: demo geçmiş dönem (Vize + Final, örnek dosyalar) servislerle girilir, dönem kapatılır.
/// Beklenen değerler SampleFiles/README.md'deki elle (koddan bağımsız) hesaplanan değerlerdir.
/// </summary>
public sealed class TermEvaluationTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;
    private readonly AcademicTerm _pastTerm;
    private readonly AcademicTerm _activeTerm;
    private readonly int _courseId;
    private readonly int _ownerId;
    private readonly int _otherId;
    private readonly int _headId;

    public TermEvaluationTests()
    {
        _connection.Open();
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));
        services.AddScoped<CourseService>();
        services.AddScoped<IExamService, ExamService>();
        services.AddScoped<IOptikParser, OptikParser>();
        services.AddScoped<IClassListReader, ClassListReader>();
        services.AddScoped<IExamFileService, ExamFileService>();
        services.AddScoped<IAnswerKeyService, AnswerKeyService>();
        services.AddScoped<IScoringService, ScoringService>();
        services.AddScoped<IMatchingService, MatchingService>();
        services.AddScoped<ILearningOutcomeService, LearningOutcomeService>();
        services.AddScoped<IGradeAdjustmentService, GradeAdjustmentService>();
        services.AddScoped<TermService>();
        services.AddScoped<GradingRuleService>();
        services.AddScoped<TermEvaluationService>();
        services.AddScoped<AssessmentPlanService>();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _db.Database.EnsureCreated();

        // Demo ile aynı: sınavlar girilirken geçmiş dönem aktif, sonra kapanır
        _pastTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar, IsActive = true };
        _activeTerm = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = false };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var other = new User { Email = "b@test", FullName = "Başka", EmployeeNumber = "2", Role = Role, PasswordHash = "x" };
        var head = new User { Email = "c@test", FullName = "Başkan", EmployeeNumber = "3", Role = UserRole.BolumBaskani, PasswordHash = "x" };
        var dept = TestDepartments.New();
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = _pastTerm, EducationType = EducationType.Normal, ClassLevel = 4, Department = dept };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        _db.AddRange(_activeTerm, owner, other, head, course);
        _db.GradingRules.AddRange(
            GradingRuleService.CreateRule(_pastTerm, GradeRules.Default),
            GradingRuleService.CreateRule(_activeTerm, GradeRules.Default));
        _db.OptikFormSettings.Add(new OptikFormSetting
        {
            StudentNoStart = 0, StudentNoLength = 9, ExamTypeStart = 9,
            NameStart = 10, NameLength = 30, AnswersStart = 40, AnswersLength = 26, BookletInFirstChar = true
        });
        head.Department = dept;
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, dept, head);
        (_courseId, _ownerId, _otherId, _headId) = (course.Id, owner.Id, other.Id, head.Id);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
        _connection.Dispose();
    }

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    private static string SampleDir => Path.Combine(AppContext.BaseDirectory, "SampleFiles");

    private async Task CloseTermAsync()
    {
        await Get<TermService>().SetActiveAsync(_activeTerm.Id, UserRole.Admin);
        _db.ChangeTracker.Clear();
    }

    private async Task SeedVizeAndFinalAsync()
    {
        await DemoPastTermSeeder.CreateCompletedVizeAsync(_scope.ServiceProvider, _courseId, _ownerId, SampleDir);
        await DemoPastTermSeeder.CreateCompletedFinalAsync(_scope.ServiceProvider, _courseId, _ownerId, SampleDir);
    }

    [Fact]
    public async Task Demo_past_term_matches_expected_values_in_readme()
    {
        await SeedVizeAndFinalAsync();
        await CloseTermAsync();

        var result = await Get<TermEvaluationService>().GetEvaluationAsync(_courseId, _ownerId, Role);

        Assert.True(result.Ok, result.Status.ToString());
        Assert.True(result.Course!.IsReadOnly);                 // kapalı dönemde de görüntülenir
        Assert.Equal([ExamType.Vize, ExamType.Final], result.Plan.Select(p => p.Component));   // varsayılan plan: Ara Sınav 40 + Final 60
        Assert.False(result.IsCustomPlan);
        Assert.Equal(40, result.StudentCount);
        Assert.Equal(63.20m, result.ClassAverage);
        Assert.Equal(82.5m, result.SuccessRate);

        var rows = result.Rows.ToDictionary(r => r.StudentNumber);
        void Expect(string no, string name, decimal? midterm, decimal? final, decimal average, string letter)
        {
            var row = rows[no];
            Assert.Equal(name, row.FullName);
            Assert.Equal(midterm, row.Cells[0].Score);
            Assert.Equal(final, row.Cells[1].Score);
            Assert.Equal(average, row.Average);
            Assert.Equal(letter, row.Letter);
        }
        Expect("233011001", "Ahmet Yılmaz", 72, 88, 81.60m, "BA");
        Expect("233011002", "Ayşe Demir", 52, 60, 56.80m, "DC");
        Expect("233011004", "Fatma Şahin", 88, 96, 92.80m, "AA");
        Expect("233011007", "Emre Aydın", 52, 48, 49.60m, "FF");          // yuvarlansa 50 → DC olurdu
        Expect("233011014", "Hatice Kara", 72, null, 28.80m, "FF");       // Final'e girmedi
        Expect("233011017", "Hüseyin Özkan", 84, 88, 86.40m, "BA");       // Vize'de hatalı numara (önerilen eşleşme)
        Expect("233011029", "İrem Özçelik", null, null, 0m, "FF");        // iki sınava da girmedi
        Expect("233011036", "Volkan Güler", 80, 96, 89.60m, "AA");
        Assert.True(rows["233011014"].Cells[1].Absent);
        // Görev 23-A: plana göre hesapta demo değerleri birebir aynı
        Assert.Equal(33.60m, rows["233011008"].Average);                  // Elif Özdemir
        Assert.Equal("FF", rows["233011008"].Letter);
    }

    [Fact]
    public async Task Adjusted_score_from_step_4_is_used()
    {
        await SeedVizeAndFinalAsync();
        // Final'de Ahmet'e +5 bonus (Adım 4): Final 88 → 93, ortalama 28,8 + 55,8 = 84,60
        var finalId = await _db.Exams.Where(e => e.ExamType == ExamType.Final).Select(e => e.Id).SingleAsync();
        Assert.True((await Get<IGradeAdjustmentService>().AddBonusAsync(finalId, 5, ["233011001"], _ownerId, Role, "Bonus gerekçesi")).Ok);
        _db.ChangeTracker.Clear();

        var result = await Get<TermEvaluationService>().GetEvaluationAsync(_courseId, _ownerId, Role);

        var ahmet = result.Rows.Single(r => r.StudentNumber == "233011001");
        Assert.Equal(93m, ahmet.Cells[1].Score);
        Assert.Equal(84.60m, ahmet.Average);
    }

    [Fact]
    public async Task Head_of_department_can_view_other_instructor_cannot()
    {
        await SeedVizeAndFinalAsync();
        await CloseTermAsync();
        var service = Get<TermEvaluationService>();

        Assert.True((await service.GetEvaluationAsync(_courseId, _headId, UserRole.BolumBaskani)).Ok);

        var other = await service.GetEvaluationAsync(_courseId, _otherId, Role);
        Assert.Equal(TermEvaluationStatus.Forbidden, other.Status);
        Assert.Empty(other.Rows);
        Assert.Equal(TermEvaluationStatus.Forbidden, (await service.GetEvaluationAsync(_courseId, _otherId, UserRole.Admin)).Status);
        Assert.Equal(TermEvaluationStatus.NotFound, (await service.GetEvaluationAsync(999, _ownerId, Role)).Status);
    }

    [Fact]
    public async Task Not_available_with_only_midterm()
    {
        await DemoPastTermSeeder.CreateCompletedVizeAsync(_scope.ServiceProvider, _courseId, _ownerId, SampleDir);

        var result = await Get<TermEvaluationService>().GetEvaluationAsync(_courseId, _ownerId, Role);

        Assert.Equal(TermEvaluationStatus.NotAvailable, result.Status);
        Assert.Empty(result.Rows);
    }

    [Fact]
    public async Task Closed_term_uses_its_own_rule_and_rule_cannot_change()
    {
        await SeedVizeAndFinalAsync();
        await CloseTermAsync();
        var rules = Get<GradingRuleService>();
        var changed = GradeRules.Default with { Plan = [new(ExamType.Vize, 1, 50), new(ExamType.Final, 1, 50)] };

        // Geçmiş dönemin kuralı değiştirilemez; aktif dönemin kuralı değişse de geçmiş harfler aynı kalır
        Assert.Equal(GradingRuleStatus.TermClosed, (await rules.SaveRuleAsync(_pastTerm.Id, changed, UserRole.Admin)).Status);
        Assert.True((await rules.SaveRuleAsync(_activeTerm.Id, changed, UserRole.Admin)).Ok);
        _db.ChangeTracker.Clear();

        var result = await Get<TermEvaluationService>().GetEvaluationAsync(_courseId, _ownerId, Role);
        Assert.Equal([40, 60], result.Plan.Select(p => p.WeightPercent));
        Assert.Equal(81.60m, result.Rows.Single(r => r.StudentNumber == "233011001").Average);
        Assert.Equal(63.20m, result.ClassAverage);
        Assert.Equal(82.5m, result.SuccessRate);

        // Arşiv: kapalı dönemde derse özel plan da oluşturulamaz (sonuçlar değişmez)
        var plan = await Get<AssessmentPlanService>().SaveCoursePlanAsync(_courseId,
            [new(ExamType.Vize, 1, 50), new(ExamType.Final, 1, 50)], _ownerId, Role);
        Assert.Equal(CoursePlanStatus.TermClosed, plan.Status);
    }

    [Fact]
    public async Task Course_plan_drives_evaluation_and_missing_component_locks_it()
    {
        await SeedVizeAndFinalAsync();
        var plans = Get<AssessmentPlanService>();
        var evaluation = Get<TermEvaluationService>();

        // Proje eklendi ama sınavı yok → Dönem Değerlendirme kapalı, eksik bileşen adıyla
        Assert.True((await plans.SaveCoursePlanAsync(_courseId,
            [new(ExamType.Vize, 1, 30), new(ExamType.Proje, 1, 20), new(ExamType.Final, 1, 50)], _ownerId, Role)).Ok);
        _db.ChangeTracker.Clear();
        var locked = await evaluation.GetEvaluationAsync(_courseId, _ownerId, Role);
        Assert.Equal(TermEvaluationStatus.NotAvailable, locked.Status);
        Assert.Equal(["Proje"], locked.Missing);
        Assert.Empty(locked.Rows);

        // Ara Sınav 50 + Final 50: Ahmet 72 × 0,5 + 88 × 0,5 = 80,00 (BA); Emre 52 × 0,5 + 48 × 0,5 = 50,00 (DC)
        Assert.True((await plans.SaveCoursePlanAsync(_courseId,
            [new(ExamType.Vize, 1, 50), new(ExamType.Final, 1, 50)], _ownerId, Role)).Ok);
        _db.ChangeTracker.Clear();
        var result = await evaluation.GetEvaluationAsync(_courseId, _ownerId, Role);
        Assert.True(result.Ok, result.Status.ToString());
        Assert.True(result.IsCustomPlan);
        var rows = result.Rows.ToDictionary(r => r.StudentNumber);
        Assert.Equal(80.00m, rows["233011001"].Average);
        Assert.Equal("BA", rows["233011001"].Letter);
        Assert.Equal(50.00m, rows["233011007"].Average);
        Assert.Equal("DC", rows["233011007"].Letter);

        // Varsayılana dönünce demo değerleri birebir geri gelir
        Assert.True((await plans.ResetToDefaultAsync(_courseId, _ownerId, Role)).Ok);
        _db.ChangeTracker.Clear();
        result = await evaluation.GetEvaluationAsync(_courseId, _ownerId, Role);
        Assert.False(result.IsCustomPlan);
        Assert.Equal(81.60m, result.Rows.Single(r => r.StudentNumber == "233011001").Average);
        Assert.Equal(63.20m, result.ClassAverage);
    }
}
