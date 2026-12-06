using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 25-A: boş / çift / geçersiz işaret (Yönerge §3 adım 3, Kabul kriteri 4).
/// Örnek: SampleFiles/optik-cift-isaret-ornek.txt = optik-ornek.txt + 4 çift ('*') + 1 geçersiz ('X').
/// </summary>
public sealed class OptikDoubleMarkTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly ExamFileService _files;
    private readonly AnswerKeyService _keys;
    private readonly ScoringService _scoring;
    private readonly MatchingService _matching;
    private readonly int _ownerId;
    private readonly int _vizeId;
    private readonly int _finalId;

    static OptikDoubleMarkTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public OptikDoubleMarkTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var course = new Course { Code = "1", Name = "Ders", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 1, Department = TestDepartments.New() };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var vize = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        var final = new Exam { Course = course, ExamType = ExamType.Final, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(owner, vize, final);
        _db.OptikFormSettings.Add(OptikTemplateStore.FacultyLayout());   // Faz 4: örnek dosyalar Fakülte Formu düzeninde
        _db.SaveChanges();
        _ownerId = owner.Id;
        _vizeId = vize.Id;
        _finalId = final.Id;

        var examService = new ExamService(_db, new CourseService(_db));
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

    private static List<AnswerKeyQuestion> Key(params string[] correct) =>
        correct.Select((c, i) => new AnswerKeyQuestion(i + 1, c, 20)).ToList();

    private static Dictionary<string, List<AnswerKeyQuestion>> Keys(List<AnswerKeyQuestion> key) => new() { ["A"] = key };

    // ---------- Kural (veritabanı yok) ----------

    [Theory]
    [InlineData(' ', ' ')]
    [InlineData('-', ' ')]
    [InlineData('*', '*')]
    [InlineData('A', 'A')]
    [InlineData('X', 'X')]
    public void Default_template_normalizes_blank_and_double(char raw, char stored) =>
        Assert.Equal(stored, OptikMarks.Normalize(raw, OptikMarks.DefaultBlankChars, OptikMarks.DefaultDoubleChar));

    [Fact]
    public void Custom_template_characters_are_used()
    {
        // Şablon: boş '.', çift '#'. Ham '*' bu şablonda çift değil → geçersiz ('?' olarak saklanır); '-' boş değil → geçersiz
        Assert.Equal(' ', OptikMarks.Normalize('.', " .", "#"));
        Assert.Equal('*', OptikMarks.Normalize('#', " .", "#"));
        Assert.Equal(MarkKind.Invalid, OptikMarks.Classify(OptikMarks.Normalize('*', " .", "#")));
        Assert.Equal(MarkKind.Invalid, OptikMarks.Classify(OptikMarks.Normalize('-', " .", "#")));
    }

    [Theory]
    [InlineData(' ', MarkKind.Blank)]
    [InlineData('*', MarkKind.Double)]
    [InlineData('a', MarkKind.Answer)]
    [InlineData('E', MarkKind.Answer)]
    [InlineData('F', MarkKind.Invalid)]
    [InlineData('X', MarkKind.Invalid)]
    [InlineData('?', MarkKind.Invalid)]
    public void Classify_stored_characters(char stored, MarkKind kind) => Assert.Equal(kind, OptikMarks.Classify(stored));

    [Fact]
    public void Double_and_invalid_score_zero_and_are_counted_separately()
    {
        // 1 doğru, 2 çift, 3 geçersiz, 4 boş, 5 yanlış
        var result = ScoringService.Score("A", "A*X D", Keys(Key("A", "B", "C", "D", "E")), 1, 100);

        Assert.Equal((1, 1, 1, 1, 1), (result.CorrectCount, result.WrongCount, result.BlankCount, result.DoubleCount, result.InvalidCount));
        Assert.Equal(20m, result.RawScore);
    }

    [Fact]
    public void Multiple_correct_setting_does_not_accept_double_mark()
    {
        // "AB" iki şık da doğru kabul ediliyor; öğrenci çift işaretlediyse yine 0
        var result = ScoringService.Score("A", "*", Keys(Key("AB")), 1, 100);

        Assert.Equal(0, result.CorrectCount);
        Assert.Equal(1, result.DoubleCount);
        Assert.Equal(0m, result.RawScore);
    }

    [Fact]
    public void Question_analysis_has_double_and_invalid_columns()
    {
        var q = QuestionAnalysisService.Analyze("A", Key("A"), ["A", "*", "*", "X", " ", "B"]).Questions[0];

        Assert.Equal((1, 1, 1, 2, 1), (q.CorrectCount, q.WrongCount, q.BlankCount, q.DoubleCount, q.InvalidCount));
    }

    [Fact]
    public void Invalid_characters_are_validated()
    {
        Assert.Empty(OptikMarks.Validate("-", "*"));
        Assert.Contains(OptikMarks.Validate("-", "A"), e => e.Contains("A–E"));
        Assert.Contains(OptikMarks.Validate("-*", "*"), e => e.Contains("boş işaret karakterleri arasında"));
        Assert.Contains(OptikMarks.Validate("-", ""), e => e.Contains("tek bir karakter"));
        Assert.Contains(OptikMarks.Validate("b", "*"), e => e.Contains("A–E"));
        Assert.Equal(" -", OptikMarks.NormalizeBlankChars("- -"));
    }

    // ---------- Örnek dosya: optik-cift-isaret-ornek.txt ----------

    private static ExamUploadFile Open(string name) =>
        new(name, File.OpenRead(TestSamples.File(name)));

    /// <summary>Yükle → dosyadaki A/B anahtarı → önerileri kabul → puanla. Dönen: öğrenci no → satır.</summary>
    private async Task<Dictionary<string, ScoreRow>> ScoreSampleAsync(int examId, string optikFile)
    {
        var upload = await _files.UploadAsync(examId, Open(optikFile), [Open("sinif-listesi-ornek.xlsx")], _ownerId, Role);
        Assert.Equal(ExamFileStatus.Ok, upload.Status);
        var keyLines = await _db.OptikRecords.Where(r => r.ExamId == examId && r.IsKeyLine).OrderBy(r => r.LineNumber).ToListAsync();
        foreach (var line in keyLines)
        {
            var saved = await _keys.SaveBookletAsync(examId, new AnswerKeySettings(100, 2, true, false), line.Booklet,
                line.Answers.Select(c => c.ToString()).ToList(), null, _ownerId, Role);
            Assert.True(saved.Ok, string.Join("; ", saved.Errors));
        }
        await _matching.GetStateAsync(examId, _ownerId, Role);
        await _matching.AcceptSuggestionsAsync(examId, null, _ownerId, Role);
        Assert.True((await _matching.CompleteAsync(examId, _ownerId, Role)).Ok);
        var scores = await _scoring.GetScoresAsync(examId, _ownerId, Role);
        return scores.Rows.ToDictionary(r => r.StudentNumber);
    }

    [Fact]
    public async Task Double_mark_sample_changes_only_the_marked_students()
    {
        var before = await ScoreSampleAsync(_vizeId, "optik-ornek.txt");
        var after = await ScoreSampleAsync(_finalId, "optik-cift-isaret-ornek.txt");

        // Referans değerler (README): Ahmet 72, Ayşe 52, ortalama 62,74 — optik-ornek.txt ile değişmez
        Assert.Equal(72m, before["233011001"].DisplayScore);
        Assert.Equal(52m, before["233011002"].DisplayScore);
        var statistics = new StatisticsService();
        Assert.Equal(62.74m, statistics.Calculate(before.Values).Mean);

        // Çift: Mehmet S1+S2 (−8), Fatma S1 (−4), Mustafa S3 (−4); geçersiz: Zeynep S4 'X' (−4) — hepsi önceden doğruydu
        var expectedDrop = new Dictionary<string, decimal>
        {
            ["233011003"] = 8, ["233011004"] = 4, ["233011005"] = 4, ["233011006"] = 4
        };
        foreach (var (number, row) in before)
            Assert.Equal(row.DisplayScore - expectedDrop.GetValueOrDefault(number), after[number].DisplayScore);

        Assert.Equal((2, 0), (after["233011003"].DoubleCount, after["233011003"].InvalidCount));
        Assert.Equal((1, 0), (after["233011004"].DoubleCount, after["233011004"].InvalidCount));
        Assert.Equal((1, 0), (after["233011005"].DoubleCount, after["233011005"].InvalidCount));
        Assert.Equal((0, 1), (after["233011006"].DoubleCount, after["233011006"].InvalidCount));
        // Boş sayısı değişmez (çift/geçersiz boş sayılmaz)
        Assert.Equal(before["233011003"].BlankCount, after["233011003"].BlankCount);

        // Yeni ortalama: 20 puan / 38 giren
        var mean = statistics.Calculate(after.Values).Mean;
        Assert.Equal(62.21m, mean);
    }

    [Fact]
    public async Task Mark_issue_list_names_student_question_booklet_and_character()
    {
        await ScoreSampleAsync(_finalId, "optik-cift-isaret-ornek.txt");

        var issues = await _scoring.GetMarkIssuesAsync(_finalId, _ownerId, Role);

        Assert.True(issues.Ok);
        Assert.Equal((4, 4, 1), (issues.StudentCount, issues.DoubleCount, issues.InvalidCount));
        Assert.Equal(
            [
                ("233011003", "Mehmet Çelik", 1, "A", MarkKind.Double, "*"),
                ("233011003", "Mehmet Çelik", 2, "A", MarkKind.Double, "*"),
                ("233011004", "Fatma Şahin", 1, "B", MarkKind.Double, "*"),
                ("233011005", "Mustafa Öztürk", 3, "A", MarkKind.Double, "*"),
                ("233011006", "Zeynep Kaya", 4, "B", MarkKind.Invalid, "X")
            ],
            issues.Issues.Select(i => (i.StudentNumber, i.FullName, i.QuestionNo, i.Booklet, i.Kind, i.Character)));
    }

    [Fact]
    public async Task Original_sample_has_no_mark_issues()
    {
        await ScoreSampleAsync(_vizeId, "optik-ornek.txt");

        Assert.Empty((await _scoring.GetMarkIssuesAsync(_vizeId, _ownerId, Role)).Issues);
    }

    [Fact]
    public async Task Question_analysis_excel_has_double_column_matching_screen()
    {
        await ScoreSampleAsync(_finalId, "optik-cift-isaret-ornek.txt");
        var analysis = await new QuestionAnalysisService(_db, new ExamService(_db, new CourseService(_db)))
            .GetAnalysisAsync(_finalId, _ownerId, Role);
        Assert.True(analysis.HasInvalid);

        using var workbook = new ClosedXML.Excel.XLWorkbook(new MemoryStream(QuestionAnalysisExcel.Create(analysis, "Başlık")));
        var sheet = workbook.Worksheet("A Kitapçığı");
        var headers = QuestionAnalysisExcel.Headers(true);
        Assert.Equal("Çift", sheet.Cell(4, headers.IndexOf("Çift") + 1).GetString());
        Assert.Equal("Geçersiz", sheet.Cell(4, headers.IndexOf("Geçersiz") + 1).GetString());

        var bookletA = analysis.Booklets.Single(b => b.Booklet == "A");
        for (var i = 0; i < bookletA.Questions.Count; i++)
        {
            var q = bookletA.Questions[i];
            Assert.Equal(q.DoubleCount, sheet.Cell(5 + i, headers.IndexOf("Çift") + 1).GetValue<int>());
            Assert.Equal(q.BlankCount, sheet.Cell(5 + i, headers.IndexOf("Boş") + 1).GetValue<int>());
        }
        // A kitapçığında S1, S2 (Mehmet) ve S3 (Mustafa) çift işaretli
        Assert.Equal([1, 1, 1], bookletA.Questions.Take(3).Select(q => q.DoubleCount));

        // Görev 37 (Madde 19): Zorluk sütunu yok; "Doğru Oranı (Güçlük)" ve "En Çok Yanlış" son sütun (ekranla aynı)
        Assert.DoesNotContain("Zorluk", headers);
        Assert.Contains("Doğru Oranı (Güçlük) (%)", headers);
        Assert.Equal("En Çok Yanlış", headers[^1]);
        Assert.Equal("En Çok Yanlış", sheet.Cell(4, headers.Count).GetString());
        Assert.True(sheet.Cell(4, headers.Count + 1).IsEmpty());
        Assert.Equal(bookletA.Questions[0].CorrectRate, (decimal)sheet.Cell(5, headers.IndexOf("Doğru Oranı (Güçlük) (%)") + 1).GetDouble());
    }
}
