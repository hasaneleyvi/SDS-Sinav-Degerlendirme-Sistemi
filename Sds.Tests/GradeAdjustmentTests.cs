using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Bonus, manuel düzeltme ve proje notu: gerçek SQLite (bellekte) üzerinde.</summary>
public sealed class GradeAdjustmentTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    // Görev 33 (Not 28): elle yapılan not değişikliğinde taslakta da gerekçe zorunlu
    private const string R = "Test gerekçesi";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly GradeAdjustmentService _service;
    private readonly ScoringService _scoring;
    private readonly int _examId;
    private readonly int _ownerId;
    private readonly int _strangerId;

    // 233011001-233011040 sınıf listesinde; 233011008 ve 233011029 sınava girmedi.
    // Girenlerin ham puanı: 233011001 → 50, 233011002 → 60, diğerleri 70; 233011003 → 98.
    private static readonly HashSet<string> AbsentNumbers = ["233011008", "233011029"];

    private static decimal RawFor(string number) => number switch
    {
        "233011001" => 50,
        "233011002" => 60,
        "233011003" => 98,
        _ => 70
    };

    public GradeAdjustmentTests()
    {
        _connection.Open();
        _db = NewContext();
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var stranger = new User { Email = "b@test", FullName = "Yabancı", EmployeeNumber = "2", Role = Role, PasswordHash = "x" };
        var dept = TestDepartments.New();
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 3, Department = dept };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var exam = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(owner, stranger, exam);
        _db.SaveChanges();
        _examId = exam.Id;
        _ownerId = owner.Id;
        _strangerId = stranger.Id;

        for (var i = 1; i <= 40; i++)
        {
            var number = (233011000 + i).ToString();
            _db.ClassListEntries.Add(new ClassListEntry { ExamId = _examId, StudentNumber = number, FullName = $"Öğrenci {i}" });
            var attended = !AbsentNumbers.Contains(number);
            _db.ExamScores.Add(new ExamScore
            {
                ExamId = _examId, StudentNumber = number, Attended = attended,
                Booklet = attended ? "A" : null, RawScore = attended ? RawFor(number) : null
            });
        }
        _db.SaveChanges();

        var examService = new ExamService(_db, new CourseService(_db));
        _service = new GradeAdjustmentService(_db, examService, new ClassListReader());
        _scoring = new ScoringService(_db, examService);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private async Task<Dictionary<string, ScoreRow>> RowsAsync()
    {
        var result = await _scoring.GetScoresAsync(_examId, _ownerId, Role);
        Assert.True(result.Ok);
        return result.Rows.ToDictionary(r => r.StudentNumber);
    }

    private static ExamUploadFile SampleProjectFile() =>
        new("proje-notlari-ornek.xlsx", File.OpenRead(TestSamples.File("proje-notlari-ornek.xlsx")));

    private static ExamUploadFile ProjectFile(params (string No, object Score)[] rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Notlar");
        ws.Cell(1, 1).Value = "OGRENCINO";
        ws.Cell(1, 2).Value = "ADSOYAD";
        ws.Cell(1, 3).Value = "SINAVNOTU";
        for (var i = 0; i < rows.Length; i++)
        {
            ws.Cell(i + 2, 1).SetValue(rows[i].No);
            ws.Cell(i + 2, 2).SetValue("Ad Soyad");
            ws.Cell(i + 2, 3).Value = XLCellValue.FromObject(rows[i].Score);
        }
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return new ExamUploadFile("proje.xlsx", ms);
    }

    // --- Bonus ---

    [Fact]
    public async Task Bonus_for_all_applies_to_attended_only()
    {
        var result = await _service.AddBonusAsync(_examId, 5, null, _ownerId, Role, R);

        Assert.True(result.Ok);
        Assert.Equal(38, result.AffectedCount);
        var rows = await RowsAsync();
        Assert.Equal(55m, rows["233011001"].DisplayScore);
        Assert.Equal(5m, rows["233011001"].Bonus);
        Assert.Equal(100m, rows["233011003"].DisplayScore); // 98 + 5 → 100 sınırı
        Assert.Null(rows["233011008"].DisplayScore);
        Assert.Equal(0m, rows["233011008"].Bonus);
        Assert.False(await _db.ScoreAdjustments.AnyAsync(a => AbsentNumbers.Contains(a.StudentNumber)));
    }

    [Fact]
    public async Task Bonus_for_selected_students_only()
    {
        var result = await _service.AddBonusAsync(_examId, 10, ["233011001", "233011002"], _ownerId, Role, R);

        Assert.Equal(2, result.AffectedCount);
        var rows = await RowsAsync();
        Assert.Equal(60m, rows["233011001"].DisplayScore);
        Assert.Equal(70m, rows["233011002"].DisplayScore);
        Assert.Equal(70m, rows["233011004"].DisplayScore);
    }

    /// <summary>Görev 41-C (madde 7): bonus nihai notu 100'ün üstüne çıkaramaz; sınır uygulanırsa açık mesaj.</summary>
    [Fact]
    public async Task Gorev41C_bonus_never_exceeds_100_and_tells_why()
    {
        var capped = await _service.AddBonusAsync(_examId, 5, ["233011003", "233011001"], _ownerId, Role, R);   // 98 + 5, 50 + 5
        Assert.True(capped.Ok);
        Assert.Equal("1 öğrencinin notu 100'ü aşacağı için 100 ile sınırlandı (bonus nihai notu 100'ün üstüne çıkaramaz).", capped.Info);
        var rows = await RowsAsync();
        Assert.Equal(100m, rows["233011003"].DisplayScore);
        Assert.Equal(55m, rows["233011001"].DisplayScore);
        Assert.Contains(await _db.AuditLogs.Select(a => a.Description).ToListAsync(), d => d.Contains("ile sınırlandı"));

        // Sınır yoksa mesaj yok
        Assert.Null((await _service.AddBonusAsync(_examId, 1, ["233011001"], _ownerId, Role, R)).Info);
        Assert.All((await RowsAsync()).Values, r => Assert.True(r.DisplayScore is null or <= 100m));
    }

    [Fact]
    public async Task Bonus_for_selected_absent_student_is_not_applied()
    {
        var result = await _service.AddBonusAsync(_examId, 10, ["233011008"], _ownerId, Role, R);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Empty(await _db.ScoreAdjustments.ToListAsync());
    }

    [Fact]
    public async Task Bonuses_accumulate_and_negative_bonus_is_allowed()
    {
        await _service.AddBonusAsync(_examId, 5, ["233011001"], _ownerId, Role, R);
        await _service.AddBonusAsync(_examId, -2, ["233011001"], _ownerId, Role, R);

        var row = (await RowsAsync())["233011001"];
        Assert.Equal(3m, row.Bonus);
        Assert.Equal(53m, row.DisplayScore);
    }

    [Fact]
    public async Task Zero_bonus_is_rejected()
    {
        var result = await _service.AddBonusAsync(_examId, 0, null, _ownerId, Role, R);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
    }

    [Fact]
    public async Task Remove_bonus_then_add_again_starts_from_zero()
    {
        await _service.AddBonusAsync(_examId, 5, null, _ownerId, Role, R);
        var removed = await _service.RemoveBonusAsync(_examId, null, _ownerId, Role, R);
        await _service.AddBonusAsync(_examId, 3, ["233011001"], _ownerId, Role, R);

        Assert.Equal(38, removed.AffectedCount);
        var rows = await RowsAsync();
        Assert.Equal(53m, rows["233011001"].DisplayScore);
        Assert.Equal(60m, rows["233011002"].DisplayScore);
    }

    [Fact]
    public async Task Remove_bonus_for_selected_keeps_others()
    {
        await _service.AddBonusAsync(_examId, 5, null, _ownerId, Role, R);
        await _service.RemoveBonusAsync(_examId, ["233011001"], _ownerId, Role, R);

        var rows = await RowsAsync();
        Assert.Equal(50m, rows["233011001"].DisplayScore);
        Assert.Equal(65m, rows["233011002"].DisplayScore);
    }

    // --- Manuel düzeltme ---

    [Fact]
    public async Task Manual_score_overrides_bonus_and_reset_restores_it()
    {
        await _service.AddBonusAsync(_examId, 5, null, _ownerId, Role, R);
        var set = await _service.SetManualScoreAsync(_examId, "233011001", 80, "  İtiraz: 12. soru  ", _ownerId, Role, R);

        Assert.True(set.Ok);
        var row = (await RowsAsync())["233011001"];
        Assert.Equal(80m, row.DisplayScore);
        Assert.Equal(80m, row.ManualScore);
        Assert.Equal("İtiraz: 12. soru", row.ManualNote);

        await _service.ResetManualScoreAsync(_examId, "233011001", _ownerId, Role, R);
        row = (await RowsAsync())["233011001"];
        Assert.Null(row.ManualScore);
        Assert.Null(row.ManualNote);
        Assert.Equal(55m, row.DisplayScore);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100.5)]
    public async Task Manual_score_out_of_range_is_rejected(decimal score)
    {
        var result = await _service.SetManualScoreAsync(_examId, "233011001", score, null, _ownerId, Role, R);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
    }

    [Fact]
    public async Task Manual_score_for_absent_student_is_rejected()
    {
        var result = await _service.SetManualScoreAsync(_examId, "233011008", 50, null, _ownerId, Role, R);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Null((await RowsAsync())["233011008"].DisplayScore);
    }

    // --- Proje notu ---

    [Fact]
    public async Task Sample_project_file_reports_unmatched_and_missing_students()
    {
        var result = await _service.ImportProjectScoresAsync(_examId, SampleProjectFile(), 80, 20, _ownerId, Role, R);

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        Assert.Equal(39, result.ImportedCount);
        Assert.Equal("233011099", Assert.Single(result.Unmatched).StudentNumber);
        Assert.Equal(["233011015"], result.MissingStudents);

        var scores = await RowsAsync();
        var missing = scores["233011015"];
        Assert.True(missing.ProjectMissing);
        Assert.Equal(56m, missing.DisplayScore); // 70 × 0,8 + 0 × 0,2
        Assert.False(scores["233011001"].ProjectMissing);
        Assert.Null(scores["233011008"].DisplayScore); // girmedi: proje uygulanmaz
        Assert.False(scores["233011008"].ProjectMissing);
    }

    [Fact]
    public async Task Project_score_is_weighted_with_bonus_and_exam_ratio()
    {
        await _service.AddBonusAsync(_examId, 10, ["233011001"], _ownerId, Role, R);
        var result = await _service.ImportProjectScoresAsync(_examId, ProjectFile(("233011001", 90), ("233011002", "85,5")), 70, 30, _ownerId, Role, R);

        Assert.True(result.Ok);
        var page = await _scoring.GetScoresAsync(_examId, _ownerId, Role);
        Assert.Equal(new ProjectWeights(70, 30), page.Project);
        var rows = page.Rows.ToDictionary(r => r.StudentNumber);
        Assert.Equal(69m, rows["233011001"].DisplayScore);    // 60 × 0,7 + 90 × 0,3 = 42 + 27
        Assert.Equal(67.65m, rows["233011002"].DisplayScore); // 60 × 0,7 + 85,5 × 0,3 = 42 + 25,65
        Assert.Equal(85.5m, rows["233011002"].ProjectScore);
    }

    [Theory]
    [InlineData(70, 20)]
    [InlineData(90, 20)]
    public async Task Weights_not_summing_to_100_are_rejected(int examPercent, int projectPercent)
    {
        var result = await _service.ImportProjectScoresAsync(_examId, SampleProjectFile(), examPercent, projectPercent, _ownerId, Role, R);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Contains("100", Assert.Single(result.Errors));
        Assert.Null((await _db.Exams.AsNoTracking().FirstAsync()).ProjectWeightPercent);
    }

    [Fact]
    public async Task Invalid_and_out_of_range_project_scores_are_skipped_with_warning()
    {
        var result = await _service.ImportProjectScoresAsync(_examId,
            ProjectFile(("233011001", 90), ("233011002", "abc"), ("233011003", 120)), 80, 20, _ownerId, Role, R);

        Assert.True(result.Ok);
        Assert.Equal(1, result.ImportedCount);
        Assert.Equal(2, result.Warnings.Count);
    }

    [Fact]
    public async Task File_without_any_matching_student_is_rejected()
    {
        var result = await _service.ImportProjectScoresAsync(_examId, ProjectFile(("999999999", 90)), 80, 20, _ownerId, Role, R);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Single(result.Unmatched);
    }

    [Fact]
    public async Task New_project_file_replaces_previous_scores()
    {
        await _service.ImportProjectScoresAsync(_examId, ProjectFile(("233011001", 90), ("233011002", 80)), 80, 20, _ownerId, Role, R);
        await _service.ImportProjectScoresAsync(_examId, ProjectFile(("233011001", 40)), 80, 20, _ownerId, Role, R);

        var rows = await RowsAsync();
        Assert.Equal(40m, rows["233011001"].ProjectScore);
        Assert.Null(rows["233011002"].ProjectScore);
        Assert.True(rows["233011002"].ProjectMissing);
    }

    [Fact]
    public async Task Remove_project_restores_exam_score()
    {
        await _service.ImportProjectScoresAsync(_examId, SampleProjectFile(), 80, 20, _ownerId, Role, R);
        var removed = await _service.RemoveProjectScoresAsync(_examId, _ownerId, Role, R);

        Assert.True(removed.Ok);
        var page = await _scoring.GetScoresAsync(_examId, _ownerId, Role);
        Assert.Null(page.Project);
        var row = page.Rows.Single(r => r.StudentNumber == "233011015");
        Assert.False(row.ProjectMissing);
        Assert.Equal(70m, row.DisplayScore);
    }

    // --- Kalıcılık, Excel, yetki ---

    [Fact]
    public async Task Adjustments_survive_new_context_and_rescoring()
    {
        await _service.AddBonusAsync(_examId, 5, ["233011001"], _ownerId, Role, R);
        await _service.SetManualScoreAsync(_examId, "233011002", 90, null, _ownerId, Role, R);

        // Yeni DbContext = sayfa yenilendi / uygulama yeniden başladı
        using var db = NewContext();
        var scoring = new ScoringService(db, new ExamService(db, new CourseService(db)));
        var rows = (await scoring.GetScoresAsync(_examId, _ownerId, Role)).Rows.ToDictionary(r => r.StudentNumber);
        Assert.Equal(55m, rows["233011001"].DisplayScore);
        Assert.Equal(90m, rows["233011002"].DisplayScore);
    }

    [Fact]
    public async Task Obis_export_uses_adjusted_score()
    {
        await _service.AddBonusAsync(_examId, 5, ["233011001"], _ownerId, Role, R);
        var file = await new ExcelExportService(_scoring).ExportObisAsync(_examId, _ownerId, Role);

        var sheet = new XLWorkbook(new MemoryStream(file.Content)).Worksheet(1);
        Assert.Equal("233011001", sheet.Cell(2, 1).GetString());
        Assert.Equal(55, sheet.Cell(2, 3).GetDouble());
    }

    [Fact]
    public async Task Stranger_cannot_change_anything()
    {
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.AddBonusAsync(_examId, 5, null, _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.RemoveBonusAsync(_examId, null, _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.SetManualScoreAsync(_examId, "233011001", 90, null, _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.ResetManualScoreAsync(_examId, "233011001", _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.ImportProjectScoresAsync(_examId, SampleProjectFile(), 80, 20, _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _service.RemoveProjectScoresAsync(_examId, _strangerId, Role)).Status);

        Assert.Empty(await _db.ScoreAdjustments.ToListAsync());
        Assert.Null((await _db.Exams.AsNoTracking().FirstAsync()).ProjectWeightPercent);
    }

    [Fact]
    public async Task Missing_exam_returns_not_found()
    {
        var result = await _service.AddBonusAsync(9999, 5, null, _ownerId, Role, R);

        Assert.Equal(ExamFileStatus.NotFound, result.Status);
    }
}
