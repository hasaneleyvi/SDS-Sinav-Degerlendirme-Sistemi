using System.Globalization;
using System.Net;
using System.Text;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;
using Sds.Web.Services.Reports;
using UglyToad.PdfPig;

namespace Sds.Tests;

/// <summary>
/// Görev 29 (Yönerge §5, Kabul Kriteri 9): raporlar PDF + Excel + Word. Demo ile aynı veri: 2024-2025 Güz (ters dosyalar, eski ÖÇ3) ve
/// 2025-2026 Bahar Bulut Bilişim (Ara Sınav ortalama 62,74; Dönem 63,20 / %82,5). Değerler: ekran servisi = PDF (PdfPig metni) = Excel (hücre) = Word (metin).
/// </summary>
public sealed partial class ReportTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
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
    private readonly int _otherHeadId;
    private readonly int _adminId;
    private readonly int _departmentId;
    private readonly int _otherDepartmentId;

    static ReportTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public ReportTests()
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
        var otherHead = new User { Email = "e@test", FullName = "Prof. Dr. Ahmet Kurt", EmployeeNumber = "5", Role = UserRole.BolumBaskani, PasswordHash = "x" };
        var admin = new User { Email = "d@test", FullName = "Dekan", EmployeeNumber = "4", Role = UserRole.Admin, PasswordHash = "x" };
        var faculty = new Faculty { Name = "Teknoloji Fakültesi" };
        var dept = TestDepartments.New(faculty: faculty);
        var otherDept = TestDepartments.New("Elektrik-Elektronik Mühendisliği", "EEM", faculty);
        head.Department = dept;
        otherHead.Department = otherDept;
        Course NewCourse(AcademicTerm term)
        {
            var c = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 4, Department = dept };
            c.CourseInstructors.Add(new CourseInstructor { Course = c, User = owner });
            return c;
        }
        var older = NewCourse(_olderTerm);
        var past = NewCourse(_pastTerm);
        var active = NewCourse(_activeTerm);
        _db.AddRange(owner, other, head, otherHead, admin, older, past, active, otherDept);
        foreach (var t in new[] { _olderTerm, _pastTerm, _activeTerm })
            _db.GradingRules.Add(GradingRuleService.CreateRule(t, GradeRules.Default));
        _db.OptikFormSettings.Add(OptikTemplateStore.FacultyLayout());   // Faz 4: örnek dosyalar Fakülte Formu düzeninde
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, dept, head);
        TestDepartments.MakeHead(_db, otherDept, otherHead);
        (_olderCourseId, _pastCourseId) = (older.Id, past.Id);
        (_ownerId, _otherId, _headId, _otherHeadId, _adminId) = (owner.Id, other.Id, head.Id, otherHead.Id, admin.Id);
        (_departmentId, _otherDepartmentId) = (dept.Id, otherDept.Id);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
        _connection.Dispose();
    }

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();
    private ReportService Reports => Get<ReportService>();
    private static string SampleDir => TestSamples.DemoDir;

    private async Task ActivateAsync(AcademicTerm term)
    {
        await Get<TermService>().SetActiveAsync(term.Id, UserRole.Admin);
        _db.ChangeTracker.Clear();
    }

    /// <summary>Demo ile aynı (SeedData). 2025-2026 Bahar Ara Sınav Id'si döner.</summary>
    /// <summary>Görev 41-D: dersin raporları Bölüm Başkanlığına gönderilmiş say (demo seed ile aynı durum).</summary>
    private async Task SubmitReportsAsync(int courseId)
    {
        _db.ReportSubmissions.Add(new ReportSubmission { CourseId = courseId, Status = ReportSubmissionStatus.Gonderildi, SubmissionCount = 1 });
        await _db.SaveChangesAsync();
    }

    private async Task<int> SeedAsync()
    {
        var sp = _scope.ServiceProvider;
        await ActivateAsync(_olderTerm);
        await DemoPastTermSeeder.CreateCompletedExamAsync(sp, _olderCourseId, _ownerId, SampleDir,
            ExamType.Vize, DemoPastTermSeeder.FinalOptikFile, DemoPastTermSeeder.OlderOutcomeTexts);
        await DemoPastTermSeeder.CreateCompletedExamAsync(sp, _olderCourseId, _ownerId, SampleDir,
            ExamType.Final, DemoPastTermSeeder.VizeOptikFile, DemoPastTermSeeder.OlderOutcomeTexts);
        await ActivateAsync(_pastTerm);
        var vize = await DemoPastTermSeeder.CreateCompletedVizeAsync(sp, _pastCourseId, _ownerId, SampleDir);
        await DemoPastTermSeeder.CreateCompletedFinalAsync(sp, _pastCourseId, _ownerId, SampleDir);
        await ActivateAsync(_activeTerm);
        return vize;
    }

    private async Task<ReportDocument> BuildAsync(ReportRequest request, int? userId = null, UserRole role = Role)
    {
        var result = await Reports.BuildAsync(request, userId ?? _ownerId, role);
        Assert.True(result.Ok, $"{request.Kind}: {result.Status} {result.Message}");
        return result.Document!;
    }

    // ---------- Okuyucular (dosyadan geri okuma) ----------

    /// <summary>PDF metni (PdfPig): tüm sayfaların kelimeleri boşlukla.</summary>
    private static string PdfText(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return string.Join(" ", document.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }

    /// <summary>Word: tüm tablolar → satırlar → hücre metinleri.</summary>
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

    /// <summary>Excel: etiketin sağındaki hücre (anahtar–değer).</summary>
    private static IXLCell ExcelValue(XLWorkbook workbook, string sheet, string label) =>
        workbook.Worksheet(sheet).CellsUsed().First(c => c.Address.ColumnNumber == 1 && c.GetString() == label).CellRight();

    /// <summary>Excel tablosu: başlık satırında headerColumn, ilk sütunu rowKey olan satırın o sütundaki hücresi.</summary>
    private static IXLCell ExcelTableCell(XLWorkbook workbook, string sheet, string headerMarker, string rowKey, string column)
    {
        var ws = workbook.Worksheet(sheet);
        var header = ws.RowsUsed().First(r => r.CellsUsed().Any(c => c.GetString() == headerMarker));
        var index = header.CellsUsed().First(c => c.GetString() == column).Address.ColumnNumber;
        var row = ws.RowsUsed().First(r => r.RowNumber() > header.RowNumber() && r.Cell(1).GetString() == rowKey);
        return row.Cell(index);
    }

    /// <summary>Word tablosu: başlığında headerMarker olan tabloda ilk hücresi rowKey olan satırın column sütunu.</summary>
    private static string WordTableCell(List<List<string[]>> tables, string headerMarker, string rowKey, string column)
    {
        var table = tables.First(t => t.Count > 0 && t[0].Contains(headerMarker));
        var index = Array.IndexOf(table[0], column);
        return table.Skip(1).First(r => r[0] == rowKey)[index];
    }

    private static string WordPair(List<List<string[]>> tables, string label) =>
        tables.SelectMany(t => t).First(r => r.Length == 2 && r[0] == label)[1];

    private static string Pct(decimal value) => "%" + ExamLabels.Points(value);

    // ---------- Kabul Kriteri 9: ekran = PDF = Excel = Word ----------

    [Fact]
    public async Task Exam_report_values_in_pdf_excel_and_word_equal_screen_service()
    {
        var vize = await SeedAsync();
        var screen = await Get<IExamReportService>().GetReportAsync(vize, _ownerId, Role);
        Assert.True(screen.Ok);
        // Mevcut değerler değişmedi (Görev 26/28 demo değeri)
        Assert.Equal(62.74m, screen.Statistics.Mean);
        var question = screen.Questions.First(q => !q.IsCancelled);
        var outcome = screen.Outcomes.First(o => o.Rate is not null);

        var document = await BuildAsync(new ReportRequest(ReportKind.Sinav, ExamId: vize));
        Assert.Equal("TF-BM-SBA-01", document.Header.FormCode);

        // Excel: hücreden (sayı hücresi; değer ekrandakiyle aynı)
        using (var workbook = new XLWorkbook(new MemoryStream(ReportWriter.Write(document, ReportFormat.Excel))))
        {
            Assert.Equal(screen.Statistics.Mean, (decimal)ExcelValue(workbook, "Sınıf Geneli", "Ortalama").GetDouble());
            Assert.Equal(screen.Statistics.Median, (decimal)ExcelValue(workbook, "Sınıf Geneli", "Medyan").GetDouble());
            Assert.Equal(screen.PassRate, (decimal)ExcelValue(workbook, "Sınıf Geneli", "Başarı Oranı (≥ 50)").GetDouble());
            Assert.Equal(question.Rate, (decimal)ExcelTableCell(workbook, "Soru Analizi", "Ayırt edicilik (D)", question.QuestionNo.ToString(), "Başarı").GetDouble());
            Assert.Equal(outcome.Rate, (decimal)ExcelTableCell(workbook, "Öğrenme Çıktıları", "Başarı oranı", outcome.Label, "Başarı oranı").GetDouble());
            Assert.Equal(question.CorrectCount, ExcelTableCell(workbook, "Soru Analizi", "Ayırt edicilik (D)", question.QuestionNo.ToString(), "Doğru").GetValue<int>());
        }

        // Word: metinden (ekrandaki biçim: virgül ondalık, % önde)
        var tables = WordTables(ReportWriter.Write(document, ReportFormat.Word));
        Assert.Equal(ExamLabels.Points(screen.Statistics.Mean), WordPair(tables, "Ortalama"));
        Assert.Equal("62,74", WordPair(tables, "Ortalama"));
        Assert.Equal(ExamLabels.Points(screen.Statistics.Median), WordPair(tables, "Medyan"));
        Assert.Equal(Pct(screen.PassRate), WordPair(tables, "Başarı Oranı (≥ 50)"));
        Assert.Equal(Pct(question.Rate!.Value), WordTableCell(tables, "Ayırt edicilik (D)", question.QuestionNo.ToString(), "Başarı"));
        Assert.Equal(Pct(outcome.Rate!.Value), WordTableCell(tables, "Başarı oranı", outcome.Label, "Başarı oranı"));

        // PDF: PdfPig ile metinden (etiket ve değer aynı satırda)
        var pdf = PdfText(ReportWriter.Write(document, ReportFormat.Pdf));
        Assert.Contains($"Ortalama {ExamLabels.Points(screen.Statistics.Mean)}", pdf);
        Assert.Contains($"Medyan {ExamLabels.Points(screen.Statistics.Median)}", pdf);
        Assert.Contains($"(≥ 50) {Pct(screen.PassRate)}", pdf);
        Assert.Contains(Pct(question.Rate!.Value), pdf);
        Assert.Contains($"{outcome.Label} ", pdf);
        Assert.Contains(Pct(outcome.Rate!.Value), pdf);
    }

    [Fact]
    public async Task Term_report_values_in_pdf_excel_and_word_equal_screen_service()
    {
        await SeedAsync();
        var screen = await Get<TermAnalysisService>().GetAnalysisAsync(_pastCourseId, _ownerId, Role);
        Assert.True(screen.Ok);
        Assert.Equal(63.20m, screen.Summary.Mean);       // eski değer değişmedi
        Assert.Equal(82.5m, screen.Summary.PassRate);
        var outcome = screen.Outcomes.First(o => o.Measured);

        var document = await BuildAsync(new ReportRequest(ReportKind.Donem, CourseId: _pastCourseId));
        Assert.Equal("TF-BM-SBA-02", document.Header.FormCode);

        using (var workbook = new XLWorkbook(new MemoryStream(ReportWriter.Write(document, ReportFormat.Excel))))
        {
            Assert.Equal(screen.Summary.Mean, (decimal)ExcelValue(workbook, "Özet", "Ağırlıklı Ortalama").GetDouble());
            Assert.Equal(screen.Summary.Median, (decimal)ExcelValue(workbook, "Özet", "Medyan").GetDouble());
            Assert.Equal(screen.Summary.PassRate, (decimal)ExcelValue(workbook, "Özet", "Geçme Oranı (FF değil)").GetDouble());
            Assert.Equal(outcome.Rate, (decimal)ExcelTableCell(workbook, "Öğrenme Çıktıları", "Ölçüldüğü sınavlar", outcome.Label, "Başarı oranı").GetDouble());
        }
        var tables = WordTables(ReportWriter.Write(document, ReportFormat.Word));
        Assert.Equal("63,20", WordPair(tables, "Ağırlıklı Ortalama"));
        Assert.Equal(ExamLabels.TwoDecimals(screen.Summary.Median!.Value), WordPair(tables, "Medyan"));
        Assert.Equal("%82,5", WordPair(tables, "Geçme Oranı (FF değil)"));
        Assert.Equal(Pct(outcome.Rate!.Value), WordTableCell(tables, "Ölçüldüğü sınavlar", outcome.Label, "Başarı oranı"));

        var pdf = PdfText(ReportWriter.Write(document, ReportFormat.Pdf));
        Assert.Contains("Ağırlıklı Ortalama 63,20", pdf);
        Assert.Contains("(FF değil) %82,5", pdf);
        Assert.Contains(Pct(outcome.Rate!.Value), pdf);

        // Görev 31 (Not 9): DC "Şartlı geçer" (harf aralıkları ve sayılar aynı: DC 8 öğrenci; DC alt sınırı 50)
        Assert.Equal(8, screen.Letters.Single(l => l.Letter == "DC").Count);
        Assert.Equal(50, GradeRules.Default.Letters.Single(l => l.Letter == "DC").MinScore);
        using (var workbook = new XLWorkbook(new MemoryStream(ReportWriter.Write(document, ReportFormat.Excel))))
        {
            Assert.Equal("Şartlı geçer", ExcelTableCell(workbook, "Harf Dağılımı", "Harf", "DC", "Açıklama").GetString());
            Assert.Equal("", ExcelTableCell(workbook, "Harf Dağılımı", "Harf", "CC", "Açıklama").GetString());
            Assert.Equal(8, (int)ExcelTableCell(workbook, "Harf Dağılımı", "Harf", "DC", "Öğrenci").GetDouble());
        }
        Assert.Equal("Şartlı geçer", WordTableCell(tables, "Harf", "DC", "Açıklama"));
        Assert.Contains("DC 8 %20 Şartlı geçer", pdf);
        Assert.Contains("Kesin karar OBİS'te YANO'ya göre verilir.", pdf);
    }

    [Fact]
    public async Task Course_outcome_report_equals_term_analysis_outcome_rows()
    {
        await SeedAsync();
        var screen = await Get<TermAnalysisService>().GetAnalysisAsync(_pastCourseId, _ownerId, Role);
        var document = await BuildAsync(new ReportRequest(ReportKind.OgrenmeCiktilari, CourseId: _pastCourseId));
        var tables = WordTables(ReportWriter.Write(document, ReportFormat.Word));
        // Demo: ÖÇ1 %88,2 · ÖÇ2 %88,2 · ÖÇ3 %86,8 (değişmedi)
        foreach (var (label, expected) in new[] { ("ÖÇ1", "%88,2"), ("ÖÇ2", "%88,2"), ("ÖÇ3", "%86,8") })
        {
            Assert.Equal(expected, WordTableCell(tables, "Ölçüldüğü sınavlar", label, "Başarı oranı"));
            Assert.Equal(Pct(screen.Outcomes.First(o => o.Label == label).Rate!.Value), expected);
        }
    }

    // ---------- Öğrenci kimliği: toplu raporda gizli, tek öğrenci raporunda görünür ----------

    private async Task<List<(string Number, string Name)>> AttendedStudentsAsync(int examId) =>
        (await Get<IScoringService>().GetScoresAsync(examId, _ownerId, Role)).Rows.Select(r => (r.StudentNumber, r.FullName)).ToList();

    [Theory]
    [InlineData(ReportKind.Sinav)]
    [InlineData(ReportKind.OrnekKagitlar)]
    [InlineData(ReportKind.Iyilestirme)]
    public async Task Collective_reports_do_not_contain_student_names_or_numbers(ReportKind kind)
    {
        var vize = await SeedAsync();
        var students = await AttendedStudentsAsync(vize);
        Assert.NotEmpty(students);
        var document = await BuildAsync(new ReportRequest(kind, ExamId: vize));

        var texts = new[]
        {
            PdfText(ReportWriter.Write(document, ReportFormat.Pdf)),
            ExcelText(ReportWriter.Write(document, ReportFormat.Excel)),
            WordText(ReportWriter.Write(document, ReportFormat.Word))
        };
        foreach (var text in texts)
            foreach (var (number, name) in students)
            {
                Assert.DoesNotContain(number, text);
                Assert.DoesNotContain(name, text);
            }
    }

    [Fact]
    public async Task Sample_papers_pick_high_middle_low_and_mask_identity()
    {
        var vize = await SeedAsync();
        var screen = await Get<IExamReportService>().GetReportAsync(vize, _ownerId, Role);
        var scores = (await Get<IScoringService>().GetScoresAsync(vize, _ownerId, Role)).Rows;
        var picks = SamplePapers.Pick(scores, screen.Statistics.Median);
        Assert.Equal(3, picks.Count);
        Assert.Equal(screen.Statistics.Max, picks[0].Row.DisplayScore);
        Assert.Equal(screen.Statistics.Min, picks[2].Row.DisplayScore);
        var mid = picks[1].Row.DisplayScore!.Value;
        Assert.All(scores.Where(r => r.Attended && r != picks[0].Row && r != picks[2].Row),
            r => Assert.True(Math.Abs(mid - screen.Statistics.Median) <= Math.Abs(r.DisplayScore!.Value - screen.Statistics.Median)));

        var document = await BuildAsync(new ReportRequest(ReportKind.OrnekKagitlar, ExamId: vize));
        var word = WordText(ReportWriter.Write(document, ReportFormat.Word));
        Assert.Contains("Seçim kuralı", word);
        Assert.Contains("Öğrenci 1 — Yüksek başarı", word);
        Assert.Contains("Öğrenci 3 — Düşük başarı", word);
        var tables = WordTables(ReportWriter.Write(document, ReportFormat.Word));
        Assert.Contains(tables.SelectMany(t => t), r => r.Length == 2 && r[0] == "Öğrenci No" && r[1] == SamplePapers.Mask(picks[0].Row.StudentNumber));
        Assert.Contains(tables.SelectMany(t => t), r => r.Length == 2 && r[0] == "Puan" && r[1] == ExamLabels.Points(picks[0].Row.DisplayScore!.Value));
    }

    [Fact]
    public async Task Single_student_report_shows_identity_answers_and_outcomes()
    {
        var vize = await SeedAsync();
        var (number, name) = (await AttendedStudentsAsync(vize)).First();
        var screen = await Get<IExamReportService>().GetStudentReportAsync(vize, number, _ownerId, Role);
        Assert.True(screen.Ok);
        Assert.NotEmpty(screen.Outcomes);

        var document = await BuildAsync(new ReportRequest(ReportKind.OgrenciPerformans, ExamId: vize, StudentNumber: number));
        Assert.EndsWith(".pdf", document.FileName(ReportFormat.Pdf));
        foreach (var text in new[]
                 {
                     PdfText(ReportWriter.Write(document, ReportFormat.Pdf)),
                     ExcelText(ReportWriter.Write(document, ReportFormat.Excel)),
                     WordText(ReportWriter.Write(document, ReportFormat.Word))
                 })
        {
            Assert.Contains(number, text);
            Assert.Contains(name, text);
        }
        var tables = WordTables(ReportWriter.Write(document, ReportFormat.Word));
        Assert.Equal(ExamLabels.Points(screen.Score!.DisplayScore!.Value), WordPair(tables, "Puan"));
        var o = screen.Outcomes.First(x => x.Percent is not null);
        Assert.Equal(Pct(o.Percent!.Value), WordTableCell(tables, "ÖÇ puanı", o.Label, "ÖÇ puanı"));
    }

    [Fact]
    public async Task Student_outcome_result_uses_same_formula_as_class_calculation()
    {
        // Tek öğrenci: ÖÇ puanı = Σ(alınan × ağırlık) / Σ(tam × ağırlık); sınıf hesabında başarılı sayılmasıyla aynı karar
        OutcomeLink[] links = [new(1, 1, OutcomeLinkRole.Birincil, 70), new(1, 2, OutcomeLinkRole.Ikincil, 30)];
        var student = new Dictionary<int, QuestionPoints> { [1] = new(4, 4), [2] = new(0, 4) };
        var result = OutcomeAnalysis.StudentResult(links, student, 50);
        Assert.Equal(70m, result!.Value.Percent);
        Assert.True(result.Value.Successful);
        var cls = OutcomeAnalysis.Calculate(links, [student], new Dictionary<int, decimal> { [1] = 4, [2] = 4 }, 75);
        Assert.Equal(0, cls.Successful);
        Assert.False(OutcomeAnalysis.StudentResult(links, student, 75)!.Value.Successful);
    }

    // ---------- Yetki (sunucuda) ----------

    [Theory]
    [InlineData(ReportKind.Sinav)]
    [InlineData(ReportKind.OrnekKagitlar)]
    [InlineData(ReportKind.Iyilestirme)]
    [InlineData(ReportKind.OgrenciPerformans)]
    public async Task Other_instructor_and_other_department_head_cannot_download_exam_reports(ReportKind kind)
    {
        var vize = await SeedAsync();
        var number = (await AttendedStudentsAsync(vize)).First().Number;
        var request = new ReportRequest(kind, ExamId: vize, StudentNumber: number);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.BuildAsync(request, _otherId, Role)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.BuildAsync(request, _otherHeadId, UserRole.BolumBaskani)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.BuildAsync(request, _adminId, UserRole.Admin)).Status);
        // Kendi bölümünün başkanı görüntüleyebilir (Yönerge §2: izler)
        // Görev 41-D: rapor Bölüm Başkanlığına gönderilmeden başkan da göremez; gönderilince görür (Dekanlık da, kendi fakültesi)
        Assert.Equal(ReportStatus.Forbidden, (await Reports.BuildAsync(request, _headId, UserRole.BolumBaskani)).Status);
        await SubmitReportsAsync(await _db.Exams.Where(e => e.Id == vize).Select(e => e.CourseId).SingleAsync());
        Assert.Equal(ReportStatus.Ok, (await Reports.BuildAsync(request, _headId, UserRole.BolumBaskani)).Status);
        Assert.Equal(ReportStatus.Ok, (await Reports.BuildAsync(request, _adminId, UserRole.Admin)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.BuildAsync(request, _otherHeadId, UserRole.BolumBaskani)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.BuildAsync(request, _otherId, Role)).Status);
    }

    [Theory]
    [InlineData(ReportKind.Donem)]
    [InlineData(ReportKind.OgrenmeCiktilari)]
    public async Task Other_instructor_and_other_department_head_cannot_download_course_reports(ReportKind kind)
    {
        await SeedAsync();
        var request = new ReportRequest(kind, CourseId: _pastCourseId);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.BuildAsync(request, _otherId, Role)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.BuildAsync(request, _otherHeadId, UserRole.BolumBaskani)).Status);
        // Görev 41-D: gönderilmeden başkan göremez, eğitmen her zaman görür
        Assert.Equal(ReportStatus.Forbidden, (await Reports.BuildAsync(request, _headId, UserRole.BolumBaskani)).Status);
        Assert.Equal(ReportStatus.Ok, (await Reports.BuildAsync(request, _ownerId, Role)).Status);
        await SubmitReportsAsync(_pastCourseId);
        Assert.Equal(ReportStatus.Ok, (await Reports.BuildAsync(request, _headId, UserRole.BolumBaskani)).Status);
        Assert.Equal(ReportStatus.Ok, (await Reports.BuildAsync(request, _ownerId, Role)).Status);
    }

    [Fact]
    public async Task Department_report_only_own_department_for_head_and_all_for_dean()
    {
        await SeedAsync();
        var own = new ReportRequest(ReportKind.Bolum, DepartmentId: _departmentId, TermId: _pastTerm.Id);
        var otherDept = new ReportRequest(ReportKind.Bolum, DepartmentId: _otherDepartmentId, TermId: _pastTerm.Id);
        Assert.Equal(ReportStatus.Ok, (await Reports.BuildAsync(own, _headId, UserRole.BolumBaskani)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.BuildAsync(otherDept, _headId, UserRole.BolumBaskani)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.BuildAsync(own, _otherHeadId, UserRole.BolumBaskani)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.BuildAsync(own, _ownerId, Role)).Status);
        Assert.Equal(ReportStatus.Ok, (await Reports.BuildAsync(own, _adminId, UserRole.Admin)).Status);
        Assert.Equal(ReportStatus.Ok, (await Reports.BuildAsync(otherDept, _adminId, UserRole.Admin)).Status);
    }

    [Fact]
    public async Task Faculty_report_only_for_dean()
    {
        await SeedAsync();
        var request = new ReportRequest(ReportKind.Fakulte, TermId: _pastTerm.Id);
        Assert.Equal(ReportStatus.Ok, (await Reports.BuildAsync(request, _adminId, UserRole.Admin)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.BuildAsync(request, _headId, UserRole.BolumBaskani)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.BuildAsync(request, _ownerId, Role)).Status);
    }

    [Fact]
    public async Task Department_and_faculty_reports_use_term_evaluation_numbers()
    {
        await SeedAsync();
        var departments = Get<DepartmentReportService>();
        // Görev 41-D: gönderilmeden sayılmaz ("Henüz gönderilmedi"); gönderilince aynı sayılar
        var before = Assert.Single((await departments.GetDepartmentReportAsync(_departmentId, _pastTerm.Id, _adminId, UserRole.Admin)).Courses);
        Assert.Equal((false, false, null, "Henüz gönderilmedi"), (before.Submitted, before.Completed, before.Mean, before.CompletedText));
        await SubmitReportsAsync(_pastCourseId);
        var report = await departments.GetDepartmentReportAsync(_departmentId, _pastTerm.Id, _adminId, UserRole.Admin);
        var course = Assert.Single(report.Courses);
        Assert.True(course.Completed);
        Assert.Equal(40, course.StudentCount);
        Assert.Equal(63.20m, course.Mean);
        Assert.Equal(82.5m, course.PassRate);
        Assert.Equal("Ölçülen ÖÇ 3/3 · en düşük ÖÇ3 %86,8", course.OutcomeSummary);

        // Aktif dönemde (sınav yok) değerlendirme tamamlanmadı
        var active = await departments.GetDepartmentReportAsync(_departmentId, _activeTerm.Id, _headId, UserRole.BolumBaskani);
        Assert.False(Assert.Single(active.Courses).Completed);

        var faculty = await departments.GetFacultyReportAsync(_pastTerm.Id, _adminId, UserRole.Admin);
        var bm = faculty.Departments.Single(d => d.DepartmentId == _departmentId);
        Assert.Equal((1, 1, 40, 63.20m, 82.5m), (bm.CourseCount, bm.CompletedCount, bm.StudentCount, bm.Mean, bm.PassRate));
        var eem = faculty.Departments.Single(d => d.DepartmentId == _otherDepartmentId);
        Assert.Equal(0, eem.CourseCount);

        // İndirilen bölüm raporu aynı nesneden: Word'de ortalama ve geçme oranı
        var document = await BuildAsync(new ReportRequest(ReportKind.Bolum, DepartmentId: _departmentId, TermId: _pastTerm.Id), _headId, UserRole.BolumBaskani);
        var tables = WordTables(ReportWriter.Write(document, ReportFormat.Word));
        Assert.Equal("63,20", WordTableCell(tables, "Değerlendirme tamamlandı mı", "3301767 Bulut Bilişim", "Ortalama"));
        Assert.Equal("%82,5", WordTableCell(tables, "Değerlendirme tamamlandı mı", "3301767 Bulut Bilişim", "Geçme oranı"));
    }

    // ---------- Türkçe karakterler, üst bilgi, dosya adı, işlem kaydı ----------

    [Fact]
    public async Task Turkish_characters_survive_in_word_excel_and_pdf()
    {
        var vize = await SeedAsync();
        var document = await BuildAsync(new ReportRequest(ReportKind.Sinav, ExamId: vize));
        var word = WordText(ReportWriter.Write(document, ReportFormat.Word));
        var excel = ExcelText(ReportWriter.Write(document, ReportFormat.Excel));
        var pdf = PdfText(ReportWriter.Write(document, ReportFormat.Pdf));
        foreach (var text in new[] { word, excel, pdf })
        {
            Assert.Contains("ÖÇ", text);
            Assert.Contains("Şık", text);
            Assert.Contains("ı", text);
            Assert.Contains("Öğrenme Çıktıları", text);
            Assert.Contains("Selçuk Üniversitesi", text);
            Assert.Contains("Dr. Öğr. Üyesi Şükrü Aydoğan", text);
        }
        using var workbook = new XLWorkbook(new MemoryStream(ReportWriter.Write(document, ReportFormat.Excel)));
        Assert.Contains(workbook.Worksheets, s => s.Name == "Öğrenme Çıktıları");
    }

    [Fact]
    public async Task Header_contains_required_fields_and_file_name_is_ascii()
    {
        var vize = await SeedAsync();
        var document = await BuildAsync(new ReportRequest(ReportKind.Sinav, ExamId: vize));
        var h = document.Header;
        Assert.Equal("Teknoloji Fakültesi", h.Faculty);
        Assert.Equal("Bilgisayar Mühendisliği", h.Department);
        Assert.Equal("2025-2026", h.AcademicYear);
        Assert.Equal("Bahar", h.Semester);
        Assert.Equal("3301767 Bulut Bilişim", h.Course);
        Assert.Equal("Sorumlu: Dr. Öğr. Üyesi Şükrü Aydoğan", h.Instructors);
        Assert.Equal("Ara Sınav · Çoktan Seçmeli", h.Exam);
        var labels = h.Lines.Select(l => l.Label).ToList();
        Assert.Equal(["Üniversite / Fakülte", "Bölüm", "Öğretim yılı", "Dönem", "Ders", "Öğretim elemanı", "Sınav türü / bileşeni", "Rapor tarihi", "Form kodu"], labels);
        var date = h.ReportDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        Assert.Equal($"SDS_SBA01_3301767_2025-2026_Bahar_{date}.xlsx", document.FileName(ReportFormat.Excel));
        Assert.Equal($"SDS_SBA01_3301767_2025-2026_Bahar_{date}.docx", document.FileName(ReportFormat.Word));
        Assert.Equal("2024-2025_Guz", ReportDocument.Ascii("2024-2025 Güz"));
        Assert.Equal("Ogrenci_Calisma_Sinavi_Ici", ReportDocument.Ascii("Öğrenci Çalışma Sınavı İçi"));

        // Word ve PDF'te üst bilgi satırları
        var tables = WordTables(ReportWriter.Write(document, ReportFormat.Word));
        Assert.Equal("Selçuk Üniversitesi / Teknoloji Fakültesi", WordPair(tables, "Üniversite / Fakülte"));
        Assert.Equal("TF-BM-SBA-01", WordPair(tables, "Form kodu"));
        Assert.Contains("TF-BM-SBA-01", PdfText(ReportWriter.Write(document, ReportFormat.Pdf)));
    }

    [Fact]
    public async Task Not_completed_or_missing_items_return_status_instead_of_file()
    {
        await SeedAsync();
        Assert.Equal(ReportStatus.NotFound, (await Reports.BuildAsync(new ReportRequest(ReportKind.Sinav, ExamId: 9999), _ownerId, Role)).Status);
        Assert.Equal(ReportStatus.Invalid, (await Reports.BuildAsync(new ReportRequest(ReportKind.Sinav), _ownerId, Role)).Status);
        // Aktif dönem dersi: Dönem Değerlendirme açık değil
        var activeCourse = await _db.Courses.Where(c => c.AcademicTermId == _activeTerm.Id).Select(c => c.Id).FirstAsync();
        var term = await Reports.BuildAsync(new ReportRequest(ReportKind.Donem, CourseId: activeCourse), _ownerId, Role);
        Assert.Equal(ReportStatus.NotAvailable, term.Status);
    }

    [Fact]
    public async Task Download_is_written_to_audit_log_with_kind_format_and_course()
    {
        var vize = await SeedAsync();
        var result = await Reports.BuildAsync(new ReportRequest(ReportKind.Sinav, ExamId: vize), _ownerId, Role);
        var fileName = result.Document!.FileName(ReportFormat.Pdf);
        await ReportEndpoints.LogAsync(Get<IAuditService>(), _ownerId, result, result.Document, ReportFormat.Pdf, fileName);

        var log = await _db.AuditLogs.AsNoTracking().OrderByDescending(l => l.Id).FirstAsync();
        Assert.Equal(AuditAction.ReportDownloaded, log.Action);
        Assert.Equal(AuditTargets.Exam, log.TargetType);
        Assert.Equal(vize, log.TargetId);
        Assert.Equal(_departmentId, log.DepartmentId);
        Assert.Contains("Sınav Başarı Analiz Raporu (TF-BM-SBA-01)", log.Description);
        Assert.Contains("PDF", log.Description);
        Assert.Contains("3301767 Bulut Bilişim", log.Description);
        Assert.Contains(fileName, log.Description);
    }

    [Fact]
    public void Report_urls_and_formats_round_trip()
    {
        Assert.Equal("/rapor/sinav/pdf?sinav=5&esik=60", ReportKinds.Url(ReportKind.Sinav, ReportFormat.Pdf, examId: 5, threshold: 60));
        Assert.Equal("/rapor/bolum/word?bolum=2&donem=3", ReportKinds.Url(ReportKind.Bolum, ReportFormat.Word, departmentId: 2, termId: 3));
        foreach (var kind in Enum.GetValues<ReportKind>())
            Assert.Equal(kind, ReportKinds.Parse(ReportKinds.Slug(kind)));
        Assert.Equal(ReportFormat.Excel, ReportFormats.Parse("excel"));
        Assert.Null(ReportFormats.Parse("csv"));
        Assert.Null(ReportKinds.Parse("bilinmeyen"));
    }
}

/// <summary>Görev 29: rapor adresi gerçek HTTP isteğinde de korumalı (giriş yoksa giriş sayfasına yönlenir, dosya dönmez).</summary>
public sealed class ReportEndpointTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"sds-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;

    public ReportEndpointTests()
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
        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
    }

    [Theory]
    [InlineData("/rapor/sinav/pdf?sinav=1")]
    [InlineData("/rapor/donem/excel?ders=1")]
    [InlineData("/rapor/fakulte/word")]
    public async Task Anonymous_request_is_redirected_to_login(string url)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/giris", response.Headers.Location!.ToString());
    }
}
