using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 28-C: Sürekli iyileştirme (MÜDEK, Yönerge §5). Demo ile aynı veri: 2024-2025 Güz (ters dosyalar, eski ÖÇ3 metni) ve 2025-2026 Bahar
/// Bulut Bilişim; aktif dönem 2026-2027 Güz (sınavsız). Etki = karar dönemi ÖÇ başarısı → uygulama dönemi ÖÇ başarısı (Dönem Analiz Raporu hesabı).
/// </summary>
public sealed class ContinuousImprovementTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;
    private readonly AcademicTerm _olderTerm;
    private readonly AcademicTerm _pastTerm;
    private readonly AcademicTerm _activeTerm;
    private readonly AcademicTerm _futureTerm;
    private readonly int _olderCourseId;
    private readonly int _pastCourseId;
    private readonly int _activeCourseId;
    private readonly int _ownerId;
    private readonly int _otherId;
    private readonly int _headId;
    private readonly int _adminId;

    static ContinuousImprovementTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public ContinuousImprovementTests()
    {
        _connection.Open();
        var services = new ServiceCollection();
        services.AddLogging();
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
        services.AddScoped<IStatisticsService, StatisticsService>();
        services.AddScoped<IQuestionAnalysisService, QuestionAnalysisService>();
        services.AddScoped<IExamReportService, ExamReportService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<TermService>();
        services.AddScoped<GradingRuleService>();
        services.AddScoped<TermEvaluationService>();
        services.AddScoped<AssessmentPlanService>();
        services.AddScoped<TermAnalysisService>();
        services.AddScoped<AnonymizationService>();
        services.AddScoped<AiRequestLogService>();
        services.AddSingleton<IAiService, DemoAiService>();
        services.AddScoped<IImprovementService, ImprovementService>();
        services.AddScoped<ContinuousImprovementService>();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _db.Database.EnsureCreated();

        _olderTerm = new AcademicTerm { Year = "2024-2025", Semester = Semester.Guz };
        _pastTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar };
        _activeTerm = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        _futureTerm = new AcademicTerm { Year = "2026-2027", Semester = Semester.Bahar };
        var owner = new User { Email = "a@test", FullName = "Dr. Öğr. Üyesi Şükrü Aydoğan", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var other = new User { Email = "b@test", FullName = "Başka", EmployeeNumber = "2", Role = Role, PasswordHash = "x" };
        var head = new User { Email = "c@test", FullName = "Başkan", EmployeeNumber = "3", Role = UserRole.BolumBaskani, PasswordHash = "x" };
        var admin = new User { Email = "d@test", FullName = "Dekan", EmployeeNumber = "4", Role = UserRole.Admin, PasswordHash = "x" };
        var dept = TestDepartments.New();
        head.Department = dept;
        Course NewCourse(AcademicTerm term)
        {
            var c = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 4, Department = dept };
            c.CourseInstructors.Add(new CourseInstructor { Course = c, User = owner });
            return c;
        }
        var older = NewCourse(_olderTerm);
        var past = NewCourse(_pastTerm);
        var active = NewCourse(_activeTerm);
        _db.AddRange(_futureTerm, owner, other, head, admin, older, past, active);
        foreach (var t in new[] { _olderTerm, _pastTerm, _activeTerm, _futureTerm })
            _db.GradingRules.Add(GradingRuleService.CreateRule(t, GradeRules.Default));
        _db.OptikFormSettings.Add(OptikTemplateStore.FacultyLayout());   // Faz 4: örnek dosyalar Fakülte Formu düzeninde
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, dept, head);
        (_olderCourseId, _pastCourseId, _activeCourseId) = (older.Id, past.Id, active.Id);
        (_ownerId, _otherId, _headId, _adminId) = (owner.Id, other.Id, head.Id, admin.Id);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
        _connection.Dispose();
    }

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();
    private ContinuousImprovementService Service => Get<ContinuousImprovementService>();
    private static string SampleDir => TestSamples.DemoDir;

    private async Task ActivateAsync(AcademicTerm term)
    {
        await Get<TermService>().SetActiveAsync(term.Id, UserRole.Admin);
        _db.ChangeTracker.Clear();
    }

    /// <summary>
    /// Demo ile aynı (SeedData): Güz ters dosyalar + eski ÖÇ3 + Faz 4 Güz ÖÇ eşleştirmesi (ÖÇ3 = 17, 20, 23), Bahar normal dosyalar.
    /// Bahar Ara Sınav Id'si döner.
    /// </summary>
    private async Task<int> SeedAsync()
    {
        var sp = _scope.ServiceProvider;
        await ActivateAsync(_olderTerm);
        await DemoPastTermSeeder.CreateOlderTermExamsAsync(sp, _olderCourseId, _ownerId, SampleDir);
        await ActivateAsync(_pastTerm);
        var vize = await DemoPastTermSeeder.CreateCompletedVizeAsync(sp, _pastCourseId, _ownerId, SampleDir);
        await DemoPastTermSeeder.CreateCompletedFinalAsync(sp, _pastCourseId, _ownerId, SampleDir);
        await ActivateAsync(_activeTerm);
        return vize;
    }

    private ImprovementActionForm Form(int decisionCourseId, int applyTermId, string? code = "ÖÇ3", string text = "ÖÇ3 için mimari örneği eklenecek.") =>
        new(text, code, "17, 18", decisionCourseId, applyTermId, ImprovementActionStatus.Planlandi, "Dr. Öğr. Üyesi Şükrü Aydoğan", null);

    [Fact]
    public async Task Seed_action_effect_equals_term_analysis_outcome_rates()
    {
        await SeedAsync();
        // SeedData ile aynı eylem: 2024-2025 Güz kararı, 2025-2026 Bahar'da uygulandı (aktif dönemin dersinden eklenir)
        var added = await Service.AddAsync(_activeCourseId, Form(_olderCourseId, _pastTerm.Id) with { Status = ImprovementActionStatus.Uygulandi }, _ownerId, Role);
        Assert.True(added.Ok, string.Join(" ", added.Errors));

        var row = Assert.Single((await Service.GetPageAsync(_activeCourseId, _ownerId, Role)).Rows);
        Assert.Equal(("2024-2025 Güz", "2025-2026 Bahar", "ÖÇ3"), (row.DecisionTerm, row.ApplyTerm, row.OutcomeCode));
        var effect = row.Effect;
        // Faz 4 (MÜDEK, Yönerge §5): etki GÖRÜNÜR — önce %61,8 (47/76; Güz'de ÖÇ3 sadece 17, 20, 23. sorularla ölçüldü)
        // → sonra %86,8 (66/76), fark +25,0. (Faz 4 öncesi: %86,8 → %86,8, fark 0.)
        Assert.Equal((61.8m, 47, 76, 86.8m, 66, 76, 25.0m),
            (effect.Before, effect.BeforeSuccessful, effect.BeforeTotal, effect.After, effect.AfterSuccessful, effect.AfterTotal, effect.Difference));
        // ÖÇ3 metni iki dönemde farklı (Görev 23-C/24 demosu) → belirtilir
        Assert.Equal($"ÖÇ3 tanımı değişti: \"{DemoPastTermSeeder.OlderOutcomeTexts[2]}\" → \"{DemoPastTermSeeder.OutcomeTexts[2]}\"", effect.DefinitionChange);

        // Sayılar Dönem Analiz Raporu ile aynı (aynı hesap) ve mevcut değerler değişmedi (ÖÇ1 %88,2 · ÖÇ2 %88,2 · ÖÇ3 %86,8; ortalama 63,20)
        var spring = await Get<TermAnalysisService>().GetAnalysisAsync(_pastCourseId, _ownerId, Role);
        var autumn = await Get<TermAnalysisService>().GetAnalysisAsync(_olderCourseId, _ownerId, Role);
        Assert.Equal(spring.Outcomes.Single(o => o.Code == "ÖÇ3").Rate, effect.After);
        Assert.Equal(autumn.Outcomes.Single(o => o.Code == "ÖÇ3").Rate, effect.Before);
        Assert.Equal([88.2m, 88.2m, 86.8m], spring.Outcomes.Select(o => o.Rate!.Value));
        Assert.Equal(63.20m, spring.Summary.Mean);
        // Güz'de sadece soru ↔ ÖÇ ilişkisi değişti: dönem ortalaması 62,00 / %85,0 aynı; ÖÇ1 aynı, ÖÇ2 %93,4, ÖÇ3 %61,8
        Assert.Equal((62.00m, 85.0m), (autumn.Summary.Mean, autumn.Summary.PassRate));
        Assert.Equal([88.2m, 93.4m, 61.8m], autumn.Outcomes.Select(o => o.Rate!.Value));
    }

    [Fact]
    public async Task Not_measured_yet_when_apply_term_has_no_data()
    {
        await SeedAsync();
        // Aktif dönemde (2026-2027 Güz) dersin kaydı var ama tamamlanmış sınav yok; 2026-2027 Bahar'da kayıt yok
        Assert.True((await Service.AddAsync(_activeCourseId, Form(_pastCourseId, _activeTerm.Id), _ownerId, Role)).Ok);
        Assert.True((await Service.AddAsync(_activeCourseId, Form(_pastCourseId, _futureTerm.Id, "ÖÇ1"), _ownerId, Role)).Ok);
        Assert.True((await Service.AddAsync(_activeCourseId, Form(_pastCourseId, _activeTerm.Id, null), _ownerId, Role)).Ok);

        var rows = (await Service.GetPageAsync(_activeCourseId, _ownerId, Role)).Rows;
        var active = rows.Single(r => r.ApplyTermId == _activeTerm.Id && r.OutcomeCode == "ÖÇ3").Effect;
        Assert.Equal((86.8m, (decimal?)null), (active.Before!.Value, active.After));
        Assert.StartsWith(ContinuousImprovementService.NotMeasuredYet, active.Note);
        Assert.Contains("kaydı yok", rows.Single(r => r.ApplyTermId == _futureTerm.Id).Effect.Note);
        Assert.Contains("Çıktı seçilmedi", rows.Single(r => r.OutcomeCode is null).Effect.Note);
    }

    [Fact]
    public async Task Validation_rules()
    {
        await SeedAsync();
        Assert.Contains("boş olamaz", (await Service.AddAsync(_activeCourseId, Form(_pastCourseId, _activeTerm.Id, text: " "), _ownerId, Role)).Errors.Single());
        Assert.Contains("karar döneminden önce", (await Service.AddAsync(_activeCourseId, Form(_pastCourseId, _olderTerm.Id), _ownerId, Role)).Errors.Single());
        Assert.Contains("öğrenme çıktısı değil", (await Service.AddAsync(_activeCourseId, Form(_pastCourseId, _activeTerm.Id, "ÖÇ9"), _ownerId, Role)).Errors.Single());
        Assert.Contains("soru numaraları", (await Service.AddAsync(_activeCourseId, Form(_pastCourseId, _activeTerm.Id) with { QuestionNos = "S2 ve S9" }, _ownerId, Role)).Errors.Single());
        Assert.False(await _db.ImprovementActions.AnyAsync());
    }

    [Fact]
    public async Task Permissions_and_audit()
    {
        await SeedAsync();
        Assert.True((await Service.AddAsync(_activeCourseId, Form(_olderCourseId, _pastTerm.Id), _ownerId, Role)).Ok);
        var id = (await _db.ImprovementActions.SingleAsync()).Id;

        // Kapalı dönemin ders sayfasından eklenemez; başka hoca göremez; başkan ve Dekanlık sadece görür
        Assert.Equal(TermClosedText.Message, Assert.Single((await Service.AddAsync(_pastCourseId, Form(_olderCourseId, _pastTerm.Id), _ownerId, Role)).Errors));
        Assert.Equal(CourseAccessStatus.Forbidden, (await Service.GetPageAsync(_activeCourseId, _otherId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await Service.AddAsync(_activeCourseId, Form(_olderCourseId, _pastTerm.Id), _otherId, Role)).Status);
        var headPage = await Service.GetPageAsync(_pastCourseId, _headId, UserRole.BolumBaskani);
        Assert.Equal((true, false, 1), (headPage.Ok, headPage.CanEdit, headPage.Rows.Count));
        Assert.Equal(ExamFileStatus.Forbidden, (await Service.UpdateAsync(_activeCourseId, id, Form(_olderCourseId, _pastTerm.Id), _headId, UserRole.BolumBaskani)).Status);
        var adminPage = await Service.GetPageAsync(_olderCourseId, _adminId, UserRole.Admin);
        Assert.Equal((true, false, 1), (adminPage.Ok, adminPage.CanEdit, adminPage.Rows.Count));
        Assert.Single((await Service.GetAllAsync(UserRole.Admin))!);
        Assert.Null(await Service.GetAllAsync(UserRole.BolumBaskani));

        // Güncelleme: durum Etkisi ölçüldü
        var updated = await Service.UpdateAsync(_activeCourseId, id, Form(_olderCourseId, _pastTerm.Id) with { Status = ImprovementActionStatus.EtkisiOlculdu }, _ownerId, Role);
        Assert.True(updated.Ok);
        var action = await _db.ImprovementActions.AsNoTracking().SingleAsync();
        Assert.Equal((ImprovementActionStatus.EtkisiOlculdu, "Dr. Öğr. Üyesi Şükrü Aydoğan", "Elle"), (action.Status, action.UpdatedByName, action.Source));
        Assert.Equal(1, await _db.AuditLogs.CountAsync(a => a.Action == AuditAction.ImprovementActionCreated));
        Assert.Contains("Etkisi ölçüldü", (await _db.AuditLogs.SingleAsync(a => a.Action == AuditAction.ImprovementActionUpdated)).Description);
    }

    [Fact]
    public async Task Accepted_suggestion_converts_to_action()
    {
        var vize = await SeedAsync();
        await ActivateAsync(_pastTerm);   // öneri ve karar açık dönemde
        var improvements = Get<IImprovementService>();
        Assert.True((await improvements.GenerateAsync(vize, _ownerId, Role)).Ok);
        var rows = (await improvements.GetStateAsync(vize, _ownerId, Role)).Rows;
        var low = rows.Single(r => r.Kind == ImprovementKind.SoruDusuk);

        // Kabul edilmemiş öneri dönüştürülemez
        Assert.Null(await Service.GetSuggestionDraftAsync(vize, low.Id, _ownerId, Role));
        Assert.True((await improvements.DecideAsync(vize, low.Id, ImprovementDecisionKind.Accept, null, _ownerId, Role)).Ok);

        var draft = await Service.GetSuggestionDraftAsync(vize, low.Id, _ownerId, Role);
        Assert.NotNull(draft);
        Assert.Equal((_pastCourseId, low.AiText, "ÖÇ1", "2", _activeTerm.Id), (draft.CourseId, draft.Form.Text, draft.Form.OutcomeCode, draft.Form.QuestionNos, draft.Form.ApplyTermId));
        var result = await Service.AddFromSuggestionAsync(vize, low.Id, draft.Form, _ownerId, Role);
        Assert.True(result.Ok, string.Join(" ", result.Errors));
        var action = await _db.ImprovementActions.AsNoTracking().SingleAsync();
        Assert.Equal((_pastCourseId, vize), (action.CourseId, action.SourceExamId));
        Assert.Equal("Yapay zekâ önerisi (demo-iyilestirme 1.0; Ara Sınav) → öğretim elemanı kabul etti", action.Source);
    }
}
