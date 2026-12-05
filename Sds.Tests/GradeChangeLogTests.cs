using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 22-B: not değişikliği geçmişi, zorunlu gerekçe ve geri alma (Yönerge Bölüm 3 madde 4, Bölüm 6; kabul kriteri 7).
/// Taslakta kayıt yok; Tamamlandı'da gerekçesiz değişiklik sunucuda reddedilir; eski/yeni/nihai değerler doğru;
/// toplu işlemde sadece nihai puanı değişen öğrenciler; geri alma puanı ve istatistikleri düzeltir.
/// </summary>
public sealed class GradeChangeLogTests : IDisposable
{
    private const UserRole Instructor = UserRole.OgretimUyesi;
    private const string Reason = "İtiraz kabul edildi";
    private const int N = 25;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly ExamService _exams;
    private readonly ScoringService _scoring;
    private readonly GradeAdjustmentService _adjustments;
    private readonly GradeHistoryService _history;
    private readonly AcademicTerm _term;
    private readonly User _owner;
    private readonly User _assistant;
    private readonly User _stranger;
    private readonly User _head;
    private readonly User _foreignHead;
    private readonly User _dean;
    private readonly int _examId;       // Tamamlandı, çoktan seçmeli (Vize)
    private readonly int _draftExamId;  // Taslak (Final)
    private readonly int _openExamId;   // Tamamlandı, açık uçlu (Bütünleme)

    public GradeChangeLogTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        _term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var bm = TestDepartments.New();
        var eem = TestDepartments.New("Elektrik-Elektronik Mühendisliği", "EEM", bm.Faculty);
        _owner = NewUser("saydogan", "Dr. Şükrü Aydoğan", Instructor, bm);
        _assistant = NewUser("myalin", "Arş. Gör. Mert Yalın", Instructor, bm);
        _stranger = NewUser("ekaratas", "Dr. Elif Karataş", Instructor, bm);
        _head = NewUser("myildirim", "Prof. Dr. Murat Yıldırım", UserRole.BolumBaskani, bm);
        _foreignHead = NewUser("akurt", "Prof. Dr. Ahmet Kurt", UserRole.BolumBaskani, eem);
        _dean = NewUser("hkaplan", "Prof. Dr. Hüseyin Kaplan", UserRole.Admin, null);

        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = _term, Department = bm, EducationType = EducationType.Normal, ClassLevel = 4 };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = _owner, Role = InstructorRole.Sorumlu });
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = _assistant, Role = InstructorRole.Yardimci });
        var exam = new Exam
        {
            Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli, Status = ExamStatus.Tamamlandi,
            CurrentStep = 5, QuestionCount = N, BookletCount = 1, KeyBookletsSaved = "A"
        };
        var draft = new Exam { Course = course, ExamType = ExamType.Final, Format = ExamFormat.CoktanSecmeli, Status = ExamStatus.Taslak };
        var open = new Exam
        {
            Course = course, ExamType = ExamType.Butunleme, Format = ExamFormat.AcikUcLu, Status = ExamStatus.Tamamlandi,
            CurrentStep = 5, QuestionCount = 2, MaxScore = 100
        };
        _db.AddRange(_owner, _assistant, _stranger, _head, _foreignHead, _dean, exam, draft, open, eem);
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, bm, _head);
        TestDepartments.MakeHead(_db, eem, _foreignHead);
        (_examId, _draftExamId, _openExamId) = (exam.Id, draft.Id, open.Id);

        // Anahtar: hepsi "A", 25 × 4 = 100
        for (var q = 1; q <= N; q++)
            _db.AnswerKeyItems.Add(new AnswerKeyItem { ExamId = _examId, Booklet = "A", QuestionNo = q, CorrectAnswers = "A", Points = 4 });
        AddStudent("233011001", new string('A', N));                            // 100 (manuel puan 95)
        AddStudent("233011002", new string('A', 12) + new string('C', 13));     // 48
        AddStudent("233011003", new string('A', 20) + new string('C', 5));      // 80
        _db.ClassListEntries.Add(new ClassListEntry { ExamId = _examId, StudentNumber = "233011004", FullName = "Öğrenci 4" }); // girmedi
        _db.SaveChanges();

        _exams = new ExamService(_db, new CourseService(_db));
        _scoring = new ScoringService(_db, _exams);
        Assert.True(_scoring.ScoreExamAsync(_examId, _owner.Id, Instructor).Result.Ok);
        _db.ScoreAdjustments.Add(new ScoreAdjustment { ExamId = _examId, StudentNumber = "233011001", ManualScore = 95 });

        // Taslak sınav: hazır puanlar
        foreach (var (number, raw) in new[] { ("233011001", 60m), ("233011002", 70m) })
        {
            _db.ClassListEntries.Add(new ClassListEntry { ExamId = _draftExamId, StudentNumber = number, FullName = "Öğrenci" });
            _db.ExamScores.Add(new ExamScore { ExamId = _draftExamId, StudentNumber = number, Attended = true, RawScore = raw });
        }

        // Açık uçlu: 2 soru × 50; 233011001 → 40 + 30 = 70, 233011002 girmedi
        _db.ExamQuestions.AddRange(
            new ExamQuestion { ExamId = _openExamId, QuestionNo = 1, MaxPoints = 50 },
            new ExamQuestion { ExamId = _openExamId, QuestionNo = 2, MaxPoints = 50 });
        _db.ClassListEntries.AddRange(
            new ClassListEntry { ExamId = _openExamId, StudentNumber = "233011001", FullName = "Öğrenci 1" },
            new ClassListEntry { ExamId = _openExamId, StudentNumber = "233011002", FullName = "Öğrenci 2" });
        _db.QuestionScores.AddRange(
            new QuestionScore { ExamId = _openExamId, StudentNumber = "233011001", QuestionNo = 1, Points = 40 },
            new QuestionScore { ExamId = _openExamId, StudentNumber = "233011001", QuestionNo = 2, Points = 30 });
        _db.ExamScores.AddRange(
            new ExamScore { ExamId = _openExamId, StudentNumber = "233011001", Attended = true, RawScore = 70 },
            new ExamScore { ExamId = _openExamId, StudentNumber = "233011002", Attended = false });
        _db.SaveChanges();
        _db.ChangeTracker.Clear();

        _adjustments = new GradeAdjustmentService(_db, _exams, new ClassListReader());
        _history = new GradeHistoryService(_db, _exams);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static User NewUser(string name, string fullName, UserRole role, Department? department) => new()
    {
        Email = $"{name}@selcuk.edu.tr", FullName = fullName, EmployeeNumber = name, Role = role, PasswordHash = "x", Department = department
    };

    private void AddStudent(string number, string answers)
    {
        var record = new OptikRecord { ExamId = _examId, StudentNoRaw = number, Booklet = "A", Answers = answers };
        _db.OptikRecords.Add(record);
        _db.ClassListEntries.Add(new ClassListEntry { ExamId = _examId, StudentNumber = number, FullName = "Öğrenci " + number[^1] });
        _db.SaveChanges();
        _db.StudentMatches.Add(new StudentMatch { ExamId = _examId, OptikRecordId = record.Id, StudentNumber = number, Method = MatchMethod.Exact, Confirmed = true });
    }

    private async Task<ScoreRow> RowAsync(string number, int? examId = null) =>
        (await _scoring.GetScoresAsync(examId ?? _examId, _owner.Id, Instructor)).Rows.Single(r => r.StudentNumber == number);

    private Task<List<GradeChangeLog>> LogsAsync(int? examId = null) =>
        _db.GradeChangeLogs.AsNoTracking().Where(l => l.ExamId == (examId ?? _examId)).OrderBy(l => l.Id).ToListAsync();

    private static readonly AnswerKeySettings Settings = new(100, 1, true, false);

    // ---------- Taslak: Görev 33 (Not 28, Yönerge §3) — elle değişiklikte de gerekçe zorunlu ----------

    [Fact]
    public async Task Draft_exam_manual_change_requires_reason_and_writes_history()
    {
        // Gerekçesiz: sunucu reddeder, hiçbir şey değişmez
        var rejected = await _adjustments.AddBonusAsync(_draftExamId, 5, null, _owner.Id, Instructor);
        Assert.Equal(ExamFileStatus.Invalid, rejected.Status);
        Assert.Contains(GradeHistoryService.ReasonRequiredMessage, rejected.Errors);
        Assert.Equal(70m, (await RowAsync("233011002", _draftExamId)).DisplayScore);

        // Gerekçeyle: uygulanır ve eski/yeni değer, kullanıcı, gerekçe not geçmişine yazılır
        var result = await _adjustments.AddBonusAsync(_draftExamId, 5, null, _owner.Id, Instructor, Reason);

        Assert.True(result.Ok);
        Assert.Equal(75m, (await RowAsync("233011002", _draftExamId)).DisplayScore);
        var log = Assert.Single(await _db.GradeChangeLogs.Where(l => l.StudentNumber == "233011002").ToListAsync());
        Assert.Equal((0m, 5m, Reason, _owner.Id), (log.OldValue!.Value, log.NewValue!.Value, log.Reason, log.UserId));
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == AuditAction.GradeChanged));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abcd")]
    public async Task Draft_exam_manual_score_and_bonus_removal_without_reason_are_rejected(string? reason)
    {
        var manual = await _adjustments.SetManualScoreAsync(_draftExamId, "233011002", 90, null, _owner.Id, Instructor, reason);
        var remove = await _adjustments.RemoveBonusAsync(_draftExamId, null, _owner.Id, Instructor, reason);

        Assert.All([manual, remove], r => Assert.Equal(ExamFileStatus.Invalid, r.Status));
        Assert.Equal(70m, (await RowAsync("233011002", _draftExamId)).DisplayScore);
        Assert.Empty(await LogsAsync(_draftExamId));
    }

    [Fact]
    public async Task Automatic_scoring_in_draft_needs_no_reason_but_manual_change_does()
    {
        // İlk otomatik hesaplama (anahtar, eşleştirme, ilk not girişi): taslakta gerekçe istenmez
        var automatic = await _history.BeginAsync(_draftExamId, null);
        Assert.Null(automatic.Error);
        Assert.False(automatic.Tracking);

        // Elle değişiklik: taslakta da gerekçe zorunlu ve izlenir
        var manual = await _history.BeginAsync(_draftExamId, null, manual: true);
        Assert.Equal(GradeHistoryService.ReasonRequiredMessage, manual.Error);
        var withReason = await _history.BeginAsync(_draftExamId, Reason, manual: true);
        Assert.Null(withReason.Error);
        Assert.True(withReason.Tracking);
    }

    [Fact]
    public async Task Draft_exam_manual_change_can_be_reverted_with_reason()
    {
        Assert.True((await _adjustments.SetManualScoreAsync(_draftExamId, "233011002", 90, null, _owner.Id, Instructor, Reason)).Ok);
        var log = Assert.Single(await LogsAsync(_draftExamId));

        Assert.Equal(ExamFileStatus.Invalid, (await _history.RevertAsync(log.Id, null, _owner.Id, Instructor)).Status);
        Assert.True((await _history.RevertAsync(log.Id, "Yanlış öğrenciye girildi", _owner.Id, Instructor)).Ok);
        Assert.Equal(70m, (await RowAsync("233011002", _draftExamId)).DisplayScore);
    }

    // ---------- Tamamlandı: gerekçe zorunlu (sunucu) ----------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abcd")]   // 4 karakter: en az 5 olmalı
    public async Task Completed_exam_change_without_valid_reason_is_rejected(string? reason)
    {
        var bonus = await _adjustments.AddBonusAsync(_examId, 5, ["233011002"], _owner.Id, Instructor, reason);
        var manual = await _adjustments.SetManualScoreAsync(_examId, "233011002", 70, null, _owner.Id, Instructor, reason);
        var key = await new AnswerKeyService(_db, _exams, _scoring).SaveBookletAsync(
            _examId, Settings, "A", Enumerable.Repeat("C", N).ToArray(), null, _owner.Id, Instructor, reason);

        Assert.Equal(ExamFileStatus.Invalid, bonus.Status);
        Assert.Contains(GradeHistoryService.ReasonRequiredMessage, bonus.Errors);
        Assert.Equal(ExamFileStatus.Invalid, manual.Status);
        Assert.Equal(ExamFileStatus.Invalid, key.Status);
        // Hiçbir şey değişmedi
        var row = await RowAsync("233011002");
        Assert.Equal(0m, row.Bonus);
        Assert.Null(row.ManualScore);
        Assert.Equal(48m, row.RawScore);
        Assert.False(await _db.AnswerKeyItems.AnyAsync(k => k.ExamId == _examId && k.CorrectAnswers == "C"));
        Assert.Empty(await LogsAsync());
    }

    [Fact]
    public async Task Matching_change_without_reason_is_rejected()
    {
        var record = await _db.StudentMatches.AsNoTracking().SingleAsync(m => m.ExamId == _examId && m.StudentNumber == "233011003");
        await _db.StudentMatches.Where(m => m.Id == record.Id).ExecuteDeleteAsync();
        var decisions = new ManualDecisions([new ManualMatchPair(record.OptikRecordId, "233011004")], [], []);
        var matching = new MatchingService(_db, _exams, _scoring);

        Assert.Equal(ExamFileStatus.Invalid, await matching.SaveDecisionsAsync(_examId, decisions, _owner.Id, Instructor));
        Assert.False(await _db.StudentMatches.AnyAsync(m => m.ExamId == _examId && m.StudentNumber == "233011004"));
    }

    // ---------- Tekil değişiklik: eski / yeni / nihai ----------

    [Fact]
    public async Task Bonus_change_records_old_new_final_user_and_reason()
    {
        var result = await _adjustments.AddBonusAsync(_examId, 5, ["233011002"], _owner.Id, Instructor, "  " + Reason + "  ");

        Assert.True(result.Ok);
        var log = Assert.Single(await LogsAsync());
        Assert.Equal("233011002", log.StudentNumber);
        Assert.Equal(GradeField.Bonus, log.Field);
        Assert.Equal(0m, log.OldValue);
        Assert.Equal(5m, log.NewValue);
        Assert.Equal(48m, log.OldFinalScore);
        Assert.Equal(53m, log.NewFinalScore);
        Assert.Equal(_owner.Id, log.UserId);
        Assert.Equal(_owner.FullName, log.UserName);
        Assert.Equal(Reason, log.Reason);   // kırpılmış
        Assert.Equal(GradeChangeKind.Bonus, log.Kind);
        Assert.False(log.IsBulk);
        Assert.Null(log.RevertedLogId);
        // Nihai puan ekrandaki puanla aynı
        Assert.Equal((await RowAsync("233011002")).DisplayScore, log.NewFinalScore);

        // İşlem kaydına özet
        var audit = Assert.Single(await _db.AuditLogs.Where(a => a.Action == AuditAction.GradeChanged).ToListAsync());
        Assert.Contains("Ara Sınav: 1 öğrencinin notu değişti", audit.Description);
        Assert.Contains(Reason, audit.Description);
    }

    [Fact]
    public async Task Bonus_for_all_writes_one_row_per_attended_student_with_same_group()
    {
        await _adjustments.AddBonusAsync(_examId, 2, null, _owner.Id, Instructor, Reason);

        var logs = await LogsAsync();
        Assert.Equal(["233011001", "233011002", "233011003"], logs.Select(l => l.StudentNumber));   // girmeyen yok
        Assert.Single(logs.Select(l => l.OperationGroupId).Distinct());
        // 233011001'de manuel puan geçerli: bonus değişti ama nihai puan aynı (95)
        var first = logs.Single(l => l.StudentNumber == "233011001");
        Assert.Equal(95m, first.OldFinalScore);
        Assert.Equal(95m, first.NewFinalScore);
    }

    [Fact]
    public async Task Manual_score_change_records_null_as_old_value()
    {
        await _adjustments.SetManualScoreAsync(_examId, "233011002", 70, "itiraz", _owner.Id, Instructor, Reason);

        var log = Assert.Single(await LogsAsync());
        Assert.Equal(GradeField.ManualScore, log.Field);
        Assert.Null(log.OldValue);
        Assert.Equal(70m, log.NewValue);
        Assert.Equal(48m, log.OldFinalScore);
        Assert.Equal(70m, log.NewFinalScore);
        Assert.Equal(GradeChangeKind.ManualScore, log.Kind);
    }

    [Fact]
    public async Task No_actual_change_writes_no_history()
    {
        // Bonusu olmayan öğrencilerde bonus kaldırma: değişiklik yok → kayıt yok
        var result = await _adjustments.RemoveBonusAsync(_examId, null, _owner.Id, Instructor, Reason);

        Assert.True(result.Ok);
        Assert.Empty(await LogsAsync());
        Assert.False(await _db.AuditLogs.AnyAsync(a => a.Action == AuditAction.GradeChanged));
    }

    // ---------- Toplu yeniden puanlama ----------

    [Fact]
    public async Task Answer_key_change_logs_only_students_whose_final_score_changed()
    {
        // Soru 13 artık "C": 002 → 52 (+4), 003 → 76 (-4), 001'in ham puanı 96 olur ama manuel puan (95) geçerli
        var answers = Enumerable.Repeat("A", N).ToArray();
        answers[12] = "C";
        var result = await new AnswerKeyService(_db, _exams, _scoring).SaveBookletAsync(
            _examId, Settings, "A", answers, null, _owner.Id, Instructor, "Soru 13 anahtarı hatalıydı");

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        Assert.Equal(2, result.ChangedStudents);
        var logs = await LogsAsync();
        Assert.Equal(["233011002", "233011003"], logs.Select(l => l.StudentNumber));
        Assert.All(logs, l =>
        {
            Assert.Equal(GradeField.RawScore, l.Field);
            Assert.True(l.IsBulk);
            Assert.Equal(GradeChangeKind.AnswerKey, l.Kind);
            Assert.Equal("Soru 13 anahtarı hatalıydı", l.Reason);
        });
        Assert.Single(logs.Select(l => l.OperationGroupId).Distinct());
        var s2 = logs.Single(l => l.StudentNumber == "233011002");
        Assert.Equal((48m, 52m, 48m, 52m), (s2.OldValue!.Value, s2.NewValue!.Value, s2.OldFinalScore!.Value, s2.NewFinalScore!.Value));
        var s3 = logs.Single(l => l.StudentNumber == "233011003");
        Assert.Equal((80m, 76m), (s3.OldFinalScore!.Value, s3.NewFinalScore!.Value));
        Assert.Contains(await _db.AuditLogs.Select(a => a.Description).ToListAsync(), d => d.Contains("2 öğrencinin notu değişti (cevap anahtarı)"));
    }

    [Fact]
    public async Task Same_answer_key_saved_again_writes_no_rows_but_logs_exam_edit()
    {
        var result = await new AnswerKeyService(_db, _exams, _scoring).SaveBookletAsync(
            _examId, Settings, "A", Enumerable.Repeat("A", N).ToArray(), null, _owner.Id, Instructor, "Kontrol amaçlı kayıt");

        Assert.True(result.Ok);
        Assert.Equal(0, result.ChangedStudents);
        Assert.Empty(await LogsAsync());
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == AuditAction.ExamEdited && a.Description.Contains("hiçbir öğrencinin notu değişmedi")));
    }

    [Fact]
    public async Task Matching_change_logs_newly_attending_student()
    {
        // 233011003'ün optik satırı aslında 233011004'e ait: eşleşme değişir
        var record = await _db.StudentMatches.AsNoTracking().SingleAsync(m => m.ExamId == _examId && m.StudentNumber == "233011003");
        await _db.StudentMatches.Where(m => m.Id == record.Id).ExecuteDeleteAsync();
        var matching = new MatchingService(_db, _exams, _scoring);

        var status = await matching.SaveDecisionsAsync(_examId,
            new ManualDecisions([new ManualMatchPair(record.OptikRecordId, "233011004")], [], []), _owner.Id, Instructor, "Numara yanlış kodlanmış");

        Assert.Equal(ExamFileStatus.Ok, status);
        var logs = await LogsAsync();
        Assert.Equal(["233011003", "233011004"], logs.Select(l => l.StudentNumber));
        var gone = logs[0];
        Assert.Equal((80m, (decimal?)null), (gone.OldFinalScore!.Value, gone.NewFinalScore));
        var came = logs[1];
        Assert.Equal(((decimal?)null, 80m), (came.OldFinalScore, came.NewFinalScore!.Value));
        Assert.All(logs, l => Assert.Equal(GradeChangeKind.Matching, l.Kind));
    }

    [Fact]
    public async Task Project_file_is_bulk_and_needs_reason()
    {
        static ExamUploadFile File()
        {
            using var wb = new ClosedXML.Excel.XLWorkbook();
            var ws = wb.AddWorksheet("Notlar");
            ws.Cell(1, 1).Value = "OGRENCINO";
            ws.Cell(1, 2).Value = "ADSOYAD";
            ws.Cell(1, 3).Value = "SINAVNOTU";
            ws.Cell(2, 1).SetValue("233011002");
            ws.Cell(2, 2).SetValue("Ad Soyad");
            ws.Cell(2, 3).Value = 100;
            var ms = new MemoryStream();
            wb.SaveAs(ms);
            ms.Position = 0;
            return new ExamUploadFile("proje.xlsx", ms);
        }

        Assert.Equal(ExamFileStatus.Invalid, (await _adjustments.ImportProjectScoresAsync(_examId, File(), 80, 20, _owner.Id, Instructor)).Status);
        var result = await _adjustments.ImportProjectScoresAsync(_examId, File(), 80, 20, _owner.Id, Instructor, "Proje notları eklendi");

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var logs = await LogsAsync();
        // 001: manuel 95 × 0,8 + 0 = 76; 002: 48 × 0,8 + 100 × 0,2 = 58,4; 003: 80 × 0,8 = 64 — hepsinin nihai puanı değişti
        Assert.Equal(["233011001", "233011002", "233011003"], logs.Select(l => l.StudentNumber));
        Assert.All(logs, l => Assert.True(l.IsBulk));
        var s2 = logs.Single(l => l.StudentNumber == "233011002");
        Assert.Equal((GradeField.ProjectScore, (decimal?)null, 100m, 48m, 58.4m),
            (s2.Field, s2.OldValue, s2.NewValue!.Value, s2.OldFinalScore!.Value, s2.NewFinalScore!.Value));
        Assert.Equal(58.4m, (await RowAsync("233011002")).DisplayScore);
    }

    // ---------- Açık uçlu: soru puanı ----------

    [Fact]
    public async Task Open_ended_question_change_is_logged_per_question_and_can_be_reverted()
    {
        var service = new OpenEndedExamService(_db, _exams, new ClassListReader());
        var rows = new List<GradeInput>
        {
            new("233011001", false, [45m, 30m]),
            new("233011002", true, [null, null])
        };

        Assert.False((await service.SaveGradesAsync(_openExamId, rows, _owner.Id, Instructor)).Ok);   // gerekçesiz
        Assert.True((await service.SaveGradesAsync(_openExamId, rows, _owner.Id, Instructor, Reason)).Ok);

        var log = Assert.Single(await LogsAsync(_openExamId));
        Assert.Equal((GradeField.QuestionScore, 1), (log.Field, log.QuestionNo!.Value));
        Assert.Equal((40m, 45m, 70m, 75m), (log.OldValue!.Value, log.NewValue!.Value, log.OldFinalScore!.Value, log.NewFinalScore!.Value));

        var revert = await _history.RevertAsync(log.Id, "Yanlış hücreye yazılmış", _owner.Id, Instructor);

        Assert.True(revert.Ok, string.Join("; ", revert.Errors));
        var row = await RowAsync("233011001", _openExamId);
        Assert.Equal(70m, row.RawScore);
        Assert.Equal(70m, row.DisplayScore);
        Assert.Equal(40m, (await _db.QuestionScores.SingleAsync(q => q.ExamId == _openExamId && q.StudentNumber == "233011001" && q.QuestionNo == 1)).Points);
    }

    // ---------- Geri alma ----------

    [Fact]
    public async Task Revert_restores_value_display_score_and_statistics_and_is_logged()
    {
        var before = new StatisticsService().Calculate((await _scoring.GetScoresAsync(_examId, _owner.Id, Instructor)).Rows);
        await _adjustments.AddBonusAsync(_examId, 10, ["233011002"], _owner.Id, Instructor, Reason);
        var original = Assert.Single(await LogsAsync());
        var changed = new StatisticsService().Calculate((await _scoring.GetScoresAsync(_examId, _owner.Id, Instructor)).Rows);
        Assert.NotEqual(before.Mean, changed.Mean);

        var result = await _history.RevertAsync(original.Id, "Bonus yanlış öğrenciye verildi", _owner.Id, Instructor);

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var row = await RowAsync("233011002");
        Assert.Equal(0m, row.Bonus);
        Assert.Equal(48m, row.DisplayScore);
        var after = new StatisticsService().Calculate((await _scoring.GetScoresAsync(_examId, _owner.Id, Instructor)).Rows);
        Assert.Equal(before, after);

        // Geri alma da yeni bir satırdır
        var logs = await LogsAsync();
        Assert.Equal(2, logs.Count);
        var undo = logs[1];
        Assert.Equal(original.Id, undo.RevertedLogId);
        Assert.Equal((10m, 0m, 58m, 48m), (undo.OldValue!.Value, undo.NewValue!.Value, undo.OldFinalScore!.Value, undo.NewFinalScore!.Value));
        Assert.Equal("Bonus yanlış öğrenciye verildi", undo.Reason);
        Assert.Equal(GradeChangeKind.Revert, undo.Kind);
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == AuditAction.GradeChangeReverted));

        // Aynı kayıt ikinci kez ve geri alma kaydının kendisi geri alınamaz
        Assert.Equal(ExamFileStatus.Invalid, (await _history.RevertAsync(original.Id, Reason, _owner.Id, Instructor)).Status);
        Assert.Equal(ExamFileStatus.Invalid, (await _history.RevertAsync(undo.Id, Reason, _owner.Id, Instructor)).Status);
        var history = await _history.GetHistoryAsync(_examId, null, _owner.Id, Instructor);
        Assert.All(history.Rows, r => Assert.False(r.CanRevert));
    }

    [Fact]
    public async Task Revert_requires_reason()
    {
        await _adjustments.AddBonusAsync(_examId, 5, ["233011002"], _owner.Id, Instructor, Reason);
        var log = Assert.Single(await LogsAsync());

        var result = await _history.RevertAsync(log.Id, "kısa", _owner.Id, Instructor);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Equal(5m, (await RowAsync("233011002")).Bonus);
    }

    [Fact]
    public async Task Value_changed_again_cannot_be_reverted()
    {
        await _adjustments.AddBonusAsync(_examId, 5, ["233011002"], _owner.Id, Instructor, Reason);
        await _adjustments.AddBonusAsync(_examId, 2, ["233011002"], _owner.Id, Instructor, "İkinci düzeltme");
        var logs = await LogsAsync();

        var history = await _history.GetHistoryAsync(_examId, "233011002", _owner.Id, Instructor);
        var first = history.Rows.Single(r => r.Id == logs[0].Id);
        Assert.False(first.CanRevert);
        Assert.Equal(GradeHistoryService.ChangedAgainMessage, first.RevertBlockedReason);
        Assert.True(history.Rows.Single(r => r.Id == logs[1].Id).CanRevert);

        var result = await _history.RevertAsync(logs[0].Id, Reason, _owner.Id, Instructor);
        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Contains(GradeHistoryService.ChangedAgainMessage, result.Errors);
        Assert.Equal(7m, (await RowAsync("233011002")).Bonus);
    }

    [Fact]
    public async Task Bulk_rescoring_rows_cannot_be_reverted()
    {
        var answers = Enumerable.Repeat("A", N).ToArray();
        answers[12] = "C";
        await new AnswerKeyService(_db, _exams, _scoring).SaveBookletAsync(_examId, Settings, "A", answers, null, _owner.Id, Instructor, Reason);
        var log = (await LogsAsync()).First();

        var result = await _history.RevertAsync(log.Id, Reason, _owner.Id, Instructor);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Contains("Toplu", result.Errors.Single());
    }

    [Fact]
    public async Task Revert_in_closed_term_is_rejected()
    {
        await _adjustments.AddBonusAsync(_examId, 5, ["233011002"], _owner.Id, Instructor, Reason);
        var log = Assert.Single(await LogsAsync());
        await _db.AcademicTerms.Where(t => t.Id == _term.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.IsActive, false));

        var closed = await _history.RevertAsync(log.Id, Reason, _owner.Id, Instructor);
        Assert.Equal(ExamFileStatus.Forbidden, closed.Status);
        Assert.Contains(TermClosedText.Message, closed.Errors);
        Assert.Equal(5m, (await RowAsync("233011002")).Bonus);
        var history = await _history.GetHistoryAsync(_examId, null, _owner.Id, Instructor);
        Assert.True(history.Ok);
        Assert.False(history.CanEdit);
        Assert.False(Assert.Single(history.Rows).CanRevert);
    }

    // ---------- Yetki ----------

    [Fact]
    public async Task Unauthorized_users_cannot_see_or_revert_history()
    {
        await _adjustments.AddBonusAsync(_examId, 5, ["233011002"], _owner.Id, Instructor, Reason);
        var log = Assert.Single(await LogsAsync());

        // Başka öğretim üyesi ve başka bölümün başkanı göremez
        Assert.Equal(ExamFileStatus.Forbidden, (await _history.GetHistoryAsync(_examId, null, _stranger.Id, Instructor)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _history.GetHistoryAsync(_examId, null, _foreignHead.Id, UserRole.BolumBaskani)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _history.RevertAsync(log.Id, Reason, _stranger.Id, Instructor)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _history.RevertAsync(log.Id, Reason, _foreignHead.Id, UserRole.BolumBaskani)).Status);

        // Kendi bölümünün başkanı görür; Dekanlık sadece görüntüler (geri alamaz)
        Assert.True((await _history.GetHistoryAsync(_examId, null, _head.Id, UserRole.BolumBaskani)).Ok);
        var dean = await _history.GetHistoryAsync(_examId, null, _dean.Id, UserRole.Admin);
        Assert.True(dean.Ok);
        Assert.False(dean.CanEdit);
        Assert.Equal(ExamFileStatus.Forbidden, (await _history.RevertAsync(log.Id, Reason, _dean.Id, UserRole.Admin)).Status);

        Assert.Equal(5m, (await RowAsync("233011002")).Bonus);
        Assert.Single(await LogsAsync());
    }

    [Fact]
    public async Task Assistant_can_change_grades_and_is_recorded_by_name()
    {
        var result = await _adjustments.SetManualScoreAsync(_examId, "233011003", 85, null, _assistant.Id, Instructor, Reason);

        Assert.True(result.Ok);
        var log = Assert.Single(await LogsAsync());
        Assert.Equal(_assistant.Id, log.UserId);
        Assert.Equal("Arş. Gör. Mert Yalın", log.UserName);
        var history = await _history.GetHistoryAsync(_examId, null, _assistant.Id, Instructor);
        Assert.True(history.Ok);
        Assert.Equal("Arş. Gör. Mert Yalın", Assert.Single(history.Rows).UserName);
    }

    [Fact]
    public async Task Stranger_cannot_change_grades_even_with_reason()
    {
        var result = await _adjustments.AddBonusAsync(_examId, 5, null, _stranger.Id, Instructor, Reason);

        Assert.Equal(ExamFileStatus.Forbidden, result.Status);
        Assert.Empty(await LogsAsync());
    }

    [Fact]
    public async Task Deleting_exam_removes_its_grade_history()
    {
        await _adjustments.AddBonusAsync(_examId, 5, ["233011002"], _owner.Id, Instructor, Reason);
        var owner = await _db.Users.FirstAsync(u => u.Id == _owner.Id);
        owner.PasswordHash = new Microsoft.AspNetCore.Identity.PasswordHasher<User>().HashPassword(owner, "Sifre1234x");
        await _db.SaveChangesAsync();

        Assert.Equal(DeleteExamStatus.Deleted, await _exams.DeleteExamAsync(_examId, "Sifre1234x", _owner.Id, Instructor));
        Assert.Empty(await _db.GradeChangeLogs.Where(l => l.ExamId == _examId).ToListAsync());
    }
}
