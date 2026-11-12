using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Gerçek senaryo (örnek dosyalar): optik-ornek.txt + sinif-listesi-ornek.xlsx, 2 kitapçık, 38 giren,
/// kitapçık eşleştirmesi (A i → B ((i+2) mod 25)+1), ÖÇ1 → A1 + A2 (her soru 4 puan).
/// Beklenen değer testte elle sayılır ve servisle karşılaştırılır.
/// </summary>
public sealed class OutcomeSuccessScenarioTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private const int QuestionCount = 25;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly ExamService _exams;
    private readonly LearningOutcomeService _outcomes;
    private readonly int _examId;
    private readonly int _courseId;
    private readonly int _ownerId;

    public OutcomeSuccessScenarioTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var dept = TestDepartments.New();
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 3, Department = dept };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var exam = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(owner, exam);
        _db.OptikFormSettings.Add(new OptikFormSetting
        {
            StudentNoStart = 0, StudentNoLength = 9, ExamTypeStart = 9,
            NameStart = 10, NameLength = 30, AnswersStart = 40, AnswersLength = 26, BookletInFirstChar = true
        });
        _db.SaveChanges();
        (_examId, _courseId, _ownerId) = (exam.Id, course.Id, owner.Id);

        var courses = new CourseService(_db);
        _exams = new ExamService(_db, courses);
        _outcomes = new LearningOutcomeService(_db, _exams, courses);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static ExamUploadFile Open(string name) =>
        new(name, File.OpenRead(Path.Combine(AppContext.BaseDirectory, "SampleFiles", name)));

    // README: A kitapçığındaki i. soru B kitapçığında ((i + 2) mod 25) + 1. sırada (doğru eşleştirme)
    private static readonly int?[] CorrectRow = Enumerable.Range(1, QuestionCount).Select(a => (int?)((a + 2) % QuestionCount + 1)).ToArray();

    // Tarayıcı testinde kaydedilmiş YANLIŞ eşleştirme (sds.db'den): A1 → B8, A2 → B9 ... (doğrusu A1 → B4, A2 → B5)
    private static readonly int?[] BrowserRow = [8, 9, 10, 11, 12, 13, 14, 20, 7, 6, 16, 17, 18, 15, 21, 19, 22, 23, 2, 1, 3, 5, 24, 4, 25];

    /// <summary>Sihirbazın 1-5. adımlarını örnek dosyalarla çalıştırır; ÖÇ1 → A1 + A2. Sınav tamamlanır.</summary>
    private async Task<int> RunWizardAsync(int?[] bookletRow)
    {
        var files = new ExamFileService(_db, _exams, new OptikParser(), new ClassListReader());
        var upload = await files.UploadAsync(_examId, Open("optik-ornek.txt"), [Open("sinif-listesi-ornek.xlsx")], _ownerId, Role);
        Assert.Equal(ExamFileStatus.Ok, upload.Status);

        // Adım 2: dosyadaki iki anahtar satırı A ve B anahtarı (100 puan, 25 soru → her soru 4 puan)
        var keys = new AnswerKeyService(_db, _exams);
        foreach (var line in await _db.OptikRecords.Where(r => r.IsKeyLine).OrderBy(r => r.LineNumber).ToListAsync())
        {
            var saved = await keys.SaveBookletAsync(_examId, new AnswerKeySettings(100, 2, true, false), line.Booklet,
                line.Answers.Select(c => c.ToString()).ToList(), null, _ownerId, Role);
            Assert.True(saved.Ok, string.Join("; ", saved.Errors));
        }

        // Adım 3: önerileri kabul et ve puanla
        var scoring = new ScoringService(_db, _exams);
        var matching = new MatchingService(_db, _exams, scoring);
        await matching.GetStateAsync(_examId, _ownerId, Role);
        await matching.AcceptSuggestionsAsync(_examId, null, _ownerId, Role);
        var completed = await matching.CompleteAsync(_examId, _ownerId, Role);
        Assert.True(completed.Ok, string.Join("; ", completed.Errors));

        // Adım 5: kitapçık eşleştirmesi, ÖÇ1 ve matris (A1, A2), tamamla
        var map = await _outcomes.SaveBookletMapAsync(_examId, new() { ["B"] = bookletRow }, _ownerId, Role);
        Assert.True(map.Ok, string.Join("; ", map.Errors));
        Assert.True((await _outcomes.AddOutcomeAsync(_courseId, "ÖÇ1", _ownerId, Role)).Ok);
        var outcomeId = (await _outcomes.GetOutcomesAsync(_courseId, _ownerId, Role)).Outcomes.Single().Id;
        Assert.True((await _outcomes.SaveMatrixAsync(_examId, [(outcomeId, 1), (outcomeId, 2)], _ownerId, Role)).Ok);
        Assert.True((await _outcomes.CompleteExamAsync(_examId, _ownerId, Role)).Ok);
        return outcomeId;
    }

    private record Student(string Booklet, string Answers);

    private async Task<(List<Student> Students, Dictionary<(string, int), string> Key)> LoadAsync()
    {
        var key = (await _db.AnswerKeyItems.ToListAsync()).ToDictionary(k => (k.Booklet, k.QuestionNo), k => k.CorrectAnswers);
        var students = await _db.ExamScores
            .Where(s => s.ExamId == _examId && s.Attended)
            .Join(_db.OptikRecords, s => s.OptikRecordId, r => r.Id, (s, r) => new Student(s.Booklet!, r.Answers))
            .ToListAsync();
        return (students, key);
    }

    /// <summary>
    /// Elle (servis kodu kullanılmadan): öğrencinin A sorusundaki karşılığını kendi kitapçığının
    /// anahtarıyla kontrol eder. bookletRow[a-1] = A sorusunun B'deki numarası.
    /// </summary>
    private static bool CorrectByHand(Student s, int aNo, int?[] bookletRow, Dictionary<(string, int), string> key)
    {
        var no = s.Booklet == "A" ? aNo : bookletRow[aNo - 1]!.Value;
        var mark = s.Answers.Length >= no ? s.Answers[no - 1] : ' ';
        return mark != ' ' && key[(s.Booklet, no)].Contains(mark);
    }

    private async Task AssertConsistentAsync(int outcomeId, int?[] bookletRow)
    {
        var (students, key) = await LoadAsync();
        // Her soru 4 puan; 2 soruda toplam 8, en az 4 puan = en az bir doğru → başarılı
        var a1 = students.Count(s => CorrectByHand(s, 1, bookletRow, key));
        var a2 = students.Count(s => CorrectByHand(s, 2, bookletRow, key));
        var atLeastOne = students.Count(s => CorrectByHand(s, 1, bookletRow, key) || CorrectByHand(s, 2, bookletRow, key));

        // Sihirbaz Adım 5'in kaydettiği verilerle hesaplanan çıktı başarısı
        var success = (await _outcomes.GetOutcomeSuccessAsync(_examId, _ownerId, Role))!.Single(o => o.OutcomeId == outcomeId);
        Assert.Equal(38, students.Count);
        Assert.Equal([1, 2], success.QuestionNos);
        Assert.Equal(38, success.StudentCount);
        Assert.Equal(atLeastOne, success.SuccessfulCount);

        // Analiz sayfası: soru başarısı ve çıktı satırı aynı kuraldan gelir
        var report = await new ExamReportService(_db, _exams, new ScoringService(_db, _exams), new StatisticsService(),
            new QuestionAnalysisService(_db, _exams), _outcomes).GetReportAsync(_examId, _ownerId, Role);
        Assert.True(report.Ok);
        Assert.Equal(a1, report.Questions[0].CorrectCount);
        Assert.Equal(a2, report.Questions[1].CorrectCount);
        var row = report.Outcomes.Single();
        Assert.Equal((atLeastOne, 38), (row.SuccessfulCount, row.StudentCount));
        // Değişmez kural: çıktı başarısı, sayfadaki soru sayılarının "en az biri doğru" üst sınırını aşamaz
        Assert.True(row.SuccessfulCount <= report.Questions[0].CorrectCount + report.Questions[1].CorrectCount);
        Assert.True(row.SuccessfulCount <= atLeastOne);

        // Tüm soru çiftleri için: çıktı başarısı hiçbir zaman "en az biri doğru" sayısını aşmaz
        var keys = AnswerKeyService.ToKeys(await _db.AnswerKeyItems.ToListAsync());
        var map = new Dictionary<string, Dictionary<int, int>>
        {
            ["B"] = bookletRow.Select((b, i) => (B: b!.Value, A: i + 1)).ToDictionary(x => x.B, x => x.A)
        };
        var answers = students.Select(s => new StudentAnswers(s.Booklet, s.Answers)).ToList();
        for (var x = 1; x <= QuestionCount; x++)
            for (var y = x + 1; y <= QuestionCount; y++)
            {
                var (successful, _) = LearningOutcomeService.CalculateOutcomeSuccess([x, y], keys, map, answers);
                var union = students.Count(s => CorrectByHand(s, x, bookletRow, key) || CorrectByHand(s, y, bookletRow, key));
                Assert.Equal(union, successful);
            }
    }

    [Fact]
    public async Task Outcome_success_matches_hand_count_with_correct_booklet_map()
    {
        var outcomeId = await RunWizardAsync(CorrectRow);

        await AssertConsistentAsync(outcomeId, CorrectRow);

        // Doğru eşleştirmede beklenen değerler (elle sayıldı): A1 28 (%73,7), A2 18 (%47,4), ÖÇ1 35/38
        var report = await new ExamReportService(_db, _exams, new ScoringService(_db, _exams), new StatisticsService(),
            new QuestionAnalysisService(_db, _exams), _outcomes).GetReportAsync(_examId, _ownerId, Role);
        Assert.Equal((73.7m, 47.4m), (report.Questions[0].Rate, report.Questions[1].Rate));
        Assert.Equal(35, report.Outcomes.Single().SuccessfulCount);
        Assert.Empty(report.MapKeyConflicts);
        Assert.Empty((await _outcomes.GetBookletMapAsync(_examId, _ownerId, Role)).KeyConflicts);
    }

    [Fact]
    public async Task Wrong_booklet_map_from_browser_is_flagged_and_numbers_stay_consistent()
    {
        var outcomeId = await RunWizardAsync(BrowserRow);

        // Önceden: soru başarısı A anahtarıyla (A1 %36,8, A2 %26,3), çıktı kendi anahtarıyla (35/38) → çelişki.
        // Şimdi ikisi de aynı kuraldan; sayılar tutarlı.
        await AssertConsistentAsync(outcomeId, BrowserRow);

        // Yanlış eşleştirme hem Adım 5'te hem analiz sayfasında uyarılır
        var state = await _outcomes.GetBookletMapAsync(_examId, _ownerId, Role);
        Assert.Contains("A1 (A) ↔ B8 (E)", state.KeyConflicts);
        var report = await new ExamReportService(_db, _exams, new ScoringService(_db, _exams), new StatisticsService(),
            new QuestionAnalysisService(_db, _exams), _outcomes).GetReportAsync(_examId, _ownerId, Role);
        Assert.Equal(state.KeyConflicts, report.MapKeyConflicts);
    }

    [Fact]
    public void Cancelled_question_is_ignored_in_outcome_success()
    {
        var keys = new Dictionary<string, List<AnswerKeyQuestion>>
        {
            ["A"] = [new(1, "A", 50), new(2, "B", 50, IsCancelled: true)]
        };
        // A1 yanlış; A2 iptal (doğru işaretlense de sayılmaz) → başarısız
        var (successful, total) = LearningOutcomeService.CalculateOutcomeSuccess([1, 2], keys, new Dictionary<string, Dictionary<int, int>>(), [new StudentAnswers("A", "CB")]);
        Assert.Equal((0, 1), (successful, total));
        // Sadece iptal edilen soruya bağlı çıktıda öğrenci sayılmaz
        Assert.Equal((0, 0), LearningOutcomeService.CalculateOutcomeSuccess([2], keys, new Dictionary<string, Dictionary<int, int>>(), [new StudentAnswers("A", "CB")]));
    }
}
