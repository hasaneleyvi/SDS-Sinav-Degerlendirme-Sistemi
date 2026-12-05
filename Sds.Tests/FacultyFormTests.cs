using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 34: hocanın gerçek dosyaları (SampleFiles/Hoca/ornek_optik_cikti.txt + Sinif_Listesi.xlsx) ve "Fakülte Formu (2026)":
/// ayrı kitapçık sütunu, F alanı yok, anahtar satırı 000000000, okunamayan hane / tek hane farkı önerisi, OBİS Excel aynı yapıda.
/// </summary>
public sealed class FacultyFormTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private const string OptikFile = "Hoca/ornek_optik_cikti.txt";
    private const string ListFile = "Hoca/Sinif_Listesi.xlsx";

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Sds.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly OptikSettingsService _templates;
    private readonly ExamFileService _files;
    private readonly AnswerKeyService _keys;
    private readonly ScoringService _scoring;
    private readonly MatchingService _matching;
    private readonly int _ownerId;
    private readonly int _examId;
    private readonly int _otherExamId;

    public FacultyFormTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var course = new Course { Code = "3301767", Name = "Ders", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 1, Department = TestDepartments.New() };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var exam = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        var other = new Exam { Course = course, ExamType = ExamType.Final, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(owner, exam, other);
        _db.SaveChanges();
        // Açılıştaki sırayla (Faz 4: tek hazır şablon Fakülte Formu, varsayılan)
        OptikTemplateStore.EnsureSeedAsync(_db).GetAwaiter().GetResult();
        OptikTemplateStore.EnsureFacultyFormAsync(_db).GetAwaiter().GetResult();
        _ownerId = owner.Id;
        _examId = exam.Id;
        _otherExamId = other.Id;

        var examService = new ExamService(_db, new CourseService(_db));
        _templates = new OptikSettingsService(_db, new OptikParser(), new TestEnvironment());
        _files = new ExamFileService(_db, examService, new OptikParser(), new ClassListReader());
        _keys = new AnswerKeyService(_db, examService);
        _scoring = new ScoringService(_db, examService);
        _matching = new MatchingService(_db, examService, _scoring);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static string SamplePath(string name) => TestSamples.File(name);

    private static ExamUploadFile Open(string name) => new(Path.GetFileName(name), File.OpenRead(SamplePath(name)));

    private Task<OptikTemplate> TemplateAsync(string name) => _db.OptikTemplates.AsNoTracking().SingleAsync(t => t.Name == name);

    /// <summary>Varsayılan şablonla (= Fakülte Formu) yükler; dosyadaki A/B anahtarı, soru başı 4 puan (100 / 25).</summary>
    private async Task<ExamFileUploadResult> UploadAndSaveKeysAsync()
    {
        var upload = await _files.UploadAsync(_examId, Open(OptikFile), [Open(ListFile)], _ownerId, Role);
        Assert.Equal(ExamFileStatus.Ok, upload.Status);
        foreach (var line in await _db.OptikRecords.Where(r => r.ExamId == _examId && r.IsKeyLine).OrderBy(r => r.LineNumber).ToListAsync())
        {
            var saved = await _keys.SaveBookletAsync(_examId, new AnswerKeySettings(100, 2, true, false), line.Booklet,
                line.Answers.Select(c => c.ToString()).ToList(), null, _ownerId, Role);
            Assert.True(saved.Ok, string.Join("; ", saved.Errors));
        }
        return upload;
    }

    private async Task<ExamScoresResult> ScoreAfterApprovalAsync()
    {
        await UploadAndSaveKeysAsync();
        await _matching.GetStateAsync(_examId, _ownerId, Role);
        Assert.Equal(ExamFileStatus.Ok, await _matching.AcceptSuggestionsAsync(_examId, null, _ownerId, Role));
        Assert.True((await _matching.CompleteAsync(_examId, _ownerId, Role)).Ok);
        return await _scoring.GetScoresAsync(_examId, _ownerId, Role);
    }

    // ---------- Şablon (seed) ----------

    [Fact]
    public async Task Faculty_form_is_seeded_as_the_only_default_template()
    {
        var rows = (await _templates.ListAsync(UserRole.Admin))!;

        // Faz 4 (Not 24): Standart Form ve Alternatif Form demo verisinden kaldırıldı
        Assert.Equal([OptikTemplateStore.FacultyName], rows.Select(r => r.Name));
        var faculty = rows[0];
        Assert.True(faculty.IsDefault);
        Assert.Single(rows, r => r.IsDefault);
        Assert.All(rows, r => Assert.True(r.IsActive));
        // 1 tabanlı konumlar: Öğrenci No 1–9 · F yok · Kitapçık 21 · Ad 22–42 · Cevaplar 43–67
        var f = faculty.Form;
        Assert.Equal((1, 9, false, 21, 22, 21, 43, 25, "000000000"),
            (f.StudentNoStart, f.StudentNoLength, f.HasExamTypeField, f.BookletColumn, f.NameStart, f.NameLength, f.AnswersStart, f.QuestionCount, f.KeyLineStudentNo));
        Assert.Empty(OptikSettingsService.Validate(f));
        Assert.Equal(OptikTemplateStore.FacultyName, (await _templates.ActiveTemplatesAsync())[0].Name);
    }

    [Fact]
    public async Task Faculty_form_seed_runs_once_and_keeps_dean_choice()
    {
        // Dekanlık yeni bir şablon tanımlayıp varsayılan yapar; açılış tekrar çalışınca seçimi korunur
        var created = await _templates.CreateAsync(TestSamples.AlternativeForm(), UserRole.Admin);
        Assert.True(created.Ok, string.Join("; ", created.Errors));
        Assert.True((await _templates.SetDefaultAsync(created.TemplateId!.Value, UserRole.Admin)).Ok);

        await OptikTemplateStore.EnsureSeedAsync(_db);
        await OptikTemplateStore.EnsureFacultyFormAsync(_db);

        Assert.Equal(2, await _db.OptikTemplates.CountAsync());
        Assert.True((await TemplateAsync("Alternatif Form")).IsDefault);
        Assert.False((await TemplateAsync(OptikTemplateStore.FacultyName)).IsDefault);
    }

    [Fact]
    public void Faculty_layout_round_trips_through_the_form()
    {
        var entity = OptikTemplateStore.FacultyLayout();
        var back = OptikSettingsService.ToEntity(OptikSettingsService.FromEntity(entity));

        Assert.True(OptikTemplateStore.SameReading(entity, back));
        Assert.Equal((20, false, true, 42, 25), (back.BookletStart, back.BookletInFirstChar, back.NoExamTypeField, back.AnswersStart, back.AnswersLength));
        Assert.Equal(25, ExamFileService.AnswerLength(back));
    }

    [Fact]
    public void Key_line_number_longer_than_student_number_is_rejected()
    {
        var form = OptikSettingsService.FromEntity(OptikTemplateStore.FacultyLayout());
        form.KeyLineStudentNo = "0000000000";

        Assert.Contains(OptikSettingsService.Validate(form), e => e.StartsWith("Anahtar satırı öğrenci numarası"));
    }

    [Fact]
    public async Task Key_line_number_is_editable_and_versioned()
    {
        var faculty = await TemplateAsync(OptikTemplateStore.FacultyName);
        var form = (await _templates.ListAsync(UserRole.Admin))!.Single(r => r.Id == faculty.Id).Form;
        form.KeyLineStudentNo = "999999999";

        var result = await _templates.UpdateAsync(faculty.Id, form, UserRole.Admin);

        Assert.True(result.Ok);
        Assert.Equal(OptikTemplateChange.Edited, result.Change);
        var current = await OptikTemplateStore.CurrentVersionAsync(_db, faculty.Id);
        Assert.Equal("999999999", current!.KeyLineStudentNo);
        // Artık 000000000 satırları anahtar değil: önizlemede 17 öğrenci satırı, 0 anahtar
        using var stream = File.OpenRead(SamplePath(OptikFile));
        var preview = _templates.Preview(stream, form, UserRole.Admin);
        Assert.Equal((17, 0), (preview.RecordCount, preview.KeyLineCount));
    }

    // ---------- Ayrıştırma ----------

    [Fact]
    public void Real_file_is_read_with_faculty_layout()
    {
        using var stream = File.OpenRead(SamplePath(OptikFile));
        var result = new OptikParser().Parse(stream, OptikTemplateStore.FacultyLayout());

        Assert.Equal(2, result.KeyLines.Count);
        Assert.Equal(["A", "B"], result.KeyLines.Select(k => k.Booklet));
        Assert.Equal("EECBADCCEBADCAEDBCCDABAEC", result.KeyLines[0].Answers);
        Assert.Equal("AEDBCCDABAECAEECBADCCEBAD", result.KeyLines[1].Answers);
        Assert.Equal(15, result.Records.Count);
        var mehmet = result.Records[0];
        Assert.Equal(("193301103", "MEHMET AK", "A", 25), (mehmet.StudentNoRaw, mehmet.Name, mehmet.Booklet, mehmet.Answers.Count));
        // Son satır (satır sonu ve sondaki boşluklar yok, 67 karakter) da okunur; Türkçe karakterler UTF-8
        Assert.Equal(("203301046", "DENİZ CANDENİZCİ", "B"), (result.Records[^1].StudentNoRaw, result.Records[^1].Name, result.Records[^1].Booklet));
        // Okunamayan haneli numara reddedilmez; sadece bilgi notu, şablon uyumsuzluğu uyarısı yok
        Assert.Contains(result.Records, r => r.StudentNoRaw == "2133110 2" && r.Name == "AHMET MEHMET");
        var note = Assert.Single(result.Warnings);
        Assert.StartsWith("Satır 11: öğrenci numarasında okunamayan hane var (\"2133110 2\")", note);
    }

    [Fact]
    public void Other_layout_does_not_fit_the_real_file()
    {
        // Başka düzende tanımlanmış bir şablon (testin kendi "Alternatif Form"u) hocanın dosyasını okuyamaz → genel uyarı
        using var stream = File.OpenRead(SamplePath(OptikFile));
        var result = new OptikParser().Parse(stream, TestSamples.AlternativeLayout());

        Assert.Equal(OptikParser.TemplateMismatchWarning, result.Warnings[0]);
    }

    // ---------- Yükleme + Adım 2 ----------

    [Fact]
    public async Task Upload_with_default_template_counts_key_lines_separately()
    {
        var upload = await UploadAndSaveKeysAsync();

        Assert.Equal((15, 2, 17), (upload.OptikRecordCount, upload.KeyLineCount, upload.StudentCount));
        var summary = await _files.GetSummaryAsync(_examId, _ownerId, Role);
        Assert.Equal("Fakülte Formu (2026) (Sürüm 1)", summary.OptikTemplateLabel);
        var exam = await _db.Exams.AsNoTracking().SingleAsync(e => e.Id == _examId);
        Assert.Equal((25, "Sayfa1", "OGRENCINO;ADSOYAD;SINAVNOTU"), (exam.QuestionCount, exam.ClassListSheetName, exam.ClassListHeaders));
    }

    [Fact]
    public async Task Step2_lists_answer_key_lines_first_with_booklet_label()
    {
        await _files.UploadAsync(_examId, Open(OptikFile), [Open(ListFile)], _ownerId, Role);

        var state = await _keys.GetStateAsync(_examId, _ownerId, Role);

        Assert.Equal(17, state.OptikLines.Count);
        Assert.Equal(["Cevap anahtarı – Kitapçık A (satır 1)", "Cevap anahtarı – Kitapçık B (satır 2)"], state.OptikLines.Take(2).Select(l => l.Label));
        Assert.All(state.OptikLines.Take(2), l => Assert.True(l.IsKeyLine));
        Assert.All(state.OptikLines.Skip(2), l => Assert.False(l.IsKeyLine));
    }

    // ---------- Adım 3: öneriler ----------

    [Fact]
    public async Task Two_suggestions_with_reasons_and_nothing_merged_before_approval()
    {
        await UploadAndSaveKeysAsync();

        var state = await _matching.GetStateAsync(_examId, _ownerId, Role);

        Assert.Equal((13, 2, 0), (state.MatchedCount, state.SuggestedCount, state.UnmatchedCount));
        Assert.False(state.CanComplete);
        var suggestions = state.Rows.Where(r => r.Status == MatchRowStatus.Suggested).OrderBy(r => r.LineNumber).ToList();
        Assert.Equal(("2133110 2", "213311042", "AHMET MEHMET", "8. hane okunamadı · ad soyad aynı"),
            (suggestions[0].OptikNo, suggestions[0].ListNo, suggestions[0].ListName, suggestions[0].Reason));
        Assert.Equal(("223301027", "203301027", "İSMAİL HAYTA", "2. hane farklı · ad soyad aynı"),
            (suggestions[1].OptikNo, suggestions[1].ListNo, suggestions[1].ListName, suggestions[1].Reason));
        // Onaysız: kayıtlı eşleşme onaylı değil, puanlama yapılamaz
        Assert.Equal(2, await _db.StudentMatches.CountAsync(m => m.ExamId == _examId && !m.Confirmed));
        Assert.False((await _matching.CompleteAsync(_examId, _ownerId, Role)).Ok);
        // Anahtar satırları eşleşmemiş listesinde yok
        Assert.DoesNotContain(state.Rows, r => r.OptikNo == "000000000");
        Assert.Equal(["223301016", "233311045"], state.Absent.Select(a => a.StudentNumber).Order());
    }

    private static AutoMatchResult Match(string optikNo, string optikName, params (string No, string Name)[] list) =>
        MatchingService.AutoMatch([new MatchInputRow(1, optikNo, false, optikName)], list.Select(s => s.No).ToList(),
            list.ToDictionary(s => s.No, s => s.Name));

    [Theory]
    [InlineData("2133110 2", "AHMET MEHMET", "213311042", "Ahmet Mehmet")]          // okunamayan hane (boşluk) joker
    [InlineData("21331*042", "AHMET MEHMET", "213311042", "AHMET  MEHMET")]          // rakam olmayan karakter joker, fazla boşluk önemsiz
    [InlineData("223301027", "İSMAİL HAYTA", "203301027", "ismail hayta")]           // tek hane farkı, Türkçe karakter normalize
    [InlineData("223301027", "ISMAIL HAYTA", "203301027", "İSMAİL HAYTA")]
    [InlineData("2   01027", "İSMAİL HAYTA", "203301027", "İSMAİL HAYTA")]           // 3 okunamayan hane, okunanlar aynı
    public void Unreadable_or_one_digit_off_with_same_name_is_suggested(string optikNo, string optikName, string listNo, string listName)
    {
        var match = Assert.Single(Match(optikNo, optikName, (listNo, listName), ("999999999", "BAŞKA KİŞİ")).Matches);

        Assert.Equal(new AutoMatch(1, listNo, MatchMethod.Suggested), match);
    }

    [Theory]
    [InlineData("223301027", "İSMAİL HAYTA", "203301027", "İSMAİL HAYTAÇ")]          // ad farklı → öneri yok
    [InlineData("2133110 2", "AHMET MEHMET", "213311042", "MEHMET AHMET")]          // okunamayan hane ama ad farklı
    [InlineData("21     42", "AHMET MEHMET", "213311042", "AHMET MEHMET")]          // hanelerin yarısından fazlası okunamadı
    [InlineData("223301037", "İSMAİL HAYTA", "203301027", "İSMAİL HAYTA")]           // iki hane farklı
    [InlineData("20330102", "İSMAİL HAYTA", "203301027", "İSMAİL HAYTA")]            // uzunluk farklı (8 hane)
    public void Other_differences_are_not_suggested(string optikNo, string optikName, string listNo, string listName)
    {
        Assert.Empty(Match(optikNo, optikName, (listNo, listName)).Matches);
    }

    [Fact]
    public void Two_candidates_with_same_name_give_no_suggestion()
    {
        var result = Match("2133110 2", "AHMET MEHMET", ("213311042", "AHMET MEHMET"), ("213311052", "AHMET MEHMET"));

        Assert.Empty(result.Matches);
    }

    [Fact]
    public void Old_first_or_last_digit_rule_still_ignores_names()
    {
        Assert.Single(Match("133011001", "", ("233011001", "Ali Yılmaz")).Matches);
        Assert.Equal("1. hane farklı", MatchingService.SuggestionReason("133011001", "X", "233011001", "Y"));
    }

    [Fact]
    public void Suggestion_reason_names_positions()
    {
        Assert.Equal("8. hane okunamadı · ad soyad aynı", MatchingService.SuggestionReason("2133110 2", "AHMET MEHMET", "213311042", "AHMET MEHMET"));
        Assert.Equal("7. ve 8. hane okunamadı", MatchingService.SuggestionReason("213311  2", "A", "213311042", "B"));
        Assert.Equal("2. hane farklı · ad soyad aynı", MatchingService.SuggestionReason("223301027", "İSMAİL HAYTA", "203301027", "İsmail Hayta"));
    }

    // ---------- Puanlar ve istatistik ----------

    [Fact]
    public async Task Scores_and_statistics_match_hand_calculation()
    {
        var scores = await ScoreAfterApprovalAsync();

        Assert.Equal(17, scores.Rows.Count);
        var attended = scores.Rows.Where(r => r.Attended).ToList();
        Assert.Equal(15, attended.Count);
        Assert.Equal([("223301016", "ALİ VELİ"), ("233311045", "AYŞE FATMA")],
            scores.Rows.Where(r => !r.Attended).Select(r => (r.StudentNumber, r.FullName)));
        Assert.DoesNotContain(scores.Rows, r => r.StudentNumber == "000000000");

        var stats = new StatisticsService().Calculate(attended.Select(r => r.DisplayScore!.Value));
        Assert.Equal(15, stats.Count);
        Assert.Equal(30.13m, Math.Round(stats.Mean, 2));
        Assert.Equal(24m, stats.Median);
        Assert.Equal(24.47m, Math.Round(stats.StdDev, 2));
        Assert.Equal((0m, 84m), (stats.Min, stats.Max));
        Assert.Equal("ZEYNEP CANERİ", attended.Single(r => r.DisplayScore == 0).FullName);
        var top = attended.Single(r => r.DisplayScore == 84);
        Assert.Equal(("BERKAY TEMA", 21), (top.FullName, top.CorrectCount));
        Assert.Equal(2, attended.Count(r => r.DisplayScore >= 50));

        ScoreRow Row(string name) => attended.Single(r => r.FullName == name);
        Assert.Equal(("A", 24m), (Row("MEHMET AK").Booklet, Row("MEHMET AK").DisplayScore!.Value));
        Assert.Equal(("B", 80m), (Row("DENİZ CANDENİZCİ").Booklet, Row("DENİZ CANDENİZCİ").DisplayScore!.Value));
        Assert.Equal(("B", 36m, "213311042"), (Row("AHMET MEHMET").Booklet, Row("AHMET MEHMET").DisplayScore!.Value, Row("AHMET MEHMET").StudentNumber));
        Assert.Equal(("A", 24m, "203301027"), (Row("İSMAİL HAYTA").Booklet, Row("İSMAİL HAYTA").DisplayScore!.Value, Row("İSMAİL HAYTA").StudentNumber));
    }

    // ---------- OBİS Excel ----------

    [Fact]
    public async Task Obis_excel_has_the_same_structure_as_the_uploaded_list()
    {
        var scores = await ScoreAfterApprovalAsync();

        var file = await new ExcelExportService(_scoring).ExportObisAsync(_examId, _ownerId, Role);

        Assert.True(file.Ok);
        using var original = new XLWorkbook(SamplePath(ListFile));
        using var output = new XLWorkbook(new MemoryStream(file.Content));
        Assert.Equal(original.Worksheets.Select(w => w.Name), output.Worksheets.Select(w => w.Name));
        var source = original.Worksheet("Sayfa1");
        var sheet = output.Worksheet("Sayfa1");
        Assert.Equal(["OGRENCINO", "ADSOYAD", "SINAVNOTU"], Enumerable.Range(1, 3).Select(c => sheet.Cell(1, c).GetString()));
        Assert.True(sheet.Cell(1, 4).IsEmpty());
        Assert.True(sheet.Cell(1, 1).Style.Font.Bold);
        Assert.Equal(18, sheet.LastRowUsed()!.RowNumber());

        var byNumber = scores.Rows.ToDictionary(r => r.StudentNumber);
        for (var r = 2; r <= 18; r++)
        {
            // Sıra, numara (sayı hücresi) ve ad yüklenen listeyle aynı
            Assert.Equal(XLDataType.Number, sheet.Cell(r, 1).DataType);
            Assert.Equal(source.Cell(r, 1).GetDouble(), sheet.Cell(r, 1).GetDouble());
            Assert.Equal(source.Cell(r, 2).GetString(), sheet.Cell(r, 2).GetString());
            var row = byNumber[sheet.Cell(r, 1).GetDouble().ToString("0")];
            if (row.Attended)
                Assert.Equal((double)row.DisplayScore!.Value, sheet.Cell(r, 3).GetDouble());
            else
                Assert.True(sheet.Cell(r, 3).IsEmpty()); // girmeyen: boş (mevcut davranış, BELİRSİZ)
        }
        // Örnek hücreler: A2 = 193301061 AHMET BERAT TAKA, A5 = 203301027 İSMAİL HAYTA 24, A10 = 213311042 AHMET MEHMET 36, A13 = 223301016 ALİ VELİ (boş)
        Assert.Equal(193301061d, sheet.Cell(2, 1).GetDouble());
        Assert.Equal(24d, sheet.Cell(5, 3).GetDouble());
        Assert.Equal(36d, sheet.Cell(10, 3).GetDouble());
        Assert.Equal("ALİ VELİ", sheet.Cell(13, 2).GetString());
        Assert.True(sheet.Cell(13, 3).IsEmpty());
    }

    [Fact]
    public void Obis_without_stored_layout_keeps_old_sheet_name()
    {
        var bytes = ExcelExportService.CreateObisWorkbook([new ScoreRow("233011001", "Ali", true, "A", 0, 0, 0, 50, null, 50)]);

        using var output = new XLWorkbook(new MemoryStream(bytes));
        Assert.Equal(ExcelExportService.DefaultSheetName, output.Worksheet(1).Name);
        Assert.Equal(XLDataType.Number, output.Worksheet(1).Cell(2, 1).DataType);
    }

    [Fact]
    public void Obis_follows_list_column_order()
    {
        var bytes = ExcelExportService.CreateObisWorkbook(
            [new ScoreRow("233011001", "Ali", true, "A", 0, 0, 0, 50, null, 50)], "Liste", ["ADSOYAD", "OGRENCINO"]);

        var sheet = new XLWorkbook(new MemoryStream(bytes)).Worksheet("Liste");
        Assert.Equal(["ADSOYAD", "OGRENCINO", "SINAVNOTU"], Enumerable.Range(1, 3).Select(c => sheet.Cell(1, c).GetString()));
        Assert.Equal(("Ali", 233011001d, 50d), (sheet.Cell(2, 1).GetString(), sheet.Cell(2, 2).GetDouble(), sheet.Cell(2, 3).GetDouble()));
    }

    // ---------- Demo-Veri dosyası Fakülte Formu ile aynı değerleri verir (Faz 4, Not 24) ----------

    [Fact]
    public async Task Demo_file_in_faculty_form_gives_reference_values_with_default_template()
    {
        // optik-ornek.txt Fakülte Formu düzenine çevrildi (öğrenci, cevap aynı): şablon seçilmeden (varsayılan) 62,74 / Ahmet 72
        var upload = await _files.UploadAsync(_otherExamId, Open("optik-ornek.txt"), [Open("sinif-listesi-ornek.xlsx")], _ownerId, Role, null);
        Assert.Equal(ExamFileStatus.Ok, upload.Status);
        foreach (var line in await _db.OptikRecords.Where(r => r.ExamId == _otherExamId && r.IsKeyLine).OrderBy(r => r.LineNumber).ToListAsync())
            Assert.True((await _keys.SaveBookletAsync(_otherExamId, new AnswerKeySettings(100, 2, true, false), line.Booklet,
                line.Answers.Select(c => c.ToString()).ToList(), null, _ownerId, Role)).Ok);
        await _matching.GetStateAsync(_otherExamId, _ownerId, Role);
        await _matching.AcceptSuggestionsAsync(_otherExamId, null, _ownerId, Role);
        Assert.True((await _matching.CompleteAsync(_otherExamId, _ownerId, Role)).Ok);

        var scores = await _scoring.GetScoresAsync(_otherExamId, _ownerId, Role);
        var stats = new StatisticsService().Calculate(scores.Rows.Where(r => r.Attended).Select(r => r.DisplayScore!.Value));
        Assert.Equal(62.74m, Math.Round(stats.Mean, 2));
        Assert.Equal(72m, scores.Rows.Single(r => r.StudentNumber == "233011001").DisplayScore);
    }
}
