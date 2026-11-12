using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// İptal edilen soru: iki yöntemin puan hesabı, kitapçık başına iptal, doğrulama, yeniden puanlama,
/// soru analizi ve çıktı başarısında iptalin hariç tutulması.
/// </summary>
public sealed class CancelledQuestionTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private const int N = 25;

    // 25 soru × 4 puan = 100; doğru cevap hep aynı harf; cancelled: iptal soru numaraları
    private static List<AnswerKeyQuestion> Key(char correct, params int[] cancelled) =>
        Enumerable.Range(1, N).Select(q => new AnswerKeyQuestion(q, correct.ToString(), 4, cancelled.Contains(q))).ToList();

    private static Dictionary<string, List<AnswerKeyQuestion>> Keys(List<AnswerKeyQuestion> a, List<AnswerKeyQuestion>? b = null)
    {
        var keys = new Dictionary<string, List<AnswerKeyQuestion>> { ["A"] = a };
        if (b is not null) keys["B"] = b;
        return keys;
    }

    // İlk `correct` soru doğru (A), kalanlar yanlış (C)
    private static string Answers(int correct) => new string('A', correct) + new string('C', N - correct);

    // ---------- Puan hesabı (veritabanı yok) ----------

    [Fact]
    public void Full_points_gives_cancelled_question_to_everyone()
    {
        var keys = Keys(Key('A', 25));

        Assert.Equal(100m, ScoringService.Score("A", Answers(24), keys, 1, 100, CancelMethod.FullPoints).RawScore);
        // 12 doğru × 4 + iptal 4 = 52
        Assert.Equal(52m, ScoringService.Score("A", Answers(12), keys, 1, 100, CancelMethod.FullPoints).RawScore);
        // Hiç cevap vermeyen de iptalin puanını alır
        Assert.Equal(4m, ScoringService.Score("A", new string(' ', N), keys, 1, 100, CancelMethod.FullPoints).RawScore);
    }

    [Fact]
    public void Redistribute_with_one_cancel_keeps_max_score_100()
    {
        var keys = Keys(Key('A', 25));

        Assert.Equal(100m, ScoringService.Score("A", Answers(24), keys, 1, 100, CancelMethod.Redistribute).RawScore);
        // 12 / 24 doğru = 50
        Assert.Equal(50m, ScoringService.Score("A", Answers(12), keys, 1, 100, CancelMethod.Redistribute).RawScore);

        var points = ScoringService.EffectivePoints(keys["A"], CancelMethod.Redistribute);
        Assert.Equal(4.1667m, points[0]);
        Assert.Equal(0m, points[24]);
    }

    [Fact]
    public void Two_cancels_with_both_methods()
    {
        var keys = Keys(Key('A', 24, 25));

        Assert.Equal(100m, ScoringService.Score("A", Answers(23), keys, 1, 100, CancelMethod.FullPoints).RawScore);
        Assert.Equal(48m, ScoringService.Score("A", Answers(10), keys, 1, 100, CancelMethod.FullPoints).RawScore);
        Assert.Equal(100m, ScoringService.Score("A", Answers(23), keys, 1, 100, CancelMethod.Redistribute).RawScore);
        // 10 × 4 × 100 / 92 = 43,478… → 43,48
        Assert.Equal(43.48m, ScoringService.Score("A", Answers(10), keys, 1, 100, CancelMethod.Redistribute).RawScore);
        Assert.Equal(4.3478m, ScoringService.EffectivePoints(keys["A"], CancelMethod.Redistribute)[0]);
    }

    [Fact]
    public void Cancelled_question_is_not_counted_as_correct_wrong_or_blank()
    {
        var keys = Keys(Key('A', 3));
        // Soru 3 yanlış işaretli ama iptal: sayılmaz; 1-2 doğru, 4-24 yanlış, 25 boş
        var answers = "AAC" + new string('C', 21) + " ";

        var result = ScoringService.Score("A", answers, keys, 1, 100);

        Assert.Equal(2, result.CorrectCount);
        Assert.Equal(21, result.WrongCount);
        Assert.Equal(1, result.BlankCount);
        Assert.Equal(24, result.CorrectCount + result.WrongCount + result.BlankCount);
    }

    [Fact]
    public void Each_booklet_uses_its_own_cancelled_number()
    {
        // A3 = B5 aynı soru: A'da 3, B'de 5 iptal
        var keys = Keys(Key('A', 3), Key('B', 5));
        // B öğrencisi: B5 hariç hepsi doğru, B5 yanlış → iptal olduğu için tam puan
        var bAnswers = new string('B', N).ToCharArray();
        bAnswers[4] = 'C';

        var b = ScoringService.Score("B", new string(bAnswers), keys, 2, 100, CancelMethod.Redistribute);
        Assert.Equal(100m, b.RawScore);
        Assert.Equal(24, b.CorrectCount);
        Assert.Equal(0, b.WrongCount);

        // A öğrencisinde iptal A3; A5 iptal değil, yanlışsa puan düşer: 23 × 4 × 100 / 96 = 95,83
        var aAnswers = new string('A', N).ToCharArray();
        aAnswers[4] = 'C';
        Assert.Equal(95.83m, ScoringService.Score("A", new string(aAnswers), keys, 2, 100, CancelMethod.Redistribute).RawScore);
    }

    // ---------- Doğrulama ----------

    [Fact]
    public void Unequal_cancel_counts_are_rejected()
    {
        var errors = CancelledQuestionService.Validate(2, N, new Dictionary<string, IReadOnlyCollection<int>>
        {
            ["A"] = [3], ["B"] = []
        });
        Assert.Contains(errors, e => e.Contains("aynı olmalıdır") && e.Contains("A: 1") && e.Contains("B: 0"));

        // Listede olmayan kitapçık 0 sayılır
        Assert.NotEmpty(CancelledQuestionService.Validate(2, N, new Dictionary<string, IReadOnlyCollection<int>> { ["A"] = [3] }));
    }

    [Fact]
    public void Equal_cancel_counts_with_different_numbers_are_valid()
    {
        Assert.Empty(CancelledQuestionService.Validate(2, N, new Dictionary<string, IReadOnlyCollection<int>>
        {
            ["A"] = [3], ["B"] = [5]
        }));
    }

    [Fact]
    public void Invalid_number_and_all_cancelled_are_rejected()
    {
        Assert.NotEmpty(CancelledQuestionService.Validate(1, N, new Dictionary<string, IReadOnlyCollection<int>> { ["A"] = [26] }));
        Assert.Contains(CancelledQuestionService.Validate(1, 2, new Dictionary<string, IReadOnlyCollection<int>> { ["A"] = [1, 2] }),
            e => e.Contains("Tüm sorular"));
    }

    [Fact]
    public void Map_conflicts_are_detected()
    {
        // B5 = A3
        var map = new Dictionary<string, Dictionary<int, int>> { ["B"] = new() { [5] = 3, [3] = 5 } };

        Assert.Empty(CancelledQuestionService.FindMapConflicts(
            new Dictionary<string, IReadOnlyCollection<int>> { ["A"] = [3], ["B"] = [5] }, map));

        var conflicts = CancelledQuestionService.FindMapConflicts(
            new Dictionary<string, IReadOnlyCollection<int>> { ["A"] = [3], ["B"] = [3] }, map);
        Assert.Contains("A3 iptal ama karşılığı B5 iptal değil.", conflicts);
        Assert.Contains("B3 iptal ama karşılığı A5 iptal değil.", conflicts);
    }

    // ---------- Soru analizi ve çıktı başarısı ----------

    [Fact]
    public void Question_analysis_marks_cancelled_and_excludes_it_from_summary()
    {
        var key = new List<AnswerKeyQuestion>
        {
            new(1, "A", 25), new(2, "A", 25, IsCancelled: true), new(3, "A", 25), new(4, "A", 25)
        };
        // Soru 2'yi kimse bilmedi; iptal olmasa en zor soru olurdu
        var analysis = QuestionAnalysisService.Analyze("A", key, ["ACAC", "ACAA", "ACCA"]);

        var cancelled = analysis.Questions.Single(q => q.QuestionNo == 2);
        Assert.True(cancelled.IsCancelled);
        Assert.Equal(0, cancelled.CorrectCount + cancelled.WrongCount + cancelled.BlankCount);
        Assert.DoesNotContain(analysis.Hardest, q => q.QuestionNo == 2);
        Assert.DoesNotContain(analysis.Easiest, q => q.QuestionNo == 2);
        Assert.Equal(3, analysis.Hardest.Count);
    }

    [Fact]
    public void Outcome_success_excludes_cancelled_question()
    {
        // Çıktı A1 + A2'ye bağlı; A2 iptal → sadece A1'e bakılır
        var keys = new Dictionary<string, List<AnswerKeyQuestion>>
        {
            ["A"] = [new(1, "A", 50), new(2, "A", 50, IsCancelled: true)]
        };
        var students = new[] { new StudentAnswers("A", "AC"), new StudentAnswers("A", "CA") };

        var (successful, total) = LearningOutcomeService.CalculateOutcomeSuccess(
            [1, 2], keys, new Dictionary<string, Dictionary<int, int>>(), students);

        // 1. öğrenci A1'i bildi (%100), 2. bilmedi (A2'yi bilmesi sayılmaz)
        Assert.Equal((1, 2), (successful, total));

        // Sadece iptal sorusuna bağlı çıktı: kimse sayılmaz
        Assert.Equal((0, 0), LearningOutcomeService.CalculateOutcomeSuccess(
            [2], keys, new Dictionary<string, Dictionary<int, int>>(), students));
    }

    // ---------- Veritabanı ile (gerçek SQLite, bellekte) ----------

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly CancelledQuestionService _service;
    private readonly ScoringService _scoring;
    private readonly AnswerKeyService _keys;
    private readonly int _examId;
    private readonly int _ownerId;
    private readonly int _strangerId;

    // S1 (A): hepsi doğru · S2 (B): ilk 12 doğru (B1-B12) · S3 girmedi
    public CancelledQuestionTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var stranger = new User { Email = "b@test", FullName = "Yabancı", EmployeeNumber = "2", Role = Role, PasswordHash = "x" };
        var dept = TestDepartments.New();
        var course = new Course { Code = "3301753", Name = "Veri Bilimi", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 3, Department = dept };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var exam = new Exam
        {
            Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli,
            BookletCount = 2, QuestionCount = N, MaxScore = 100, KeyBookletsSaved = "A,B"
        };
        _db.AddRange(owner, stranger, exam);
        _db.SaveChanges();
        (_examId, _ownerId, _strangerId) = (exam.Id, owner.Id, stranger.Id);

        for (var q = 1; q <= N; q++)
        {
            _db.AnswerKeyItems.Add(new AnswerKeyItem { ExamId = _examId, Booklet = "A", QuestionNo = q, CorrectAnswers = "A", Points = 4 });
            _db.AnswerKeyItems.Add(new AnswerKeyItem { ExamId = _examId, Booklet = "B", QuestionNo = q, CorrectAnswers = "B", Points = 4 });
        }
        AddStudent("233011001", "A", new string('A', N));
        AddStudent("233011002", "B", new string('B', 12) + new string('C', 13));
        _db.ClassListEntries.Add(new ClassListEntry { ExamId = _examId, StudentNumber = "233011003", FullName = "Öğrenci 3" });
        _db.SaveChanges();

        var exams = new ExamService(_db, new CourseService(_db));
        _scoring = new ScoringService(_db, exams);
        _keys = new AnswerKeyService(_db, exams);
        _service = new CancelledQuestionService(_db, exams, _scoring);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private void AddStudent(string number, string booklet, string answers)
    {
        var record = new OptikRecord { ExamId = _examId, StudentNoRaw = number, Booklet = booklet, Answers = answers };
        _db.OptikRecords.Add(record);
        _db.ClassListEntries.Add(new ClassListEntry { ExamId = _examId, StudentNumber = number, FullName = "Öğrenci " + number[^1] });
        _db.SaveChanges();
        _db.StudentMatches.Add(new StudentMatch { ExamId = _examId, OptikRecordId = record.Id, StudentNumber = number, Confirmed = true });
    }

    private static Dictionary<string, IReadOnlyCollection<int>> Cancel(int[] a, int[] b) => new() { ["A"] = a, ["B"] = b };

    private async Task<ScoreRow> RowAsync(string number) =>
        (await _scoring.GetScoresAsync(_examId, _ownerId, Role)).Rows.Single(r => r.StudentNumber == number);

    [Fact]
    public async Task Unequal_counts_are_not_saved()
    {
        var result = await _service.SaveAsync(_examId, Cancel([3], []), CancelMethod.FullPoints, _ownerId, Role);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.False(await _db.AnswerKeyItems.AnyAsync(k => k.IsCancelled));
    }

    [Fact]
    public async Task Cancel_change_rescores_and_keeps_score_adjustments()
    {
        Assert.True((await _scoring.ScoreExamAsync(_examId, _ownerId, Role)).Ok);
        _db.ScoreAdjustments.Add(new ScoreAdjustment { ExamId = _examId, StudentNumber = "233011002", Bonus = 5, ManualNote = "not" });
        await _db.SaveChangesAsync();
        Assert.Equal(48m, (await RowAsync("233011002")).RawScore);

        // A3 = B5 (B5, S2'nin bildiği 12 sorudan biri)
        var result = await _service.SaveAsync(_examId, Cancel([3], [5]), CancelMethod.Redistribute, _ownerId, Role);

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        Assert.True(result.Rescored);
        var s1 = await RowAsync("233011001");
        var s2 = await RowAsync("233011002");
        Assert.Equal(100m, s1.RawScore);
        // 11 doğru × 4 × 100 / 96 = 45,83; D/Y/B iptal hariç 24 soru
        Assert.Equal(45.83m, s2.RawScore);
        Assert.Equal((11, 13, 0), (s2.CorrectCount, s2.WrongCount, s2.BlankCount));
        // Bonus korunur
        Assert.Equal(5m, s2.Bonus);
        Assert.Equal("not", s2.ManualNote);
        Assert.Equal(50.83m, s2.AdjustedScore);
        Assert.False((await RowAsync("233011003")).Attended);

        // Yöntem değişince yine yeniden puanlanır: 11 × 4 + 4 = 48
        Assert.True((await _service.SaveAsync(_examId, Cancel([3], [5]), CancelMethod.FullPoints, _ownerId, Role)).Ok);
        Assert.Equal(48m, (await RowAsync("233011002")).RawScore);
        Assert.Equal(53m, (await RowAsync("233011002")).AdjustedScore);
        Assert.Single(await _db.ScoreAdjustments.Where(a => a.ExamId == _examId).ToListAsync());
    }

    [Fact]
    public async Task Cancels_are_saved_per_booklet_and_kept_when_booklet_key_is_saved_again()
    {
        Assert.True((await _service.SaveAsync(_examId, Cancel([3], [5]), CancelMethod.Redistribute, _ownerId, Role)).Ok);

        var state = await _keys.GetStateAsync(_examId, _ownerId, Role);
        Assert.Equal(CancelMethod.Redistribute, state.CancelMethod);
        Assert.Equal([3], state.Keys["A"].Where(q => q.IsCancelled).Select(q => q.QuestionNo));
        Assert.Equal([5], state.Keys["B"].Where(q => q.IsCancelled).Select(q => q.QuestionNo));

        // A anahtarı yeniden kaydedilince iptal işareti kaybolmaz
        var saved = await _keys.SaveBookletAsync(_examId, new AnswerKeySettings(100, 2, true, false), "A",
            Enumerable.Repeat("A", N).ToList(), null, _ownerId, Role);
        Assert.True(saved.Ok, string.Join("; ", saved.Errors));
        Assert.True(await _db.AnswerKeyItems.AnyAsync(k => k.Booklet == "A" && k.QuestionNo == 3 && k.IsCancelled));
    }

    [Fact]
    public async Task Removing_all_cancels_restores_normal_scoring()
    {
        Assert.True((await _scoring.ScoreExamAsync(_examId, _ownerId, Role)).Ok);
        Assert.True((await _service.SaveAsync(_examId, Cancel([3], [5]), CancelMethod.FullPoints, _ownerId, Role)).Ok);
        Assert.True((await _service.SaveAsync(_examId, Cancel([], []), CancelMethod.FullPoints, _ownerId, Role)).Ok);

        var s2 = await RowAsync("233011002");
        Assert.Equal(48m, s2.RawScore);
        Assert.Equal(12, s2.CorrectCount);
    }

    [Fact]
    public async Task Save_warns_when_cancels_conflict_with_saved_booklet_map()
    {
        // B soru no → A soru no: B5 = A3, B3 = A5, diğerleri aynı
        for (var q = 1; q <= N; q++)
            _db.BookletQuestionMaps.Add(new BookletQuestionMap { ExamId = _examId, Booklet = "B", QuestionNo = q, AQuestionNo = q == 5 ? 3 : q == 3 ? 5 : q });
        await _db.SaveChangesAsync();

        var ok = await _service.SaveAsync(_examId, Cancel([3], [5]), CancelMethod.FullPoints, _ownerId, Role);
        Assert.Empty(ok.Warnings);

        var conflicting = await _service.SaveAsync(_examId, Cancel([3], [3]), CancelMethod.FullPoints, _ownerId, Role);
        Assert.True(conflicting.Ok);
        Assert.Contains("A3 iptal ama karşılığı B5 iptal değil.", conflicting.Warnings);

        // Adım 5 de aynı uyarıyı gösterir
        var outcomes = new LearningOutcomeService(_db, new ExamService(_db, new CourseService(_db)), new CourseService(_db));
        var map = await outcomes.GetBookletMapAsync(_examId, _ownerId, Role);
        Assert.Contains("A3 iptal ama karşılığı B5 iptal değil.", map.CancelConflicts);
    }

    [Fact]
    public async Task Question_analysis_and_outcome_success_skip_cancelled_from_database()
    {
        Assert.True((await _scoring.ScoreExamAsync(_examId, _ownerId, Role)).Ok);
        Assert.True((await _service.SaveAsync(_examId, Cancel([3], [3]), CancelMethod.FullPoints, _ownerId, Role)).Ok);

        var analysis = await new QuestionAnalysisService(_db, new ExamService(_db, new CourseService(_db)))
            .GetAnalysisAsync(_examId, _ownerId, Role);
        var a3 = analysis.Booklets.Single(b => b.Booklet == "A").Questions.Single(q => q.QuestionNo == 3);
        Assert.True(a3.IsCancelled);
        Assert.Equal(0, a3.CorrectCount);
    }

    [Fact]
    public async Task Stranger_cannot_save_cancels()
    {
        var result = await _service.SaveAsync(_examId, Cancel([3], [5]), CancelMethod.FullPoints, _strangerId, Role);
        Assert.Equal(ExamFileStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task Cancels_require_all_booklet_keys_saved()
    {
        var exam = await _db.Exams.FirstAsync(e => e.Id == _examId);
        exam.KeyBookletsSaved = "A";
        await _db.SaveChangesAsync();

        var result = await _service.SaveAsync(_examId, Cancel([3], [5]), CancelMethod.FullPoints, _ownerId, Role);
        Assert.Equal(ExamFileStatus.Invalid, result.Status);
    }
}
