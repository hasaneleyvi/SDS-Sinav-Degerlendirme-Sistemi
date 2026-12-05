using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 31-B: Maksimum Puan sabit 100 (26a, ZORUNLU), sınav içi proje payı formülü (26b, mevcut), bonus 100 sınırı (26c, mevcut),
/// elle puan toplamı (26d, mevcut), kitapçık sayısının optik anahtar satırlarından gelmesi, yardımcı adayları (Not 23),
/// rol değiştirme dönüş adresi (Not 21).
/// </summary>
public sealed class Gorev31BTests : IDisposable
{
    private const UserRole Instructor = UserRole.OgretimUyesi;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly CourseService _courses;
    private readonly ExamFileService _files;
    private readonly AnswerKeyService _keys;
    private readonly OpenEndedExamService _openEnded;
    private readonly Department _bm;
    private readonly User _owner;
    private readonly User _dean;
    private readonly User _assistant;
    private readonly User _colleague;
    private readonly User _secondAssistant;
    private readonly Course _course;
    private readonly int _mcExamId;
    private readonly int _openExamId;

    public Gorev31BTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        _bm = TestDepartments.New();
        _owner = NewUser("saydogan", "Dr. Öğr. Üyesi", "Şükrü Aydoğan", Instructor);
        // Görev 31 (Not 15): ders verdiği bölümü BM olan Dekanlık hesabı — yardımcı adayı OLMAMALI
        _dean = NewUser("hkaplan", "Prof. Dr.", "Hüseyin Kaplan", UserRole.Admin);
        _assistant = NewUser("myalin", "Arş. Gör.", "Mert Yalın", Instructor);
        _secondAssistant = NewUser("aakin", "Arş.Gör.", "Ayşe Akın", Instructor);
        _colleague = NewUser("ekaratas", "Dr. Öğr. Üyesi", "Elif Karataş", Instructor);

        _course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, Department = _bm, EducationType = EducationType.Normal, ClassLevel = 4 };
        _course.CourseInstructors.Add(new CourseInstructor { Course = _course, User = _owner, Role = InstructorRole.Sorumlu });
        var mcExam = new Exam { Course = _course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        var openExam = new Exam { Course = _course, ExamType = ExamType.Final, Format = ExamFormat.AcikUcLu };
        _db.AddRange(_owner, _dean, _assistant, _secondAssistant, _colleague, mcExam, openExam);
        _db.OptikFormSettings.Add(new OptikFormSetting
        {
            StudentNoStart = 0, StudentNoLength = 9, ExamTypeStart = 9,
            NameStart = 10, NameLength = 30, AnswersStart = 40, AnswersLength = 26, BookletInFirstChar = true
        });
        _db.SaveChanges();
        _mcExamId = mcExam.Id;
        _openExamId = openExam.Id;

        _courses = new CourseService(_db);
        var exams = new ExamService(_db, _courses);
        _files = new ExamFileService(_db, exams, new OptikParser(), new ClassListReader());
        _keys = new AnswerKeyService(_db, exams);
        _openEnded = new OpenEndedExamService(_db, exams, new ClassListReader());
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private User NewUser(string email, string title, string name, UserRole role) => new()
    {
        Email = $"{email}@selcuk.edu.tr", Title = title, FirstName = name.Split(' ')[0], LastName = name.Split(' ')[1],
        FullName = User.BuildFullName(title, name.Split(' ')[0], name.Split(' ')[1]), EmployeeNumber = email,
        Role = role, PasswordHash = "x", Department = _bm
    };

    private static ExamUploadFile Open(string name) =>
        new(name, File.OpenRead(Path.Combine(AppContext.BaseDirectory, "SampleFiles", name)));

    private Task<ExamFileUploadResult> UploadAsync() =>
        _files.UploadAsync(_mcExamId, Open("optik-ornek.txt"), [Open("sinif-listesi-ornek.xlsx")], _owner.Id, Instructor);

    // ---------- 26a (ZORUNLU): Maksimum Puan sabit 100 ----------

    [Fact]
    public async Task Multiple_choice_max_score_other_than_100_is_rejected_by_server()
    {
        Assert.Equal(ExamFileStatus.Ok, (await UploadAsync()).Status);

        var fifty = await _keys.SaveSettingsAsync(_mcExamId, new AnswerKeySettings(50, 2, true, false), _owner.Id, Instructor);
        var hundred = await _keys.SaveSettingsAsync(_mcExamId, new AnswerKeySettings(100, 2, true, false), _owner.Id, Instructor);

        Assert.Equal(ExamFileStatus.Invalid, fifty.Status);
        Assert.Contains(ExamMaxScore.Message, fifty.Errors);
        Assert.True(hundred.Ok);
        Assert.Equal(100, (await _keys.GetStateAsync(_mcExamId, _owner.Id, Instructor)).Settings.MaxScore);
    }

    [Fact]
    public async Task Saving_a_booklet_with_max_score_other_than_100_is_rejected()
    {
        Assert.Equal(ExamFileStatus.Ok, (await UploadAsync()).Status);
        var line = await _db.OptikRecords.Where(r => r.IsKeyLine).OrderBy(r => r.LineNumber).FirstAsync();
        var answers = line.Answers.Select(c => c.ToString()).ToList();

        var result = await _keys.SaveBookletAsync(_mcExamId, new AnswerKeySettings(120, 2, true, false), line.Booklet, answers, null, _owner.Id, Instructor);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Contains(ExamMaxScore.Message, result.Errors);
        Assert.Empty(_db.AnswerKeyItems);
    }

    [Fact]
    public async Task Open_ended_max_score_other_than_100_is_rejected_and_nothing_is_saved()
    {
        var result = await _openEnded.SaveQuestionsAsync(_openExamId, 50, [10, 15, 25], _owner.Id, Instructor);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Contains(ExamMaxScore.Message, result.Errors);
        Assert.Empty(_db.ExamQuestions);
        Assert.True((await _openEnded.SaveQuestionsAsync(_openExamId, 100, [20, 30, 50], _owner.Id, Instructor)).Ok);
    }

    [Fact]
    public async Task Old_exam_saved_with_another_max_score_keeps_working()
    {
        // Kuraldan önce 50 ile kaydedilmiş eski sınav: aynı değerle yeniden kaydedilebilir, başka değer yine reddedilir
        var exam = await _db.Exams.FirstAsync(e => e.Id == _openExamId);
        exam.MaxScore = 50;
        await _db.SaveChangesAsync();

        Assert.True((await _openEnded.SaveQuestionsAsync(_openExamId, 50, [10, 15, 25], _owner.Id, Instructor)).Ok);
        Assert.False((await _openEnded.SaveQuestionsAsync(_openExamId, 60, [10, 25, 25], _owner.Id, Instructor)).Ok);
    }

    [Theory]
    [InlineData(100, 100, true)]
    [InlineData(50, 100, false)]
    [InlineData(1000, 100, false)]
    [InlineData(50, 50, true)]      // eski sınav, aynı değer
    [InlineData(60, 50, false)]
    public void Max_score_rule(decimal requested, decimal stored, bool valid) =>
        Assert.Equal(valid, ExamMaxScore.Validate(requested, stored) is null);

    // ---------- 26d (mevcut): elle girilen puanların toplamı 100 değilse kaydedilmez ----------

    [Fact]
    public async Task Manual_points_must_sum_to_100()
    {
        Assert.Equal(ExamFileStatus.Ok, (await UploadAsync()).Status);
        var line = await _db.OptikRecords.Where(r => r.IsKeyLine).OrderBy(r => r.LineNumber).FirstAsync();
        var answers = line.Answers.Select(c => c.ToString()).ToList();
        var settings = new AnswerKeySettings(100, 2, false, false);
        var wrong = Enumerable.Repeat(3m, answers.Count).ToList();     // 25 × 3 = 75

        var result = await _keys.SaveBookletAsync(_mcExamId, settings, line.Booklet, answers, wrong, _owner.Id, Instructor);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Contains(result.Errors, e => e.Contains("toplamı") && e.Contains("eşit olmalıdır"));
        Assert.Empty(_db.AnswerKeyItems);
        var right = Enumerable.Repeat(4m, answers.Count).ToList();     // 25 × 4 = 100
        Assert.True((await _keys.SaveBookletAsync(_mcExamId, settings, line.Booklet, answers, right, _owner.Id, Instructor)).Ok);
    }

    // ---------- 26b (mevcut): sınav içi proje payını öğretim elemanı seçer ----------

    [Theory]
    // soru puanı × (100 − p)/100 + proje × p/100
    [InlineData(80, 90, 30, 83)]        // 80 × 0,7 + 90 × 0,3 = 56 + 27
    [InlineData(80, 90, 20, 82)]        // 80 × 0,8 + 90 × 0,2 = 64 + 18
    [InlineData(60, 100, 50, 80)]
    [InlineData(75, 40, 0, 75)]         // proje payı 0 → sadece sorular
    public void Project_share_formula(decimal exam, decimal project, int p, decimal expected) =>
        Assert.Equal(expected, ScoringService.CalculateAdjustedScore(true, exam, 0, null, 100, new ProjectWeights(100 - p, p), project));

    // ---------- 26c (mevcut): bonus sonrası not 100'ü geçmez ----------

    [Theory]
    [InlineData(95, 20, 100)]
    [InlineData(100, 5, 100)]
    [InlineData(90, 10, 100)]
    [InlineData(89.5, 10, 99.5)]
    public void Bonus_never_exceeds_100(decimal raw, decimal bonus, decimal expected) =>
        Assert.Equal(expected, ScoringService.CalculateAdjustedScore(true, raw, bonus, null, 100, null, null));

    [Fact]
    public void Bonus_with_project_never_exceeds_100() =>
        // min(95 + 20, 100) = 100 → 100 × 0,7 + 100 × 0,3 = 100
        Assert.Equal(100m, ScoringService.CalculateAdjustedScore(true, 95, 20, null, 100, new ProjectWeights(70, 30), 100));

    // ---------- Kitapçık Sayısı: optikteki A ve B anahtar satırlarından ----------

    [Fact]
    public async Task Two_key_lines_set_booklet_count_to_two_and_each_booklet_gets_its_line()
    {
        Assert.Equal(1, (await _keys.GetStateAsync(_mcExamId, _owner.Id, Instructor)).Settings.BookletCount);

        Assert.Equal(ExamFileStatus.Ok, (await UploadAsync()).Status);

        var state = await _keys.GetStateAsync(_mcExamId, _owner.Id, Instructor);
        Assert.Equal(2, state.Settings.BookletCount);
        // Adım 2 her kitapçığa harfi aynı olan anahtar satırını önerir (StepAnswerKey.BuildBooklets)
        Assert.Equal(["A", "B"], state.OptikLines.Where(l => l.IsKeyLine).Select(l => l.Booklet).OrderBy(b => b));

        // Kullanıcı değiştirebilir ve seçimi kalır
        Assert.True((await _keys.SaveSettingsAsync(_mcExamId, new AnswerKeySettings(100, 1, true, false), _owner.Id, Instructor)).Ok);
        Assert.Equal(1, (await _keys.GetStateAsync(_mcExamId, _owner.Id, Instructor)).Settings.BookletCount);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, null)]
    [InlineData(2, 2)]
    [InlineData(4, 4)]
    [InlineData(6, 4)]
    public void Booklet_count_from_key_lines(int keyLines, int? expected) =>
        Assert.Equal(expected, ExamFileService.BookletCountFromKeyLines(keyLines));

    // ---------- Not 23: Yardımcı Ekle listesi ----------

    [Fact]
    public async Task Assistant_candidates_exclude_deans_and_list_research_assistants_first()
    {
        var candidates = await _courses.GetAssistantCandidatesAsync(_course.Id, _owner.Id, Instructor);

        Assert.DoesNotContain(candidates, c => c.Id == _dean.Id);
        Assert.DoesNotContain(candidates, c => c.Id == _owner.Id);
        // Önce Arş. Gör. (alfabetik: Ayşe, Mert), sonra diğerleri
        Assert.Equal([_secondAssistant.Id, _assistant.Id, _colleague.Id], candidates.Select(c => c.Id));
    }

    [Fact]
    public async Task Dean_cannot_be_assigned_as_assistant_on_server()
    {
        var result = await _courses.AddAssistantAsync(_course.Id, _dean.Id, _owner.Id, Instructor);

        Assert.Equal(InstructorUpdateStatus.Invalid, result.Status);
        Assert.Contains("Dekanlık", result.Error);
        Assert.False(_db.CourseInstructors.Any(ci => ci.UserId == _dean.Id));
        // Unvana göre başka kısıtlama yok: Arş. Gör. olmayan öğretim elemanı da atanabilir
        Assert.True((await _courses.AddAssistantAsync(_course.Id, _colleague.Id, _owner.Id, Instructor)).Ok);
    }

    [Theory]
    [InlineData("Arş. Gör.", true)]
    [InlineData("Arş.Gör.", true)]
    [InlineData("ARŞ. GÖR. Dr.", true)]
    [InlineData("Dr. Öğr. Üyesi", false)]
    [InlineData("Prof. Dr.", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Research_assistant_title(string? title, bool expected) =>
        Assert.Equal(expected, CourseService.IsResearchAssistant(title));

    // ---------- Not 21: kendi dersine tıklayınca Derslerim'e geçip dersin sayfasına dönüş ----------

    [Theory]
    [InlineData("/dersler/12", UserRole.OgretimUyesi, "/dersler/12")]
    [InlineData("/dersler/12", UserRole.BolumBaskani, null)]     // sadece Derslerim'e geçişte
    [InlineData("https://kotu.example/dersler/12", UserRole.OgretimUyesi, null)]
    [InlineData("//kotu.example", UserRole.OgretimUyesi, null)]
    [InlineData("/dersler/12/../../yonetim", UserRole.OgretimUyesi, null)]
    [InlineData("/dersler/12\n", UserRole.OgretimUyesi, null)]
    [InlineData("/yonetim", UserRole.OgretimUyesi, null)]
    [InlineData("", UserRole.OgretimUyesi, null)]
    [InlineData(null, UserRole.OgretimUyesi, null)]
    public void Role_switch_return_url_only_accepts_course_pages(string? url, UserRole view, string? expected) =>
        Assert.Equal(expected, RoleSwitchService.SafeReturnUrl(url, view));
}
