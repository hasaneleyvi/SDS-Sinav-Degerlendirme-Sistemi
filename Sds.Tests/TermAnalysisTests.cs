using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Dönem Analiz Raporu (Görev 23-C) uçtan uca. Demo ile aynı dönemler: 2023-2024 Güz (sadece Ara Sınav → Tamamlanmadı),
/// 2024-2025 Güz (örnek dosyalar ters sırada, ÖÇ3 metni farklı), 2025-2026 Bahar (rapor edilen ders; ortalama 63,20, geçme %82,5).
/// </summary>
public sealed class TermAnalysisTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;
    private readonly AcademicTerm _incompleteTerm;
    private readonly AcademicTerm _olderTerm;
    private readonly AcademicTerm _pastTerm;
    private readonly AcademicTerm _activeTerm;
    private readonly int _incompleteCourseId;
    private readonly int _olderCourseId;
    private readonly int _courseId;
    private readonly int _ownerId;
    private readonly int _otherId;
    private readonly int _headId;
    private readonly int _otherHeadId;
    private readonly Department _dept;

    public TermAnalysisTests()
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
        services.AddScoped<TermService>();
        services.AddScoped<GradingRuleService>();
        services.AddScoped<TermEvaluationService>();
        services.AddScoped<AssessmentPlanService>();
        services.AddScoped<TermAnalysisService>();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _db.Database.EnsureCreated();

        _incompleteTerm = new AcademicTerm { Year = "2023-2024", Semester = Semester.Guz };
        _olderTerm = new AcademicTerm { Year = "2024-2025", Semester = Semester.Guz };
        _pastTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar };
        _activeTerm = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var other = new User { Email = "b@test", FullName = "Başka", EmployeeNumber = "2", Role = Role, PasswordHash = "x" };
        var head = new User { Email = "c@test", FullName = "Başkan", EmployeeNumber = "3", Role = UserRole.BolumBaskani, PasswordHash = "x" };
        var otherHead = new User { Email = "d@test", FullName = "Diğer Başkan", EmployeeNumber = "4", Role = UserRole.BolumBaskani, PasswordHash = "x" };
        _dept = TestDepartments.New();
        var otherDept = TestDepartments.New("Elektrik-Elektronik Mühendisliği", "EEM", _dept.Faculty);

        Course NewCourse(AcademicTerm term, User instructor)
        {
            var c = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 4, Department = _dept };
            c.CourseInstructors.Add(new CourseInstructor { Course = c, User = instructor });
            return c;
        }
        var incomplete = NewCourse(_incompleteTerm, owner);
        var older = NewCourse(_olderTerm, owner);
        var course = NewCourse(_pastTerm, owner);
        _db.AddRange(_activeTerm, owner, other, head, otherHead, otherDept, incomplete, older, course);
        foreach (var t in new[] { _incompleteTerm, _olderTerm, _pastTerm, _activeTerm })
            _db.GradingRules.Add(GradingRuleService.CreateRule(t, GradeRules.Default));
        _db.OptikFormSettings.Add(new OptikFormSetting
        {
            StudentNoStart = 0, StudentNoLength = 9, ExamTypeStart = 9,
            NameStart = 10, NameLength = 30, AnswersStart = 40, AnswersLength = 26, BookletInFirstChar = true
        });
        head.Department = _dept;
        other.Department = _dept;
        otherHead.Department = otherDept;
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, _dept, head);
        TestDepartments.MakeHead(_db, otherDept, otherHead);
        (_incompleteCourseId, _olderCourseId, _courseId) = (incomplete.Id, older.Id, course.Id);
        (_ownerId, _otherId, _headId, _otherHeadId) = (owner.Id, other.Id, head.Id, otherHead.Id);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
        _connection.Dispose();
    }

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    private static string SampleDir => Path.Combine(AppContext.BaseDirectory, "SampleFiles");

    private async Task ActivateAsync(AcademicTerm term)
    {
        await Get<TermService>().SetActiveAsync(term.Id, UserRole.Admin);
        _db.ChangeTracker.Clear();
    }

    /// <summary>Demo ile aynı: 2023-2024 sadece Ara Sınav; 2024-2025 ters dosyalar + farklı ÖÇ3; 2025-2026 normal dosyalar. Sonunda aktif dönem 2026-2027.</summary>
    private async Task SeedAllAsync()
    {
        var sp = _scope.ServiceProvider;
        await ActivateAsync(_incompleteTerm);
        await DemoPastTermSeeder.CreateCompletedVizeAsync(sp, _incompleteCourseId, _ownerId, SampleDir);
        await ActivateAsync(_olderTerm);
        await DemoPastTermSeeder.CreateCompletedExamAsync(sp, _olderCourseId, _ownerId, SampleDir,
            ExamType.Vize, DemoPastTermSeeder.FinalOptikFile, DemoPastTermSeeder.OlderOutcomeTexts);
        await DemoPastTermSeeder.CreateCompletedExamAsync(sp, _olderCourseId, _ownerId, SampleDir,
            ExamType.Final, DemoPastTermSeeder.VizeOptikFile, DemoPastTermSeeder.OlderOutcomeTexts);
        await ActivateAsync(_pastTerm);
        await DemoPastTermSeeder.CreateCompletedVizeAsync(sp, _courseId, _ownerId, SampleDir);
        await DemoPastTermSeeder.CreateCompletedFinalAsync(sp, _courseId, _ownerId, SampleDir);
        await ActivateAsync(_activeTerm);
    }

    private Task<TermAnalysis> AnalyzeAsync(int? courseId = null, int? userId = null, UserRole? role = null) =>
        Get<TermAnalysisService>().GetAnalysisAsync(courseId ?? _courseId, userId ?? _ownerId, role ?? Role);

    [Fact]
    public async Task Report_numbers_equal_term_evaluation_and_readme_values()
    {
        await SeedAllAsync();

        var report = await AnalyzeAsync();
        var evaluation = await Get<TermEvaluationService>().GetEvaluationAsync(_courseId, _ownerId, Role);

        Assert.True(report.Ok, report.Status.ToString());
        Assert.Equal(evaluation.StudentCount, report.Summary.StudentCount);
        Assert.Equal(evaluation.ClassAverage, report.Summary.Mean);
        Assert.Equal(evaluation.SuccessRate, report.Summary.PassRate);
        Assert.Equal(40, report.Summary.StudentCount);
        Assert.Equal(63.20m, report.Summary.Mean);       // README / Dönem Değerlendirme demosu
        Assert.Equal(82.5m, report.Summary.PassRate);
        Assert.Equal(evaluation.Rows.Min(r => r.Average), report.Summary.Min);
        Assert.Equal(evaluation.Rows.Max(r => r.Average), report.Summary.Max);
        Assert.Equal(0m, report.Summary.Min);            // İrem Özçelik iki sınava da girmedi
        Assert.Equal(92.80m, report.Summary.Max);        // Fatma Şahin
        // Değerlendirmeye giren = en az bir sınava girmiş: sadece İrem Özçelik (233011029) hiçbirine girmedi → 39
        Assert.Equal(evaluation.Rows.Count(r => r.Cells.Any(c => c.Score is not null)), report.Summary.Evaluated);
        Assert.Equal(39, report.Summary.Evaluated);
        // Demo değerleri (CLAUDE.md'de yazılı)
        Assert.Equal(64.00m, report.Summary.Median);
        Assert.Equal(17.75m, report.Summary.StdDev);
    }

    [Fact]
    public async Task Letter_distribution_totals_equal_student_count()
    {
        await SeedAllAsync();

        var report = await AnalyzeAsync();
        var evaluation = await Get<TermEvaluationService>().GetEvaluationAsync(_courseId, _ownerId, Role);

        Assert.Equal(["AA", "BA", "BB", "CB", "CC", "DC", "FF"], report.Letters.Select(l => l.Letter));
        Assert.Equal(40, report.Letters.Sum(l => l.Count));
        foreach (var letter in report.Letters)
            Assert.Equal(evaluation.Rows.Count(r => r.Letter == letter.Letter), letter.Count);
        // Geçme oranı = FF olmayanlar: Dönem Değerlendirme ile aynı (33 / 40 = %82,5)
        Assert.Equal(7, report.Letters.Single(l => l.Letter == "FF").Count);
        Assert.Equal(17.5m, report.Letters.Single(l => l.Letter == "FF").Percent);
    }

    [Fact]
    public async Task Component_summary_matches_exam_statistics()
    {
        await SeedAllAsync();

        var report = await AnalyzeAsync();

        Assert.Equal(["Ara Sınav", "Final"], report.Components.Select(c => c.Label));
        Assert.Equal([40, 60], report.Components.Select(c => c.Weight));
        Assert.All(report.Components, c => Assert.Equal(ExamFormat.CoktanSecmeli, c.Format));
        Assert.All(report.Components, c => Assert.Equal(40, c.Listed));
        // Ahmet 72 / 88 ve Fatma 88 / 96 örnek değerleri tabloda; ortalama ve geçme oranı Adım 4 istatistikleriyle aynı kaynaktan
        var statistics = Get<IStatisticsService>();
        var scoring = Get<IScoringService>();
        foreach (var component in report.Components)
        {
            var examId = await _db.Exams.Where(e => e.CourseId == _courseId && e.ExamType == (component.Label == "Final" ? ExamType.Final : ExamType.Vize))
                .Select(e => e.Id).SingleAsync();
            var rows = (await scoring.GetScoresAsync(examId, _ownerId, Role)).Rows;
            Assert.Equal(rows.Count(r => r.Attended), component.Attended);
            Assert.Equal(statistics.Calculate(rows).Mean, component.Mean);
            Assert.Equal(statistics.CalculatePassRate(rows), component.PassRate);
        }
        Assert.True(report.Components[1].Attended < 40);    // Hatice Kara Final'e girmedi
    }

    [Fact]
    public async Task Outcome_without_linked_question_is_not_measured()
    {
        await SeedAllAsync();
        // Dönem kapanmadan önce sorusuz 4. çıktı eklenir (2026-2027 aktif; 2025-2026 kapalı → geçici açılır)
        await ActivateAsync(_pastTerm);
        Assert.True((await Get<ILearningOutcomeService>().AddOutcomeAsync(_courseId, "Sorusu olmayan çıktı.", _ownerId, Role)).Ok);
        await ActivateAsync(_activeTerm);

        var report = await AnalyzeAsync();

        Assert.Equal(4, report.Outcomes.Count);
        Assert.All(report.Outcomes.Take(3), o =>
        {
            Assert.True(o.Measured);
            Assert.Equal(["Ara Sınav", "Final"], o.MeasuredIn);
            Assert.Equal(Math.Round(o.Successful * 100m / o.Total, 1, MidpointRounding.AwayFromZero), o.Rate);
        });
        var unmeasured = report.Outcomes[3];
        Assert.False(unmeasured.Measured);
        Assert.Null(unmeasured.Rate);
        Assert.Empty(unmeasured.MeasuredIn);
        // Eklenen çıktı "değişen çıktı tanımları" içinde de görünür
        Assert.Contains(report.OutcomeChanges, c => c.Kind == OutcomeChangeKind.Added && c.Code == "ÖÇ4");
    }

    [Fact]
    public async Task Outcome_rate_combines_exams_from_learning_outcome_service()
    {
        await SeedAllAsync();

        var report = await AnalyzeAsync();

        var outcomes = Get<ILearningOutcomeService>();
        var examIds = await _db.Exams.Where(e => e.CourseId == _courseId).Select(e => e.Id).ToListAsync();
        var successful = 0;
        var total = 0;
        foreach (var examId in examIds)
        {
            var one = (await outcomes.GetOutcomeSuccessAsync(examId, _ownerId, Role))!.Single(o => o.Label == "ÖÇ1");
            successful += one.SuccessfulCount;
            total += one.StudentCount;
        }
        var first = report.Outcomes[0];
        Assert.Equal(successful, first.Successful);
        Assert.Equal(total, first.Total);
    }

    [Fact]
    public async Task Comparison_lists_current_then_previous_terms_newest_first_and_marks_incomplete()
    {
        await SeedAllAsync();

        var report = await AnalyzeAsync();

        Assert.Equal(["2025-2026 Bahar", "2024-2025 Güz", "2023-2024 Güz"], report.Comparison.Select(c => c.TermName));
        Assert.True(report.Comparison[0].IsCurrent);
        Assert.Equal(63.20m, report.Comparison[0].Mean);

        var older = report.Comparison[1];
        Assert.True(older.Completed);
        Assert.Equal(40, older.StudentCount);
        Assert.Equal(40, older.Letters.Sum(l => l.Count));
        Assert.NotEqual(report.Comparison[0].Mean, older.Mean);       // farklı sayılar
        Assert.Equal(62.00m, older.Mean);                             // demo: 2024-2025 Güz (CLAUDE.md)
        Assert.Equal(85.0m, older.PassRate);
        Assert.Equal("AA 1 · BA 3 · BB 5 · CB 7 · CC 8 · DC 10 · FF 6", older.LettersText);
        // Aynı sonuç, doğrudan Dönem Değerlendirme'den
        var olderEvaluation = await Get<TermEvaluationService>().GetEvaluationAsync(_olderCourseId, _ownerId, Role);
        Assert.Equal(olderEvaluation.ClassAverage, older.Mean);
        Assert.Equal(olderEvaluation.SuccessRate, older.PassRate);
        // Elle: Ahmet Vize'de 88, Final'de 72 aldı (dosyalar ters) → 0,4 × 88 + 0,6 × 72 = 78,40
        Assert.Equal(78.40m, olderEvaluation.Rows.Single(r => r.StudentNumber == "233011001").Average);

        var incomplete = report.Comparison[2];
        Assert.False(incomplete.Completed);
        Assert.Equal(["Final"], incomplete.Missing);
        Assert.Null(incomplete.Mean);
        Assert.Equal(0, incomplete.StudentCount);
    }

    [Fact]
    public async Task Previous_term_of_another_instructor_is_hidden_but_department_head_sees_it()
    {
        await SeedAllAsync();
        var oldest = new AcademicTerm { Year = "2022-2023", Semester = Semester.Bahar };
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = oldest, EducationType = EducationType.Normal, ClassLevel = 4, DepartmentId = _dept.Id };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, UserId = _otherId });
        _db.Add(course);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var asOwner = await AnalyzeAsync();
        Assert.Equal(1, asOwner.HiddenTerms);
        Assert.DoesNotContain(asOwner.Comparison, c => c.TermName == "2022-2023 Bahar");

        var asHead = await AnalyzeAsync(userId: _headId, role: UserRole.BolumBaskani);
        Assert.Equal(0, asHead.HiddenTerms);
        Assert.Equal("2022-2023 Bahar", asHead.Comparison[^1].TermName);
        Assert.False(asHead.Comparison[^1].Completed);
    }

    [Fact]
    public async Task Changed_outcome_definitions_are_detected()
    {
        await SeedAllAsync();

        var report = await AnalyzeAsync();

        Assert.Equal("2024-2025 Güz", report.OutcomeBaselineTerm);
        var change = Assert.Single(report.OutcomeChanges);
        Assert.Equal(OutcomeChangeKind.TextChanged, change.Kind);
        Assert.Equal("ÖÇ3", change.Code);
        Assert.Equal(DemoPastTermSeeder.OlderOutcomeTexts[2], change.OldText);
        Assert.Equal(DemoPastTermSeeder.OutcomeTexts[2], change.NewText);
    }

    [Fact]
    public void Compare_outcomes_finds_added_removed_and_changed()
    {
        static List<OutcomeItem> Items(params (string Code, string Text, int Version)[] items) =>
            items.Select((x, i) => new OutcomeItem(i + 1, x.Code, x.Text, Version: x.Version)).ToList();

        // Boşluk farkı değişiklik sayılmaz
        Assert.Empty(TermAnalysisService.CompareOutcomes(Items(("ÖÇ1", "A  b", 1), ("ÖÇ2", "C", 1)), Items(("ÖÇ1", "A b ", 1), ("ÖÇ2", "C", 1))));

        var changes = TermAnalysisService.CompareOutcomes(
            Items(("ÖÇ1", "Bir", 1), ("ÖÇ2", "İki", 1), ("ÖÇ3", "Üç", 1)),
            Items(("ÖÇ1", "Bir", 1), ("ÖÇ2", "İki değişti", 2)));
        Assert.Equal([OutcomeChangeKind.TextChanged, OutcomeChangeKind.Removed], changes.Select(c => c.Kind));
        Assert.Equal(["ÖÇ2", "ÖÇ3"], changes.Select(c => c.Code));
        Assert.Equal("ÖÇ2 (s1 → s2)", changes[0].Label);

        var added = Assert.Single(TermAnalysisService.CompareOutcomes(Items(("ÖÇ1", "Bir", 1)), Items(("ÖÇ1", "Bir", 1), ("ÖÇ2", "Yeni", 1))));
        Assert.Equal(OutcomeChangeKind.Added, added.Kind);
        Assert.Equal("Yeni", added.NewText);
    }

    [Fact]
    public void Compare_outcomes_matches_by_code_not_position()
    {
        // Görev 24-B: önceki dönemde ÖÇ2 çıkarılmış; sıra no ile eşleşseydi "ÖÇ2 metni değişti + ÖÇ3 çıkarıldı" çıkardı
        var previous = new List<OutcomeItem> { new(1, "ÖÇ1", "Bir"), new(2, "ÖÇ2", "İki"), new(3, "ÖÇ3", "Üç") };
        var current = new List<OutcomeItem> { new(4, "ÖÇ1", "Bir"), new(5, "ÖÇ3", "Üç") };

        var change = Assert.Single(TermAnalysisService.CompareOutcomes(previous, current));
        Assert.Equal((OutcomeChangeKind.Removed, "ÖÇ2", "İki"), (change.Kind, change.Code, change.OldText!));
    }

    [Fact]
    public void Terms_are_ordered_by_year_then_semester()
    {
        Assert.True(TermAnalysisService.IsEarlier("2024-2025", Semester.Bahar, "2025-2026", Semester.Guz));
        Assert.True(TermAnalysisService.IsEarlier("2025-2026", Semester.Guz, "2025-2026", Semester.Bahar));
        Assert.False(TermAnalysisService.IsEarlier("2025-2026", Semester.Bahar, "2025-2026", Semester.Bahar));
    }

    [Fact]
    public async Task Not_available_until_every_plan_component_is_completed()
    {
        await SeedAllAsync();

        var report = await AnalyzeAsync(_incompleteCourseId);

        Assert.Equal(TermAnalysisStatus.NotAvailable, report.Status);
        Assert.Equal(["Final"], report.Missing);
        Assert.Null(report.Header);
    }

    [Fact]
    public async Task Header_has_year_semester_department_course_instructors_plan_and_date()
    {
        await SeedAllAsync();
        // Yardımcı eklemek için dönem açık olmalı: 2025-2026 geçici aktif
        await ActivateAsync(_pastTerm);
        Assert.True((await Get<CourseService>().AddAssistantAsync(_courseId, _otherId, _ownerId, Role)).Ok);
        await ActivateAsync(_activeTerm);

        var h = (await AnalyzeAsync()).Header!;

        Assert.Equal("2025-2026", h.AcademicYear);
        Assert.Equal("Bahar", h.Semester);
        Assert.Equal("Bilgisayar Mühendisliği", h.Department);
        Assert.Equal("3301767", h.CourseCode);
        Assert.Equal("Bulut Bilişim", h.CourseName);
        Assert.Equal(["Sahip"], h.Responsible);
        Assert.Equal(["Başka"], h.Assistants);
        Assert.Equal("Sorumlu: Sahip · Yardımcı: Başka", TermAnalysisExcel.ExcelInstructors(h));
        Assert.Equal("Ara Sınav %40, Final %60", AssessmentPlans.Describe(h.Plan));
        Assert.False(h.IsCustomPlan);
        Assert.Equal(DateOnly.FromDateTime(DateTime.Now), h.ReportDate);
    }

    [Fact]
    public async Task Excel_cells_equal_report_values()
    {
        await SeedAllAsync();
        var report = await AnalyzeAsync();
        Assert.Equal("DonemAnaliz_3301767_2025-2026_Bahar.xlsx", report.FileName);

        using var workbook = new XLWorkbook(new MemoryStream(TermAnalysisExcel.Create(report)));

        Assert.Equal([TermAnalysisExcel.SummarySheet, TermAnalysisExcel.LettersSheet, TermAnalysisExcel.ComponentsSheet,
            TermAnalysisExcel.OutcomesSheet, TermAnalysisExcel.ComparisonSheet], workbook.Worksheets.Select(w => w.Name));

        // Her sayfada aynı üst bilgi
        foreach (var sheet in workbook.Worksheets)
        {
            Assert.Equal("2025-2026", sheet.Cell(2, 2).GetString());
            Assert.Equal("Bahar", sheet.Cell(3, 2).GetString());
            Assert.Equal("Bilgisayar Mühendisliği", sheet.Cell(4, 2).GetString());
            Assert.Equal("3301767 Bulut Bilişim", sheet.Cell(5, 2).GetString());
            Assert.Equal("Sorumlu: Sahip", sheet.Cell(6, 2).GetString());
            Assert.Equal("Varsayılan: Ara Sınav %40, Final %60", sheet.Cell(7, 2).GetString());
            Assert.Equal(report.Header!.ReportDate.ToString("dd.MM.yyyy"), sheet.Cell(8, 2).GetString());
        }

        // Özet
        var summary = workbook.Worksheet(TermAnalysisExcel.SummarySheet);
        var top = TermAnalysisExcel.HeaderRows + 2;
        Assert.Equal(report.Summary.StudentCount, (int)summary.Cell(top, 2).GetDouble());
        Assert.Equal(report.Summary.Evaluated, (int)summary.Cell(top + 1, 2).GetDouble());
        Assert.Equal(63.20m, (decimal)summary.Cell(top + 2, 2).GetDouble());
        Assert.Equal(report.Summary.Median, (decimal)summary.Cell(top + 3, 2).GetDouble());
        Assert.Equal(report.Summary.StdDev, (decimal)summary.Cell(top + 4, 2).GetDouble());
        Assert.Equal(report.Summary.Min, (decimal)summary.Cell(top + 5, 2).GetDouble());
        Assert.Equal(report.Summary.Max, (decimal)summary.Cell(top + 6, 2).GetDouble());
        Assert.Equal(82.5m, (decimal)summary.Cell(top + 7, 2).GetDouble());

        // Harf dağılımı
        var letters = workbook.Worksheet(TermAnalysisExcel.LettersSheet);
        for (var i = 0; i < report.Letters.Count; i++)
        {
            Assert.Equal(report.Letters[i].Letter, letters.Cell(top + 1 + i, 1).GetString());
            Assert.Equal(report.Letters[i].Count, (int)letters.Cell(top + 1 + i, 2).GetDouble());
            Assert.Equal(report.Letters[i].Percent, (decimal)letters.Cell(top + 1 + i, 3).GetDouble());
        }

        // Bileşenler
        var components = workbook.Worksheet(TermAnalysisExcel.ComponentsSheet);
        for (var i = 0; i < report.Components.Count; i++)
        {
            var c = report.Components[i];
            Assert.Equal(c.Label, components.Cell(top + 1 + i, 1).GetString());
            Assert.Equal(c.Weight, (int)components.Cell(top + 1 + i, 2).GetDouble());
            Assert.Equal(c.Attended, (int)components.Cell(top + 1 + i, 5).GetDouble());
            Assert.Equal(c.Mean, (decimal)components.Cell(top + 1 + i, 6).GetDouble());
            Assert.Equal(c.PassRate, (decimal)components.Cell(top + 1 + i, 7).GetDouble());
        }

        // Öğrenme çıktıları
        var outcomes = workbook.Worksheet(TermAnalysisExcel.OutcomesSheet);
        for (var i = 0; i < report.Outcomes.Count; i++)
        {
            Assert.Equal(report.Outcomes[i].Label, outcomes.Cell(top + 1 + i, 1).GetString());
            Assert.Equal(report.Outcomes[i].Rate, (decimal)outcomes.Cell(top + 1 + i, 8).GetDouble());
        }

        // Karşılaştırma (Tamamlanmadı dahil) + değişen çıktı
        var comparison = workbook.Worksheet(TermAnalysisExcel.ComparisonSheet);
        Assert.Equal("2025-2026 Bahar (bu dönem)", comparison.Cell(top + 1, 1).GetString());
        Assert.Equal(63.20m, (decimal)comparison.Cell(top + 1, 4).GetDouble());
        Assert.Equal("2024-2025 Güz", comparison.Cell(top + 2, 1).GetString());
        Assert.Equal(report.Comparison[1].Mean, (decimal)comparison.Cell(top + 2, 4).GetDouble());
        Assert.Equal("Tamamlanmadı", comparison.Cell(top + 3, 3).GetString());
        // Harf sütunları (F..L): her harf ayrı hücrede, SAYI olarak, ekrandaki harf dağılımıyla aynı
        Assert.Equal(["AA", "BA", "BB", "CB", "CC", "DC", "FF"], Enumerable.Range(6, 7).Select(c => comparison.Cell(top, c).GetString()));
        Assert.Equal([2, 4, 6, 6, 7, 8, 7], Enumerable.Range(6, 7).Select(c => (int)comparison.Cell(top + 1, c).GetDouble()));
        Assert.Equal([1, 3, 5, 7, 8, 10, 6], Enumerable.Range(6, 7).Select(c => (int)comparison.Cell(top + 2, c).GetDouble()));
        for (var row = 0; row < 2; row++)
            for (var l = 0; l < 7; l++)
            {
                var cell = comparison.Cell(top + 1 + row, 6 + l);
                Assert.Equal(XLDataType.Number, cell.DataType);
                Assert.Equal(report.Comparison[row].Letters[l].Count, (int)cell.GetDouble());
            }
        Assert.True(comparison.Cell(top + 3, 6).IsEmpty());   // Tamamlanmadı: harf hücreleri boş
        var changeRow = top + report.Comparison.Count + 3;
        Assert.StartsWith("Değişen çıktı tanımları", comparison.Cell(changeRow, 1).GetString());
        Assert.Equal("Metni değişti", comparison.Cell(changeRow + 2, 1).GetString());
        Assert.Equal("ÖÇ3", comparison.Cell(changeRow + 2, 2).GetString());
    }

    [Fact]
    public void Outcome_labels_in_razor_pages_are_not_glued_text()
    {
        // "ÖÇ@o.Number" Razor'da e-posta gibi okunup metne yapışır; "ÖÇ@(o.Number)" yazılmalı
        var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Sds.Web", "Components"));
        Assert.True(Directory.Exists(dir), dir);
        var glued = Directory.EnumerateFiles(dir, "*.razor", SearchOption.AllDirectories)
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"\p{L}@[A-Za-z_]"))
            .Where(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"\p{L}@[A-Za-z_]\w*\.\w+")
                .Any(m => !m.Value.Contains("selcuk")))
            .Select(Path.GetFileName)
            .ToList();
        Assert.Empty(glued);
    }

    [Fact]
    public async Task Access_follows_course_view_rules()
    {
        await SeedAllAsync();

        Assert.True((await AnalyzeAsync()).Ok);                                                        // dersin sorumlusu
        Assert.True((await AnalyzeAsync(userId: _headId, role: UserRole.BolumBaskani)).Ok);            // kendi bölümünün başkanı
        Assert.Equal(TermAnalysisStatus.Forbidden, (await AnalyzeAsync(userId: _otherId)).Status);     // başkasının dersi
        Assert.Equal(TermAnalysisStatus.Forbidden, (await AnalyzeAsync(userId: _otherHeadId, role: UserRole.BolumBaskani)).Status);   // başka bölümün başkanı
        Assert.Equal(TermAnalysisStatus.Forbidden, (await AnalyzeAsync(userId: _otherId, role: UserRole.Admin)).Status);              // Dekanlık eğitmeni olmadığı dersi açamaz (Görev 31)
        Assert.Equal(TermAnalysisStatus.NotFound, (await AnalyzeAsync(courseId: 9999)).Status);
    }
}

