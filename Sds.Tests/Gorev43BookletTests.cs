using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 43-A (BMU Son Kontroller madde 9): üç kitapçık (A, B, C), soru sırası VE şık sırası karışık.
/// Örnek: SampleFiles/Ozel-Durumlar/Uc-Kitapcik/optik-uc-kitapcik-sik-karisik.txt = optik-ornek.txt'nin aynı öğrencileri ve aynı
/// doğru/yanlış/boş durumları (tools/GenerateSamples.cs). B: A'daki i. soru (i+3) mod 25, şık kaydırması (2i+1) mod 5;
/// C: (7i+4) mod 25, şık kaydırması (3i+2) mod 5 (i 0 tabanlı).
/// </summary>
public sealed class Gorev43BookletTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private const string ThreeFile = "optik-uc-kitapcik-sik-karisik.txt";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly ExamService _exams;
    private readonly ExamFileService _files;
    private readonly AnswerKeyService _keys;
    private readonly ScoringService _scoring;
    private readonly MatchingService _matching;
    private readonly LearningOutcomeService _outcomes;
    private readonly ExamReportService _reports;
    private readonly QuestionFileService _questionFiles;
    private readonly int _ownerId;
    private readonly int _otherId;
    private readonly int _refExamId;
    private readonly int _threeExamId;

    static Gorev43BookletTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public Gorev43BookletTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "oinan@selcuk.edu.tr", FullName = "Doç. Dr. Onur İNAN", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var other = new User { Email = "b@test", FullName = "Başka Hoca", EmployeeNumber = "2", Role = Role, PasswordHash = "x" };
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 4, Department = TestDepartments.New() };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var reference = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        var three = new Exam { Course = course, ExamType = ExamType.Final, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(owner, other, reference, three);
        _db.OptikFormSettings.Add(OptikTemplateStore.FacultyLayout());
        _db.SaveChanges();
        (_ownerId, _otherId, _refExamId, _threeExamId) = (owner.Id, other.Id, reference.Id, three.Id);

        var courses = new CourseService(_db);
        _exams = new ExamService(_db, courses);
        _files = new ExamFileService(_db, _exams, new OptikParser(), new ClassListReader());
        _keys = new AnswerKeyService(_db, _exams);
        _scoring = new ScoringService(_db, _exams);
        _matching = new MatchingService(_db, _exams, _scoring);
        _outcomes = new LearningOutcomeService(_db, _exams, courses);
        _reports = new ExamReportService(_db, _exams, _scoring, new StatisticsService(), new QuestionAnalysisService(_db, _exams), _outcomes);
        _questionFiles = new QuestionFileService(_db, _exams);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static ExamUploadFile Open(string name) => new(name, File.OpenRead(TestSamples.File(name)));

    // Örnek dosyanın kuralı (üretici ile aynı)
    private static int Position(char booklet, int i) => booklet == 'B' ? (i + 3) % 25 : (7 * i + 4) % 25;
    private static int Shift(char booklet, int i) => booklet == 'B' ? (2 * i + 1) % 5 : (3 * i + 2) % 5;

    /// <summary>Doğru eşleştirme: kitapçık → A sırasıyla soru no ve şık eşlemesi (kaydırma 0 → null).</summary>
    private static (Dictionary<string, int?[]> Rows, Dictionary<string, string?[]> Options) CorrectMap()
    {
        var rows = new Dictionary<string, int?[]>();
        var options = new Dictionary<string, string?[]>();
        foreach (var b in "BC")
        {
            rows[b.ToString()] = Enumerable.Range(0, 25).Select(i => (int?)(Position(b, i) + 1)).ToArray();
            options[b.ToString()] = Enumerable.Range(0, 25)
                .Select(i => Shift(b, i) == 0 ? null : new string(Enumerable.Range(0, 5).Select(o => "ABCDE"[(o + Shift(b, i)) % 5]).ToArray()))
                .ToArray();
        }
        return (rows, options);
    }

    /// <summary>Optik + sınıf listesi → anahtar satırlarından kitapçık anahtarları → eşleştirme önerileri kabul → puanlama.</summary>
    private async Task ScoreAsync(int examId, string optik, int booklets)
    {
        Assert.Equal(ExamFileStatus.Ok, (await _files.UploadAsync(examId, Open(optik), [Open("sinif-listesi-ornek.xlsx")], _ownerId, Role)).Status);
        foreach (var line in await _db.OptikRecords.Where(r => r.ExamId == examId && r.IsKeyLine).OrderBy(r => r.LineNumber).ToListAsync())
            Assert.True((await _keys.SaveBookletAsync(examId, new AnswerKeySettings(100, booklets, true, false), line.Booklet,
                line.Answers.Select(c => c.ToString()).ToList(), null, _ownerId, Role)).Ok);
        await _matching.GetStateAsync(examId, _ownerId, Role);
        await _matching.AcceptSuggestionsAsync(examId, null, _ownerId, Role);
        Assert.True((await _matching.CompleteAsync(examId, _ownerId, Role)).Ok);
    }

    private async Task CompleteReferenceAsync()
    {
        await ScoreAsync(_refExamId, "optik-ornek.txt", 2);
        Assert.True((await _outcomes.SaveBookletMapAsync(_refExamId, new() { ["B"] = DemoPastTermSeeder.CorrectBookletRow() }, _ownerId, Role)).Ok);
        Assert.True((await _outcomes.CompleteExamAsync(_refExamId, _ownerId, Role)).Ok);
    }

    // ---------- Kural (BookletOptions) ----------

    [Theory]
    [InlineData("", null, false)]
    [InlineData("abcde", null, false)]
    [InlineData("CABDE", "CABDE", false)]
    [InlineData("c a b d e", "CABDE", false)]
    [InlineData("BADC", "BADCE", false)]
    [InlineData("AABDE", null, true)]
    [InlineData("ABCDF", null, true)]
    [InlineData("ABC", null, true)]
    public void Option_map_is_normalized_and_validated(string input, string? expected, bool error)
    {
        var (value, message) = BookletOptions.Normalize(input);
        Assert.Equal(expected, value);
        Assert.Equal(error, message is not null);
    }

    [Fact]
    public void Marks_are_translated_to_main_booklet_options_and_back()
    {
        Assert.Equal('C', BookletOptions.ToA('A', "CABDE"));
        Assert.Equal('A', BookletOptions.FromA('C', "CABDE"));
        // Boş, çift, geçersiz işaret çevrilmez; eşleme yoksa aynı
        Assert.Equal([' ', '*', '?'], new[] { ' ', '*', '?' }.Select(c => BookletOptions.ToA(c, "CABDE")));
        Assert.Equal('B', BookletOptions.ToA('B', null));
        Assert.Equal("AC", BookletOptions.AnswersToA("BA", "CABDE"));
        Assert.Equal("A→C, B→A, C→B", BookletOptions.Describe("CABDE"));
    }

    [Fact]
    public void Merged_order_translates_options_and_removes_key_conflicts()
    {
        // B1 = A2 ve B'deki şıklar kaydırılmış (B'nin A şıkkı = A'nın C şıkkı); B2 = A1 şıklar aynı
        var map = new Dictionary<string, Dictionary<int, int>> { ["B"] = new() { [1] = 2, [2] = 1 } };
        var options = new Dictionary<string, Dictionary<int, string>> { ["B"] = new() { [1] = "CABDE" } };
        Assert.Equal("DC", ExamReportService.ToAOrder("B", "AD", map, 2, options));
        Assert.Equal("DA", ExamReportService.ToAOrder("B", "AD", map, 2));   // eski davranış: harf aynen

        var keys = new Dictionary<string, List<AnswerKeyQuestion>>
        {
            ["A"] = [new(1, "D", 50, false), new(2, "C", 50, false)],
            ["B"] = [new(1, "A", 50, false), new(2, "D", 50, false)]
        };
        Assert.Single(LearningOutcomeService.FindKeyConflicts(keys, map));
        Assert.Empty(LearningOutcomeService.FindKeyConflicts(keys, map, options));
    }

    // ---------- Örnek dosya: puanlar aynı, analiz aynı ----------

    [Fact]
    public async Task Three_booklet_shuffled_sample_scores_like_reference()
    {
        await ScoreAsync(_threeExamId, ThreeFile, 3);

        var exam = await _db.Exams.SingleAsync(e => e.Id == _threeExamId);
        Assert.Equal(3, exam.BookletCount);   // anahtar satırı sayısından (Görev 31-B)
        var scores = (await _scoring.GetScoresAsync(_threeExamId, _ownerId, Role)).Rows.ToDictionary(r => r.StudentNumber);
        Assert.Equal((72m, "A"), (scores["233011001"].DisplayScore!.Value, scores["233011001"].Booklet));
        Assert.Equal((52m, "B"), (scores["233011002"].DisplayScore!.Value, scores["233011002"].Booklet));
        Assert.Equal("C", scores["233011003"].Booklet);
        Assert.Equal(62.74m, new StatisticsService().Calculate(scores.Values).Mean);
    }

    [Fact]
    public async Task Exam_cannot_complete_before_booklet_map_is_approved()
    {
        await ScoreAsync(_threeExamId, ThreeFile, 3);

        var state = await _outcomes.GetBookletMapAsync(_threeExamId, _ownerId, Role);
        Assert.True(state.Required);
        Assert.False(state.Saved);
        Assert.False((await _outcomes.CompleteExamAsync(_threeExamId, _ownerId, Role)).Ok);
    }

    [Fact]
    public async Task Correct_option_map_gives_same_merged_analysis_as_reference()
    {
        await CompleteReferenceAsync();
        await ScoreAsync(_threeExamId, ThreeFile, 3);
        var (rows, options) = CorrectMap();

        Assert.True((await _outcomes.SaveBookletMapAsync(_threeExamId, rows, options, _ownerId, Role)).Ok);
        var state = await _outcomes.GetBookletMapAsync(_threeExamId, _ownerId, Role);
        Assert.True(state.Saved);
        Assert.Empty(state.KeyConflicts);   // şıklar çevrilince doğru cevaplar aynı
        Assert.Equal(options["C"], state.OptionRows["C"]);
        Assert.True((await _outcomes.CompleteExamAsync(_threeExamId, _ownerId, Role)).Ok);

        var reference = await _reports.GetReportAsync(_refExamId, _ownerId, Role);
        var three = await _reports.GetReportAsync(_threeExamId, _ownerId, Role);
        // Soru başarısı, ayırt edicilik, şık dağılımı (çeldirici) ve en çok seçilen yanlış şık AYNI: farklı kitapçıktaki aynı soru tek soru
        Assert.Equal(reference.Questions.Select(q => (q.QuestionNo, q.Rate, q.Discrimination, q.MostChosenWrong)),
            three.Questions.Select(q => (q.QuestionNo, q.Rate, q.Discrimination, q.MostChosenWrong)));
        Assert.Equal(reference.Options.Select(o => (o.QuestionNo, o.BlankPercent, string.Join(",", o.Options.Select(x => $"{x.Option}{x.Percent}{x.IsCorrect}")))),
            three.Options.Select(o => (o.QuestionNo, o.BlankPercent, string.Join(",", o.Options.Select(x => $"{x.Option}{x.Percent}{x.IsCorrect}")))));
        Assert.Equal(reference.Statistics.Mean, three.Statistics.Mean);
        Assert.Empty(three.MapKeyConflicts);
        var audit = await _db.AuditLogs.Where(a => a.Action == AuditAction.OutcomeMappingSaved).OrderBy(a => a.Id).LastAsync();
        Assert.Contains("şık sırası değişen", audit.Description);
    }

    [Fact]
    public async Task Without_option_map_shuffled_options_are_reported_as_key_conflicts()
    {
        await ScoreAsync(_threeExamId, ThreeFile, 3);
        var (rows, _) = CorrectMap();

        Assert.True((await _outcomes.SaveBookletMapAsync(_threeExamId, rows, _ownerId, Role)).Ok);

        var state = await _outcomes.GetBookletMapAsync(_threeExamId, _ownerId, Role);
        Assert.NotEmpty(state.KeyConflicts);   // öğretim elemanı uyarılır: şıklar karışık
        Assert.All(state.OptionRows.Values.SelectMany(r => r), v => Assert.Null(v));
    }

    [Fact]
    public async Task Invalid_option_map_is_rejected_on_server()
    {
        await ScoreAsync(_threeExamId, ThreeFile, 3);
        var (rows, options) = CorrectMap();
        options["B"][0] = "AABCD";

        var result = await _outcomes.SaveBookletMapAsync(_threeExamId, rows, options, _ownerId, Role);

        Assert.False(result.Ok);
        Assert.Contains(result.Errors, e => e.Contains("B kitapçığı (A1)"));
        Assert.Equal(ExamFileStatus.Forbidden, (await _outcomes.SaveBookletMapAsync(_threeExamId, rows, options, _otherId, Role)).Status);
    }

    [Fact]
    public async Task Old_two_booklet_exam_without_option_map_keeps_reference_values()
    {
        await CompleteReferenceAsync();

        var report = await _reports.GetReportAsync(_refExamId, _ownerId, Role);
        Assert.Equal(62.74m, report.Statistics.Mean);
        Assert.Empty(await _db.BookletQuestionMaps.Where(m => m.OptionMap != null).ToListAsync());
    }

    // ---------- Yapay zekâ önerisi (Demo) ----------

    private AiBookletMapService AiService(IAiService? ai = null) =>
        new(_db, _exams, ai ?? new DemoAiService(), new AnonymizationService(_db), new AiRequestLogService(_db));

    private async Task UploadAndParseQuestionFilesAsync()
    {
        var parser = new AiAnswerKeyService(_db, _exams, _keys, new DemoAiService(), new AnonymizationService(_db), new AiRequestLogService(_db));
        foreach (var b in "ABC")
        {
            var upload = await _questionFiles.UploadAsync(_threeExamId, b.ToString(), Open($"uc-kitapcik-soru-{b}.docx"), _ownerId, Role);
            Assert.True(upload.Ok, string.Join("; ", upload.Errors));
            Assert.True((await parser.ParseAsync(_threeExamId, b.ToString(), _ownerId, Role)).Ok);
        }
    }

    [Fact]
    public async Task Ai_suggestion_needs_question_texts()
    {
        await ScoreAsync(_threeExamId, ThreeFile, 3);

        var state = await AiService().GetStateAsync(_threeExamId, _ownerId, Role);

        Assert.False(state.Available);
        Assert.Equal(AiBookletMapService.NoTextReason, state.UnavailableReason);
    }

    [Fact]
    public async Task Demo_ai_suggests_question_and_option_map_without_saving()
    {
        await ScoreAsync(_threeExamId, ThreeFile, 3);
        await UploadAndParseQuestionFilesAsync();
        var service = AiService();
        Assert.True((await service.GetStateAsync(_threeExamId, _ownerId, Role)).Available);

        var preview = await service.PreviewAsync(_threeExamId, _ownerId, Role);
        var suggestion = await service.SuggestAsync(_threeExamId, _ownerId, Role);

        Assert.True(preview.Ok);
        Assert.Contains("C KİTAPÇIĞI", preview.MaskedText);
        Assert.True(suggestion.Ok, string.Join("; ", suggestion.Errors));
        Assert.True(suggestion.Notes.Count == 0, string.Join(" | ", suggestion.Notes));
        var (rows, options) = CorrectMap();
        Assert.Equal(rows["B"], suggestion.Rows["B"]);
        Assert.Equal(rows["C"], suggestion.Rows["C"]);
        Assert.Equal(options["B"], suggestion.Options["B"]);
        Assert.Equal(options["C"], suggestion.Options["C"]);
        Assert.Equal((50, 50), (suggestion.Suggested, suggestion.Total));
        // Öneri KAYDEDİLMEZ: onay (Kaydet) gelene kadar eşleştirme yok, sınav tamamlanamaz
        Assert.False((await _outcomes.GetBookletMapAsync(_threeExamId, _ownerId, Role)).Saved);
        var log = await _db.AiRequestLogs.SingleAsync(l => l.Purpose == AiPurposes.BookletMatching);
        Assert.Equal((AiRequestStatus.Basarili, DemoBookletMatcher.ModelName, true), (log.Status, log.ModelName, log.Anonymized));

        // Öğretim elemanı bir hücreyi düzeltip kaydeder (= onay); işlem kaydında yapay zekâ notu
        var note = AiBookletMapService.ApprovalNote(suggestion, suggestion.Rows, suggestion.Options);
        Assert.Contains("50/50 soru önerildi, öğretim elemanı 0 soruyu değiştirdi", note);
        Assert.True((await _outcomes.SaveBookletMapAsync(_threeExamId, suggestion.Rows, suggestion.Options, _ownerId, Role, note)).Ok);
        Assert.Contains(await _db.AuditLogs.Select(a => a.Description).ToListAsync(), d => d.Contains("yapay zekâ önerisi"));
        Assert.True((await _outcomes.CompleteExamAsync(_threeExamId, _ownerId, Role)).Ok);
    }

    [Fact]
    public async Task Ai_suggestion_is_forbidden_for_other_instructor()
    {
        await ScoreAsync(_threeExamId, ThreeFile, 3);
        await UploadAndParseQuestionFilesAsync();

        var suggestion = await AiService().SuggestAsync(_threeExamId, _otherId, Role);

        Assert.False(suggestion.Ok);
        Assert.Empty(await _db.AiRequestLogs.Where(l => l.Purpose == AiPurposes.BookletMatching).ToListAsync());
    }

    [Fact]
    public void Demo_matcher_does_not_guess_unmatched_questions_or_options()
    {
        string?[] Opts(params string[] o) => o;
        var main = new List<AiBookletQuestion>
        {
            new(1, "Bulut bilişimde IaaS nedir?", Opts("Altyapı", "Platform", "Yazılım", "Ağ", "Disk")),
            new(2, "Konteyner nedir?", Opts("Hafif", "Ağır", "Yavaş", "Pahalı", "Eski"))
        };
        var request = new AiBookletMapRequest("B", main,
        [
            new(1, "Konteyner nedir?", Opts("Ağır", "Hafif", "Yavaş", "Pahalı", "Eski")),
            new(2, "Tamamen farklı bir soru metni", Opts("x", "y", "z", "t", "u")),
            new(3, "Bulut bilişimde IaaS nedir?", Opts("Altyapı", "Platform", "Başka", "Ağ", "Disk"))
        ]);

        var result = DemoBookletMatcher.Suggest(request).Matches.ToDictionary(m => m.QuestionNo);

        Assert.Equal((2, "BACDE"), (result[1].AQuestionNo!.Value, result[1].OptionMap));
        Assert.Null(result[2].AQuestionNo);
        Assert.Equal((1, (string?)null, DemoBookletMatcher.OptionsUnmatched), (result[3].AQuestionNo!.Value, result[3].OptionMap, result[3].Note));
    }
}
