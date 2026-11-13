using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Adım 5: kitapçık soru eşleştirme, öğrenme çıktıları, matris ve çıktı başarı oranı
/// (gerçek SQLite, bellekte).
///
/// Örnek sınav (Vize): 2 kitapçık, 4 soru, her soru 25 puan.
/// B kitapçığı A'nın karıştırılmış hali: B1 = A3, B2 = A1, B3 = A4, B4 = A2.
/// Ekrandaki satır (A sırasına göre B numarası): [2, 4, 1, 3].
/// </summary>
public sealed class LearningOutcomeTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly LearningOutcomeService _service;
    private readonly ExamService _exams;
    private readonly int _courseId;
    private readonly int _otherCourseId;
    private readonly int _vizeId;
    private readonly int _finalId;
    private readonly int _ownerId;
    private readonly int _strangerId;

    private static Dictionary<string, int?[]> ValidRows() => new() { ["B"] = [2, 4, 1, 3] };

    // B kitapçığındaki soru no → A soru no
    private static readonly Dictionary<string, Dictionary<int, int>> Map = new()
    {
        ["B"] = new() { [1] = 3, [2] = 1, [3] = 4, [4] = 2 }
    };

    public LearningOutcomeTests()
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
        var other = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 3, Department = dept };
        other.CourseInstructors.Add(new CourseInstructor { Course = other, User = owner });
        var vize = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli, BookletCount = 2, QuestionCount = 4 };
        var final = new Exam { Course = course, ExamType = ExamType.Final, Format = ExamFormat.CoktanSecmeli, BookletCount = 1, QuestionCount = 4 };
        _db.AddRange(owner, stranger, vize, final, other);
        _db.SaveChanges();
        (_courseId, _otherCourseId, _vizeId, _finalId, _ownerId, _strangerId) = (course.Id, other.Id, vize.Id, final.Id, owner.Id, stranger.Id);

        // Cevap anahtarı: A = A B C D; B aynı sorular karışık sırada = C A D B
        AddKey("A", "ABCD");
        AddKey("B", "CADB");

        // S1 (A): A1, A2 doğru · S2 (A): A3, A4 doğru
        // S3 (B): B1 (=A3), B2 (=A1) doğru · S4 (B): B3 (=A4), B4 (=A2) doğru · S5 girmedi
        AddStudent("233011001", "A", "AB  ");
        AddStudent("233011002", "A", "  CD");
        AddStudent("233011003", "B", "CA  ");
        AddStudent("233011004", "B", "  DB");
        _db.ExamScores.Add(new ExamScore { ExamId = _vizeId, StudentNumber = "233011005", Attended = false });
        _db.SaveChanges();

        _exams = new ExamService(_db, new CourseService(_db));
        _service = new LearningOutcomeService(_db, _exams, new CourseService(_db));
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private void AddKey(string booklet, string answers)
    {
        for (var i = 0; i < answers.Length; i++)
            _db.AnswerKeyItems.Add(new AnswerKeyItem { ExamId = _vizeId, Booklet = booklet, QuestionNo = i + 1, CorrectAnswers = answers[i].ToString(), Points = 25 });
    }

    private void AddStudent(string number, string booklet, string answers)
    {
        var record = new OptikRecord { ExamId = _vizeId, StudentNoRaw = number, Booklet = booklet, Answers = answers };
        _db.OptikRecords.Add(record);
        _db.SaveChanges();
        _db.ExamScores.Add(new ExamScore { ExamId = _vizeId, StudentNumber = number, OptikRecordId = record.Id, Attended = true, Booklet = booklet, RawScore = 50 });
    }

    private async Task<int> AddOutcomeAsync(string text)
    {
        Assert.True((await _service.AddOutcomeAsync(_courseId, text, _ownerId, Role)).Ok);
        return (await _service.GetOutcomesAsync(_courseId, _ownerId, Role)).Outcomes.Last().Id;
    }

    // ---------- Kitapçık eşleştirme doğrulaması ----------

    [Fact]
    public void Valid_booklet_map_has_no_errors()
    {
        Assert.Empty(LearningOutcomeService.ValidateBookletMap(2, 4, ValidRows()));
        // 3 kitapçık: B ve C satırları gerekir
        Assert.Empty(LearningOutcomeService.ValidateBookletMap(3, 2, new Dictionary<string, int?[]> { ["B"] = [2, 1], ["C"] = [1, 2] }));
    }

    [Fact]
    public void Booklet_map_with_duplicate_number_is_rejected()
    {
        var errors = LearningOutcomeService.ValidateBookletMap(2, 4, new Dictionary<string, int?[]> { ["B"] = [2, 2, 1, 3] });
        Assert.Contains(errors, e => e.Contains("tekrar"));
    }

    [Fact]
    public void Booklet_map_with_empty_cell_or_missing_row_is_rejected()
    {
        Assert.Contains(LearningOutcomeService.ValidateBookletMap(2, 4, new Dictionary<string, int?[]> { ["B"] = [2, null, 1, 3] }),
            e => e.Contains("boş hücre"));
        Assert.Contains(LearningOutcomeService.ValidateBookletMap(3, 4, ValidRows()), e => e.Contains("C kitapçığı"));
        Assert.NotEmpty(LearningOutcomeService.ValidateBookletMap(2, 4, new Dictionary<string, int?[]> { ["B"] = [2, 5, 1, 3] }));
    }

    [Fact]
    public void Question_numbers_are_converted_between_booklets()
    {
        Assert.Equal(3, LearningOutcomeService.ToAQuestionNo(Map, "B", 1));
        Assert.Equal(1, LearningOutcomeService.ToAQuestionNo(Map, "b", 2));
        Assert.Equal(4, LearningOutcomeService.ToAQuestionNo(Map, "A", 4));   // A aynen kalır
        Assert.Null(LearningOutcomeService.ToAQuestionNo(Map, "C", 1));       // eşleştirmesi yok
        Assert.Equal(4, LearningOutcomeService.FromAQuestionNo(Map, "B", 2)); // ters yön: A2 = B4
    }

    [Fact]
    public async Task Booklet_map_is_saved_and_read_back()
    {
        var before = await _service.GetBookletMapAsync(_vizeId, _ownerId, Role);
        Assert.True(before.Required);
        Assert.False(before.Saved);

        Assert.True((await _service.SaveBookletMapAsync(_vizeId, ValidRows(), _ownerId, Role)).Ok);

        var after = await _service.GetBookletMapAsync(_vizeId, _ownerId, Role);
        Assert.True(after.Saved);
        Assert.Equal([2, 4, 1, 3], after.Rows["B"]);
        Assert.Equal(3, await _db.BookletQuestionMaps.Where(m => m.ExamId == _vizeId && m.Booklet == "B" && m.QuestionNo == 1).Select(m => m.AQuestionNo).SingleAsync());
    }

    [Fact]
    public async Task Invalid_booklet_map_is_not_saved()
    {
        var result = await _service.SaveBookletMapAsync(_vizeId, new() { ["B"] = [1, 1, 2, 3] }, _ownerId, Role);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.False(await _db.BookletQuestionMaps.AnyAsync());
    }

    [Fact]
    public async Task Single_booklet_exam_does_not_require_map()
    {
        var state = await _service.GetBookletMapAsync(_finalId, _ownerId, Role);
        Assert.False(state.Required);
        Assert.Empty(state.Rows);
        Assert.False((await _service.GetMatrixAsync(_finalId, _ownerId, Role)).BookletMapMissing);
    }

    // ---------- Öğrenme çıktıları (CRUD) ----------

    [Fact]
    public async Task Outcomes_can_be_added_updated_and_deleted()
    {
        var first = await AddOutcomeAsync("Veriyi temizler");
        var second = await AddOutcomeAsync("Model kurar");
        var update = await _service.UpdateOutcomeAsync(second, "  Model kurar ve değerlendirir ", _ownerId, Role);
        Assert.True(update.Ok);
        // Görev 24-B: metin değişince yeni sürüm (yeni kayıt), eski kayıt emekli edilir ve değişmez
        var secondV2 = update.NewOutcomeId!.Value;
        Assert.NotEqual(second, secondV2);

        var list = (await _service.GetOutcomesAsync(_courseId, _ownerId, Role)).Outcomes;
        Assert.Equal(["ÖÇ1", "ÖÇ2"], list.Select(o => o.Code));
        Assert.Equal("Model kurar ve değerlendirir", list[1].Text);
        Assert.Equal((2, "ÖÇ2 (s2)"), (list[1].Version, list[1].Label));
        var old = await _db.LearningOutcomes.AsNoTracking().SingleAsync(o => o.Id == second);
        Assert.Equal(("Model kurar", 1), (old.Text, old.Version));
        Assert.NotNull(old.RetiredAt);

        // Aynı metin (boşluk farkı) → yeni sürüm yok
        Assert.Null((await _service.UpdateOutcomeAsync(secondV2, "Model kurar ve  değerlendirir", _ownerId, Role)).NewOutcomeId);

        // Kaldırma: kayıt silinmez, emekli edilir
        Assert.True((await _service.DeleteOutcomeAsync(first, _ownerId, Role)).Ok);
        var remaining = Assert.Single((await _service.GetOutcomesAsync(_courseId, _ownerId, Role)).Outcomes);
        Assert.Equal(secondV2, remaining.Id);
        Assert.Equal("ÖÇ2", remaining.Code); // Görev 24: kod kalıcıdır, silinen çıktı diğerlerini yeniden numaralamaz
        Assert.Equal(3, await _db.LearningOutcomes.CountAsync());
        // Eski sürüm değiştirilemez / tekrar silinemez
        var retired = await _service.UpdateOutcomeAsync(second, "Başka", _ownerId, Role);
        Assert.Equal(ExamFileStatus.Invalid, retired.Status);
        Assert.Equal(LearningOutcomeService.RetiredMessage, Assert.Single(retired.Errors));
        Assert.Equal(ExamFileStatus.Invalid, (await _service.DeleteOutcomeAsync(first, _ownerId, Role)).Status);
        // Yeni elle eklenen çıktı silinen kodu almaz
        await AddOutcomeAsync("Yeni");
        Assert.Equal(["ÖÇ2", "ÖÇ3"], (await _service.GetOutcomesAsync(_courseId, _ownerId, Role)).Outcomes.Select(o => o.Code));
    }

    [Fact]
    public async Task Empty_outcome_text_is_rejected()
    {
        Assert.Equal(ExamFileStatus.Invalid, (await _service.AddOutcomeAsync(_courseId, "   ", _ownerId, Role)).Status);
        Assert.False(await _db.LearningOutcomes.AnyAsync());
    }

    [Fact]
    public async Task Outcomes_are_shared_by_exams_of_the_same_course()
    {
        await _service.SaveBookletMapAsync(_vizeId, ValidRows(), _ownerId, Role);
        var id = await AddOutcomeAsync("Veriyi görselleştirir");

        var vize = await _service.GetMatrixAsync(_vizeId, _ownerId, Role);
        var final = await _service.GetMatrixAsync(_finalId, _ownerId, Role);
        Assert.Equal(id, Assert.Single(vize.Outcomes).Id);
        Assert.Equal(id, Assert.Single(final.Outcomes).Id);
        Assert.Empty((await _service.GetOutcomesAsync(_otherCourseId, _ownerId, Role)).Outcomes);

        // Final'de ilişkilendirildi → Vize'den silerken uyarı için kullanım bilgisi
        Assert.True((await _service.SaveMatrixAsync(_finalId, [(id, 2)], _ownerId, Role)).Ok);
        Assert.Equal(["Final"], await _service.GetOtherExamUsagesAsync(id, _vizeId, _ownerId, Role));
        Assert.Empty(await _service.GetOtherExamUsagesAsync(id, _finalId, _ownerId, Role));

        // Silinince tüm sınavlardaki ilişkileri de silinir
        Assert.True((await _service.DeleteOutcomeAsync(id, _ownerId, Role)).Ok);
        Assert.False(await _db.OutcomeQuestions.AnyAsync());
    }

    // ---------- Matris ----------

    [Fact]
    public async Task Matrix_requires_saved_booklet_map_for_multi_booklet_exam()
    {
        var id = await AddOutcomeAsync("Veriyi temizler");

        Assert.True((await _service.GetMatrixAsync(_vizeId, _ownerId, Role)).BookletMapMissing);
        Assert.Equal(ExamFileStatus.Invalid, (await _service.SaveMatrixAsync(_vizeId, [(id, 1)], _ownerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Invalid, (await _service.CompleteExamAsync(_vizeId, _ownerId, Role)).Status);
    }

    [Fact]
    public async Task Matrix_is_saved_and_replaced()
    {
        await _service.SaveBookletMapAsync(_vizeId, ValidRows(), _ownerId, Role);
        var o1 = await AddOutcomeAsync("ÖÇ bir");
        var o2 = await AddOutcomeAsync("ÖÇ iki");

        // Bir soru birden fazla çıktıyla ilişkilendirilebilir
        Assert.True((await _service.SaveMatrixAsync(_vizeId, [(o1, 1), (o1, 2), (o2, 2)], _ownerId, Role)).Ok);
        var state = await _service.GetMatrixAsync(_vizeId, _ownerId, Role);
        Assert.Equal(4, state.QuestionCount);
        Assert.Equal(3, state.Links.Count);
        Assert.Contains((o2, 2), state.Links);

        Assert.True((await _service.SaveMatrixAsync(_vizeId, [(o2, 4)], _ownerId, Role)).Ok);
        Assert.Equal([(o2, 4)], (await _service.GetMatrixAsync(_vizeId, _ownerId, Role)).Links);
    }

    [Fact]
    public async Task Matrix_rejects_foreign_outcome_and_invalid_question()
    {
        Assert.True((await _service.AddOutcomeAsync(_otherCourseId, "Başka ders", _ownerId, Role)).Ok);
        var foreign = (await _service.GetOutcomesAsync(_otherCourseId, _ownerId, Role)).Outcomes.Single().Id;
        var own = await AddOutcomeAsync("Bu ders");

        Assert.Equal(ExamFileStatus.Invalid, (await _service.SaveMatrixAsync(_finalId, [(foreign, 1)], _ownerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Invalid, (await _service.SaveMatrixAsync(_finalId, [(own, 5)], _ownerId, Role)).Status);
        Assert.False(await _db.OutcomeQuestions.AnyAsync());
    }

    [Fact]
    public async Task Complete_marks_exam_as_completed()
    {
        await _service.SaveBookletMapAsync(_vizeId, ValidRows(), _ownerId, Role);

        Assert.True((await _service.CompleteExamAsync(_vizeId, _ownerId, Role)).Ok);

        var exam = (await _exams.GetExamsAsync(_courseId, _ownerId, Role)).Single(e => e.Id == _vizeId);
        Assert.Equal(ExamStatus.Tamamlandi, exam.Status);
        Assert.Equal(5, exam.CurrentStep);
    }

    // ---------- Çıktı başarı oranı ----------

    [Fact]
    public async Task Outcome_success_rate_uses_booklet_mapping()
    {
        await _service.SaveBookletMapAsync(_vizeId, ValidRows(), _ownerId, Role);
        var o1 = await AddOutcomeAsync("A1 ve A2");
        var o2 = await AddOutcomeAsync("A3");
        var o3 = await AddOutcomeAsync("Sorusu yok");
        await _service.SaveMatrixAsync(_vizeId, [(o1, 1), (o1, 2), (o2, 3)], _ownerId, Role);

        var result = (await _service.GetOutcomeSuccessAsync(_vizeId, _ownerId, Role))!.ToDictionary(r => r.OutcomeId);

        // ÖÇ1 (A1+A2, 50 puan): S1 50/50 ✓, S2 0 ✗, S3 B2=A1 → 25/50 ✓ (%50 sınırı), S4 B4=A2 → 25/50 ✓ → 3/4
        // (Çevrilmeseydi S3 B1+B2'den 50, S4 0 alırdı → 2/4.)
        Assert.Equal(3, result[o1].SuccessfulCount);
        Assert.Equal(4, result[o1].StudentCount); // girmeyen öğrenci sayılmaz
        Assert.Equal(75m, result[o1].Rate);
        Assert.Equal([1, 2], result[o1].QuestionNos);

        // ÖÇ2 (A3): S2 ✓, S3 B1=A3 ✓ → 2/4
        Assert.Equal(50m, result[o2].Rate);
        Assert.Null(result[o3].Rate);
    }

    [Fact]
    public void Outcome_success_threshold_is_half_of_total_points()
    {
        var keys = new Dictionary<string, List<AnswerKeyQuestion>>
        {
            ["A"] = [new(1, "A", 10), new(2, "B", 30)]
        };
        var empty = new Dictionary<string, Dictionary<int, int>>();

        // Toplam 40: sadece 1. soru (10) → %25 ✗; sadece 2. soru (30) → %75 ✓
        var (successful, total) = LearningOutcomeService.CalculateOutcomeSuccess([1, 2], keys, empty,
            [new StudentAnswers("A", "A "), new StudentAnswers("A", " B"), new StudentAnswers("B", "AB")]);

        Assert.Equal(1, successful);
        Assert.Equal(2, total); // anahtarı olmayan kitapçık (B) sayılmaz
    }

    // ---------- Yetki ----------

    [Fact]
    public async Task Stranger_cannot_access_any_operation()
    {
        var id = await AddOutcomeAsync("Sahibin çıktısı");

        Assert.Equal(ExamFileStatus.Forbidden, (await _service.GetBookletMapAsync(_vizeId, _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.SaveBookletMapAsync(_vizeId, ValidRows(), _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.GetOutcomesAsync(_courseId, _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.AddOutcomeAsync(_courseId, "x", _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.UpdateOutcomeAsync(id, "x", _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.DeleteOutcomeAsync(id, _strangerId, Role)).Status);
        Assert.Empty(await _service.GetOtherExamUsagesAsync(id, _vizeId, _strangerId, Role));
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.GetMatrixAsync(_finalId, _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.SaveMatrixAsync(_finalId, [(id, 1)], _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.CompleteExamAsync(_vizeId, _strangerId, Role)).Status);
        Assert.Null(await _service.GetOutcomeSuccessAsync(_vizeId, _strangerId, Role));

        // Hiçbir şey değişmedi
        Assert.Equal("Sahibin çıktısı", (await _db.LearningOutcomes.AsNoTracking().SingleAsync()).Text);
        Assert.False(await _db.BookletQuestionMaps.AnyAsync());
        Assert.Equal(ExamStatus.Taslak, (await _db.Exams.AsNoTracking().SingleAsync(e => e.Id == _vizeId)).Status);
    }
}
