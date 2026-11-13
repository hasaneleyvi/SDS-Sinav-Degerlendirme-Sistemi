using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 17: tamamlanmış sınavı düzenleme (yeniden puanlama, ayarlamaların korunması, kilitler)
/// ve şifreyle sınav silme (bağlı kayıtlar silinir, dersin öğrenme çıktıları kalır).
/// </summary>
public sealed class ExamEditDeleteTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private const string OwnerPassword = "Sahip123*";
    private const string StrangerPassword = "Yabanci123*";
    private const int N = 25;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly ExamService _exams;
    private readonly ScoringService _scoring;
    private readonly AnswerKeyService _keys;
    private readonly MatchingService _matching;
    private readonly int _examId;
    private readonly int _courseId;
    private readonly int _ownerId;
    private readonly int _strangerId;
    private readonly int _headId;

    public ExamEditDeleteTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var hasher = new PasswordHasher<User>();
        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role };
        var stranger = new User { Email = "b@test", FullName = "Yabancı", EmployeeNumber = "2", Role = Role };
        var head = new User { Email = "c@test", FullName = "Bölüm Başkanı", EmployeeNumber = "3", Role = UserRole.BolumBaskani };
        owner.PasswordHash = hasher.HashPassword(owner, OwnerPassword);
        stranger.PasswordHash = hasher.HashPassword(stranger, StrangerPassword);
        head.PasswordHash = hasher.HashPassword(head, OwnerPassword);
        var dept = TestDepartments.New();
        var course = new Course { Code = "1", Name = "Ders", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 1, Department = dept };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var exam = new Exam
        {
            Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli,
            Status = ExamStatus.Tamamlandi, CurrentStep = 5, QuestionCount = N, BookletCount = 2, KeyBookletsSaved = "A,B"
        };
        head.Department = dept;
        _db.AddRange(owner, stranger, head, exam);
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, dept, head);
        (_examId, _courseId, _ownerId, _strangerId, _headId) = (exam.Id, course.Id, owner.Id, stranger.Id, head.Id);

        // A anahtarı hep "A", B anahtarı hep "B"; 25 × 4 = 100
        for (var q = 1; q <= N; q++)
        {
            _db.AnswerKeyItems.Add(new AnswerKeyItem { ExamId = _examId, Booklet = "A", QuestionNo = q, CorrectAnswers = "A", Points = 4 });
            _db.AnswerKeyItems.Add(new AnswerKeyItem { ExamId = _examId, Booklet = "B", QuestionNo = q, CorrectAnswers = "B", Points = 4 });
        }
        AddStudent("233011001", "A", new string('A', N));                       // 100
        AddStudent("233011002", "B", new string('B', 12) + new string('C', 13)); // 48
        _db.ClassListEntries.Add(new ClassListEntry { ExamId = _examId, StudentNumber = "233011003", FullName = "Öğrenci 3" });

        // Ders seviyesinde öğrenme çıktısı + bu sınavın çıktı-soru ilişkisi ve kitapçık eşleştirmesi
        var outcome = new LearningOutcome { CourseId = _courseId, OrderNo = 1, Text = "ÖÇ1" };
        _db.LearningOutcomes.Add(outcome);
        _db.SaveChanges();
        _db.OutcomeQuestions.Add(new OutcomeQuestion { ExamId = _examId, LearningOutcomeId = outcome.Id, QuestionNo = 1 });
        _db.BookletQuestionMaps.Add(new BookletQuestionMap { ExamId = _examId, Booklet = "B", QuestionNo = 1, AQuestionNo = 1 });
        _db.SaveChanges();

        _exams = new ExamService(_db, new CourseService(_db));
        _scoring = new ScoringService(_db, _exams);
        _keys = new AnswerKeyService(_db, _exams, _scoring);
        _matching = new MatchingService(_db, _exams, _scoring);

        Assert.True(_scoring.ScoreExamAsync(_examId, _ownerId, Role).Result.Ok);
        // Bonus, manuel puan ve proje notu (oranlı) — düzenlemede korunmalı
        _db.ScoreAdjustments.Add(new ScoreAdjustment { ExamId = _examId, StudentNumber = "233011002", Bonus = 5, ProjectScore = 90 });
        _db.ScoreAdjustments.Add(new ScoreAdjustment { ExamId = _examId, StudentNumber = "233011001", ManualScore = 95, ManualNote = "itiraz" });
        var tracked = _db.Exams.First(e => e.Id == _examId);
        tracked.ExamWeightPercent = 80;
        tracked.ProjectWeightPercent = 20;
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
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

    private async Task<ScoreRow> RowAsync(string number) =>
        (await _scoring.GetScoresAsync(_examId, _ownerId, Role)).Rows.Single(r => r.StudentNumber == number);

    private static readonly AnswerKeySettings Settings = new(100, 2, true, false);

    // ---------- Silme ----------

    [Fact]
    public async Task Delete_with_correct_password_removes_exam_and_related_records_but_keeps_outcomes()
    {
        var status = await _exams.DeleteExamAsync(_examId, OwnerPassword, _ownerId, Role);

        Assert.Equal(DeleteExamStatus.Deleted, status);
        Assert.False(await _db.Exams.AnyAsync(e => e.Id == _examId));
        Assert.False(await _db.OptikRecords.AnyAsync(x => x.ExamId == _examId));
        Assert.False(await _db.ClassListEntries.AnyAsync(x => x.ExamId == _examId));
        Assert.False(await _db.AnswerKeyItems.AnyAsync(x => x.ExamId == _examId));
        Assert.False(await _db.StudentMatches.AnyAsync(x => x.ExamId == _examId));
        Assert.False(await _db.ExamScores.AnyAsync(x => x.ExamId == _examId));
        Assert.False(await _db.ScoreAdjustments.AnyAsync(x => x.ExamId == _examId));
        Assert.False(await _db.OutcomeQuestions.AnyAsync(x => x.ExamId == _examId));
        Assert.False(await _db.BookletQuestionMaps.AnyAsync(x => x.ExamId == _examId));
        // Dersin öğrenme çıktısı ders seviyesindedir: silinmez
        Assert.Equal(1, await _db.LearningOutcomes.CountAsync(o => o.CourseId == _courseId));
    }

    [Fact]
    public async Task Delete_with_wrong_password_deletes_nothing()
    {
        var before = (await _db.ExamScores.CountAsync(), await _db.OutcomeQuestions.CountAsync(), await _db.ScoreAdjustments.CountAsync());

        Assert.Equal(DeleteExamStatus.WrongPassword, await _exams.DeleteExamAsync(_examId, "yanlis", _ownerId, Role));
        Assert.Equal(DeleteExamStatus.WrongPassword, await _exams.DeleteExamAsync(_examId, "", _ownerId, Role));

        Assert.True(await _db.Exams.AnyAsync(e => e.Id == _examId));
        Assert.Equal(before, (await _db.ExamScores.CountAsync(), await _db.OutcomeQuestions.CountAsync(), await _db.ScoreAdjustments.CountAsync()));
    }

    [Fact]
    public async Task Unauthorized_user_cannot_delete_even_with_own_correct_password()
    {
        var status = await _exams.DeleteExamAsync(_examId, StrangerPassword, _strangerId, Role);

        Assert.Equal(DeleteExamStatus.Forbidden, status);
        Assert.True(await _db.Exams.AnyAsync(e => e.Id == _examId));
        Assert.True(await _db.ExamScores.AnyAsync(s => s.ExamId == _examId));
    }

    [Fact]
    public async Task Department_head_cannot_delete_others_exam_owner_can_and_type_is_free_again()
    {
        // Görev 23-D: bölüm başkanı dersin eğitmeni değilse sadece görüntüler (şifreye bakılmadan reddedilir)
        Assert.Equal(DeleteExamStatus.Forbidden, await _exams.DeleteExamAsync(_examId, OwnerPassword, _headId, UserRole.BolumBaskani));
        Assert.Equal(DeleteExamStatus.Deleted, await _exams.DeleteExamAsync(_examId, OwnerPassword, _ownerId, Role));

        // Kart boşaldı: aynı türde (Vize) yeni sınav girilebilir
        var created = await _exams.CreateExamAsync(_courseId, ExamType.Vize, ExamFormat.CoktanSecmeli, _ownerId, Role);
        Assert.Equal(CreateExamStatus.Created, created.Status);
        Assert.Equal(ExamStatus.Taslak, created.Exam!.Status);
    }

    // ---------- Gerçek akış: giriş → cookie claim'leri → şifre değiştirme → dialogdan gelen şifre ----------

    // Login sayfasının yaptığı gibi: AuthService ile giriş, cookie principal'ı oluştur
    private static async Task<System.Security.Claims.ClaimsPrincipal> SignInAsync(AuthService auth, string email, string password)
    {
        var login = await auth.LoginAsync(email, password);
        Assert.True(login.Succeeded, $"Giriş başarısız: {email}");
        return UserClaims.CreatePrincipal(login.User!, new AppBootId());
    }

    [Fact]
    public async Task Real_flow_after_password_change_new_password_deletes_draft_exam()
    {
        await _db.Exams.Where(e => e.Id == _examId).ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, ExamStatus.Taslak));
        var auth = new AuthService(_db);
        const string newPassword = "Sds123456*";

        // İlk giriş + şifre değiştirme (ChangePassword sayfası gibi), sonra cookie yeniden yazılır
        var principal = await SignInAsync(auth, "a@test", OwnerPassword);
        var changed = await auth.ChangePasswordAsync(principal.GetUserId(), OwnerPassword, newPassword);
        Assert.True(changed.Succeeded, string.Join("; ", changed.Errors));
        principal = UserClaims.CreatePrincipal(changed.User!, new AppBootId());
        _db.ChangeTracker.Clear();

        // Dialog: kullanıcı id/rol cookie'den, şifre metin alanından
        Assert.Equal(DeleteExamStatus.WrongPassword,
            await _exams.DeleteExamAsync(_examId, OwnerPassword, principal.GetUserId(), principal.GetRole()));
        Assert.Equal(DeleteExamStatus.Deleted,
            await _exams.DeleteExamAsync(_examId, newPassword, principal.GetUserId(), principal.GetRole()));
        Assert.False(await _db.Exams.AnyAsync(e => e.Id == _examId));
    }

    [Fact]
    public async Task Delete_checks_logged_in_users_password_not_course_instructors()
    {
        // Bölüm başkanı derste yardımcı (sorumlu değil): kendi şifresi geçerli, sorumlu eğitmenin şifresi değil.
        // (Görev 23-D: dersin eğitmeni olmayan başkan zaten silemez; bu yüzden derse yardımcı olarak eklenir.)
        _db.CourseInstructors.Add(new CourseInstructor { CourseId = _courseId, UserId = _headId, Role = InstructorRole.Yardimci });
        await _db.SaveChangesAsync();
        var auth = new AuthService(_db);
        var head = await SignInAsync(auth, "c@test", OwnerPassword);
        await _db.Users.Where(u => u.Id == _headId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, new PasswordHasher<User>().HashPassword(new User(), "Baskan123*")));

        Assert.Equal(DeleteExamStatus.WrongPassword, await _exams.DeleteExamAsync(_examId, OwnerPassword, head.GetUserId(), head.GetRole()));
        Assert.Equal(DeleteExamStatus.Deleted, await _exams.DeleteExamAsync(_examId, "Baskan123*", head.GetUserId(), head.GetRole()));
    }

    [Fact]
    public async Task Login_and_delete_use_the_same_password_check()
    {
        var auth = new AuthService(_db);
        foreach (var candidate in new[] { OwnerPassword, "yanlis", "", " " + OwnerPassword })
        {
            var loginOk = (await auth.LoginAsync("a@test", candidate)).Succeeded;
            var user = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == _ownerId);
            Assert.Equal(loginOk, AuthService.IsPasswordCorrect(user, candidate));
        }
    }

    // ---------- Düzenleme ----------

    [Fact]
    public async Task Changing_answer_key_of_completed_exam_rescores_and_keeps_adjustments()
    {
        Assert.Equal(48m, (await RowAsync("233011002")).RawScore);

        // B kitapçığında soru 13 artık "C": 233011002 bir soru daha doğru yapar (13 × 4 = 52)
        var answers = Enumerable.Repeat("B", N).ToArray();
        answers[12] = "C";
        var result = await _keys.SaveBookletAsync(_examId, Settings, "B", answers, null, _ownerId, Role, "Anahtar düzeltmesi");

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        Assert.True(result.Rescored);
        var s2 = await RowAsync("233011002");
        Assert.Equal(52m, s2.RawScore);
        Assert.Equal(13, s2.CorrectCount);
        // Bonus ve proje notu korunur: (52 + 5) × 0,8 + 90 × 0,2 = 63,6
        Assert.Equal(5m, s2.Bonus);
        Assert.Equal(90m, s2.ProjectScore);
        Assert.Equal(63.6m, s2.AdjustedScore);
        // Manuel puan korunur
        var s1 = await RowAsync("233011001");
        Assert.Equal(95m, s1.ManualScore);
        Assert.Equal("itiraz", s1.ManualNote);
        // Sınav Tamamlandı durumunda kalır
        Assert.Equal(ExamStatus.Tamamlandi, (await _db.Exams.AsNoTracking().FirstAsync(e => e.Id == _examId)).Status);
    }

    [Fact]
    public async Task Unauthorized_user_cannot_edit_answer_key()
    {
        var answers = Enumerable.Repeat("C", N).ToArray();

        var result = await _keys.SaveBookletAsync(_examId, Settings, "A", answers, null, _strangerId, Role);

        Assert.Equal(ExamFileStatus.Forbidden, result.Status);
        Assert.False(await _db.AnswerKeyItems.AnyAsync(k => k.ExamId == _examId && k.Booklet == "A" && k.CorrectAnswers == "C"));
        Assert.Equal(100m, (await RowAsync("233011001")).RawScore);
    }

    [Fact]
    public async Task Completed_exam_locks_question_and_booklet_count()
    {
        // Ayar değişikliği, Sıfırla ve kitapçık sayısı değişikliği reddedilir
        Assert.False((await _keys.SaveSettingsAsync(_examId, new AnswerKeySettings(100, 3, true, false), _ownerId, Role)).Ok);
        Assert.False((await _keys.ResetAsync(_examId, _ownerId, Role)).Ok);
        var answers = Enumerable.Repeat("A", N).ToArray();
        Assert.False((await _keys.SaveBookletAsync(_examId, new AnswerKeySettings(100, 3, true, false), "A", answers, null, _ownerId, Role)).Ok);

        Assert.Equal(2 * N, await _db.AnswerKeyItems.CountAsync(k => k.ExamId == _examId));
        Assert.True(await _db.ExamScores.AnyAsync(s => s.ExamId == _examId));
    }

    [Fact]
    public async Task Matching_change_in_completed_exam_rescores_instead_of_clearing()
    {
        // 233011002'nin optik satırının eşleşmesini kaldır, sonra elle yeniden eşleştir
        var record = await _db.StudentMatches.AsNoTracking().SingleAsync(m => m.ExamId == _examId && m.StudentNumber == "233011002");
        await _db.StudentMatches.Where(m => m.Id == record.Id).ExecuteDeleteAsync();

        var status = await _matching.SaveDecisionsAsync(_examId,
            new ManualDecisions([new ManualMatchPair(record.OptikRecordId, "233011002")], [], []), _ownerId, Role, "Optik numarası hatalı okunmuş");

        Assert.Equal(ExamFileStatus.Ok, status);
        // Puanlar silinmedi, yeniden hesaplandı; bonus korundu
        var s2 = await RowAsync("233011002");
        Assert.True(s2.Attended);
        Assert.Equal(48m, s2.RawScore);
        Assert.Equal(5m, s2.Bonus);
    }
}
