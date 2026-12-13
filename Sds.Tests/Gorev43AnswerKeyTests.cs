using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 43-E (madde 3): cevap anahtarının üç yolu — (1) optik dosyasındaki anahtar satırı, (2) manuel giriş, (3) soru dosyasından yapay
/// zekâ (Görev 26, AiAnswerKeyTests). Hangisi olursa olsun anahtar gösterilir ve kitapçık kaydedilmeden (onaylanmadan) puanlama ve sınavı
/// tamamlama SUNUCUDA reddedilir. Yöntem işlem kaydına yazılır. Referans değerler aynı (Ahmet 72, Ayşe 52, ortalama 62,74).
/// </summary>
public sealed class Gorev43AnswerKeyTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly AnswerKeyService _keys;
    private readonly ExamFileService _files;
    private readonly ScoringService _scoring;
    private readonly MatchingService _matching;
    private readonly LearningOutcomeService _outcomes;
    private readonly int _ownerId, _examId;

    static Gorev43AnswerKeyTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public Gorev43AnswerKeyTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "o@test", FullName = "Hoca", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 4, Department = TestDepartments.New() };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var exam = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(owner, exam);
        _db.OptikFormSettings.Add(OptikTemplateStore.FacultyLayout());
        _db.SaveChanges();
        (_ownerId, _examId) = (owner.Id, exam.Id);

        var courses = new CourseService(_db);
        var exams = new ExamService(_db, courses);
        _files = new ExamFileService(_db, exams, new OptikParser(), new ClassListReader());
        _keys = new AnswerKeyService(_db, exams);
        _scoring = new ScoringService(_db, exams);
        _matching = new MatchingService(_db, exams, _scoring);
        _outcomes = new LearningOutcomeService(_db, exams, courses);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static ExamUploadFile Open(string name) => new(name, File.OpenRead(TestSamples.File(name)));
    private static readonly AnswerKeySettings Settings = new(100, 2, true, false);

    private async Task UploadAsync() =>
        Assert.Equal(ExamFileStatus.Ok, (await _files.UploadAsync(_examId, Open("optik-ornek.txt"), [Open("sinif-listesi-ornek.xlsx")], _ownerId, Role)).Status);

    [Fact]
    public async Task Optik_key_lines_are_shown_but_not_saved_until_approved()
    {
        await UploadAsync();
        var state = await _keys.GetStateAsync(_examId, _ownerId, Role);
        // (1) Optikten: anahtar satırları gösterilir (A, B), kitapçık sayısı 2 önerilir — ama HİÇBİR anahtar kaydedilmez
        var keyLines = state.OptikLines.Where(l => l.IsKeyLine).ToList();
        Assert.Equal(["A", "B"], keyLines.Select(l => l.Booklet));
        Assert.All(keyLines, l => Assert.Equal(25, l.Answers.TrimEnd().Length));
        Assert.Equal(2, state.Settings.BookletCount);
        Assert.Empty(state.SavedBooklets);
        Assert.Empty(state.Keys);
        Assert.False(await _db.AnswerKeyItems.AnyAsync());

        // Onaysız değerlendirme yok: puanlama ve Adım 3 "İleri" reddedilir
        var refused = await _scoring.ScoreExamAsync(_examId, _ownerId, Role);
        Assert.False(refused.Ok);
        await _matching.GetStateAsync(_examId, _ownerId, Role);
        await _matching.AcceptSuggestionsAsync(_examId, null, _ownerId, Role);
        Assert.False((await _matching.CompleteAsync(_examId, _ownerId, Role)).Ok);
        Assert.False(await _db.ExamScores.AnyAsync());
    }

    [Fact]
    public async Task Every_booklet_must_be_approved_whatever_the_method_and_method_is_audited()
    {
        await UploadAsync();
        var lines = await _db.OptikRecords.Where(r => r.ExamId == _examId && r.IsKeyLine).OrderBy(r => r.LineNumber).ToListAsync();
        // (1) A: optik anahtar satırından, değiştirmeden onaylandı
        var a = lines.Single(l => l.Booklet == "A");
        Assert.True((await _keys.SaveBookletAsync(_examId, Settings, "A", a.Answers.Select(c => c.ToString()).ToList(), null, _ownerId, Role,
            method: AnswerKeyService.Methods.Optik(a.LineNumber, false))).Ok);

        // Sadece A onaylı: B eksik → puanlama reddedilir, mesaj kitapçığı söyler
        var refused = await _scoring.ScoreExamAsync(_examId, _ownerId, Role);
        Assert.Equal(ExamFileStatus.Invalid, refused.Status);
        Assert.Equal(AnswerKeyService.NotApprovedMessage(["B"]), Assert.Single(refused.Errors));

        // (2) B: manuel giriş (aynı cevaplar elle girildi)
        var b = lines.Single(l => l.Booklet == "B");
        Assert.True((await _keys.SaveBookletAsync(_examId, Settings, "B", b.Answers.Select(c => c.ToString()).ToList(), null, _ownerId, Role,
            method: AnswerKeyService.Methods.Manual)).Ok);
        await _matching.GetStateAsync(_examId, _ownerId, Role);
        await _matching.AcceptSuggestionsAsync(_examId, null, _ownerId, Role);
        Assert.True((await _matching.CompleteAsync(_examId, _ownerId, Role)).Ok);

        // Referans değerler aynı
        var scores = (await _scoring.GetScoresAsync(_examId, _ownerId, Role)).Rows.Where(r => r.Attended).ToList();
        Assert.Equal(62.74m, Math.Round(scores.Average(r => r.DisplayScore!.Value), 2));

        var audit = await _db.AuditLogs.AsNoTracking().Where(l => l.Action == AuditAction.AnswerKeySaved).Select(l => l.Description).ToListAsync();
        Assert.Contains(audit, d => d.Contains("Kitapçık A") && d.Contains($"yöntem: optik dosyasındaki anahtar satırı (satır {a.LineNumber})"));
        Assert.Contains(audit, d => d.Contains("Kitapçık B") && d.Contains("yöntem: elle giriş"));
    }

    [Fact]
    public async Task Exam_cannot_be_completed_while_a_booklet_key_is_not_approved()
    {
        await UploadAsync();
        foreach (var line in await _db.OptikRecords.Where(r => r.ExamId == _examId && r.IsKeyLine).ToListAsync())
            Assert.True((await _keys.SaveBookletAsync(_examId, Settings, line.Booklet, line.Answers.Select(c => c.ToString()).ToList(), null, _ownerId, Role)).Ok);
        await _matching.GetStateAsync(_examId, _ownerId, Role);
        await _matching.AcceptSuggestionsAsync(_examId, null, _ownerId, Role);
        Assert.True((await _matching.CompleteAsync(_examId, _ownerId, Role)).Ok);
        Assert.True((await _outcomes.SaveBookletMapAsync(_examId, new() { ["B"] = DemoPastTermSeeder.CorrectBookletRow() }, _ownerId, Role)).Ok);

        // Kitapçık sayısı 3'e çıkmış ama C onaylanmamış gibi (ör. eski veri) → tamamlanamaz
        var exam = await _db.Exams.SingleAsync(e => e.Id == _examId);
        exam.BookletCount = 3;
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        var result = await _outcomes.CompleteExamAsync(_examId, _ownerId, Role);
        Assert.False(result.Ok);
        Assert.Contains(AnswerKeyService.NotApprovedMessage(["C"]), result.Errors);

        exam = await _db.Exams.SingleAsync(e => e.Id == _examId);
        exam.BookletCount = 2;
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        Assert.True((await _outcomes.CompleteExamAsync(_examId, _ownerId, Role)).Ok);
    }

    [Fact]
    public void Missing_booklets_rule_and_method_texts()
    {
        Assert.Equal(["A"], AnswerKeyService.MissingBooklets(1, ""));
        Assert.Empty(AnswerKeyService.MissingBooklets(1, "A"));
        Assert.Equal(["B"], AnswerKeyService.MissingBooklets(3, "A,C"));
        Assert.Equal(["B", "C", "D"], AnswerKeyService.MissingBooklets(4, "A"));
        Assert.Equal("optik dosyasındaki anahtar satırı (satır 2), öğretim elemanınca düzeltildi", AnswerKeyService.Methods.Optik(2, true));
        Assert.Contains("yapay zekâ", AnswerKeyService.Methods.Ai);
    }
}
