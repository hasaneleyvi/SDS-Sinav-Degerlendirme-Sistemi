using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Görev 27-C: genişletilmiş öğrenme çıktısı analizi — tek hesap (<see cref="OutcomeAnalysis"/>), saf kurallar.</summary>
public class OutcomeAnalysisRuleTests
{
    private static IReadOnlyDictionary<int, QuestionPoints> Student(params (int Q, decimal Earned, decimal Possible)[] points) =>
        points.ToDictionary(p => p.Q, p => new QuestionPoints(p.Earned, p.Possible));

    private static readonly Dictionary<int, decimal> Max = new() { [1] = 10, [2] = 10, [3] = 20 };

    [Fact]
    public void Weighted_score_uses_question_weights()
    {
        // S1 (10) → ÖÇ2 İkincil %30; S2 (10) → ÖÇ2 Birincil %100. Öğrenci S1 doğru, S2 yanlış.
        // ÖÇ2 puanı = 10×30 / (10×30 + 10×100) = %23 → başarısız (ağırlıksız hesapta %50 → başarılı sayılırdı)
        var links = new List<OutcomeLink> { new(2, 1, OutcomeLinkRole.Ikincil, 30), new(2, 2, OutcomeLinkRole.Birincil, 100) };
        var result = OutcomeAnalysis.Calculate(links, [Student((1, 10, 10), (2, 0, 10))], Max, 50);

        Assert.Equal((0, 1), (result.Successful, result.Total));
        Assert.Equal(13m, result.WeightedTotal);   // 10 × 0,3 + 10 × 1
        Assert.Equal([3m, 10m], result.Details.Select(d => d.WeightedMax));
        Assert.Equal([10m, 0m], result.Details.Select(d => d.AverageEarned));
        Assert.Equal([3m, 0m], result.Details.Select(d => d.WeightedAverage));
    }

    [Fact]
    public void Shared_question_is_not_double_counted()
    {
        // S1 ÖÇ1 %70 + ÖÇ2 %30, S2 ÖÇ2 %100, S3 ÖÇ1 %50 + ÖÇ3 %50: çıktıların ağırlıklı toplamı = soruların toplam puanı (40)
        var links = new List<OutcomeLink>
        {
            new(1, 1, OutcomeLinkRole.Birincil, 70), new(2, 1, OutcomeLinkRole.Ikincil, 30), new(2, 2),
            new(1, 3, OutcomeLinkRole.Ikincil, 50), new(3, 3, OutcomeLinkRole.Ikincil, 50)
        };
        var student = Student((1, 10, 10), (2, 0, 10), (3, 20, 20));
        var totals = links.GroupBy(l => l.OutcomeId)
            .Select(g => OutcomeAnalysis.Calculate(g.ToList(), [student], Max, 50).WeightedTotal).ToList();

        Assert.Equal([17m, 13m, 10m], totals);   // ÖÇ1: 7 + 10, ÖÇ2: 3 + 10, ÖÇ3: 10
        Assert.Equal(Max.Values.Sum(), totals.Sum());
    }

    [Fact]
    public void Threshold_is_adjustable()
    {
        var links = new List<OutcomeLink> { new(1, 1), new(1, 3) };
        // 10 + 0 / 30 = %33
        IReadOnlyDictionary<int, QuestionPoints>[] students = [Student((1, 10, 10), (3, 0, 20)), Student((1, 10, 10), (3, 20, 20))];

        Assert.Equal(1, OutcomeAnalysis.Calculate(links, students, Max, 50).Successful);
        Assert.Equal(2, OutcomeAnalysis.Calculate(links, students, Max, 30).Successful);
        Assert.Equal(1, OutcomeAnalysis.Calculate(links, students, Max, 100).Successful);
    }

    [Fact]
    public void Single_outcome_questions_give_the_same_result_as_before()
    {
        // Eski kural: Σ alınan ≥ Σ tam puan × %50. Ağırlık 100 (tek çıktı) ile aynı olmalı.
        var keys = new Dictionary<string, List<AnswerKeyQuestion>> { ["A"] = [new(1, "A", 10), new(2, "B", 30), new(3, "C", 20)] };
        var none = new Dictionary<string, Dictionary<int, int>>();
        StudentAnswers[] students = [new("A", "AB "), new("A", "A  "), new("A", " BC"), new("A", "  C"), new("A", "ABC")];
        var points = OutcomeAnalysis.MultipleChoicePoints(keys, none, students, 3);
        foreach (var questions in new[] { new[] { 1 }, new[] { 1, 2 }, new[] { 2, 3 }, new[] { 1, 2, 3 } })
        {
            var expected = students.Count(s =>
                questions.Sum(q => LearningOutcomeService.StatusOf(keys["A"][q - 1], s.Answers) == AnswerStatus.Correct ? keys["A"][q - 1].Points : 0)
                >= questions.Sum(q => keys["A"][q - 1].Points) * 0.5m);
            var result = OutcomeAnalysis.Calculate(questions.Select(q => new OutcomeLink(1, q)).ToList(), points, Max, 50);
            Assert.Equal((expected, 5), (result.Successful, result.Total));
        }
    }

    [Fact]
    public void Status_not_measured_and_insufficient_data()
    {
        Assert.Equal(OutcomeMeasureStatus.Olculmedi, OutcomeAnalysis.StatusOf(0, 0));
        Assert.Equal(OutcomeMeasureStatus.YetersizVeri, OutcomeAnalysis.StatusOf(3, OutcomeAnalysis.MinStudents - 1));
        Assert.Equal(OutcomeMeasureStatus.Olculdu, OutcomeAnalysis.StatusOf(3, OutcomeAnalysis.MinStudents));
        Assert.Equal("Yetersiz veri", OutcomeAnalysis.StatusName(OutcomeMeasureStatus.YetersizVeri));
    }

    [Fact]
    public void Threshold_in_grading_rule_is_validated()
    {
        Assert.Empty(GradeRules.Validate(GradeRules.Default));
        Assert.Equal(50, GradeRules.Default.OutcomeThresholdPercent);
        Assert.Contains(GradeRules.Validate(GradeRules.Default with { OutcomeThresholdPercent = 0 }), e => e.Contains("eşiği"));
        Assert.Contains(GradeRules.Validate(GradeRules.Default with { OutcomeThresholdPercent = 101 }), e => e.Contains("eşiği"));
    }
}

/// <summary>
/// Görev 27-C uçtan uca, demo verisiyle (2025-2026 Bahar Bulut Bilişim; DemoPastTermSeeder, tek çıktılı eşleştirme).
/// Görev 27'den önceki değerler DEĞİŞMEMELİ: Ara Sınav ÖÇ1 %86,8 (33/38), ÖÇ2 %84,2 (32/38), ÖÇ3 %86,8 (33/38);
/// Dönem Analiz Raporu ÖÇ1 %88,2, ÖÇ2 %88,2, ÖÇ3 %86,8.
/// </summary>
public sealed class OutcomeAnalysisDemoTests : IDisposable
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

    public OutcomeAnalysisDemoTests()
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
        services.AddScoped<IStatisticsService, StatisticsService>();
        services.AddScoped<IQuestionAnalysisService, QuestionAnalysisService>();
        services.AddScoped<IExamReportService, ExamReportService>();
        services.AddScoped<TermService>();
        services.AddScoped<GradingRuleService>();
        services.AddScoped<TermEvaluationService>();
        services.AddScoped<AssessmentPlanService>();
        services.AddScoped<TermAnalysisService>();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _db.Database.EnsureCreated();

        _pastTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar };
        _activeTerm = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = _pastTerm, EducationType = EducationType.Normal, ClassLevel = 4, Department = TestDepartments.New() };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        _db.AddRange(_activeTerm, owner, course);
        foreach (var t in new[] { _pastTerm, _activeTerm })
            _db.GradingRules.Add(GradingRuleService.CreateRule(t, GradeRules.Default));
        _db.OptikFormSettings.Add(new OptikFormSetting
        {
            StudentNoStart = 0, StudentNoLength = 9, ExamTypeStart = 9,
            NameStart = 10, NameLength = 30, AnswersStart = 40, AnswersLength = 26, BookletInFirstChar = true
        });
        _db.SaveChanges();
        (_courseId, _ownerId) = (course.Id, owner.Id);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
        _connection.Dispose();
    }

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    private async Task<(int Vize, int Final)> SeedAsync(bool closeTerm = true)
    {
        var sp = _scope.ServiceProvider;
        var dir = Path.Combine(AppContext.BaseDirectory, "SampleFiles");
        await Get<TermService>().SetActiveAsync(_pastTerm.Id, UserRole.Admin);
        _db.ChangeTracker.Clear();
        var vize = await DemoPastTermSeeder.CreateCompletedVizeAsync(sp, _courseId, _ownerId, dir);
        var final = await DemoPastTermSeeder.CreateCompletedFinalAsync(sp, _courseId, _ownerId, dir);
        if (closeTerm)
        {
            await Get<TermService>().SetActiveAsync(_activeTerm.Id, UserRole.Admin);
            _db.ChangeTracker.Clear();
        }
        return (vize, final);
    }

    [Fact]
    public async Task Demo_values_do_not_change_for_single_outcome_links()
    {
        var (vize, _) = await SeedAsync();
        // Migration sonrası gibi: tüm ilişkiler Birincil %100
        Assert.All(await _db.OutcomeQuestions.ToListAsync(), q => Assert.Equal((OutcomeLinkRole.Birincil, 100), (q.Role, q.WeightPercent)));

        var report = await Get<IExamReportService>().GetReportAsync(vize, _ownerId, Role);
        Assert.Equal(["ÖÇ1", "ÖÇ2", "ÖÇ3"], report.Outcomes.Select(o => o.Label));
        Assert.Equal([86.8m, 84.2m, 86.8m], report.Outcomes.Select(o => o.Rate!.Value));
        Assert.Equal([(33, 38), (32, 38), (33, 38)], report.Outcomes.Select(o => (o.SuccessfulCount, o.StudentCount)));
        Assert.Equal([8, 8, 9], report.Outcomes.Select(o => o.QuestionNos.Count));
        Assert.Equal([32m, 32m, 36m], report.Outcomes.Select(o => o.WeightedTotal));            // 4 puanlık sorular
        Assert.Equal(100m, report.Outcomes.Sum(o => o.WeightedTotal));                          // sınav toplamı, çift sayım yok
        Assert.All(report.Outcomes, o => Assert.Equal(OutcomeMeasureStatus.Olculdu, o.Status));
        Assert.Equal((50, 50, false), (report.OutcomeThresholdPercent, report.DefaultOutcomeThresholdPercent, report.OutcomeThresholdIsTemporary));
        var detail = report.Outcomes[0].Details[0];
        Assert.Equal((1, OutcomeLinkRole.Birincil, 100, 4m, 4m), (detail.QuestionNo, detail.Role, detail.WeightPercent, detail.MaxPoints, detail.WeightedMax));

        var term = await Get<TermAnalysisService>().GetAnalysisAsync(_courseId, _ownerId, Role);
        Assert.Equal([88.2m, 88.2m, 86.8m], term.Outcomes.Select(o => o.Rate!.Value));
        Assert.Equal(50, term.OutcomeThresholdPercent);
        Assert.Equal([16, 16, 18], term.Outcomes.Select(o => o.QuestionCount));
        Assert.Equal(["Ara Sınav", "Final"], term.Outcomes[0].Parts.Select(p => p.Exam));
        Assert.Equal(term.Outcomes[0].Successful, term.Outcomes[0].Parts.Sum(p => p.Successful));
    }

    [Fact]
    public async Task Temporary_threshold_changes_only_the_view()
    {
        var (vize, _) = await SeedAsync();
        var reports = Get<IExamReportService>();

        var strict = await reports.GetReportAsync(vize, _ownerId, Role, 80);
        Assert.Equal((80, 50, true), (strict.OutcomeThresholdPercent, strict.DefaultOutcomeThresholdPercent, strict.OutcomeThresholdIsTemporary));
        Assert.All(strict.Outcomes.Zip((await reports.GetReportAsync(vize, _ownerId, Role)).Outcomes),
            p => Assert.True(p.First.SuccessfulCount <= p.Second.SuccessfulCount));
        Assert.True(strict.Outcomes.Sum(o => o.SuccessfulCount) < 98);
        // Kaydedilmez: varsayılan raporda yine %50
        Assert.Equal([86.8m, 84.2m, 86.8m], (await reports.GetReportAsync(vize, _ownerId, Role)).Outcomes.Select(o => o.Rate!.Value));
    }

    [Fact]
    public async Task Term_threshold_from_grading_rules_is_used_and_reported()
    {
        await SeedAsync(closeTerm: false);
        var rules = Get<GradingRuleService>();
        var data = await rules.GetRuleAsync(_pastTerm.Id);

        Assert.Equal(GradingRuleStatus.Invalid, (await rules.SaveRuleAsync(_pastTerm.Id, data with { OutcomeThresholdPercent = 0 }, UserRole.Admin)).Status);
        Assert.Equal(GradingRuleStatus.Forbidden, (await rules.SaveRuleAsync(_pastTerm.Id, data with { OutcomeThresholdPercent = 70 }, UserRole.BolumBaskani)).Status);
        Assert.True((await rules.SaveRuleAsync(_pastTerm.Id, data with { OutcomeThresholdPercent = 70 }, UserRole.Admin)).Ok);
        Assert.Equal(70, (await rules.GetRuleAsync(_pastTerm.Id)).OutcomeThresholdPercent);

        var term = await Get<TermAnalysisService>().GetAnalysisAsync(_courseId, _ownerId, Role);
        Assert.Equal(70, term.OutcomeThresholdPercent);
        Assert.True(term.Outcomes[0].Rate < 88.2m);
        Assert.Contains("%70", TermAnalysisExcel.OutcomeNote(term));

        // Kapalı dönemde eşik değiştirilemez → arşiv etkilenmez
        await Get<TermService>().SetActiveAsync(_activeTerm.Id, UserRole.Admin);
        Assert.Equal(GradingRuleStatus.TermClosed, (await rules.SaveRuleAsync(_pastTerm.Id, data, UserRole.Admin)).Status);
    }

    [Fact]
    public async Task Weighted_links_change_results_without_double_counting()
    {
        var (vize, _) = await SeedAsync(closeTerm: false);
        var outcomes = Get<ILearningOutcomeService>();
        var matrix = await outcomes.GetMatrixAsync(vize, _ownerId, Role);
        var ids = matrix.Outcomes.Select(o => o.Id).ToList();
        // S1–S8: ÖÇ1 Birincil %70 + ÖÇ2 İkincil %30, diğerleri aynı
        var links = matrix.Details.Values.Where(l => l.QuestionNo > 8).ToList();
        for (var q = 1; q <= 8; q++)
            links.AddRange([new OutcomeLink(ids[0], q, OutcomeLinkRole.Birincil, 70), new OutcomeLink(ids[1], q, OutcomeLinkRole.Ikincil, 30)]);
        Assert.True((await outcomes.SaveLinksAsync(vize, links, _ownerId, Role)).Ok);

        var report = await Get<IExamReportService>().GetReportAsync(vize, _ownerId, Role);
        Assert.Equal([16, 9], report.Outcomes.Skip(1).Select(o => o.QuestionNos.Count));
        Assert.Equal([22.4m, 41.6m, 36m], report.Outcomes.Select(o => o.WeightedTotal));   // 32×0,7 · 32 + 32×0,3 · 36
        Assert.Equal(100m, report.Outcomes.Sum(o => o.WeightedTotal));
        Assert.Equal(86.8m, report.Outcomes[0].Rate);   // ÖÇ1'in tüm soruları aynı ağırlıkta → oran değişmez
        Assert.Equal(86.8m, report.Outcomes[2].Rate);
        Assert.Equal(OutcomeLinkRole.Ikincil, report.Outcomes[1].Details[0].Role);
        Assert.Equal(9.6m, report.Outcomes[1].Details.Where(d => d.Role == OutcomeLinkRole.Ikincil).Sum(d => d.WeightedMax));
    }

    [Fact]
    public async Task Not_measured_outcome_is_listed_but_later_outcomes_do_not_change_old_report()
    {
        await Get<TermService>().SetActiveAsync(_pastTerm.Id, UserRole.Admin);
        _db.ChangeTracker.Clear();
        var outcomes = Get<ILearningOutcomeService>();
        // Sınav tamamlanmadan önce eklenen, hiçbir soruya bağlanmayan çıktı
        foreach (var text in DemoPastTermSeeder.OutcomeTexts.Append("Bulut maliyetlerini analiz eder."))
            Assert.True((await outcomes.AddOutcomeAsync(_courseId, text, _ownerId, Role)).Ok);
        var (vize, _) = await SeedAsync(closeTerm: false);

        var report = await Get<IExamReportService>().GetReportAsync(vize, _ownerId, Role);
        var unmeasured = report.Outcomes.Single(o => o.Label == "ÖÇ4");
        Assert.Equal((OutcomeMeasureStatus.Olculmedi, (decimal?)null, 0m), (unmeasured.Status, unmeasured.Rate, unmeasured.WeightedTotal));

        // Tamamlandıktan sonra eklenen çıktı eski sınav raporunda görünmez
        Assert.True((await outcomes.AddOutcomeAsync(_courseId, "Sonradan eklenen çıktı.", _ownerId, Role)).Ok);
        Assert.Equal(["ÖÇ1", "ÖÇ2", "ÖÇ3", "ÖÇ4"], (await Get<IExamReportService>().GetReportAsync(vize, _ownerId, Role)).Outcomes.Select(o => o.Label));

        var term = await Get<TermAnalysisService>().GetAnalysisAsync(_courseId, _ownerId, Role);
        Assert.Equal(OutcomeMeasureStatus.Olculmedi, term.Outcomes.Single(o => o.Label == "ÖÇ4").Status);
    }

    [Fact]
    public async Task Excel_outcome_sheet_matches_screen()
    {
        await SeedAsync();
        var term = await Get<TermAnalysisService>().GetAnalysisAsync(_courseId, _ownerId, Role);
        using var workbook = new XLWorkbook(new MemoryStream(TermAnalysisExcel.Create(term)));
        var sheet = workbook.Worksheet(TermAnalysisExcel.OutcomesSheet);
        var top = TermAnalysisExcel.HeaderRows + 2;

        Assert.Equal(TermAnalysisExcel.OutcomeHeaders, Enumerable.Range(1, 9).Select(c => sheet.Cell(top, c).GetString()));
        for (var i = 0; i < term.Outcomes.Count; i++)
        {
            var o = term.Outcomes[i];
            Assert.Equal(o.QuestionCount, (int)sheet.Cell(top + 1 + i, 4).GetDouble());
            Assert.Equal(o.WeightedTotal, (decimal)sheet.Cell(top + 1 + i, 5).GetDouble());
            Assert.Equal(o.Rate, (decimal)sheet.Cell(top + 1 + i, 8).GetDouble());
            Assert.Equal("Ölçüldü", sheet.Cell(top + 1 + i, 9).GetString());
        }
        Assert.Equal(TermAnalysisExcel.OutcomeNote(term), sheet.Cell(top + term.Outcomes.Count + 2, 1).GetString());
        // "Nasıl hesaplandı?": her çıktı × sınav × soru bir satır (3 çıktı, 2 sınav, 25 soru → 50 satır)
        var detailTop = top + term.Outcomes.Count + 5;
        Assert.Equal(TermAnalysisExcel.OutcomeDetailHeaders, Enumerable.Range(1, 11).Select(c => sheet.Cell(detailTop, c).GetString()));
        Assert.Equal("ÖÇ1", sheet.Cell(detailTop + 1, 1).GetString());
        Assert.Equal("Ara Sınav", sheet.Cell(detailTop + 1, 2).GetString());
        Assert.True(sheet.Cell(detailTop + 50, 1).GetString().Length > 0);
        Assert.True(sheet.Cell(detailTop + 51, 1).IsEmpty());
    }
}
