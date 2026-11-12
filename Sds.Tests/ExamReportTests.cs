using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 18: Sınav Başarı Analiz Raporu (ExamReportService).
///
/// Örnek: 2 kitapçık, 4 soru. A anahtarı = A B C D; B kitapçığı A'nın karışık hali (C A D B).
/// B1 = A3, B2 = A1, B3 = A4, B4 = A2.
/// </summary>
public sealed class ExamReportTests : IDisposable
{
    private static readonly Dictionary<string, Dictionary<int, int>> Map = new()
    {
        ["B"] = new() { [1] = 3, [2] = 1, [3] = 4, [4] = 2 }
    };

    private static Dictionary<string, List<AnswerKeyQuestion>> Keys(int? cancelledA = null, int? cancelledB = null) => new()
    {
        ["A"] = "ABCD".Select((c, i) => new AnswerKeyQuestion(i + 1, c.ToString(), 25, cancelledA == i + 1)).ToList(),
        ["B"] = "CADB".Select((c, i) => new AnswerKeyQuestion(i + 1, c.ToString(), 25, cancelledB == i + 1)).ToList()
    };

    // ---------- Şık dağılımı: B cevapları A sorusuna eklenir ----------

    [Fact]
    public void B_answers_are_converted_to_A_order()
    {
        // B öğrencisi: B1=C (A3), B2=B (A1), B3 boş (A4), B4=B (A2)
        Assert.Equal("BBC ", ExamReportService.ToAOrder("B", "CB B", Map, 4));
        Assert.Equal("ABCD", ExamReportService.ToAOrder("A", "ABCD", Map, 4));
        // Eşleştirmesi olmayan kitapçık sayılmaz
        Assert.Null(ExamReportService.ToAOrder("C", "ABCD", Map, 4));
    }

    [Fact]
    public void Option_distribution_merges_B_booklet_answers_into_A_questions()
    {
        var students = new[]
        {
            new StudentAnswers("A", "ABCD"),   // hepsi doğru
            new StudentAnswers("B", "CB B")    // A1'e B, A2'ye B (doğru), A3'e C (doğru), A4 boş
        };

        var merged = ExamReportService.AnalyzeMerged(Keys(), Map, students);
        var rows = ExamReportService.ToOptionRows(merged);

        Assert.Equal(2, merged.StudentCount);

        // A1: doğru A. A öğrencisi A, B öğrencisi B2'de B işaretledi → A %50, B %50
        var q1 = rows.Single(r => r.QuestionNo == 1);
        Assert.Equal(50m, q1.Options.Single(o => o.Option == 'A').Percent);
        Assert.Equal(50m, q1.Options.Single(o => o.Option == 'B').Percent);
        Assert.True(q1.Options.Single(o => o.Option == 'A').IsCorrect);
        Assert.Equal(0m, q1.BlankPercent);

        // A2 ve A3: iki öğrenci de doğru (B kitapçığındaki B4 ve B1 karşılıkları)
        Assert.Equal(100m, rows.Single(r => r.QuestionNo == 2).Options.Single(o => o.Option == 'B').Percent);
        Assert.Equal(100m, rows.Single(r => r.QuestionNo == 3).Options.Single(o => o.Option == 'C').Percent);

        // A4: B öğrencisinin B3 boşu A4'e eklenir
        var q4 = rows.Single(r => r.QuestionNo == 4);
        Assert.Equal(50m, q4.Options.Single(o => o.Option == 'D').Percent);
        Assert.Equal(50m, q4.BlankPercent);

        // Başarı: A1 %50 (en çok seçilen yanlış B), diğerleri buna göre
        var success = ExamReportService.CalculateQuestionSuccess(Keys(), Map, students, merged);
        Assert.Equal(50m, success[0].Rate);
        Assert.Equal('B', success[0].MostChosenWrong);
        Assert.Equal(100m, success[1].Rate);
    }

    // ---------- Renk eşikleri ----------

    [Theory]
    [InlineData(39.9, RateBand.Low)]
    [InlineData(40, RateBand.Medium)]
    [InlineData(69.9, RateBand.Medium)]
    [InlineData(70, RateBand.High)]
    public void Success_color_thresholds(double rate, RateBand expected)
    {
        Assert.Equal(expected, QuestionAnalysisService.Band((decimal)rate));
    }

    // ---------- İptal edilen soru ----------

    [Fact]
    public void Cancelled_question_is_excluded_from_success_and_most_missed()
    {
        // A2 iptal (karşılığı B4); iki öğrenci de A2'yi yanlış yaptı
        var students = new[] { new StudentAnswers("A", "ACCD"), new StudentAnswers("B", "CADA") };
        var merged = ExamReportService.AnalyzeMerged(Keys(cancelledA: 2, cancelledB: 4), Map, students);
        var success = ExamReportService.CalculateQuestionSuccess(Keys(cancelledA: 2, cancelledB: 4), Map, students, merged);

        var q2 = success.Single(q => q.QuestionNo == 2);
        Assert.True(q2.IsCancelled);
        Assert.Null(q2.Rate);
        Assert.Null(q2.MostChosenWrong);

        var mostMissed = ExamReportService.MostMissed(success);
        Assert.DoesNotContain(mostMissed, q => q.QuestionNo == 2);
        Assert.Equal(3, mostMissed.Count);
        Assert.True(ExamReportService.ToOptionRows(merged).Single(r => r.QuestionNo == 2).IsCancelled);

        // Öğrenci tablosu: iptal edilen soru Doğru/Yanlış sayılmaz
        var rows = ExamReportService.BuildStudentRows("B", "CADA", Keys(cancelledA: 2, cancelledB: 4), Map);
        Assert.Equal(AnswerStatus.Cancelled, rows.Single(r => r.QuestionNo == 4).Status);
        Assert.Equal(2, rows.Single(r => r.QuestionNo == 4).AQuestionNo);
        Assert.Equal(AnswerStatus.Correct, rows.Single(r => r.QuestionNo == 1).Status);
    }

    [Fact]
    public void Most_missed_takes_lowest_five_with_question_number_on_tie()
    {
        var questions = new[] { 80m, 30m, 30m, 90m, 10m, 50m, 60m }
            .Select((rate, i) => new QuestionSuccess(i + 1, rate, false, null))
            .ToList();

        var result = ExamReportService.MostMissed(questions);

        Assert.Equal([5, 2, 3, 6, 7], result.Select(q => q.QuestionNo));
    }

    [Fact]
    public void Pass_rate_counts_attended_students_with_at_least_50()
    {
        ScoreRow Row(bool attended, decimal? score) => new("1", "x", attended, "A", 0, 0, 0, score, null, score);
        var rows = new[] { Row(true, 49.99m), Row(true, 50), Row(true, 80), Row(true, 10), Row(false, null) };

        Assert.Equal(50m, new StatisticsService().CalculatePassRate(rows));
        Assert.Equal(0m, new StatisticsService().CalculatePassRate([]));
    }

    // ---------- Yetki ve durum (gerçek SQLite, bellekte) ----------

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly ExamReportService _service;
    private readonly int _completedId;
    private readonly int _draftId;
    private readonly int _ownerId;
    private readonly int _strangerId;
    private readonly int _headId;

    public ExamReportTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = UserRole.OgretimUyesi, PasswordHash = "x" };
        var stranger = new User { Email = "b@test", FullName = "Yabancı", EmployeeNumber = "2", Role = UserRole.OgretimUyesi, PasswordHash = "x" };
        var head = new User { Email = "c@test", FullName = "Başkan", EmployeeNumber = "3", Role = UserRole.BolumBaskani, PasswordHash = "x" };
        var dept = TestDepartments.New();
        var course = new Course { Code = "3301753", Name = "Veri Bilimi", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 3, Department = dept };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var completed = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli, BookletCount = 2, QuestionCount = 4, Status = ExamStatus.Tamamlandi };
        var draft = new Exam { Course = course, ExamType = ExamType.Final, Format = ExamFormat.CoktanSecmeli, BookletCount = 1, QuestionCount = 4 };
        head.Department = dept;
        _db.AddRange(owner, stranger, head, completed, draft);
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, dept, head);
        (_completedId, _draftId, _ownerId, _strangerId, _headId) = (completed.Id, draft.Id, owner.Id, stranger.Id, head.Id);

        foreach (var (booklet, key) in new[] { ("A", "ABCD"), ("B", "CADB") })
            for (var i = 0; i < 4; i++)
                _db.AnswerKeyItems.Add(new AnswerKeyItem { ExamId = _completedId, Booklet = booklet, QuestionNo = i + 1, CorrectAnswers = key[i].ToString(), Points = 25 });
        foreach (var (b, a) in Map["B"])
            _db.BookletQuestionMaps.Add(new BookletQuestionMap { ExamId = _completedId, Booklet = "B", QuestionNo = b, AQuestionNo = a });

        AddStudent("233011001", "Öğrenci Bir", "A", "ABCD", 100);
        AddStudent("233011002", "Öğrenci İki", "B", "CB B", 50);
        _db.ClassListEntries.Add(new ClassListEntry { ExamId = _completedId, StudentNumber = "233011003", FullName = "Girmedi" });
        _db.ExamScores.Add(new ExamScore { ExamId = _completedId, StudentNumber = "233011003", Attended = false });
        _db.SaveChanges();

        var courses = new CourseService(_db);
        var exams = new ExamService(_db, courses);
        _service = new ExamReportService(_db, exams, new ScoringService(_db, exams), new StatisticsService(),
            new QuestionAnalysisService(_db, exams), new LearningOutcomeService(_db, exams, courses));
    }

    private void AddStudent(string number, string name, string booklet, string answers, decimal score)
    {
        var record = new OptikRecord { ExamId = _completedId, StudentNoRaw = number, Booklet = booklet, Answers = answers };
        _db.OptikRecords.Add(record);
        _db.ClassListEntries.Add(new ClassListEntry { ExamId = _completedId, StudentNumber = number, FullName = name });
        _db.SaveChanges();
        _db.ExamScores.Add(new ExamScore { ExamId = _completedId, StudentNumber = number, OptikRecordId = record.Id, Attended = true, Booklet = booklet, RawScore = score });
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task Unauthorized_instructor_is_rejected()
    {
        Assert.Equal(ExamReportStatus.Forbidden, (await _service.GetReportAsync(_completedId, _strangerId, UserRole.OgretimUyesi)).Status);
        Assert.Equal(ExamReportStatus.Forbidden,
            (await _service.GetStudentReportAsync(_completedId, "233011001", _strangerId, UserRole.OgretimUyesi)).Status);
        // Dekan (Admin) ders verilerine erişemez
        Assert.Equal(ExamReportStatus.Forbidden, (await _service.GetReportAsync(_completedId, _strangerId, UserRole.Admin)).Status);
    }

    [Fact]
    public async Task Draft_exam_report_is_rejected()
    {
        Assert.Equal(ExamReportStatus.NotCompleted, (await _service.GetReportAsync(_draftId, _ownerId, UserRole.OgretimUyesi)).Status);
        Assert.Equal(ExamReportStatus.NotCompleted,
            (await _service.GetStudentReportAsync(_draftId, "233011001", _ownerId, UserRole.OgretimUyesi)).Status);
    }

    [Fact]
    public async Task Owner_and_department_head_get_report_of_completed_exam()
    {
        var report = await _service.GetReportAsync(_completedId, _ownerId, UserRole.OgretimUyesi);

        Assert.True(report.Ok);
        Assert.Equal(3, report.TotalStudents);
        Assert.Equal(2, report.Statistics.Count);
        Assert.Equal(100m, report.PassRate);
        // Girmeyen öğrenci seçme listesinde yok
        Assert.Equal(["233011001", "233011002"], report.Students.Select(s => s.StudentNumber));
        // A'ya göre birleştirilmiş: A1'de B öğrencisinin B2 cevabı (B) sayılır
        Assert.Equal(50m, report.Questions[0].Rate);
        Assert.Empty(report.Outcomes);

        Assert.True((await _service.GetReportAsync(_completedId, _headId, UserRole.BolumBaskani)).Ok);
    }

    [Fact]
    public async Task Student_report_shows_own_booklet_and_A_number_and_rejects_absent_student()
    {
        var student = await _service.GetStudentReportAsync(_completedId, "233011002", _ownerId, UserRole.OgretimUyesi);

        Assert.True(student.Ok);
        var b2 = student.Questions.Single(q => q.QuestionNo == 2);
        Assert.Equal(1, b2.AQuestionNo);
        Assert.Equal('B', b2.Answer);
        Assert.Equal(AnswerStatus.Wrong, b2.Status);
        Assert.Equal(AnswerStatus.Blank, student.Questions.Single(q => q.QuestionNo == 3).Status);

        Assert.Equal(ExamReportStatus.NotFound,
            (await _service.GetStudentReportAsync(_completedId, "233011003", _ownerId, UserRole.OgretimUyesi)).Status);
    }
}
