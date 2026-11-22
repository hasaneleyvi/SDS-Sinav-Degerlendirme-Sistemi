using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Gerçek SQLite (bellekte) üzerinde dosya yükleme ve cevap anahtarı servisleri.</summary>
public sealed class ExamServicesTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly ExamFileService _files;
    private readonly AnswerKeyService _keys;
    private readonly int _examId;
    private readonly int _ownerId;
    private readonly int _strangerId;

    public ExamServicesTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = UserRole.OgretimUyesi, PasswordHash = "x" };
        var stranger = new User { Email = "b@test", FullName = "Yabancı", EmployeeNumber = "2", Role = UserRole.OgretimUyesi, PasswordHash = "x" };
        var dept = TestDepartments.New();
        var course = new Course { Code = "1", Name = "Ders", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 1, Department = dept };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var exam = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(owner, stranger, exam);
        _db.OptikFormSettings.Add(new OptikFormSetting
        {
            StudentNoStart = 0, StudentNoLength = 9, ExamTypeStart = 9,
            NameStart = 10, NameLength = 30, AnswersStart = 40, AnswersLength = 26, BookletInFirstChar = true
        });
        _db.SaveChanges();
        _examId = exam.Id;
        _ownerId = owner.Id;
        _strangerId = stranger.Id;

        var examService = new ExamService(_db, new CourseService(_db));
        _files = new ExamFileService(_db, examService, new OptikParser(), new ClassListReader());
        _keys = new AnswerKeyService(_db, examService);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "SampleFiles", name);

    private static ExamUploadFile Open(string name) => new(name, File.OpenRead(Sample(name)));

    private Task<ExamFileUploadResult> UploadSamplesAsync(int userId, params string[] lists) =>
        _files.UploadAsync(_examId, Open("optik-ornek.txt"), lists.Select(Open).ToList(), userId, UserRole.OgretimUyesi);

    private static List<string> Answers(int count, string answer = "A") => Enumerable.Repeat(answer, count).ToList();

    // ---- Puan dağıtımı ----

    [Theory]
    [InlineData(100, 25)]
    [InlineData(100, 24)]
    [InlineData(100, 30)]
    [InlineData(100, 7)]
    [InlineData(50, 13)]
    [InlineData(85, 17)]
    public void Dynamic_points_sum_exactly_to_max_score(int max, int count)
    {
        var points = AnswerKeyService.DistributePoints(max, count);

        Assert.Equal(count, points.Count);
        Assert.Equal((decimal)max, points.Sum());
        Assert.All(points, p => Assert.True(p > 0));
    }

    [Fact]
    public void Dynamic_points_remainder_goes_to_last_question()
    {
        var points = AnswerKeyService.DistributePoints(100, 24);

        Assert.Equal(4.16m, points[0]);
        Assert.Equal(4.32m, points[^1]);
    }

    [Fact]
    public async Task Saved_dynamic_key_totals_max_score()
    {
        await UploadSamplesAsync(_ownerId, "sinif-listesi-ornek.xlsx");
        var settings = new AnswerKeySettings(100, 1, true, false);

        var result = await _keys.SaveBookletAsync(_examId, settings, "A", Answers(25), null, _ownerId, UserRole.OgretimUyesi);

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var points = await _db.AnswerKeyItems.Where(k => k.ExamId == _examId).Select(k => k.Points).ToListAsync();
        Assert.Equal(100m, points.Sum());
        var state = await _keys.GetStateAsync(_examId, _ownerId, UserRole.OgretimUyesi);
        Assert.Equal(["A"], state.SavedBooklets);
    }

    // ---- Çoklu doğru şık ----

    [Fact]
    public async Task Multiple_correct_answers_are_saved_when_allowed()
    {
        await UploadSamplesAsync(_ownerId, "sinif-listesi-ornek.xlsx");
        var answers = Answers(25);
        answers[2] = "CA"; // sıralanıp "AC" olarak saklanmalı

        var result = await _keys.SaveBookletAsync(
            _examId, new AnswerKeySettings(100, 1, true, true), "A", answers, null, _ownerId, UserRole.OgretimUyesi);

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var item = await _db.AnswerKeyItems.SingleAsync(k => k.ExamId == _examId && k.QuestionNo == 3);
        Assert.Equal("AC", item.CorrectAnswers);
    }

    [Fact]
    public async Task Multiple_correct_answers_are_rejected_when_not_allowed()
    {
        await UploadSamplesAsync(_ownerId, "sinif-listesi-ornek.xlsx");
        var answers = Answers(25);
        answers[0] = "AC";

        var result = await _keys.SaveBookletAsync(
            _examId, new AnswerKeySettings(100, 1, true, false), "A", answers, null, _ownerId, UserRole.OgretimUyesi);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Empty(_db.AnswerKeyItems);
    }

    [Fact]
    public async Task Manual_points_must_total_max_score()
    {
        await UploadSamplesAsync(_ownerId, "sinif-listesi-ornek.xlsx");
        var settings = new AnswerKeySettings(100, 1, false, false);

        var bad = await _keys.SaveBookletAsync(_examId, settings, "A", Answers(25), Enumerable.Repeat(3m, 25).ToList(), _ownerId, UserRole.OgretimUyesi);
        var good = await _keys.SaveBookletAsync(_examId, settings, "A", Answers(25), Enumerable.Repeat(4m, 25).ToList(), _ownerId, UserRole.OgretimUyesi);

        Assert.Equal(ExamFileStatus.Invalid, bad.Status);
        Assert.True(good.Ok);
    }

    [Fact]
    public async Task Reset_removes_all_booklet_keys()
    {
        await UploadSamplesAsync(_ownerId, "sinif-listesi-ornek.xlsx");
        await _keys.SaveBookletAsync(_examId, new AnswerKeySettings(100, 2, true, false), "A", Answers(25), null, _ownerId, UserRole.OgretimUyesi);

        var result = await _keys.ResetAsync(_examId, _ownerId, UserRole.OgretimUyesi);

        Assert.True(result.Ok);
        Assert.Empty(_db.AnswerKeyItems);
        Assert.Empty((await _keys.GetStateAsync(_examId, _ownerId, UserRole.OgretimUyesi)).SavedBooklets);
    }

    // ---- Erişim kontrolü ----

    [Fact]
    public async Task User_without_course_access_cannot_modify_exam()
    {
        await UploadSamplesAsync(_ownerId, "sinif-listesi-ornek.xlsx");
        var keysBefore = await _db.AnswerKeyItems.CountAsync();
        var recordsBefore = await _db.OptikRecords.CountAsync();

        var upload = await UploadSamplesAsync(_strangerId, "sinif-listesi-2.xlsx");
        var save = await _keys.SaveBookletAsync(_examId, new AnswerKeySettings(100, 1, true, false), "A", Answers(25), null, _strangerId, UserRole.OgretimUyesi);
        var reset = await _keys.ResetAsync(_examId, _strangerId, UserRole.OgretimUyesi);
        var state = await _keys.GetStateAsync(_examId, _strangerId, UserRole.OgretimUyesi);
        var summary = await _files.GetSummaryAsync(_examId, _strangerId, UserRole.OgretimUyesi);

        Assert.Equal(ExamFileStatus.Forbidden, upload.Status);
        Assert.Equal(ExamFileStatus.Forbidden, save.Status);
        Assert.Equal(ExamFileStatus.Forbidden, reset.Status);
        Assert.Equal(ExamFileStatus.Forbidden, state.Status);
        Assert.Equal(ExamFileStatus.Forbidden, summary.Status);
        Assert.Equal(keysBefore, await _db.AnswerKeyItems.CountAsync());
        Assert.Equal(recordsBefore, await _db.OptikRecords.CountAsync());
        Assert.Equal(40, await _db.ClassListEntries.CountAsync()); // yabancının dosyası yazılmadı
    }

    [Fact]
    public async Task Admin_role_has_no_access()
    {
        // Görev 31 (Not 15): Dekanlık hesabı sadece eğitmeni OLDUĞU derste çalışır; eğitmeni olmadığı derse erişemez
        var result = await _files.UploadAsync(_examId, Open("optik-ornek.txt"), [Open("sinif-listesi-ornek.xlsx")], _strangerId, UserRole.Admin);

        Assert.Equal(ExamFileStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task Unknown_exam_returns_not_found()
    {
        var result = await _files.UploadAsync(9999, Open("optik-ornek.txt"), [Open("sinif-listesi-ornek.xlsx")], _ownerId, UserRole.OgretimUyesi);

        Assert.Equal(ExamFileStatus.NotFound, result.Status);
    }

    // ---- Dosya yükleme entegrasyonu ----

    [Fact]
    public async Task Upload_samples_saves_38_records_40_students_and_key_lines()
    {
        var result = await UploadSamplesAsync(_ownerId, "sinif-listesi-ornek.xlsx");

        Assert.Equal(ExamFileStatus.Ok, result.Status);
        Assert.Equal(38, result.OptikRecordCount);
        Assert.Equal(2, result.KeyLineCount);
        Assert.Equal(40, result.StudentCount);
        Assert.Empty(result.Warnings);
        Assert.Equal(38, await _db.OptikRecords.CountAsync(r => !r.IsKeyLine));
        Assert.Equal(2, await _db.OptikRecords.CountAsync(r => r.IsKeyLine));
        Assert.Equal(40, await _db.ClassListEntries.CountAsync());
        // Türkçe karakterler veritabanında bozulmadan duruyor
        Assert.True(await _db.OptikRecords.AnyAsync(r => r.Name == "İbrahim Koç"));
        var summary = await _files.GetSummaryAsync(_examId, _ownerId, UserRole.OgretimUyesi);
        Assert.True(summary.HasFiles);
    }

    [Fact]
    public async Task Upload_two_class_lists_merges_to_45()
    {
        var result = await UploadSamplesAsync(_ownerId, "sinif-listesi-ornek.xlsx", "sinif-listesi-2.xlsx");

        Assert.Equal(45, result.StudentCount);
    }

    [Fact]
    public async Task Upload_same_list_twice_gives_duplicate_warnings()
    {
        var result = await UploadSamplesAsync(_ownerId, "sinif-listesi-ornek.xlsx", "sinif-listesi-ornek.xlsx");

        Assert.Equal(40, result.StudentCount);
        Assert.Equal(40, result.Warnings.Count);
    }

    [Fact]
    public async Task Reupload_replaces_files_and_clears_answer_key()
    {
        await UploadSamplesAsync(_ownerId, "sinif-listesi-ornek.xlsx");
        await _keys.SaveBookletAsync(_examId, new AnswerKeySettings(100, 1, true, false), "A", Answers(25), null, _ownerId, UserRole.OgretimUyesi);

        var result = await UploadSamplesAsync(_ownerId, "sinif-listesi-2.xlsx");

        Assert.Equal(5, result.StudentCount);
        Assert.Equal(5, await _db.ClassListEntries.CountAsync());
        Assert.Equal(40, await _db.OptikRecords.CountAsync());
        Assert.Empty(_db.AnswerKeyItems);
    }

    [Fact]
    public async Task Invalid_extension_and_oversize_files_are_rejected()
    {
        var wrongExt = await _files.UploadAsync(
            _examId, new ExamUploadFile("optik.csv", new MemoryStream([1])), [Open("sinif-listesi-ornek.xlsx")],
            _ownerId, UserRole.OgretimUyesi);
        var big = await _files.UploadAsync(
            _examId, new ExamUploadFile("optik.txt", new MemoryStream(new byte[ExamFileService.MaxFileSize + 1])),
            [Open("sinif-listesi-ornek.xlsx")], _ownerId, UserRole.OgretimUyesi);

        Assert.Equal(ExamFileStatus.Invalid, wrongExt.Status);
        Assert.Equal(ExamFileStatus.Invalid, big.Status);
        Assert.Contains(big.Errors, e => e.Contains("5 MB"));
        Assert.Empty(_db.OptikRecords);
    }

    [Fact]
    public async Task Deleting_exam_cascades_to_files_and_keys()
    {
        await UploadSamplesAsync(_ownerId, "sinif-listesi-ornek.xlsx");
        await _keys.SaveBookletAsync(_examId, new AnswerKeySettings(100, 1, true, false), "A", Answers(25), null, _ownerId, UserRole.OgretimUyesi);

        _db.Exams.Remove(await _db.Exams.SingleAsync());
        await _db.SaveChangesAsync();

        Assert.Empty(_db.OptikRecords);
        Assert.Empty(_db.ClassListEntries);
        Assert.Empty(_db.AnswerKeyItems);
    }
}
