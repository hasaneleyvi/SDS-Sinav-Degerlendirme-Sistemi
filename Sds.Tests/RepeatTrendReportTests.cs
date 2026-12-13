using System.Text;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;
using Sds.Web.Services.Reports;
using UglyToad.PdfPig;
using Xunit.Abstractions;

namespace Sds.Tests;

/// <summary>
/// Görev 32 (danışman 18-11) — demo ile aynı veri: 2024-2025 Güz ve 2025-2026 Bahar Bulut Bilişim (DemoPastTermSeeder) + soru bankası
/// metinleri (DemoQuestionBankSeeder: Güz S1/S4/S6/S10/S19/S23 = Bahar S1/S4/S6/S12/S19/S23).
/// (1) tekrarlanan sorularda başarı düşüşü, (2) yeni iyileştirme kuralı, (3) örnek kâğıtlar ve optik form raporları = ekran.
/// </summary>
public sealed class RepeatTrendReportTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private readonly ITestOutputHelper _output;
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;
    private readonly AcademicTerm _olderTerm;
    private readonly AcademicTerm _pastTerm;
    private readonly AcademicTerm _activeTerm;
    private readonly int _olderCourseId;
    private readonly int _pastCourseId;
    private readonly int _ownerId;
    private readonly int _otherId;
    private readonly int _headId;
    private readonly int _adminId;

    static RepeatTrendReportTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public RepeatTrendReportTests(ITestOutputHelper output)
    {
        _output = output;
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
        services.AddScoped<QuestionBankService>();
        services.AddScoped<SamplePaperService>();
        services.AddScoped<IImprovementService, ImprovementService>();
        services.AddScoped<ExamEvaluationService>();
        services.AddScoped<ContinuousImprovementService>();
        services.AddScoped<DepartmentReportService>();
        services.AddScoped<ReportService>();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _db.Database.EnsureCreated();

        _olderTerm = new AcademicTerm { Year = "2024-2025", Semester = Semester.Guz };
        _pastTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar };
        _activeTerm = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Dr. Öğr. Üyesi Şükrü Aydoğan", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var other = new User { Email = "b@test", FullName = "Başka Hoca", EmployeeNumber = "2", Role = Role, PasswordHash = "x" };
        var head = new User { Email = "c@test", FullName = "Prof. Dr. Murat Yıldırım", EmployeeNumber = "3", Role = UserRole.BolumBaskani, PasswordHash = "x" };
        var admin = new User { Email = "d@test", FullName = "Dekan", EmployeeNumber = "4", Role = UserRole.Admin, PasswordHash = "x" };
        var faculty = new Faculty { Name = "Teknoloji Fakültesi" };
        var dept = TestDepartments.New(faculty: faculty);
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
        _db.AddRange(owner, other, head, admin, older, past, active);
        foreach (var t in new[] { _olderTerm, _pastTerm, _activeTerm })
            _db.GradingRules.Add(GradingRuleService.CreateRule(t, GradeRules.Default));
        _db.OptikFormSettings.Add(OptikTemplateStore.FacultyLayout());   // Faz 4: örnek dosyalar Fakülte Formu düzeninde
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, dept, head);
        (_olderCourseId, _pastCourseId) = (older.Id, past.Id);
        (_ownerId, _otherId, _headId, _adminId) = (owner.Id, other.Id, head.Id, admin.Id);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
        _connection.Dispose();
    }

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();
    private QuestionBankService Bank => Get<QuestionBankService>();
    private static string SampleDir => TestSamples.DemoDir;

    private async Task ActivateAsync(AcademicTerm term)
    {
        await Get<TermService>().SetActiveAsync(term.Id, UserRole.Admin);
        _db.ChangeTracker.Clear();
    }

    /// <summary>Demo ile aynı (SeedData). Güz ve Bahar Ara Sınav Id'leri döner.</summary>
    private async Task<(int Autumn, int Spring)> SeedAsync()
    {
        var sp = _scope.ServiceProvider;
        await ActivateAsync(_olderTerm);
        var autumn = await DemoPastTermSeeder.CreateCompletedExamAsync(sp, _olderCourseId, _ownerId, SampleDir,
            ExamType.Vize, DemoPastTermSeeder.FinalOptikFile, DemoPastTermSeeder.OlderOutcomeTexts);
        await DemoPastTermSeeder.CreateCompletedExamAsync(sp, _olderCourseId, _ownerId, SampleDir,
            ExamType.Final, DemoPastTermSeeder.VizeOptikFile, DemoPastTermSeeder.OlderOutcomeTexts);
        await ActivateAsync(_pastTerm);
        var spring = await DemoPastTermSeeder.CreateCompletedVizeAsync(sp, _pastCourseId, _ownerId, SampleDir);
        await DemoPastTermSeeder.CreateCompletedFinalAsync(sp, _pastCourseId, _ownerId, SampleDir);
        await ActivateAsync(_activeTerm);
        await DemoQuestionBankSeeder.SeedAsync(_db, _olderCourseId, _pastCourseId);
        _db.ChangeTracker.Clear();
        return (autumn, spring);
    }

    // ---------- Tekrarlanan sorularda başarı düşüşü ----------

    [Fact]
    public async Task Spring_exam_S4_and_S12_dropped_increasing_questions_do_not()
    {
        var (autumn, spring) = await SeedAsync();
        var trends = await Bank.GetExamTrendsAsync(spring, _ownerId, Role);

        Assert.Equal(10, trends.ThresholdPoints);
        // S4: %81,6 → %65,8 ↓ ; S12 (Güz'de S10): %65,8 → %50 ↓
        var s4 = trends.For(4)!;
        Assert.Equal((81.6m, 65.8m, 15.8m, true), (s4.PreviousRate, s4.CurrentRate, s4.Drop, s4.IsSignificantDrop));
        Assert.Equal("Önceki %81,6 → Bu sınav %65,8", s4.Text);
        var s12 = trends.For(12)!;
        Assert.Equal((65.8m, 50m, 15.8m, true), (s12.PreviousRate, s12.CurrentRate, s12.Drop, s12.IsSignificantDrop));
        Assert.Equal(10, Assert.Single(s12.Previous).QuestionNo);
        Assert.Equal("2024-2025 Güz", s12.Previous[0].TermName);
        Assert.Equal([4, 12], trends.Drops.Select(t => t.QuestionNo));

        // Artanlar ↓ almaz: S6 %65,8 → %68,4, S19 %68,4 → %73,7, S23 %57,9 → %71,1; S1 değişmedi
        foreach (var (q, before, now) in new[] { (6, 65.8m, 68.4m), (19, 68.4m, 73.7m), (23, 57.9m, 71.1m), (1, 73.7m, 73.7m) })
        {
            var t = trends.For(q)!;
            Assert.Equal((before, now), (t.PreviousRate, t.CurrentRate));
            Assert.False(t.IsSignificantDrop);
        }
        Assert.Equal(6, trends.ByQuestion.Count);

        // "Nasıl hesaplandı?"
        Assert.Equal("Önceki = (%81,6) / 1 = %81,6 · Fark = %81,6 − %65,8 = 15,8 puan (eşik 10 puan) → belirgin düşüş", s4.Formula);
        Assert.EndsWith("→ artış", trends.For(6)!.Formula);

        // Değerler analiz raporuyla aynı (yeni hesap yok)
        var springReport = await Get<IExamReportService>().GetReportAsync(spring, _ownerId, Role);
        var autumnReport = await Get<IExamReportService>().GetReportAsync(autumn, _ownerId, Role);
        Assert.Equal(springReport.Questions.Single(q => q.QuestionNo == 4).Rate, s4.CurrentRate);
        Assert.Equal(autumnReport.Questions.Single(q => q.QuestionNo == 4).Rate, s4.PreviousRate);

        // İlk kullanımda "önceki" yok
        Assert.Empty((await Bank.GetExamTrendsAsync(autumn, _ownerId, Role)).ByQuestion);
    }

    [Fact]
    public async Task Drop_threshold_comes_from_grading_rule_of_exam_term()
    {
        var (_, spring) = await SeedAsync();
        async Task SetThresholdAsync(int points)
        {
            var rule = await _db.GradingRules.SingleAsync(r => r.AcademicTermId == _pastTerm.Id);
            rule.RepeatDropThresholdPoints = points;
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
        }
        await SetThresholdAsync(16);
        Assert.Empty((await Bank.GetExamTrendsAsync(spring, _ownerId, Role)).Drops);    // 15,8 < 16
        await SetThresholdAsync(15);
        Assert.Equal([4, 12], (await Bank.GetExamTrendsAsync(spring, _ownerId, Role)).Drops.Select(t => t.QuestionNo));

        // Dekanlık Notlandırma Kuralları'nda değiştirir (aktif dönem); doğrulama 1–100
        var rules = Get<GradingRuleService>();
        var page = await rules.GetRulePageAsync(_activeTerm.Id, UserRole.Admin);
        Assert.Equal(RepeatTrends.DefaultDropThresholdPoints, page.Rule.RepeatDropThresholdPoints);
        Assert.True((await rules.SaveRuleAsync(_activeTerm.Id, page.Rule with { RepeatDropThresholdPoints = 12 }, UserRole.Admin, _adminId)).Ok);
        Assert.Equal(12, (await rules.GetRulePageAsync(_activeTerm.Id, UserRole.Admin)).Rule.RepeatDropThresholdPoints);
        Assert.Contains(GradeRules.Validate(page.Rule with { RepeatDropThresholdPoints = 0 }), e => e.Contains("düşüş eşiği"));
        // Kapalı dönemin kuralı değişmez
        Assert.False((await rules.SaveRuleAsync(_pastTerm.Id, page.Rule with { RepeatDropThresholdPoints = 30 }, UserRole.Admin, _adminId)).Ok);
    }

    [Fact]
    public async Task Trend_access_follows_question_bank_rules()
    {
        var (_, spring) = await SeedAsync();
        Assert.Empty((await Bank.GetExamTrendsAsync(spring, _adminId, UserRole.Admin)).ByQuestion);     // Dekanlık soru bankasını görmez
        Assert.Empty((await Bank.GetExamTrendsAsync(spring, _otherId, Role)).ByQuestion);               // başka hoca
        Assert.Equal([4, 12], (await Bank.GetExamTrendsAsync(spring, _headId, UserRole.BolumBaskani)).Drops.Select(t => t.QuestionNo));
    }

    // ---------- Yeni iyileştirme kuralı ----------

    [Fact]
    public async Task Improvement_rule_repeat_drop_is_generated_and_verified()
    {
        var (_, spring) = await SeedAsync();
        var report = await Get<IExamReportService>().GetReportAsync(spring, _ownerId, Role);
        var trends = await Bank.GetExamTrendsAsync(spring, _ownerId, Role);

        // Önceki kullanımı yoksa özet (Fingerprint) Görev 28'dekiyle aynı → eski öneriler "Güncel değil" olmaz
        Assert.Equal(ImprovementRules.Fingerprint(ImprovementService.BuildRequest(report)),
            ImprovementRules.Fingerprint(ImprovementService.BuildRequest(report, trends: ExamRepeatTrends.Empty)));

        var request = ImprovementService.BuildRequest(report, trends: trends);
        Assert.Equal(81.6m, request.Questions.Single(q => q.QuestionNo == 4).PreviousRate);
        Assert.Contains("soru bankası: önceki 1 kullanımın ortalaması %81,6", ImprovementRules.Describe(request));
        var items = DemoImprovementAdvisor.Suggest(request);
        var repeat = items.Where(i => i.Kind == ImprovementKind.TekrarDusus).ToList();
        Assert.Equal([4, 12], repeat.Select(i => i.Evidence.QuestionNo!.Value));
        var s4 = repeat[0];
        Assert.Equal("Tekrarlanan soru başarısı düştü", ImprovementRules.KindName(s4.Kind));
        Assert.Equal("S4 başarısı önceki 1 kullanımın ortalamasında %81,6 iken bu sınavda %65,8; düşüş 15,8 puan, eşik 10 puan.", s4.Rationale);
        Assert.Equal("S4 önceki %81,6 → bu sınav %65,8 · düşüş 15,8 puan · ilgili çıktı: ÖÇ1 · eşik 10 puan", ImprovementRules.EvidenceSummary(s4.Evidence));
        Assert.All(items, i => Assert.Empty(ImprovementVerifier.Verify(i, request)));
        // Eski kurallar aynı: önceki kullanımlar olmadan aynı öneriler
        Assert.Equal(DemoImprovementAdvisor.Suggest(ImprovementService.BuildRequest(report)).Select(i => i.Text),
            items.Where(i => i.Kind != ImprovementKind.TekrarDusus).Select(i => i.Text));

        // Sunucu doğrulaması (Kabul Kriteri 8): sayılar soru bankasıyla tutmazsa reddedilir
        Assert.NotEmpty(ImprovementVerifier.Verify(s4 with { Evidence = s4.Evidence with { PreviousRate = 90m } }, request));
        Assert.NotEmpty(ImprovementVerifier.Verify(s4 with { Evidence = s4.Evidence with { Drop = 12m } }, request));
        Assert.NotEmpty(ImprovementVerifier.Verify(s4 with { Evidence = s4.Evidence with { Threshold = 5m } }, request));
        Assert.NotEmpty(ImprovementVerifier.Verify(s4 with { Rationale = s4.Rationale.Replace("15,8 puan", "25 puan") }, request));
        var s6 = request.Questions.Single(q => q.QuestionNo == 6);   // artan soru → iddia tutmaz
        Assert.NotEmpty(ImprovementVerifier.Verify(s4 with
        {
            Evidence = s4.Evidence with { QuestionNo = 6, QuestionLabel = "S6", QuestionRate = s6.SuccessRate, PreviousRate = s6.PreviousRate, Drop = s6.PreviousRate - s6.SuccessRate }
        }, request));

        // Tam akış: üret (sınavın dönemi açıkken) → kaydedilen öneriler arasında iki yeni kural; güncel kalır
        await ActivateAsync(_pastTerm);
        var service = Get<IImprovementService>();
        Assert.True((await service.GenerateAsync(spring, _ownerId, Role)).Ok);
        var state = await service.GetStateAsync(spring, _ownerId, Role);
        Assert.Equal(items.Count, state.Rows.Count);
        Assert.Equal(["S4", "S12"], state.Rows.Where(r => r.Kind == ImprovementKind.TekrarDusus).Select(r => r.Evidence.QuestionLabel!));
        Assert.False(state.IsStale);
        _output.WriteLine($"Bahar Ara Sınav öneri sayısı: {state.Rows.Count} (yeni kural: 2)");
    }

    // ---------- Raporlar: dosya = ekran ----------

    private async Task<ReportDocument> BuildAsync(ReportRequest request)
    {
        var result = await Get<ReportService>().BuildAsync(request, _ownerId, Role);
        Assert.True(result.Ok, $"{request.Kind}: {result.Status} {result.Message}");
        return result.Document!;
    }

    private static string PdfText(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return string.Join(" ", document.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }

    private static List<List<string[]>> WordTables(byte[] docx)
    {
        using var stream = new MemoryStream(docx);
        using var word = WordprocessingDocument.Open(stream, false);
        return word.MainDocumentPart!.Document.Body!.Elements<Table>()
            .Select(t => t.Elements<TableRow>().Select(r => r.Elements<TableCell>().Select(c => c.InnerText).ToArray()).ToList())
            .ToList();
    }

    private static string WordText(byte[] docx)
    {
        using var stream = new MemoryStream(docx);
        using var word = WordprocessingDocument.Open(stream, false);
        return string.Join("\n", word.MainDocumentPart!.Document.Body!.Descendants<Paragraph>().Select(p => p.InnerText));
    }

    private static string ExcelText(byte[] xlsx)
    {
        using var workbook = new XLWorkbook(new MemoryStream(xlsx));
        return string.Join("\n", workbook.Worksheets.SelectMany(s => s.CellsUsed()).Select(c => c.GetFormattedString()));
    }

    /// <summary>Excel: başlığında headerMarker olan tablodaki satırlar (her satır hücre metinleri).</summary>
    private static List<string[]> ExcelTableRows(IXLWorksheet ws, string headerMarker, int columns)
    {
        var header = ws.RowsUsed().First(r => r.CellsUsed().Any(c => c.GetString() == headerMarker)).RowNumber();
        var rows = new List<string[]>();
        for (var r = header + 1; !ws.Row(r).Cell(1).IsEmpty(); r++)    // tablo ilk boş satırda biter
            rows.Add(Enumerable.Range(1, columns).Select(c => ws.Row(r).Cell(c).GetFormattedString()).ToArray());
        return rows;
    }

    [Fact]
    public async Task Exam_report_previous_success_column_equals_screen_trends()
    {
        var (_, spring) = await SeedAsync();
        var trends = await Bank.GetExamTrendsAsync(spring, _ownerId, Role);
        var document = await BuildAsync(new ReportRequest(ReportKind.Sinav, ExamId: spring));

        // Excel: sayı hücresi
        using (var workbook = new XLWorkbook(new MemoryStream(ReportWriter.Write(document, ReportFormat.Excel))))
        {
            var ws = workbook.Worksheet("Soru Analizi");
            var header = ws.RowsUsed().First(r => r.CellsUsed().Any(c => c.GetString() == "Önceki başarı"));
            var column = header.CellsUsed().First(c => c.GetString() == "Önceki başarı").Address.ColumnNumber;
            IXLCell Cell(string question) => ws.RowsUsed().First(r => r.RowNumber() > header.RowNumber() && r.Cell(1).GetString() == question).Cell(column);
            Assert.Equal(81.6, Cell("4").GetDouble());
            Assert.Equal(65.8, Cell("12").GetDouble());
            Assert.Equal(65.8, Cell("6").GetDouble());
            Assert.Equal("-", Cell("2").GetString());     // bankada önceki kullanımı yok
        }

        // Word: ekrandaki metin
        var tables = WordTables(ReportWriter.Write(document, ReportFormat.Word));
        var table = tables.First(t => t[0].Contains("Önceki başarı"));
        var index = Array.IndexOf(table[0], "Önceki başarı");
        foreach (var t in trends.ByQuestion.Values)
            Assert.Equal(RepeatTrend.Pct(t.PreviousRate), table.Skip(1).First(r => r[0] == t.QuestionNo.ToString())[index]);
        var word = WordText(ReportWriter.Write(document, ReportFormat.Word));
        Assert.Contains("Önceki dönemlere göre belirgin düşen 2 soru: S4 %81,6 → %65,8 (15,8 puan düşüş); S12 %65,8 → %50 (15,8 puan düşüş).", word);

        // PDF
        var pdf = PdfText(ReportWriter.Write(document, ReportFormat.Pdf));
        Assert.Contains("Önceki başarı", pdf);
        Assert.Contains("%81,6", pdf);
        Assert.Contains("(15,8 puan düşüş)", pdf);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public async Task Sample_papers_report_uses_selected_N_and_equals_screen(int n)
    {
        var (_, spring) = await SeedAsync();
        var screen = await Get<SamplePaperService>().GetAsync(spring, n, _ownerId, Role);
        var selection = screen.Selection!;
        Assert.Equal(3 * n, selection.Picks.Count);
        Assert.Equal(screen.Report!.Statistics.Mean, selection.CenterValue);     // orta = ortalama (62,74)
        Assert.Equal(62.74m, selection.CenterValue);

        var document = await BuildAsync(new ReportRequest(ReportKind.OrnekKagitlar, ExamId: spring, SampleCount: n));
        var files = new[] { ReportFormat.Pdf, ReportFormat.Excel, ReportFormat.Word }.ToDictionary(f => f, f => ReportWriter.Write(document, f));

        // Word: seçilen kâğıtlar tablosu ekrandakiyle aynı sırada (maskeli numara, puan); 3N öğrenci bölümü
        var tables = WordTables(files[ReportFormat.Word]);
        var picks = tables.First(t => t[0].SequenceEqual(["Grup", "Öğrenci", "Öğrenci No", "Puan", "D/Y/B"])).Skip(1).ToList();
        Assert.Equal(selection.Picks.Select(p => (p.Title, p.MaskedNumber, ExamLabels.Points(p.Row.DisplayScore!.Value))),
            picks.Select(r => (r[1], r[2], r[3])));
        var word = WordText(files[ReportFormat.Word]);
        Assert.Contains($"Öğrenci {3 * n} — Düşük başarı", word);
        Assert.Contains($"Öğrenci {n + 1} — Orta başarı", word);
        Assert.Equal(n.ToString(), tables.SelectMany(t => t).First(r => r.Length == 2 && r[0] == "Her gruptan kâğıt sayısı")[1]);
        // Her kâğıdın optik formu (Word'de sembollü tablo)
        Assert.Equal(3 * n, tables.Count(t => t[0].Contains("İşaret")));

        // Excel: aynı sayı hücresi
        using (var workbook = new XLWorkbook(new MemoryStream(files[ReportFormat.Excel])))
        {
            var cell = workbook.Worksheet("Seçim Kuralı").CellsUsed().First(c => c.GetString() == "Her gruptan kâğıt sayısı").CellRight();
            Assert.Equal(n, cell.GetValue<int>());
            Assert.Equal(1 + 3 * n, workbook.Worksheets.Count);
        }
        // PDF
        var pdf = PdfText(files[ReportFormat.Pdf]);
        Assert.Contains($"Öğrenci {3 * n}", pdf);
        Assert.Contains("62,74", pdf);

        // Kimlik gizli (üç biçim)
        var students = (await Get<IScoringService>().GetScoresAsync(spring, _ownerId, Role)).Rows;
        foreach (var text in new[] { PdfText(files[ReportFormat.Pdf]), ExcelText(files[ReportFormat.Excel]), word })
            foreach (var s in students)
            {
                Assert.DoesNotContain(s.StudentNumber, text);
                Assert.DoesNotContain(s.FullName, text);
            }
    }

    [Fact]
    public async Task Sample_papers_without_count_keep_old_three_papers()
    {
        var (_, spring) = await SeedAsync();
        var document = await BuildAsync(new ReportRequest(ReportKind.OrnekKagitlar, ExamId: spring));
        Assert.Equal(1 + 3, document.Sections.Count);
        Assert.Equal("/rapor/ornek-kagitlar/pdf?sinav=5&adet=3", ReportKinds.Url(ReportKind.OrnekKagitlar, ReportFormat.Pdf, examId: 5, sampleCount: 3));

        // Bilgi: orta kâğıt ortalamaya (yeni) ve medyana (Görev 29) göre aynı öğrenci mi?
        var report = await Get<IExamReportService>().GetReportAsync(spring, _ownerId, Role);
        var rows = (await Get<IScoringService>().GetScoresAsync(spring, _ownerId, Role)).Rows;
        var byMean = SamplePapers.Select(rows, report.Statistics.Mean, 1).Group(SampleGroup.Middle).Single().Row;
        var byMedian = SamplePapers.Select(rows, report.Statistics.Median, 1).Group(SampleGroup.Middle).Single().Row;
        _output.WriteLine($"Ortalama {report.Statistics.Mean} → {byMean.DisplayScore}; medyan {report.Statistics.Median} → {byMedian.DisplayScore}");
    }

    /// <summary>
    /// Görev 35: Örnek Kâğıtlar PDF'inde her öğrenci yeni sayfada başlar; "Cevaplar (optik form)" başlığı çizimle (üst bilgi
    /// "Optik form: …") aynı sayfadadır. Öğrenci Performans raporunda da başlık + çizim birlikte.
    /// </summary>
    [Fact]
    public async Task Pdf_sample_papers_start_on_new_page_and_optik_heading_stays_with_drawing()
    {
        var (_, spring) = await SeedAsync();
        var document = await BuildAsync(new ReportRequest(ReportKind.OrnekKagitlar, ExamId: spring, SampleCount: 3));
        Assert.False(document.Sections[0].StartsOnNewPage);   // seçim kuralı ilk sayfada
        Assert.All(document.Sections.Skip(1), s => Assert.True(s.StartsOnNewPage));

        var pages = PdfPages(ReportWriter.Write(document, ReportFormat.Pdf));
        var studentPages = Enumerable.Range(1, 9)
            .Select(k => pages.FindIndex(p => p.Contains($"Öğrenci {k} — ")))
            .ToList();
        Assert.DoesNotContain(-1, studentPages);
        Assert.Equal(9, studentPages.Distinct().Count());       // her öğrenci ayrı sayfada
        Assert.DoesNotContain(0, studentPages);                  // ilk sayfa: seçim kuralı
        foreach (var index in studentPages)
            Assert.StartsWith($"Öğrenci {studentPages.IndexOf(index) + 1} — ", BodyOf(pages[index], document.Header.Title));  // sayfanın ilk içeriği öğrencinin başlığı
        AssertOptikHeadingWithDrawing(pages, expected: 9);
        // Görev 31 (Not 1): her öğrencinin kâğıdı TEK sayfa (önce ÖÇ tablosunun son satırı yeni sayfaya geçip 10 yerine 19 sayfa oluyordu):
        // 1 seçim sayfası + 9 öğrenci; ÖÇ tablosunun tamamı (son satır ÖÇ3 dahil) öğrencinin kendi sayfasında
        Assert.Equal(10, pages.Count);
        foreach (var index in studentPages)
        {
            Assert.Contains("Öğrenme Çıktısı Başarısı", pages[index]);
            Assert.Contains("ÖÇ3", pages[index].Split("Öğrenme Çıktısı Başarısı")[1]);
        }

        // Öğrenci Performans raporu: tek öğrenci, başlık + çizim aynı sayfada
        var number = (await Get<IExamReportService>().GetReportAsync(spring, _ownerId, Role)).Students.First().StudentNumber;
        var single = await BuildAsync(new ReportRequest(ReportKind.OgrenciPerformans, ExamId: spring, StudentNumber: number));
        Assert.All(single.Sections, s => Assert.False(s.StartsOnNewPage));
        AssertOptikHeadingWithDrawing(PdfPages(ReportWriter.Write(single, ReportFormat.Pdf)), expected: 1);
    }

    private static void AssertOptikHeadingWithDrawing(List<string> pages, int expected)
    {
        var headings = 0;
        foreach (var page in pages)
        {
            var count = CountOf(page, "Cevaplar (optik form)");
            headings += count;
            // Başlık sayısı kadar optik form üst bilgisi aynı sayfada (başlık sayfa sonunda tek başına kalmıyor)
            Assert.Equal(count, CountOf(page, "Optik form: Kitapçık"));
        }
        Assert.Equal(expected, headings);
    }

    private static int CountOf(string text, string value) => (text.Length - text.Replace(value, "").Length) / value.Length;

    /// <summary>Sayfa metni, sayfa üst bilgisi (rapor adı + "Selçuk Üniversitesi · SDS") çıkarılmış hâli.</summary>
    private static string BodyOf(string page, string title) => page.Replace("Selçuk Üniversitesi · SDS", "").Replace(title, "").TrimStart();

    private static List<string> PdfPages(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return document.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))).ToList();
    }

    [Fact]
    public async Task Student_report_optik_form_values_equal_screen_in_pdf_excel_word()
    {
        var (_, spring) = await SeedAsync();
        var reports = Get<IExamReportService>();
        var report = await reports.GetReportAsync(spring, _ownerId, Role);
        var number = report.Students.First().StudentNumber;
        var student = await reports.GetStudentReportAsync(spring, number, _ownerId, Role);
        var sheet = OptikSheets.Build(report, student)!;
        Assert.Equal(student.Questions.Count, sheet.Rows.Count);
        Assert.Equal(report.QuestionCount, sheet.Rows.Count);
        Assert.Equal(student.Questions.Select(q => q.Status), sheet.Rows.Select(r => r.Status));
        var expected = OptikSheets.Table(sheet);

        var document = await BuildAsync(new ReportRequest(ReportKind.OgrenciPerformans, ExamId: spring, StudentNumber: number));

        // Word: sembollü tablo birebir
        var word = ReportWriter.Write(document, ReportFormat.Word);
        var table = WordTables(word).Single(t => t[0].Contains("İşaret"));
        Assert.Equal(expected.Columns, table[0]);
        Assert.Equal(expected.Rows.Select(r => string.Join("|", r)), table.Skip(1).Select(r => string.Join("|", r)));
        Assert.Contains("Optik form: " + sheet.Summary, WordText(word));

        // Excel: aynı tablo
        using (var workbook = new XLWorkbook(new MemoryStream(ReportWriter.Write(document, ReportFormat.Excel))))
        {
            var rows = ExcelTableRows(workbook.Worksheet(1), "İşaret", expected.Columns.Count);
            Assert.Equal(expected.Rows.Select(r => string.Join("|", r)), rows.Select(r => string.Join("|", r)));
        }

        // PDF: form çizimi + üst bilgi metni (puan, D/Y/B)
        var pdf = PdfText(ReportWriter.Write(document, ReportFormat.Pdf));
        Assert.Contains($"Kitapçık {sheet.Booklet}", pdf);
        Assert.Contains($"Puan {ExamLabels.Points(sheet.Score)}", pdf);
        Assert.Contains($"Doğru {sheet.CorrectCount}", pdf);
        Assert.Contains($"Yanlış {sheet.WrongCount}", pdf);
        Assert.Contains($"Boş {sheet.BlankCount}", pdf);
    }

    /// <summary>
    /// Görev 41-A (madde 6): varsayılan her gruptan 1 kâğıt (88 / 60 / 44); her kâğıtta kitapçık, D/Y/B ve soru bazında
    /// "cevap – doğru cevap" listesi; PDF / Excel / Word aynı sayı (N) ve aynı liste; kimlik gizli.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Gorev41A_sample_papers_show_answer_list_in_all_formats(int n)
    {
        var (_, spring) = await SeedAsync();
        var screen = await Get<SamplePaperService>().GetAsync(spring, SamplePapers.DefaultPerGroup, _ownerId, Role);
        // Orta = ortalamaya (62,74) en yakın → 64 (Görev 32'den beri; medyana göre Görev 29'da 60 idi — SamplePapers.Center, BELİRSİZ)
        Assert.Equal([88m, 64m, 44m], screen.Selection!.Picks.Select(p => p.Row.DisplayScore!.Value));

        var selection = (await Get<SamplePaperService>().GetAsync(spring, n, _ownerId, Role)).Selection!;
        var document = await BuildAsync(new ReportRequest(ReportKind.OrnekKagitlar, ExamId: spring, SampleCount: n));
        Assert.Equal(1 + 3 * n, document.Sections.Count);

        var first = selection.Picks[0];
        var student = await Get<IExamReportService>().GetStudentReportAsync(spring, first.Row.StudentNumber, _ownerId, Role);
        var expected = ReportService.AnswerPair(student.Questions[0]);
        Assert.Matches(@"^[A-E-] – [A-E]+ \((D|Y|B|Çift|Geçersiz|İptal)\)$", expected);

        var word = ReportWriter.Write(document, ReportFormat.Word);
        var answerTables = WordTables(word).Where(t => t[0].SequenceEqual(ReportService.AnswerListHeaders)).ToList();
        Assert.Equal(3 * n, answerTables.Count);
        Assert.Equal(5, answerTables[0].Count - 1);                     // 25 soru, satır başına 5
        Assert.Equal(["S1", expected], answerTables[0][1].Take(2));
        Assert.Contains($"Kitapçık", WordText(word));

        var excel = ExcelText(ReportWriter.Write(document, ReportFormat.Excel));
        Assert.Contains(expected, excel);
        var pdf = PdfText(ReportWriter.Write(document, ReportFormat.Pdf));
        Assert.Contains("Soru Bazında Cevap", pdf);
        Assert.Contains($"Öğrenci {3 * n}", pdf);

        var students = (await Get<IScoringService>().GetScoresAsync(spring, _ownerId, Role)).Rows;
        foreach (var s in students)
        {
            Assert.DoesNotContain(s.StudentNumber, excel);
            Assert.DoesNotContain(s.FullName, pdf);
        }
    }

    // ---------- Görev 43-B (madde 6, MÜDEK): renkli örnek kâğıtlar ----------

    [Fact]
    public async Task Sample_papers_are_colored_by_group_and_answer_status()
    {
        var (_, spring) = await SeedAsync();
        var document = await BuildAsync(new ReportRequest(ReportKind.OrnekKagitlar, ExamId: spring, SampleCount: 1));

        // Seçilen Kâğıtlar tablosunda Grup hücresi grup renginde; renk açıklaması var
        var summary = document.Sections[0].Blocks.OfType<ReportTable>().Single();
        Assert.Equal([ReportTone.High, ReportTone.Mid, ReportTone.Low], summary.Rows.Select(r => r[0].Tone));
        Assert.Contains(document.Sections[0].Blocks.OfType<ReportParagraph>(), p => p.Text == ReportService.SampleColorLegend);

        // Her öğrencinin başında renkli şerit: grup, öğrenci, puan, D/Y/B, kitapçık
        var banners = document.Sections.Skip(1).Select(s => s.Blocks.OfType<ReportBanner>().Single()).ToList();
        Assert.Equal([ReportTone.High, ReportTone.Mid, ReportTone.Low], banners.Select(b => b.Tone));
        Assert.StartsWith("YÜKSEK BAŞARI · Öğrenci 1 · Puan ", banners[0].Text);
        Assert.All(banners, b => Assert.Matches(@"· D/Y/B \d+ / \d+ / \d+ · Kitapçık [AB]$", b.Text));

        // Soru tablosu: doğru yeşil, yanlış kırmızı, boş gri; soru no hücresi renksiz
        var answers = document.Sections.Skip(1)
            .SelectMany(s => s.Blocks.OfType<ReportTable>().Where(t => t.Columns.SequenceEqual(ReportService.AnswerListHeaders)))
            .SelectMany(t => t.Rows).SelectMany(r => r).Where(c => c.Text.Length > 0).ToList();
        Assert.All(answers.Where(c => c.Text.StartsWith('S')), c => Assert.Equal(ReportTone.None, c.Tone));
        Assert.All(answers.Where(c => c.Text.EndsWith("(D)")), c => Assert.Equal(ReportTone.Success, c.Tone));
        Assert.All(answers.Where(c => c.Text.EndsWith("(Y)")), c => Assert.Equal(ReportTone.Error, c.Tone));
        Assert.All(answers.Where(c => c.Text.EndsWith("(B)")), c => Assert.Equal(ReportTone.Muted, c.Tone));
        Assert.Contains(answers, c => c.Tone == ReportTone.Success);
        Assert.Contains(answers, c => c.Tone == ReportTone.Error);
    }

    [Fact]
    public async Task Sample_paper_colors_are_written_to_pdf_excel_and_word()
    {
        var (_, spring) = await SeedAsync();
        var document = await BuildAsync(new ReportRequest(ReportKind.OrnekKagitlar, ExamId: spring, SampleCount: 1));

        // Excel: şerit koyu yeşil zemin + beyaz yazı; doğru cevap hücresi açık yeşil
        using (var workbook = new XLWorkbook(new MemoryStream(ReportWriter.Write(document, ReportFormat.Excel))))
        {
            var cells = workbook.Worksheets.SelectMany(w => w.CellsUsed()).ToList();
            var banner = cells.First(c => c.GetString().StartsWith("YÜKSEK BAŞARI"));
            Assert.Equal(XLColor.FromHtml("#2E7D32"), banner.Style.Fill.BackgroundColor);
            Assert.Equal(XLColor.FromHtml("#FFFFFF"), banner.Style.Font.FontColor);
            var correct = cells.First(c => c.GetString().EndsWith("(D)"));
            Assert.Equal(XLColor.FromHtml("#DFF2E1"), correct.Style.Fill.BackgroundColor);
            var wrong = cells.First(c => c.GetString().EndsWith("(Y)"));
            Assert.Equal(XLColor.FromHtml("#FBE0E0"), wrong.Style.Fill.BackgroundColor);
        }

        // Word: şerit ve hücre zeminleri (shading)
        using (var word = WordprocessingDocument.Open(new MemoryStream(ReportWriter.Write(document, ReportFormat.Word)), false))
        {
            var fills = word.MainDocumentPart!.Document.Descendants<Shading>().Select(s => s.Fill?.Value).ToHashSet();
            Assert.Contains("2E7D32", fills);   // yüksek grup şeridi
            Assert.Contains("EBB805", fills);   // orta grup şeridi (altın)
            Assert.Contains("C62828", fills);   // düşük grup şeridi
            Assert.Contains("DFF2E1", fills);   // doğru
            Assert.Contains("FBE0E0", fills);   // yanlış
        }

        // PDF: şerit metni, her öğrenci yine tek sayfa (1 seçim + 3 öğrenci)
        var pages = PdfPages(ReportWriter.Write(document, ReportFormat.Pdf));
        Assert.Equal(4, pages.Count);
        Assert.Contains("YÜKSEK BAŞARI", pages[1]);
        Assert.Contains("ORTA BAŞARI", pages[2]);
        Assert.Contains("DÜŞÜK BAŞARI", pages[3]);
        // Kimlik gizli
        var students = (await Get<IScoringService>().GetScoresAsync(spring, _ownerId, Role)).Rows;
        Assert.All(students, s => Assert.DoesNotContain(s.FullName, string.Join(" ", pages)));
    }
}
