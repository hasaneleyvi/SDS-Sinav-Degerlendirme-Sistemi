using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Açık uçlu (klasik) sınav: soru ayarları, soru bazlı not girişi, Excel şablonu/yükleme,
/// Adım 4 (bonus/manuel/proje), soru analizi ve öğrenme çıktısı başarısı. Gerçek SQLite (bellekte).
///
/// Örnek sınav (Bulut Bilişim Vize, açık uçlu): 4 öğrenci, 5 soru × 20 puan.
/// </summary>
public sealed class OpenEndedExamTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private static readonly decimal[] FivePoints = [20, 20, 20, 20, 20];

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly OpenEndedExamService _service;
    private readonly ExamService _exams;
    private readonly int _examId;
    private readonly int _mcExamId;
    private readonly int _courseId;
    private readonly int _ownerId;
    private readonly int _strangerId;

    public OpenEndedExamTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var stranger = new User { Email = "b@test", FullName = "Yabancı", EmployeeNumber = "2", Role = Role, PasswordHash = "x" };
        var dept = TestDepartments.New();
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 3, Department = dept };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var exam = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.AcikUcLu };
        var mc = new Exam { Course = course, ExamType = ExamType.Final, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(owner, stranger, exam, mc);
        _db.SaveChanges();
        (_examId, _mcExamId, _courseId, _ownerId, _strangerId) = (exam.Id, mc.Id, course.Id, owner.Id, stranger.Id);

        for (var i = 1; i <= 4; i++)
            _db.ClassListEntries.Add(new ClassListEntry { ExamId = _examId, StudentNumber = $"23301100{i}", FullName = $"Öğrenci {i}" });
        _db.SaveChanges();

        _exams = new ExamService(_db, new CourseService(_db));
        _service = new OpenEndedExamService(_db, _exams, new ClassListReader());
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static GradeInput Row(string number, params decimal?[] points) => new(number, false, points);

    // 1: 20+15+10+5+0 = 50 · 2: 18+18,5+... = 80,5 · 3: Girmedi · 4: tek hücre (S1 = 12), diğerleri boş = 12
    private static List<GradeInput> SampleGrades() =>
    [
        Row("233011001", 20, 15, 10, 5, 0),
        Row("233011002", 18, 18.5m, 16, 14, 14),
        new("233011003", true, new decimal?[5]),
        Row("233011004", 12, null, null, null, null)
    ];

    private async Task SaveSampleAsync()
    {
        Assert.True((await _service.SaveQuestionsAsync(_examId, 100, FivePoints, _ownerId, Role)).Ok);
        var result = await _service.SaveGradesAsync(_examId, SampleGrades(), _ownerId, Role);
        Assert.True(result.Ok, string.Join(" ", result.Errors));
    }

    private static ExamUploadFile Workbook(string name, Action<IXLWorksheet> fill)
    {
        using var wb = new XLWorkbook();
        fill(wb.AddWorksheet("Notlar"));
        var stream = new MemoryStream();
        wb.SaveAs(stream);
        stream.Position = 0;
        return new ExamUploadFile(name, stream);
    }

    // ---------- Soru ayarları ----------

    [Fact]
    public void Question_points_must_sum_to_max_score()
    {
        Assert.Empty(OpenEndedExamService.ValidateQuestions(100, FivePoints));
        Assert.Empty(OpenEndedExamService.ValidateQuestions(100, [33.33m, 33.33m, 33.34m]));

        var errors = OpenEndedExamService.ValidateQuestions(100, [20, 20, 20, 20, 25]);
        Assert.Contains(errors, e => e.Contains("toplamı"));
        Assert.NotEmpty(OpenEndedExamService.ValidateQuestions(100, []));
        Assert.NotEmpty(OpenEndedExamService.ValidateQuestions(100, [100, 0]));
    }

    [Fact]
    public async Task Saving_questions_with_wrong_total_is_rejected_and_nothing_is_saved()
    {
        var result = await _service.SaveQuestionsAsync(_examId, 100, [30, 30, 30], _ownerId, Role);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Contains(result.Errors, e => e.Contains("toplamı"));
        Assert.Empty(_db.ExamQuestions);
        Assert.False((await _service.GetStateAsync(_examId, _ownerId, Role)).QuestionsSaved);
    }

    [Fact]
    public async Task Saving_questions_stores_points_and_updates_exam()
    {
        // Görev 31-B (26a): maksimum puan sabit 100 (önceden bu test 50 kullanıyordu; 50 artık reddedilir, ayrı test)
        var result = await _service.SaveQuestionsAsync(_examId, 100, [20, 30, 50], _ownerId, Role);

        Assert.True(result.Ok);
        var state = await _service.GetStateAsync(_examId, _ownerId, Role);
        Assert.True(state.QuestionsSaved);
        Assert.Equal(100, state.MaxScore);
        Assert.Equal([20m, 30m, 50m], state.Questions.Select(q => q.MaxPoints));
        Assert.Equal(3, _db.Exams.AsNoTracking().Single(e => e.Id == _examId).QuestionCount);
    }

    [Fact]
    public async Task Changing_question_count_removes_extra_scores_and_requires_saving_grades_again()
    {
        await SaveSampleAsync();

        Assert.True((await _service.SaveQuestionsAsync(_examId, 100, [25, 25, 25, 25], _ownerId, Role)).Ok);

        Assert.Empty(_db.ExamScores);   // notlar yeniden kaydedilmeli
        Assert.DoesNotContain(_db.QuestionScores, s => s.QuestionNo == 5);
        Assert.Contains(_db.QuestionScores, s => s.StudentNumber == "233011001" && s.QuestionNo == 1);
        Assert.False((await _service.GetStateAsync(_examId, _ownerId, Role)).HasScores);
    }

    // ---------- Not girişi ----------

    [Fact]
    public void Cell_must_be_between_zero_and_question_points()
    {
        Assert.True(OpenEndedExamService.IsCellValid(null, 20));
        Assert.True(OpenEndedExamService.IsCellValid(0, 20));
        Assert.True(OpenEndedExamService.IsCellValid(20, 20));
        Assert.True(OpenEndedExamService.IsCellValid(12.5m, 20));
        Assert.False(OpenEndedExamService.IsCellValid(20.01m, 20));
        Assert.False(OpenEndedExamService.IsCellValid(-1, 20));
    }

    [Fact]
    public void Out_of_range_cell_is_a_validation_error_but_absent_row_is_not_checked()
    {
        string[] list = ["1", "2"];
        var errors = OpenEndedExamService.ValidateGrades(FivePoints, list, [Row("1", 25, 0, 0, 0, 0)]);
        Assert.Single(errors);
        Assert.Contains("S1", errors[0]);

        // Girmedi satırındaki değerler dikkate alınmaz
        var absent = new GradeInput("2", true, [25, 0, 0, 0, 0]);
        Assert.Empty(OpenEndedExamService.ValidateGrades(FivePoints, list, [Row("1", 10, 0, 0, 0, 0), absent]));
    }

    [Fact]
    public void Grades_need_known_students_and_at_least_one_attended()
    {
        Assert.Contains(OpenEndedExamService.ValidateGrades(FivePoints, ["1"], [Row("9", 1, 1, 1, 1, 1)]), e => e.Contains("sınıf listesinde yok"));
        Assert.Contains(OpenEndedExamService.ValidateGrades(FivePoints, ["1"], [new GradeInput("1", false, new decimal?[5])]),
            e => e.Contains("En az bir"));
    }

    [Fact]
    public async Task Saving_grades_with_out_of_range_cell_is_rejected()
    {
        Assert.True((await _service.SaveQuestionsAsync(_examId, 100, FivePoints, _ownerId, Role)).Ok);

        var result = await _service.SaveGradesAsync(_examId, [Row("233011001", 20, 21, 0, 0, 0)], _ownerId, Role);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Empty(_db.ExamScores);
        Assert.Empty(_db.QuestionScores);
    }

    [Fact]
    public async Task Raw_score_is_sum_of_question_points_and_absent_rows_are_not_attended()
    {
        await SaveSampleAsync();

        var scores = _db.ExamScores.AsNoTracking().ToDictionary(s => s.StudentNumber);
        Assert.Equal(50, scores["233011001"].RawScore);
        Assert.Equal(80.5m, scores["233011002"].RawScore);
        Assert.False(scores["233011003"].Attended);         // Girmedi işaretli
        Assert.Null(scores["233011003"].RawScore);
        Assert.Equal(12, scores["233011004"].RawScore);     // boş hücre 0
        // Boş hücre için kayıt yok; 0 girilen hücre için kayıt var
        Assert.Equal(5, _db.QuestionScores.Count(s => s.StudentNumber == "233011001"));
        Assert.Equal(1, _db.QuestionScores.Count(s => s.StudentNumber == "233011004"));
        Assert.Equal(50, OpenEndedExamService.RawScore([20, 15, 10, 5, 0]));
    }

    [Fact]
    public async Task Row_with_all_cells_empty_counts_as_absent()
    {
        Assert.True((await _service.SaveQuestionsAsync(_examId, 100, FivePoints, _ownerId, Role)).Ok);

        var result = await _service.SaveGradesAsync(_examId,
            [Row("233011001", 10, 10, 10, 10, 10), new GradeInput("233011002", false, new decimal?[5])], _ownerId, Role);

        Assert.True(result.Ok);
        // 233011002 boş satır, 233011003 ve 004 hiç gönderilmedi → girmedi
        Assert.Equal(1, result.AttendedCount);
        Assert.Equal(3, result.AbsentCount);
    }

    [Fact]
    public async Task Saved_grades_are_loaded_back_for_the_entry_table()
    {
        await SaveSampleAsync();

        var state = await _service.GetGradeEntryAsync(_examId, _ownerId, Role);

        Assert.Equal(4, state.Students.Count);
        Assert.True(state.HasScores);
        Assert.Equal([20m, 15m, 10m, 5m, 0m], state.Saved["233011001"].Points.Select(p => p!.Value));
        Assert.True(state.Saved["233011003"].Absent);
        Assert.Equal([12m, null, null, null, null], state.Saved["233011004"].Points);
    }

    // ---------- Excel şablonu ve yükleme ----------

    [Fact]
    public async Task Template_has_student_list_and_question_columns()
    {
        Assert.True((await _service.SaveQuestionsAsync(_examId, 100, FivePoints, _ownerId, Role)).Ok);

        var file = await _service.CreateTemplateAsync(_examId, _ownerId, Role);

        Assert.True(file.Ok);
        Assert.Equal("NotSablonu_3301767_AraSinav.xlsx", file.FileName);
        using var wb = new XLWorkbook(new MemoryStream(file.Content));
        var ws = wb.Worksheet(1);
        Assert.Equal(["OGRENCINO", "ADSOYAD", "S1", "S2", "S3", "S4", "S5"], Enumerable.Range(1, 7).Select(c => ws.Cell(1, c).GetString()));
        Assert.Equal("233011001", ws.Cell(2, 1).GetString());
        Assert.Equal(XLDataType.Text, ws.Cell(2, 1).DataType);
        Assert.Equal("Öğrenci 4", ws.Cell(5, 2).GetString());
        Assert.True(ws.Cell(2, 3).IsEmpty());
    }

    [Fact]
    public async Task Template_read_back_by_the_reader_gives_empty_rows()
    {
        Assert.True((await _service.SaveQuestionsAsync(_examId, 100, FivePoints, _ownerId, Role)).Ok);
        var file = await _service.CreateTemplateAsync(_examId, _ownerId, Role);

        var list = new ClassListReader().ReadQuestionScoreList(new MemoryStream(file.Content), 5);

        Assert.Empty(list.Errors);
        Assert.Equal(4, list.Entries.Count);
        Assert.All(list.Entries, e => Assert.True(e.AllEmpty));
    }

    [Fact]
    public async Task Import_lists_unmatched_rows_out_of_range_cells_and_absent_rows()
    {
        Assert.True((await _service.SaveQuestionsAsync(_examId, 100, FivePoints, _ownerId, Role)).Ok);
        var file = Workbook("notlar.xlsx", ws =>
        {
            string[] header = ["OGRENCINO", "ADSOYAD", "S1", "S2", "S3", "S4", "S5"];
            for (var c = 0; c < header.Length; c++) ws.Cell(1, c + 1).Value = header[c];
            ws.Cell(2, 1).Value = "233011001"; ws.Cell(2, 2).Value = "Öğrenci 1";
            for (var q = 0; q < 5; q++) ws.Cell(2, q + 3).Value = 10;
            ws.Cell(2, 5).Value = 25;                          // S3 sınır dışı
            ws.Cell(3, 1).Value = "233011002"; ws.Cell(3, 2).Value = "Öğrenci 2";   // tüm hücreler boş → Girmedi
            ws.Cell(4, 1).Value = "233011099"; ws.Cell(4, 2).Value = "Listede Yok";
            ws.Cell(4, 3).Value = 5;
            ws.Cell(5, 1).Value = "233011004"; ws.Cell(5, 2).Value = "Öğrenci 4";
            ws.Cell(5, 3).Value = "12,5";                      // Türkçe ondalık metin
        });

        var result = await _service.ImportGradesAsync(_examId, file, _ownerId, Role);

        Assert.True(result.Ok);
        Assert.Equal(["233011001", "233011002", "233011004"], result.Rows.Select(r => r.StudentNumber));
        var outOfRange = Assert.Single(result.OutOfRange);
        Assert.Equal(("233011001", 3, 25m, 20m), (outOfRange.StudentNumber, outOfRange.QuestionNo, outOfRange.Value, outOfRange.MaxPoints));
        Assert.Equal("233011099", Assert.Single(result.Unmatched).StudentNumber);
        Assert.True(result.Rows.Single(r => r.StudentNumber == "233011002").IsAbsent);
        Assert.Equal(12.5m, result.Rows.Single(r => r.StudentNumber == "233011004").Points[0]);
        Assert.Equal(["233011003"], result.MissingStudents);
        // Yükleme kaydetmez
        Assert.Empty(_db.QuestionScores);
    }

    [Fact]
    public async Task Import_without_question_columns_is_rejected()
    {
        Assert.True((await _service.SaveQuestionsAsync(_examId, 100, FivePoints, _ownerId, Role)).Ok);
        var file = Workbook("notlar.xlsx", ws =>
        {
            ws.Cell(1, 1).Value = "OGRENCINO"; ws.Cell(1, 2).Value = "ADSOYAD"; ws.Cell(1, 3).Value = "S1";
            ws.Cell(2, 1).Value = "233011001"; ws.Cell(2, 3).Value = 5;
        });

        var result = await _service.ImportGradesAsync(_examId, file, _ownerId, Role);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Contains(result.Errors, e => e.Contains("S5"));
    }

    [Fact]
    public void Sample_file_has_two_absent_students_one_out_of_range_cell_and_one_unknown_student()
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "SampleFiles", "klasik-notlar-ornek.xlsx"));

        var list = new ClassListReader().ReadQuestionScoreList(stream, 5);

        Assert.Empty(list.Errors);
        Assert.Equal(41, list.Entries.Count);
        Assert.Equal(["233011008", "233011029"], list.Entries.Where(e => e.AllEmpty).Select(e => e.StudentNumber));
        var outOfRange = list.Entries.SelectMany(e => e.Scores.Select((s, q) => (e.StudentNumber, q, s))).Where(x => x.s is < 0 or > 20).ToList();
        Assert.Equal(("233011012", 2, (decimal?)25), Assert.Single(outOfRange));
        Assert.Contains(list.Entries, e => e.StudentNumber == "233011099");
    }

    // ---------- Adım 4: bonus, manuel, proje açık uçluda da çalışır ----------

    [Fact]
    public async Task Bonus_manual_score_and_project_work_for_open_ended_exam()
    {
        await SaveSampleAsync();
        var scoring = new ScoringService(_db, _exams);
        var adjustments = new GradeAdjustmentService(_db, _exams, new ClassListReader());

        Assert.True((await adjustments.AddBonusAsync(_examId, 5, null, _ownerId, Role, "Bonus gerekçesi")).Ok);
        Assert.True((await adjustments.SetManualScoreAsync(_examId, "233011004", 30, "İtiraz", _ownerId, Role, "İtiraz kabul edildi")).Ok);
        var project = Workbook("proje.xlsx", ws =>
        {
            ws.Cell(1, 1).Value = "OGRENCINO"; ws.Cell(1, 2).Value = "ADSOYAD"; ws.Cell(1, 3).Value = "SINAVNOTU";
            ws.Cell(2, 1).Value = "233011001"; ws.Cell(2, 2).Value = "Öğrenci 1"; ws.Cell(2, 3).Value = 100;
        });
        Assert.True((await adjustments.ImportProjectScoresAsync(_examId, project, 80, 20, _ownerId, Role, "Proje notları eklendi")).Ok);

        var rows = (await scoring.GetScoresAsync(_examId, _ownerId, Role)).Rows.ToDictionary(r => r.StudentNumber);
        Assert.Equal(50, rows["233011001"].RawScore);
        Assert.Equal(64, rows["233011001"].AdjustedScore);    // (50+5)×0,8 + 100×0,2
        Assert.Equal(68.4m, rows["233011002"].AdjustedScore); // (80,5+5)×0,8 + 0
        Assert.Equal(24, rows["233011004"].AdjustedScore);    // manuel 30 × 0,8
        Assert.False(rows["233011003"].Attended);
        Assert.Null(rows["233011003"].DisplayScore);

        // OBİS Excel de aynı düzeltilmiş puanı yazar
        var excel = await new ExcelExportService(scoring).ExportObisAsync(_examId, _ownerId, Role);
        using var wb = new XLWorkbook(new MemoryStream(excel.Content));
        Assert.Equal(64, wb.Worksheet(1).Cell(2, 3).GetValue<decimal>());
    }

    // ---------- Soru analizi ----------

    [Fact]
    public void Open_ended_question_analysis_uses_mean_over_question_points()
    {
        List<OpenQuestionInfo> questions = [new(1, 20), new(2, 10)];
        List<IReadOnlyDictionary<int, decimal>> students =
        [
            new Dictionary<int, decimal> { [1] = 20, [2] = 1 },
            new Dictionary<int, decimal> { [1] = 16, [2] = 2 },
            new Dictionary<int, decimal> { [1] = 18 }   // S2 boş = 0
        ];

        var stats = QuestionAnalysisService.AnalyzeOpenEnded(questions, students);

        Assert.Equal((18m, 90m, 16m, 20m, 1), (stats[0].Mean, stats[0].SuccessRate, stats[0].Min, stats[0].Max, stats[0].Difficulty));
        Assert.Equal((1m, 10m, 0m, 2m, 5), (stats[1].Mean, stats[1].SuccessRate, stats[1].Min, stats[1].Max, stats[1].Difficulty));
        Assert.Equal("Çok Zor", QuestionAnalysisService.DifficultyLabel(stats[1].Difficulty));
    }

    [Fact]
    public async Task Open_ended_analysis_from_database_counts_only_attended_students()
    {
        await SaveSampleAsync();

        var result = await new QuestionAnalysisService(_db, _exams).GetOpenEndedAnalysisAsync(_examId, _ownerId, Role);

        Assert.True(result.Ok);
        Assert.Equal(3, result.StudentCount);
        // S1: (20 + 18 + 12) / 3 = 16,67 → %83,3
        Assert.Equal(16.67m, result.Questions[0].Mean);
        Assert.Equal(83.3m, result.Questions[0].SuccessRate);
        Assert.Equal(12, result.Questions[0].Min);
        // S5: (0 + 14 + 0) / 3 = 4,67
        Assert.Equal(4.67m, result.Questions[4].Mean);
    }

    // ---------- Öğrenme çıktısı başarısı ----------

    [Fact]
    public void Open_ended_outcome_success_uses_half_of_linked_question_points()
    {
        var max = new Dictionary<int, decimal> { [1] = 20, [2] = 20, [3] = 60 };
        List<IReadOnlyDictionary<int, decimal>> students =
        [
            new Dictionary<int, decimal> { [1] = 15, [2] = 5 },     // 20 / 40 = %50 → başarılı
            new Dictionary<int, decimal> { [1] = 19.99m },          // 19,99 / 40 → başarısız
            new Dictionary<int, decimal>()                          // hepsi boş → başarısız
        ];

        Assert.Equal((1, 3), LearningOutcomeService.CalculateOpenEndedOutcomeSuccess([1, 2], max, students));
        Assert.Equal((0, 0), LearningOutcomeService.CalculateOpenEndedOutcomeSuccess([9], max, students));
    }

    [Fact]
    public async Task Outcome_success_rate_for_open_ended_exam_is_not_zero_anymore()
    {
        await SaveSampleAsync();
        var outcomes = new LearningOutcomeService(_db, _exams, new CourseService(_db));
        Assert.True((await outcomes.AddOutcomeAsync(_courseId, "Bulut servis modellerini açıklar", _ownerId, Role)).Ok);
        Assert.True((await outcomes.AddOutcomeAsync(_courseId, "Sanallaştırmayı uygular", _ownerId, Role)).Ok);
        var ids = (await outcomes.GetOutcomesAsync(_courseId, _ownerId, Role)).Outcomes.Select(o => o.Id).ToList();

        // Açık uçluda kitapçık eşleştirmesi gerekmez; matris doğrudan kaydedilir
        var matrix = await outcomes.GetMatrixAsync(_examId, _ownerId, Role);
        Assert.False(matrix.BookletMapMissing);
        Assert.Equal(5, matrix.QuestionCount);
        Assert.True((await outcomes.SaveMatrixAsync(_examId, [(ids[0], 1), (ids[0], 2), (ids[1], 5)], _ownerId, Role)).Ok);

        var success = await outcomes.GetOutcomeSuccessAsync(_examId, _ownerId, Role);

        // ÖÇ1 (S1+S2, 40 puan): 35 ✓, 36,5 ✓, 12 ✗ → 2/3
        Assert.Equal((2, 3, 66.7m), (success![0].SuccessfulCount, success[0].StudentCount, success[0].Rate!.Value));
        // ÖÇ2 (S5, 20 puan): 0 ✗, 14 ✓, 0 ✗ → 1/3
        Assert.Equal((1, 3), (success[1].SuccessfulCount, success[1].StudentCount));
        Assert.True((await outcomes.CompleteExamAsync(_examId, _ownerId, Role)).Ok);
    }

    // ---------- Sınıf listesi ----------

    [Fact]
    public async Task New_class_list_keeps_scores_of_remaining_students_and_requires_saving_again()
    {
        await SaveSampleAsync();
        var list = Workbook("liste.xlsx", ws =>
        {
            ws.Cell(1, 1).Value = "OGRENCINO"; ws.Cell(1, 2).Value = "ADSOYAD";
            ws.Cell(2, 1).Value = "233011001"; ws.Cell(2, 2).Value = "Öğrenci 1";
            ws.Cell(3, 1).Value = "233011005"; ws.Cell(3, 2).Value = "Öğrenci 5";
        });

        var result = await _service.UploadClassListAsync(_examId, [list], _ownerId, Role);

        Assert.Equal(ExamFileStatus.Ok, result.Status);
        Assert.Equal(2, result.StudentCount);
        Assert.Empty(_db.ExamScores);
        Assert.All(_db.QuestionScores, s => Assert.Equal("233011001", s.StudentNumber));
        var state = await _service.GetStateAsync(_examId, _ownerId, Role);
        Assert.Equal(2, state.StudentCount);
        Assert.True(state.QuestionsSaved);   // soru ayarları korunur
    }

    // ---------- Yetki ----------

    [Fact]
    public async Task Stranger_cannot_use_any_open_ended_operation()
    {
        await SaveSampleAsync();

        Assert.Equal(ExamFileStatus.Forbidden, (await _service.GetStateAsync(_examId, _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.SaveQuestionsAsync(_examId, 100, FivePoints, _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.GetGradeEntryAsync(_examId, _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.SaveGradesAsync(_examId, SampleGrades(), _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.CreateTemplateAsync(_examId, _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.ImportGradesAsync(_examId, Workbook("x.xlsx", _ => { }), _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.UploadClassListAsync(_examId, [Workbook("x.xlsx", _ => { })], _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await new QuestionAnalysisService(_db, _exams).GetOpenEndedAnalysisAsync(_examId, _strangerId, Role)).Status);
        Assert.Null(await new LearningOutcomeService(_db, _exams, new CourseService(_db)).GetOutcomeSuccessAsync(_examId, _strangerId, Role));

        // Yabancının denemeleri kayıtlı notları değiştirmedi
        Assert.Equal(50, _db.ExamScores.AsNoTracking().Single(s => s.StudentNumber == "233011001").RawScore);
    }

    [Fact]
    public async Task Open_ended_operations_are_rejected_for_multiple_choice_exam()
    {
        Assert.Equal(ExamFileStatus.Invalid, (await _service.SaveQuestionsAsync(_mcExamId, 100, FivePoints, _ownerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Invalid, (await _service.SaveGradesAsync(_mcExamId, SampleGrades(), _ownerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Invalid, (await _service.CreateTemplateAsync(_mcExamId, _ownerId, Role)).Status);
        Assert.Empty(_db.ExamQuestions);
    }

    // ---------- Düzenleme modu (Görev 17) ----------

    [Fact]
    public async Task Completed_exam_locks_questions_and_list_but_grades_can_change_keeping_bonus()
    {
        await SaveSampleAsync();
        _db.ScoreAdjustments.Add(new ScoreAdjustment { ExamId = _examId, StudentNumber = "233011001", Bonus = 3 });
        await _db.Exams.Where(e => e.Id == _examId).ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, ExamStatus.Tamamlandi));
        await _db.SaveChangesAsync();

        // Soru sayısı / puanları ve sınıf listesi kilitli
        Assert.False((await _service.SaveQuestionsAsync(_examId, 100, [25, 25, 25, 25], _ownerId, Role)).Ok);
        Assert.False((await _service.SaveQuestionsAsync(_examId, 100, [30, 10, 20, 20, 20], _ownerId, Role)).Ok);
        Assert.Equal(5, await _db.ExamQuestions.CountAsync(q => q.ExamId == _examId));
        var list = Workbook("liste.xlsx", ws => { ws.Cell(1, 1).Value = "OGRENCINO"; ws.Cell(1, 2).Value = "ADSOYAD"; ws.Cell(2, 1).Value = "233011009"; ws.Cell(2, 2).Value = "Yeni"; });
        Assert.Equal(ExamFileStatus.Invalid, (await _service.UploadClassListAsync(_examId, [list], _ownerId, Role)).Status);

        // Öğrenci puanı değiştirilebilir; bonus korunur
        var grades = SampleGrades();
        grades[0] = Row("233011001", 20, 20, 20, 20, 0);
        Assert.True((await _service.SaveGradesAsync(_examId, grades, _ownerId, Role, "İtiraz sonrası düzeltme")).Ok);
        var scoring = new ScoringService(_db, _exams);
        var row = (await scoring.GetScoresAsync(_examId, _ownerId, Role)).Rows.Single(r => r.StudentNumber == "233011001");
        Assert.Equal(80m, row.RawScore);
        Assert.Equal(83m, row.AdjustedScore);
    }
}
