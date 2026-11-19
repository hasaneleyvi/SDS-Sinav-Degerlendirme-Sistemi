using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Örnek dosyalarla gerçek SQLite (bellekte) üzerinde eşleştirme ve puanlama.</summary>
public sealed class MatchingScoringIntegrationTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly ExamFileService _files;
    private readonly AnswerKeyService _keys;
    private readonly ScoringService _scoring;
    private readonly MatchingService _matching;
    private readonly int _examId;
    private readonly int _ownerId;
    private readonly int _strangerId;

    public MatchingScoringIntegrationTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var stranger = new User { Email = "b@test", FullName = "Yabancı", EmployeeNumber = "2", Role = Role, PasswordHash = "x" };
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
        _scoring = new ScoringService(_db, examService);
        _matching = new MatchingService(_db, examService, _scoring);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static ExamUploadFile Open(string name) =>
        new(name, File.OpenRead(Path.Combine(AppContext.BaseDirectory, "SampleFiles", name)));

    private Task<ExamFileUploadResult> UploadAsync(params string[] lists) =>
        _files.UploadAsync(_examId, Open("optik-ornek.txt"), lists.Select(Open).ToList(), _ownerId, Role);

    // Dosyadaki iki anahtar satırını A ve B anahtarı olarak kaydeder
    private async Task SaveKeysFromKeyLinesAsync()
    {
        var keyLines = await _db.OptikRecords.Where(r => r.IsKeyLine).OrderBy(r => r.LineNumber).ToListAsync();
        var settings = new AnswerKeySettings(100, 2, true, false);
        foreach (var line in keyLines)
        {
            var answers = line.Answers.Select(c => c.ToString()).ToList();
            var saved = await _keys.SaveBookletAsync(_examId, settings, line.Booklet, answers, null, _ownerId, Role);
            Assert.True(saved.Ok, string.Join("; ", saved.Errors));
        }
    }

    private Task<MatchingState> StateAsync() => _matching.GetStateAsync(_examId, _ownerId, Role);

    // ---- Örnek dosyalarla eşleştirme sayıları ----

    [Fact]
    public async Task Single_list_gives_36_matched_2_suggested_2_absent()
    {
        await UploadAsync("sinif-listesi-ornek.xlsx");

        var state = await StateAsync();

        Assert.Equal(38, state.Rows.Count);
        Assert.Equal(36, state.MatchedCount);
        Assert.Equal(2, state.SuggestedCount);
        Assert.Equal(0, state.UnmatchedCount);
        Assert.Equal(0, state.DuplicateCount);
        Assert.Equal(["233011008", "233011029"], state.Absent.Select(a => a.StudentNumber));
        var suggestions = state.Rows.Where(r => r.Status == MatchRowStatus.Suggested).Select(r => (r.OptikNo, r.ListNo));
        Assert.Equal([("033011017", "233011017"), ("933011033", "233011033")], suggestions);
        Assert.False(state.CanComplete);
    }

    [Fact]
    public async Task Merged_lists_give_36_matched_2_suggested_7_absent()
    {
        await UploadAsync("sinif-listesi-ornek.xlsx", "sinif-listesi-2.xlsx");

        var state = await StateAsync();

        Assert.Equal(36, state.MatchedCount);
        Assert.Equal(2, state.SuggestedCount);
        Assert.Equal(0, state.UnmatchedCount);
        Assert.Equal(7, state.Absent.Count);
    }

    [Fact]
    public async Task Key_lines_are_never_matched()
    {
        await UploadAsync("sinif-listesi-ornek.xlsx");

        await StateAsync();

        var keyIds = await _db.OptikRecords.Where(r => r.IsKeyLine).Select(r => r.Id).ToListAsync();
        Assert.DoesNotContain(_db.StudentMatches, m => keyIds.Contains(m.OptikRecordId));
    }

    [Fact]
    public async Task Saved_matches_are_loaded_again_without_rerunning()
    {
        await UploadAsync("sinif-listesi-ornek.xlsx");
        var first = await StateAsync();
        var rejected = first.Rows.First(r => r.Status == MatchRowStatus.Suggested).OptikRecordId;
        await _matching.RejectSuggestionAsync(_examId, rejected, _ownerId, Role);

        var second = await StateAsync();

        Assert.Equal(38, await _db.StudentMatches.CountAsync() + 1);
        Assert.Equal(MatchRowStatus.Unmatched, second.Rows.Single(r => r.OptikRecordId == rejected).Status);
        Assert.Equal(1, second.SuggestedCount);
        Assert.Equal(3, second.Absent.Count); // reddedilen önerinin öğrencisi "Girmedi" oldu
    }

    // ---- Örnek anahtar satırlarının puanı ----

    [Fact]
    public async Task Key_lines_score_100_with_their_own_booklet_key()
    {
        await UploadAsync("sinif-listesi-ornek.xlsx");
        await SaveKeysFromKeyLinesAsync();
        var keys = (await _keys.GetStateAsync(_examId, _ownerId, Role)).Keys;
        var keyLines = await _db.OptikRecords.Where(r => r.IsKeyLine).OrderBy(r => r.LineNumber).ToListAsync();

        Assert.Equal(["A", "B"], keyLines.Select(k => k.Booklet));
        foreach (var line in keyLines)
        {
            var result = ScoringService.Score(line.Booklet, line.Answers, keys, 2, 100);
            Assert.Equal(100m, result.RawScore);
            Assert.Equal(25, result.CorrectCount);
        }
    }

    // ---- Tamamlama ve puanlama akışı ----

    [Fact]
    public async Task Complete_is_blocked_while_suggestions_are_pending()
    {
        await UploadAsync("sinif-listesi-ornek.xlsx");
        await SaveKeysFromKeyLinesAsync();

        var result = await _matching.CompleteAsync(_examId, _ownerId, Role);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Empty(_db.ExamScores);
    }

    [Fact]
    public async Task Complete_scores_every_listed_student_and_moves_to_step_4()
    {
        await UploadAsync("sinif-listesi-ornek.xlsx");
        await SaveKeysFromKeyLinesAsync();
        await StateAsync();
        await _matching.AcceptSuggestionsAsync(_examId, null, _ownerId, Role);

        var result = await _matching.CompleteAsync(_examId, _ownerId, Role);
        var again = await _scoring.ScoreExamAsync(_examId, _ownerId, Role); // tekrar çalıştırılabilir

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        Assert.Equal(38, again.AttendedCount);
        Assert.Equal(2, again.AbsentCount);
        Assert.Equal(0, again.WarningCount);
        var scores = await _db.ExamScores.ToListAsync();
        Assert.Equal(40, scores.Count);
        Assert.All(scores.Where(s => !s.Attended), s => Assert.Null(s.RawScore));
        Assert.All(scores.Where(s => s.Attended), s => Assert.InRange(s.RawScore!.Value, 0m, 100m));
        Assert.All(scores.Where(s => s.Attended), s => Assert.Equal(25, s.CorrectCount + s.WrongCount + s.BlankCount));
        Assert.True(scores.Single(s => s.StudentNumber == "233011017").Attended); // kabul edilen öneri
        Assert.Equal(4, (await _db.Exams.SingleAsync()).CurrentStep);
    }

    [Fact]
    public async Task Ignored_row_allows_complete_and_is_not_scored()
    {
        await UploadAsync("sinif-listesi-ornek.xlsx");
        await SaveKeysFromKeyLinesAsync();
        var state = await StateAsync();
        var suggestions = state.Rows.Where(r => r.Status == MatchRowStatus.Suggested).ToList();
        await _matching.AcceptSuggestionsAsync(_examId, [suggestions[0].OptikRecordId], _ownerId, Role);
        await _matching.RejectSuggestionAsync(_examId, suggestions[1].OptikRecordId, _ownerId, Role);
        Assert.False((await StateAsync()).CanComplete);

        await _matching.SetIgnoredAsync(_examId, suggestions[1].OptikRecordId, true, _ownerId, Role);
        var result = await _matching.CompleteAsync(_examId, _ownerId, Role);

        Assert.True(result.Ok);
        Assert.Equal(37, result.AttendedCount);
        Assert.DoesNotContain(_db.ExamScores, s => s.OptikRecordId == suggestions[1].OptikRecordId);
    }

    [Fact]
    public async Task Reupload_clears_matches_and_scores_key_change_clears_only_scores()
    {
        await UploadAsync("sinif-listesi-ornek.xlsx");
        await SaveKeysFromKeyLinesAsync();
        await StateAsync();
        await _matching.AcceptSuggestionsAsync(_examId, null, _ownerId, Role);
        await _matching.CompleteAsync(_examId, _ownerId, Role);

        await SaveKeysFromKeyLinesAsync();
        Assert.Empty(_db.ExamScores);
        Assert.Equal(38, await _db.StudentMatches.CountAsync());

        await _scoring.ScoreExamAsync(_examId, _ownerId, Role);
        await UploadAsync("sinif-listesi-ornek.xlsx");
        Assert.Empty(_db.ExamScores);
        Assert.Empty(_db.StudentMatches);
    }

    // ---- Not Düzenleme: puan tablosu, istatistik ve OBİS Excel ----

    private async Task ScoreSampleAsync()
    {
        await UploadAsync("sinif-listesi-ornek.xlsx");
        await SaveKeysFromKeyLinesAsync();
        await StateAsync();
        await _matching.AcceptSuggestionsAsync(_examId, null, _ownerId, Role);
        Assert.True((await _matching.CompleteAsync(_examId, _ownerId, Role)).Ok);
    }

    [Fact]
    public async Task Score_rows_follow_class_list_and_statistics_use_only_attended()
    {
        await ScoreSampleAsync();

        var result = await _scoring.GetScoresAsync(_examId, _ownerId, Role);
        var stats = new StatisticsService().Calculate(await _db.ExamScores.ToListAsync());

        Assert.True(result.Ok);
        Assert.Equal(40, result.Rows.Count);
        Assert.Equal(await _db.ClassListEntries.OrderBy(c => c.Id).Select(c => c.StudentNumber).ToListAsync(),
            result.Rows.Select(r => r.StudentNumber));
        Assert.All(result.Rows.Where(r => !r.Attended), r => Assert.Null(r.RawScore));
        Assert.Equal(38, stats.Count);
        Assert.InRange(stats.Mean, stats.Min, stats.Max);
    }

    [Fact]
    public async Task Obis_export_has_every_listed_student_and_blank_for_absent()
    {
        await ScoreSampleAsync();
        var excel = new ExcelExportService(_scoring);

        var file = await excel.ExportObisAsync(_examId, _ownerId, Role);

        Assert.True(file.Ok);
        Assert.Equal("SinavSonuclari_1_AraSinav.xlsx", file.FileName);
        var sheet = new ClosedXML.Excel.XLWorkbook(new MemoryStream(file.Content)).Worksheet(1);
        Assert.Equal(41, sheet.LastRowUsed()!.RowNumber());
        var absentRow = sheet.RowsUsed().Single(r => r.Cell(1).GetString() == "233011008");
        Assert.True(absentRow.Cell(3).IsEmpty());
        Assert.Equal(ExamFileStatus.Forbidden, (await excel.ExportObisAsync(_examId, _strangerId, Role)).Status);
    }

    // ---- Soru analizi ----

    [Fact]
    public async Task Question_analysis_counts_each_booklet_separately_with_only_attended()
    {
        await ScoreSampleAsync();
        var analysis = new QuestionAnalysisService(_db, new ExamService(_db, new CourseService(_db)));

        var result = await analysis.GetAnalysisAsync(_examId, _ownerId, Role);

        Assert.True(result.Ok);
        Assert.Equal(["A", "B"], result.Booklets.Select(b => b.Booklet));
        var scores = await _db.ExamScores.ToListAsync();
        foreach (var booklet in result.Booklets)
        {
            // Sadece giren öğrenciler; girmeyen 2 öğrenci ve anahtar satırları sayılmaz
            Assert.Equal(scores.Count(s => s.Attended && s.Booklet == booklet.Booklet), booklet.StudentCount);
            Assert.Equal(25, booklet.Questions.Count);
            Assert.All(booklet.Questions, q => Assert.Equal(booklet.StudentCount, q.CorrectCount + q.WrongCount + q.BlankCount));
            // Puanlamadaki toplam doğru sayısıyla tutarlı
            Assert.Equal(scores.Where(s => s.Booklet == booklet.Booklet).Sum(s => s.CorrectCount),
                booklet.Questions.Sum(q => q.CorrectCount));
            Assert.Equal(3, booklet.Hardest.Count);
        }
        Assert.Equal(38, result.Booklets.Sum(b => b.StudentCount));
        Assert.Equal(ExamFileStatus.Forbidden, (await analysis.GetAnalysisAsync(_examId, _strangerId, Role)).Status);
    }

    [Fact]
    public async Task Question_analysis_excludes_ignored_rows()
    {
        await UploadAsync("sinif-listesi-ornek.xlsx");
        await SaveKeysFromKeyLinesAsync();
        var state = await StateAsync();
        var suggestions = state.Rows.Where(r => r.Status == MatchRowStatus.Suggested).ToList();
        await _matching.AcceptSuggestionsAsync(_examId, [suggestions[0].OptikRecordId], _ownerId, Role);
        await _matching.RejectSuggestionAsync(_examId, suggestions[1].OptikRecordId, _ownerId, Role);
        await _matching.SetIgnoredAsync(_examId, suggestions[1].OptikRecordId, true, _ownerId, Role);
        Assert.True((await _matching.CompleteAsync(_examId, _ownerId, Role)).Ok);
        var analysis = new QuestionAnalysisService(_db, new ExamService(_db, new CourseService(_db)));

        var result = await analysis.GetAnalysisAsync(_examId, _ownerId, Role);

        Assert.Equal(37, result.Booklets.Sum(b => b.StudentCount));
    }

    [Fact]
    public async Task Settings_are_saved_before_any_booklet_and_locked_after()
    {
        await UploadAsync("sinif-listesi-ornek.xlsx");

        var saved = await _keys.SaveSettingsAsync(_examId, new AnswerKeySettings(100, 2, false, false), _ownerId, Role);
        var settings = (await _keys.GetStateAsync(_examId, _ownerId, Role)).Settings;
        await SaveKeysFromKeyLinesAsync();
        var locked = await _keys.SaveSettingsAsync(_examId, new AnswerKeySettings(50, 1, true, false), _ownerId, Role);

        Assert.True(saved.Ok);
        Assert.Equal(new AnswerKeySettings(100, 2, false, false), settings);
        Assert.Equal(ExamFileStatus.Invalid, locked.Status);
        Assert.Equal(ExamFileStatus.Forbidden,
            (await _keys.SaveSettingsAsync(_examId, settings, _strangerId, Role)).Status);
    }

    // ---- Manuel eşleştirme (Adım 3) ----

    // Bir öneri reddedilir: satırı eşleşmeyen optik, öğrencisi "Girmedi" olur
    private async Task<(MatchingState State, MatchRow Rejected)> RejectOneSuggestionAsync()
    {
        await UploadAsync("sinif-listesi-ornek.xlsx");
        await SaveKeysFromKeyLinesAsync();
        var suggestions = (await StateAsync()).Rows.Where(r => r.Status == MatchRowStatus.Suggested).ToList();
        await _matching.AcceptSuggestionsAsync(_examId, [suggestions[1].OptikRecordId], _ownerId, Role);
        await _matching.RejectSuggestionAsync(_examId, suggestions[0].OptikRecordId, _ownerId, Role);
        return (await StateAsync(), suggestions[0]);
    }

    [Fact]
    public async Task Manual_match_is_saved_and_scored_on_next()
    {
        var (state, rejected) = await RejectOneSuggestionAsync();
        var draft = new MatchingDraft(state);
        Assert.False(draft.AllProcessed);
        Assert.True(draft.Match(rejected.OptikRecordId, "233011017"));
        Assert.True(draft.AllProcessed);

        var saved = await _matching.SaveDecisionsAsync(_examId, draft.ToDecisions(), _ownerId, Role);
        var result = await _matching.CompleteAsync(_examId, _ownerId, Role);

        Assert.Equal(ExamFileStatus.Ok, saved);
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var match = await _db.StudentMatches.SingleAsync(m => m.OptikRecordId == rejected.OptikRecordId);
        Assert.Equal((MatchMethod.Manual, true, "233011017"), (match.Method, match.Confirmed, match.StudentNumber));
        Assert.Equal(MatchDisplayStatus.Manual,
            new MatchingDraft(await StateAsync()).Overview().Single(r => r.OptikNo == "033011017").Status);
        Assert.True((await _db.ExamScores.SingleAsync(s => s.StudentNumber == "233011017")).Attended);
        Assert.Equal((38, 2), (result.AttendedCount, result.AbsentCount));
    }

    [Fact]
    public async Task Absent_students_get_blank_score_and_stay_out_of_statistics()
    {
        var (state, rejected) = await RejectOneSuggestionAsync();
        var draft = new MatchingDraft(state);
        draft.Ignore([rejected.OptikRecordId]);
        Assert.Equal(["233011008", "233011017", "233011029"], draft.UnmatchedStudents.Select(s => s.StudentNumber));

        await _matching.SaveDecisionsAsync(_examId, draft.ToDecisions(), _ownerId, Role);
        var result = await _matching.CompleteAsync(_examId, _ownerId, Role);
        var scores = await _db.ExamScores.ToListAsync();

        Assert.True(result.Ok);
        Assert.Equal(3, result.AbsentCount);
        Assert.All(scores.Where(s => draft.UnmatchedStudents.Any(a => a.StudentNumber == s.StudentNumber)),
            s => Assert.Equal((false, (decimal?)null), (s.Attended, s.RawScore)));
        Assert.Equal(37, new StatisticsService().Calculate(scores).Count);
        Assert.True((await _db.OptikRecords.SingleAsync(r => r.Id == rejected.OptikRecordId)).IsIgnored);
    }

    [Fact]
    public async Task Unignore_is_saved_and_blocks_complete_until_processed()
    {
        var (_, rejected) = await RejectOneSuggestionAsync();
        await _matching.SetIgnoredAsync(_examId, rejected.OptikRecordId, true, _ownerId, Role);
        var draft = new MatchingDraft(await StateAsync());
        Assert.True(draft.AllProcessed);
        draft.Unignore(rejected.OptikRecordId);

        await _matching.SaveDecisionsAsync(_examId, draft.ToDecisions(), _ownerId, Role);
        var result = await _matching.CompleteAsync(_examId, _ownerId, Role);

        Assert.False((await _db.OptikRecords.SingleAsync(r => r.Id == rejected.OptikRecordId)).IsIgnored);
        Assert.Equal(ExamFileStatus.Invalid, result.Status);   // işlenmemiş kayıt varken puanlama yok
        Assert.Empty(_db.ExamScores);
    }

    [Fact]
    public async Task Server_rejects_matching_an_already_matched_student_or_row()
    {
        var (state, rejected) = await RejectOneSuggestionAsync();
        var matchedRow = state.Rows.First(r => r.Status == MatchRowStatus.Matched);
        var before = await _db.StudentMatches.CountAsync();

        // Eşleşmiş öğrenci, eşleşmiş satır, aynı öğrenci iki kez, aynı satır hem eşleştirilip hem göz ardı
        ManualDecisions[] invalid =
        [
            new([new(rejected.OptikRecordId, matchedRow.ListNo!)], [], []),
            new([new(matchedRow.OptikRecordId, "233011017")], [], []),
            new([new(rejected.OptikRecordId, "233011017"), new(rejected.OptikRecordId, "233011008")], [], []),
            new([new(rejected.OptikRecordId, "233011017")], [rejected.OptikRecordId], []),
            new([new(rejected.OptikRecordId, "999999999")], [], [])
        ];
        foreach (var decisions in invalid)
            Assert.Equal(ExamFileStatus.Invalid, await _matching.SaveDecisionsAsync(_examId, decisions, _ownerId, Role));

        Assert.Equal(before, await _db.StudentMatches.CountAsync());
        Assert.False((await _db.OptikRecords.SingleAsync(r => r.Id == rejected.OptikRecordId)).IsIgnored);
    }

    [Fact]
    public async Task Stranger_cannot_save_manual_decisions()
    {
        var (_, rejected) = await RejectOneSuggestionAsync();
        var decisions = new ManualDecisions([new(rejected.OptikRecordId, "233011017")], [], []);

        Assert.Equal(ExamFileStatus.Forbidden, await _matching.SaveDecisionsAsync(_examId, decisions, _strangerId, Role));
        Assert.DoesNotContain(_db.StudentMatches, m => m.OptikRecordId == rejected.OptikRecordId);
    }

    [Fact]
    public async Task Stranger_cannot_read_or_change_matching()
    {
        await UploadAsync("sinif-listesi-ornek.xlsx");
        var state = await StateAsync();
        var suggestion = state.Rows.First(r => r.Status == MatchRowStatus.Suggested).OptikRecordId;

        Assert.Equal(ExamFileStatus.Forbidden, (await _matching.GetStateAsync(_examId, _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, await _matching.AcceptSuggestionsAsync(_examId, null, _strangerId, Role));
        Assert.Equal(ExamFileStatus.Forbidden, await _matching.RejectSuggestionAsync(_examId, suggestion, _strangerId, Role));
        Assert.Equal(ExamFileStatus.Forbidden, (await _matching.CompleteAsync(_examId, _strangerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await _scoring.ScoreExamAsync(_examId, _strangerId, Role)).Status);
        Assert.Equal(2, await _db.StudentMatches.CountAsync(m => !m.Confirmed));
    }
}
