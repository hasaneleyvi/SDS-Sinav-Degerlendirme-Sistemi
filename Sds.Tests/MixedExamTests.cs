using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 23-B: karma sınav (çoktan seçmeli + açık uçlu aynı sınavda; Yönerge Bölüm 1, Bölüm 3 madde 1).
/// Kurallar MixedExam'da (bizim yorumumuz). Entegrasyon testleri örnek dosyalarla:
/// optik-ornek.txt (25 soru, A/B, B = A + 3), sinif-listesi-ornek.xlsx, karma-acik-uclu-ornek.xlsx (S26 15p, S27 15p, S28 10p).
/// ÇS bölümü 60 puan, dinamik dağıtım → her soru 2,4. Beklenen doğru sayıları optik dosyadan ayrıca (awk) sayıldı:
/// Ahmet 18, Ayşe 13, Mehmet 14, Fatma 22.
/// </summary>
public sealed class MixedExamTests : IDisposable
{
    private const UserRole Instructor = UserRole.OgretimUyesi;
    private const string Reason = "İtiraz kabul edildi";
    private const string Ahmet = "233011001", Ayse = "233011002", Mehmet = "233011003", Fatma = "233011004";
    private const string Elif = "233011008", Irem = "233011029", Pinar = "233011033";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly ExamService _exams;
    private readonly ExamFileService _files;
    private readonly AnswerKeyService _keys;
    private readonly ScoringService _scoring;
    private readonly MatchingService _matching;
    private readonly OpenEndedExamService _openEnded;
    private readonly LearningOutcomeService _outcomes;
    private readonly GradeHistoryService _history;
    private readonly ExamReportService _reports;
    private readonly User _owner, _assistant, _stranger, _head;
    private readonly int _courseId;

    public MixedExamTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var bm = TestDepartments.New();
        _owner = NewUser("saydogan", "Dr. Şükrü Aydoğan", Instructor, bm);
        _assistant = NewUser("myalin", "Arş. Gör. Mert Yalın", Instructor, bm);
        _stranger = NewUser("ekaratas", "Dr. Elif Karataş", Instructor, bm);
        _head = NewUser("myildirim", "Prof. Dr. Murat Yıldırım", UserRole.BolumBaskani, bm);
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, Department = bm, EducationType = EducationType.Normal, ClassLevel = 4 };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = _owner, Role = InstructorRole.Sorumlu });
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = _assistant, Role = InstructorRole.Yardimci });
        _db.AddRange(_owner, _assistant, _stranger, _head, course);
        _db.CoursePlanItems.AddRange(
            new CoursePlanItem { Course = course, Component = ExamType.Vize, WeightPercent = 40 },
            new CoursePlanItem { Course = course, Component = ExamType.Final, WeightPercent = 60 });
        _db.OptikFormSettings.Add(new OptikFormSetting
        {
            StudentNoStart = 0, StudentNoLength = 9, ExamTypeStart = 9,
            NameStart = 10, NameLength = 30, AnswersStart = 40, AnswersLength = 26, BookletInFirstChar = true
        });
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, bm, _head);
        _courseId = course.Id;

        var courses = new CourseService(_db);
        _exams = new ExamService(_db, courses);
        _files = new ExamFileService(_db, _exams, new OptikParser(), new ClassListReader());
        _scoring = new ScoringService(_db, _exams);
        _keys = new AnswerKeyService(_db, _exams, _scoring);
        _matching = new MatchingService(_db, _exams, _scoring);
        _openEnded = new OpenEndedExamService(_db, _exams, new ClassListReader());
        _outcomes = new LearningOutcomeService(_db, _exams, courses);
        _history = new GradeHistoryService(_db, _exams);
        _reports = new ExamReportService(_db, _exams, _scoring, new StatisticsService(),
            new QuestionAnalysisService(_db, _exams), _outcomes);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static User NewUser(string name, string fullName, UserRole role, Department department) => new()
    {
        Email = $"{name}@selcuk.edu.tr", FullName = fullName, EmployeeNumber = name, Role = role, PasswordHash = "x", Department = department
    };

    private static ExamUploadFile Open(string name) =>
        new(name, File.OpenRead(Path.Combine(AppContext.BaseDirectory, "SampleFiles", name)));

    // ---------- Sihirbaz akışı (örnek dosyalarla) ----------

    private async Task<int> CreateAsync()
    {
        var created = await _exams.CreateExamAsync(_courseId, ExamType.Vize, ExamFormat.Karma, _owner.Id, Instructor);
        Assert.Equal(CreateExamStatus.Created, created.Status);
        return created.Exam!.Id;
    }

    /// <summary>Adım 1–2: dosyalar, A/B anahtarı (ÇS 60, dinamik), açık uçlu sorular 15 + 15 + 10 (toplam 100).</summary>
    private async Task<int> PrepareAsync()
    {
        var examId = await CreateAsync();
        var upload = await _files.UploadAsync(examId, Open("optik-ornek.txt"), [Open("sinif-listesi-ornek.xlsx")], _owner.Id, Instructor);
        Assert.True(upload.Status == ExamFileStatus.Ok, string.Join("; ", upload.Errors));

        var keyLines = await _db.OptikRecords.AsNoTracking().Where(r => r.ExamId == examId && r.IsKeyLine).OrderBy(r => r.LineNumber).ToListAsync();
        foreach (var line in keyLines)
        {
            var saved = await _keys.SaveBookletAsync(examId, new AnswerKeySettings(60, 2, true, false), line.Booklet,
                line.Answers.Select(c => c.ToString()).ToList(), null, _owner.Id, Instructor);
            Assert.True(saved.Ok, string.Join("; ", saved.Errors));
        }
        var questions = await _openEnded.SaveQuestionsAsync(examId, 100, [15, 15, 10], _owner.Id, Instructor);
        Assert.True(questions.Ok, string.Join("; ", questions.Errors));
        return examId;
    }

    /// <summary>Adım 3 (eşleştirme) + açık uçlu notlar (Excel'den yükle → kaydet). ignorePinar: 933011033 satırı göz ardı edilir.</summary>
    private async Task<int> EnterAsync(bool ignorePinar = false)
    {
        var examId = await PrepareAsync();
        var state = await _matching.GetStateAsync(examId, _owner.Id, Instructor);
        var suggestions = state.Rows.Where(r => r.Status == MatchRowStatus.Suggested).ToList();
        if (ignorePinar)
        {
            var pinar = suggestions.Single(r => r.OptikNo == "933011033");
            await _matching.AcceptSuggestionsAsync(examId, [suggestions.Single(r => r != pinar).OptikRecordId], _owner.Id, Instructor);
            await _matching.RejectSuggestionAsync(examId, pinar.OptikRecordId, _owner.Id, Instructor);
            await _matching.SetIgnoredAsync(examId, pinar.OptikRecordId, true, _owner.Id, Instructor);
        }
        else
            await _matching.AcceptSuggestionsAsync(examId, null, _owner.Id, Instructor);
        Assert.True((await _matching.CompleteAsync(examId, _owner.Id, Instructor)).Ok);

        var imported = await _openEnded.ImportGradesAsync(examId, Open("karma-acik-uclu-ornek.xlsx"), _owner.Id, Instructor);
        Assert.True(imported.Ok, string.Join("; ", imported.Errors));
        Assert.Empty(imported.OutOfRange);
        var saved = await _openEnded.SaveGradesAsync(examId, imported.Rows, _owner.Id, Instructor);
        Assert.True(saved.Ok, string.Join("; ", saved.Errors));
        _db.ChangeTracker.Clear();
        return examId;
    }

    /// <summary>Kitapçık eşleştirmesi (B = A + 3) + Kaydet ve Tamamla.</summary>
    private async Task<int> CompleteAsync()
    {
        var examId = await EnterAsync();
        var map = new Dictionary<string, int?[]> { ["B"] = Enumerable.Range(0, 25).Select(i => (int?)((i + 3) % 25 + 1)).ToArray() };
        Assert.True((await _outcomes.SaveBookletMapAsync(examId, map, _owner.Id, Instructor)).Ok);
        Assert.True((await _outcomes.CompleteExamAsync(examId, _owner.Id, Instructor)).Ok);
        _db.ChangeTracker.Clear();
        return examId;
    }

    private async Task<ScoreRow> RowAsync(int examId, string number) =>
        (await _scoring.GetScoresAsync(examId, _owner.Id, Instructor)).Rows.Single(r => r.StudentNumber == number);

    // ---------- Kural: puan toplamı ----------

    [Fact]
    public void Parts_must_add_up_to_max_score()
    {
        Assert.Empty(MixedExam.ValidateParts(100, 60, [15, 15, 10]));
        Assert.Contains(MixedExam.ValidateParts(100, 60, [15, 15]), e => e.Contains("eşit olmalıdır"));
        Assert.NotEmpty(MixedExam.ValidateParts(100, 100, [10]));   // ÇS bölümü maksimum puandan küçük olmalı
        Assert.NotEmpty(MixedExam.ValidateParts(100, 0, [100]));    // ÇS bölümü 0 olamaz (o zaman açık uçlu sınav)
        Assert.NotEmpty(MixedExam.ValidateParts(100, 60, [40, 0])); // her açık uçlu soru > 0
        Assert.NotEmpty(MixedExam.ValidateParts(100, 60, []));
    }

    [Fact]
    public async Task Server_rejects_open_questions_that_do_not_add_up()
    {
        var examId = await CreateAsync();
        await _files.UploadAsync(examId, Open("optik-ornek.txt"), [Open("sinif-listesi-ornek.xlsx")], _owner.Id, Instructor);

        var wrong = await _openEnded.SaveQuestionsAsync(examId, 100, [15, 15], _owner.Id, Instructor);

        Assert.Equal(ExamFileStatus.Invalid, wrong.Status);
        Assert.False((await _openEnded.GetStateAsync(examId, _owner.Id, Instructor)).QuestionsSaved);
    }

    [Fact]
    public async Task New_mixed_exam_starts_with_60_point_multiple_choice_part()
    {
        var examId = await CreateAsync();

        var exam = await _db.Exams.AsNoTracking().SingleAsync(e => e.Id == examId);
        Assert.Equal(ExamFormat.Karma, exam.Format);
        Assert.Equal(60, exam.MultipleChoiceMaxScore);
        Assert.Equal(100, exam.MaxScore);
        Assert.Equal(60, (await _keys.GetStateAsync(examId, _owner.Id, Instructor)).Settings.MaxScore);
    }

    [Fact]
    public async Task Answer_key_distributes_only_the_multiple_choice_part()
    {
        var examId = await PrepareAsync();

        var exam = await _db.Exams.AsNoTracking().SingleAsync(e => e.Id == examId);
        Assert.Equal(60, exam.MultipleChoiceMaxScore);
        Assert.Equal(100, exam.MaxScore);   // anahtar kaydı sınavın toplamını değiştirmez
        Assert.All(await _db.AnswerKeyItems.Where(k => k.ExamId == examId).ToListAsync(), k => Assert.Equal(2.4m, k.Points));
        Assert.True((await _openEnded.GetStateAsync(examId, _owner.Id, Instructor)).QuestionsSaved);
    }

    // ---------- Kural: numaralama ----------

    [Fact]
    public async Task Open_questions_are_numbered_after_multiple_choice_questions()
    {
        Assert.Equal(26, MixedExam.OpenQuestionNo(25, 0));
        var examId = await PrepareAsync();

        var state = await _openEnded.GetStateAsync(examId, _owner.Id, Instructor);
        Assert.Equal([26, 27, 28], state.Questions.Select(q => q.QuestionNo));
        Assert.Equal(25, state.NumberOffset);
        Assert.Equal(25, (await _db.Exams.AsNoTracking().SingleAsync(e => e.Id == examId)).QuestionCount);   // ÇS soru sayısı aynı

        // Not şablonu S26..S28 başlıklı; aynı dosya geri okunabilir
        var template = await _openEnded.CreateTemplateAsync(examId, _owner.Id, Instructor);
        Assert.True(template.Ok);
        using var workbook = new XLWorkbook(new MemoryStream(template.Content));
        Assert.Equal(["S26", "S27", "S28"], Enumerable.Range(3, 3).Select(c => workbook.Worksheet(1).Cell(1, c).GetString()));
        var read = new ClassListReader().ReadQuestionScoreList(new MemoryStream(template.Content), 3, 26);
        Assert.Empty(read.Errors);
        Assert.Equal(40, read.Entries.Count);
    }

    [Fact]
    public async Task Reupload_with_different_question_count_renumbers_open_questions()
    {
        var examId = await PrepareAsync();
        _db.QuestionScores.Add(new QuestionScore { ExamId = examId, StudentNumber = Ahmet, QuestionNo = 27, Points = 10 });
        var outcome = new LearningOutcome { CourseId = _courseId, OrderNo = 1, Text = "ÖÇ" };
        _db.LearningOutcomes.Add(outcome);
        await _db.SaveChangesAsync();
        _db.OutcomeQuestions.AddRange(
            new OutcomeQuestion { ExamId = examId, LearningOutcomeId = outcome.Id, QuestionNo = 22 },   // ÇS sorusu, artık yok
            new OutcomeQuestion { ExamId = examId, LearningOutcomeId = outcome.Id, QuestionNo = 26 });
        await _db.SaveChangesAsync();

        await MixedExam.RenumberOpenQuestionsAsync(_db, examId, 25, 20);
        _db.ChangeTracker.Clear();   // toplu güncelleme izlenen nesneleri yenilemez

        Assert.Equal([21, 22, 23], await _db.ExamQuestions.Where(q => q.ExamId == examId).OrderBy(q => q.QuestionNo).Select(q => q.QuestionNo).ToListAsync());
        Assert.Equal(22, (await _db.QuestionScores.SingleAsync(q => q.ExamId == examId)).QuestionNo);
        Assert.Equal([21], await _db.OutcomeQuestions.Where(q => q.ExamId == examId).Select(q => q.QuestionNo).ToListAsync());
    }

    // ---------- Kural: ham puan ----------

    [Fact]
    public void Raw_score_is_multiple_choice_plus_open_points()
    {
        Assert.Equal(76.2m, MixedExam.RawScore(43.2m, [15, 10, 8], 100));
        Assert.Equal(27m, MixedExam.RawScore(null, [12, 10, 5], 100));   // optik yok: ÇS 0
        Assert.Equal(52.8m, MixedExam.RawScore(52.8m, [], 100));        // açık uçlu yok: 0
        Assert.Equal(100m, MixedExam.RawScore(60m, [45], 100));         // tavan
    }

    [Fact]
    public async Task Sample_files_give_expected_scores()
    {
        var examId = await EnterAsync();
        var scores = await _scoring.GetScoresAsync(examId, _owner.Id, Instructor);
        ScoreRow Row(string number) => scores.Rows.Single(r => r.StudentNumber == number);

        Assert.True(scores.Mixed);
        Assert.Equal(60, scores.MultipleChoiceMaxScore);
        Assert.Equal(26, scores.OpenFrom);
        // README: Ahmet 18 × 2,4 = 43,2 + (15 + 10 + 8) = 76,2; Ayşe 13 × 2,4 = 31,2 + 27 = 58,2; Mehmet 14 × 2,4 = 33,6 + 30 = 63,6
        Assert.Equal((43.2m, 33m, 76.2m), (Row(Ahmet).MultipleChoiceScore!.Value, Row(Ahmet).OpenScore!.Value, Row(Ahmet).DisplayScore!.Value));
        Assert.Equal((31.2m, 27m, 58.2m), (Row(Ayse).MultipleChoiceScore!.Value, Row(Ayse).OpenScore!.Value, Row(Ayse).DisplayScore!.Value));
        Assert.Equal((33.6m, 30m, 63.6m), (Row(Mehmet).MultipleChoiceScore!.Value, Row(Mehmet).OpenScore!.Value, Row(Mehmet).DisplayScore!.Value));
        Assert.Equal(18, Row(Ahmet).CorrectCount);
        Assert.Equal(38, scores.Rows.Count(r => r.Attended));
    }

    // ---------- Kural: katılım ----------

    [Fact]
    public void Attendance_and_part_warnings()
    {
        Assert.True(MixedExam.Attended(true, false));
        Assert.True(MixedExam.Attended(false, true));
        Assert.False(MixedExam.Attended(false, false));
        Assert.Equal(MixedExam.NoOpenWarning, MixedExam.PartWarning(true, false));
        Assert.Equal(MixedExam.NoOptikWarning, MixedExam.PartWarning(false, true));
        Assert.Null(MixedExam.PartWarning(true, true));
        Assert.Null(MixedExam.PartWarning(false, false));
    }

    [Fact]
    public async Task Only_optik_student_attends_with_open_part_zero()
    {
        var examId = await EnterAsync();

        var fatma = await RowAsync(examId, Fatma);
        Assert.True(fatma.Attended);
        Assert.Null(fatma.OpenScore);
        Assert.Equal(52.8m, fatma.MultipleChoiceScore);   // 22 × 2,4
        Assert.Equal(52.8m, fatma.DisplayScore);
        Assert.Equal(MixedExam.NoOpenWarning, fatma.PartWarning);
    }

    [Fact]
    public async Task Only_open_ended_student_attends_with_multiple_choice_part_zero()
    {
        // Pınar Taş'ın optik satırı (933011033) göz ardı edilir: sadece açık uçlu puanı kalır
        var examId = await EnterAsync(ignorePinar: true);
        var openPoints = await _db.QuestionScores.Where(q => q.ExamId == examId && q.StudentNumber == Pinar).SumAsync(q => q.Points);

        var pinar = await RowAsync(examId, Pinar);
        Assert.True(openPoints > 0);
        Assert.True(pinar.Attended);
        Assert.Null(pinar.MultipleChoiceScore);
        Assert.Null(pinar.Booklet);
        Assert.Equal(openPoints, pinar.OpenScore);
        Assert.Equal(openPoints, pinar.DisplayScore);
        Assert.Equal(MixedExam.NoOptikWarning, pinar.PartWarning);
    }

    [Fact]
    public async Task Student_without_optik_and_open_points_is_absent()
    {
        var examId = await EnterAsync();

        foreach (var number in new[] { Elif, Irem })
        {
            var row = await RowAsync(examId, number);
            Assert.False(row.Attended);
            Assert.Null(row.DisplayScore);
            Assert.Null(row.PartWarning);
        }
    }

    // ---------- Tamamlandı sonrası düzenleme: yeniden hesap + not geçmişi ----------

    [Fact]
    public async Task Answer_key_change_rescores_multiple_choice_part_and_logs_bulk_row()
    {
        var examId = await CompleteAsync();
        // A kitapçığı 2. soru: Ahmet "A" işaretledi, anahtar "B" → anahtar "A" yapılır, Ahmet +2,4
        var keyA = await _db.AnswerKeyItems.AsNoTracking().Where(k => k.ExamId == examId && k.Booklet == "A").OrderBy(k => k.QuestionNo).ToListAsync();
        var answers = keyA.Select(k => k.CorrectAnswers).ToList();
        Assert.Equal("B", answers[1]);
        answers[1] = "A";

        var noReason = await _keys.SaveBookletAsync(examId, new AnswerKeySettings(60, 2, true, false), "A", answers, null, _owner.Id, Instructor);
        Assert.Equal(ExamFileStatus.Invalid, noReason.Status);
        var result = await _keys.SaveBookletAsync(examId, new AnswerKeySettings(60, 2, true, false), "A", answers, null, _owner.Id, Instructor, Reason);
        Assert.True(result.Ok, string.Join("; ", result.Errors));

        var ahmet = await RowAsync(examId, Ahmet);
        Assert.Equal((45.6m, 33m, 78.6m), (ahmet.MultipleChoiceScore!.Value, ahmet.OpenScore!.Value, ahmet.DisplayScore!.Value));
        var log = await _db.GradeChangeLogs.AsNoTracking().SingleAsync(l => l.ExamId == examId && l.StudentNumber == Ahmet);
        Assert.Equal((GradeChangeKind.AnswerKey, GradeField.RawScore, true), (log.Kind, log.Field, log.IsBulk));
        Assert.Equal((76.2m, 78.6m), (log.OldFinalScore!.Value, log.NewFinalScore!.Value));
        // B kitapçığındaki öğrenciler A anahtarından etkilenmez
        Assert.DoesNotContain(await _db.GradeChangeLogs.Where(l => l.ExamId == examId).Select(l => l.StudentNumber).ToListAsync(), n => n == Ayse);
    }

    [Fact]
    public async Task Open_question_change_is_single_row_and_can_be_reverted()
    {
        var examId = await CompleteAsync();
        var entry = await _openEnded.GetGradeEntryAsync(examId, _owner.Id, Instructor);
        Assert.True(entry.Mixed);
        var rows = entry.Students.Select(s => entry.Saved.GetValueOrDefault(s.StudentNumber)
            ?? new GradeInput(s.StudentNumber, false, new decimal?[3])).ToList();
        var index = rows.FindIndex(r => r.StudentNumber == Ahmet);
        rows[index] = new GradeInput(Ahmet, false, [12, 10, 8]);   // S26: 15 → 12

        Assert.Equal(ExamFileStatus.Invalid, (await _openEnded.SaveGradesAsync(examId, rows, _owner.Id, Instructor)).Status);
        Assert.True((await _openEnded.SaveGradesAsync(examId, rows, _owner.Id, Instructor, Reason)).Ok);

        var changed = await RowAsync(examId, Ahmet);
        Assert.Equal((43.2m, 30m, 73.2m), (changed.MultipleChoiceScore!.Value, changed.OpenScore!.Value, changed.DisplayScore!.Value));
        var log = await _db.GradeChangeLogs.AsNoTracking().SingleAsync(l => l.ExamId == examId);
        Assert.Equal((GradeField.QuestionScore, 26, false), (log.Field, log.QuestionNo!.Value, log.IsBulk));
        Assert.Equal((15m, 12m, 76.2m, 73.2m), (log.OldValue!.Value, log.NewValue!.Value, log.OldFinalScore!.Value, log.NewFinalScore!.Value));

        var revert = await _history.RevertAsync(log.Id, "Yanlış hücreye yazılmış", _owner.Id, Instructor);
        Assert.True(revert.Ok, string.Join("; ", revert.Errors));
        _db.ChangeTracker.Clear();
        var reverted = await RowAsync(examId, Ahmet);
        Assert.Equal((43.2m, 33m, 76.2m), (reverted.MultipleChoiceScore!.Value, reverted.OpenScore!.Value, reverted.DisplayScore!.Value));
        Assert.True(reverted.Attended);
    }

    // ---------- Öğrenme çıktıları ----------

    [Fact]
    public void Outcome_success_uses_both_parts()
    {
        // ÇS: 2 soru × 2,4 (A kitapçığı, doğru "A"); açık uçlu S3 (10 puan). Çıktı: soru 1 + S3 → toplam 12,4, eşik 6,2
        var keys = new Dictionary<string, List<AnswerKeyQuestion>>
        {
            ["A"] = [new(1, "A", 2.4m), new(2, "A", 2.4m)]
        };
        var openMax = new Dictionary<int, decimal> { [3] = 10 };
        var NoMap = new Dictionary<string, Dictionary<int, int>>();
        MixedStudentResult Student(string? answers, decimal? open) =>
            new(answers is null ? null : new StudentAnswers("A", answers),
                open is decimal p ? new Dictionary<int, decimal> { [3] = p } : new Dictionary<int, decimal>());

        var students = new[]
        {
            Student("AA", 4),    // 2,4 + 4 = 6,4 ≥ 6,2 → başarılı
            Student("BA", 6),    // 0 + 6 = 6 → başarısız
            Student(null, 7),    // optik yok: 0 + 7 = 7 → başarılı (ÇS sorusu yine sayılır)
            Student("AA", null)  // açık uçlu yok: 2,4 + 0 → başarısız
        };

        var (successful, total) = LearningOutcomeService.CalculateMixedOutcomeSuccess([1, 3], 2, keys, NoMap, openMax, students);

        Assert.Equal((2, 4), (successful, total));
        // Sadece ÇS sorusuna bağlı çıktı: optiksiz öğrenci de 0 ile sayılır
        Assert.Equal((2, 4), LearningOutcomeService.CalculateMixedOutcomeSuccess([1], 2, keys, NoMap, openMax, students));
    }

    [Fact]
    public async Task Matrix_contains_all_questions_and_outcome_success_counts_every_attendee()
    {
        var examId = await CompleteAsync();
        Assert.True((await _outcomes.AddOutcomeAsync(_courseId, "Bulut servis modellerini açıklar", _owner.Id, Instructor)).Ok);
        var outcomeId = (await _db.LearningOutcomes.SingleAsync()).Id;

        var matrix = await _outcomes.GetMatrixAsync(examId, _owner.Id, Instructor);
        Assert.Equal((28, 26), (matrix.QuestionCount, matrix.OpenFrom!.Value));
        Assert.Equal(ExamFileStatus.Invalid, (await _outcomes.SaveMatrixAsync(examId, [(outcomeId, 29)], _owner.Id, Instructor)).Status);
        Assert.True((await _outcomes.SaveMatrixAsync(examId, [(outcomeId, 28)], _owner.Id, Instructor)).Ok);

        // Sadece S28 (10 puan): S28 ≥ 5 olanlar başarılı; açık uçlu puanı olmayan giren (Fatma) 0 ile sayılır
        var scores = await _db.QuestionScores.Where(q => q.ExamId == examId && q.QuestionNo == 28).ToListAsync();
        var success = Assert.Single((await _outcomes.GetOutcomeSuccessAsync(examId, _owner.Id, Instructor))!);
        Assert.Equal(38, success.StudentCount);
        Assert.Equal(scores.Count(s => s.Points >= 5), success.SuccessfulCount);
    }

    // ---------- Rapor, OBİS ----------

    [Fact]
    public async Task Report_has_both_analyses_and_part_summaries()
    {
        var examId = await CompleteAsync();

        var report = await _reports.GetReportAsync(examId, _owner.Id, Instructor);

        Assert.True(report.Ok);
        Assert.True(report.IsMixed && report.IsMultipleChoice);
        Assert.Equal(28, report.QuestionCount);
        Assert.Equal(26, report.OpenFrom);
        Assert.Equal(25, report.Options.Count);                           // ÇS şık dağılımı
        Assert.Equal([26, 27, 28], report.OpenQuestions.Select(q => q.QuestionNo));
        Assert.Equal(3, report.Questions.Count(q => q.IsOpen));
        var parts = report.Parts!;
        Assert.Equal((60m, 40m), (parts.MultipleChoiceMax, parts.OpenMax));
        Assert.Equal((0, 1), (parts.MissingOptikCount, parts.MissingOpenCount));   // Fatma: açık uçlu yok
        var rows = (await _scoring.GetScoresAsync(examId, _owner.Id, Instructor)).Rows.Where(r => r.Attended).ToList();
        Assert.Equal(Math.Round(rows.Sum(r => r.MultipleChoiceScore ?? 0) / rows.Count, 2, MidpointRounding.AwayFromZero), parts.MultipleChoiceMean);

        var student = await _reports.GetStudentReportAsync(examId, Ahmet, _owner.Id, Instructor);
        Assert.Equal(25, student.Questions.Count);
        Assert.Equal([15m, 10m, 8m], student.OpenQuestions.Select(q => q.Points!.Value));
    }

    [Fact]
    public async Task Obis_excel_uses_combined_score()
    {
        var examId = await EnterAsync();

        var file = await new ExcelExportService(_scoring).ExportObisAsync(examId, _owner.Id, Instructor);

        using var workbook = new XLWorkbook(new MemoryStream(file.Content));
        var sheet = workbook.Worksheet(1);
        var row = sheet.RowsUsed().Single(r => r.Cell(1).GetString() == Ahmet);
        Assert.Equal(76.2, row.Cell(3).GetDouble(), 2);
        Assert.True(sheet.RowsUsed().Single(r => r.Cell(1).GetString() == Elif).Cell(3).IsEmpty());
    }

    // ---------- Yetki (Görev 23-D: değişiklik sadece sorumlu / yardımcı) ----------

    [Fact]
    public async Task Only_responsible_or_assistant_can_change_mixed_exam()
    {
        var examId = await EnterAsync();
        var entry = await _openEnded.GetGradeEntryAsync(examId, _owner.Id, Instructor);
        var rows = entry.Saved.Values.ToList();

        Assert.Equal(ExamFileStatus.Forbidden, (await _openEnded.SaveGradesAsync(examId, rows, _stranger.Id, Instructor)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _openEnded.SaveGradesAsync(examId, rows, _head.Id, UserRole.BolumBaskani)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _openEnded.SaveQuestionsAsync(examId, 100, [15, 15, 10], _head.Id, UserRole.BolumBaskani)).Status);
        Assert.False((await _keys.SaveSettingsAsync(examId, new AnswerKeySettings(50, 2, true, false), _head.Id, UserRole.BolumBaskani)).Ok);
        // Bölüm başkanı görüntüler
        Assert.True((await _scoring.GetScoresAsync(examId, _head.Id, UserRole.BolumBaskani)).Ok);
        // Yardımcı not girebilir
        Assert.True((await _openEnded.SaveGradesAsync(examId, rows, _assistant.Id, Instructor)).Ok);
    }
}
