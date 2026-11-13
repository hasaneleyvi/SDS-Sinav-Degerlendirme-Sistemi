using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Sınav Başarı Analiz Raporu. Yeni hesap yazmaz; StatisticsService, QuestionAnalysisService.Analyze,
/// AnalyzeOpenEnded ve LearningOutcomeService.GetOutcomeSuccessAsync sonuçlarını birleştirir.
/// Tek yeni iş: B/C/D kitapçığı cevaplarını kitapçık eşleştirmesiyle A sırasına çevirmek.
/// </summary>
public class ExamReportService(
    AppDbContext db,
    IExamService examService,
    IScoringService scoring,
    IStatisticsService statistics,
    IQuestionAnalysisService questionAnalysis,
    ILearningOutcomeService outcomes) : IExamReportService
{
    /// <summary>"En Çok Yanlış Yapılan Sorular" listesindeki soru sayısı.</summary>
    public const int MostMissedCount = 5;

    // ---------- Veritabanısız yardımcılar (testlerde doğrudan kullanılır) ----------

    /// <summary>
    /// Öğrencinin cevap dizisini A kitapçığı sırasına çevirir: sonuçtaki (a-1). karakter, öğrencinin
    /// A'daki a. sorunun kendi kitapçığındaki karşılığına verdiği cevaptır (boş = ' ').
    /// A kitapçığı aynen döner; eşleştirmesi olmayan kitapçık için null (öğrenci sayılmaz).
    /// </summary>
    public static string? ToAOrder(string booklet, string answers, IReadOnlyDictionary<string, Dictionary<int, int>> map, int questionCount)
    {
        var letter = (booklet ?? string.Empty).Trim().ToUpperInvariant();
        if (letter == "A")
            return answers;
        if (!map.ContainsKey(letter))
            return null;

        var result = new char[questionCount];
        for (var a = 1; a <= questionCount; a++)
        {
            var mark = LearningOutcomeService.FromAQuestionNo(map, letter, a) is int questionNo
                ? ScoringService.AnswerAt(answers, questionNo)
                : null;
            result[a - 1] = mark ?? ' ';
        }
        return new string(result);
    }

    /// <summary>
    /// Tüm kitapçıkları A'ya göre birleştirip mevcut soru analizini (QuestionAnalysisService.Analyze)
    /// A anahtarıyla çalıştırır. İptal bilgisi A anahtarından gelir.
    /// </summary>
    public static BookletAnalysis AnalyzeMerged(
        IReadOnlyDictionary<string, List<AnswerKeyQuestion>> keys,
        IReadOnlyDictionary<string, Dictionary<int, int>> map,
        IEnumerable<StudentAnswers> students)
    {
        var keyA = keys.TryGetValue("A", out var k) ? k : [];
        var questionCount = keyA.Count == 0 ? 0 : keyA.Max(q => q.QuestionNo);
        var answers = students
            .Select(s => ToAOrder(s.Booklet, s.Answers, map, questionCount))
            .OfType<string>()
            .ToList();
        return QuestionAnalysisService.Analyze("A", keyA, answers);
    }

    /// <summary>
    /// Soru bazlı başarı (çoktan seçmeli, A numarasıyla). Doğru sayısı çıktı başarısıyla AYNI kuraldan
    /// gelir (LearningOutcomeService.ResultForAQuestion: öğrencinin kendi kitapçığı ve kendi anahtarı).
    /// Oran = doğru / değerlendirilen öğrenci. İptal edilen sorunun oranı yok.
    /// En çok seçilen yanlış şık, A'ya göre birleştirilmiş şık dağılımından (merged) alınır.
    /// </summary>
    public static List<QuestionSuccess> CalculateQuestionSuccess(
        IReadOnlyDictionary<string, List<AnswerKeyQuestion>> keys,
        IReadOnlyDictionary<string, Dictionary<int, int>> map,
        IReadOnlyCollection<StudentAnswers> students,
        BookletAnalysis merged)
    {
        var result = new List<QuestionSuccess>();
        foreach (var q in merged.Questions)
        {
            if (q.IsCancelled)
            {
                result.Add(new QuestionSuccess(q.QuestionNo, null, true, null));
                continue;
            }
            var answers = students
                .Select(s => LearningOutcomeService.ResultForAQuestion(s, q.QuestionNo, keys, map))
                .Where(r => r is not null && r.Status != AnswerStatus.Cancelled)
                .ToList();
            var correct = answers.Count(r => r!.Status == AnswerStatus.Correct);
            var rate = answers.Count == 0 ? 0 : Math.Round(correct * 100m / answers.Count, 1, MidpointRounding.AwayFromZero);
            result.Add(new QuestionSuccess(q.QuestionNo, rate, false, q.MostChosenWrong) { CorrectCount = correct });
        }
        return result;
    }

    /// <summary>Şık dağılımı (A'ya göre birleştirilmiş); boş yüzdesi girenlere göre.</summary>
    public static List<OptionDistributionRow> ToOptionRows(BookletAnalysis analysis) =>
        analysis.Questions
            .Select(q => new OptionDistributionRow(q.QuestionNo, q.CorrectAnswers, q.Options,
                analysis.StudentCount == 0 ? 0 : Math.Round(q.BlankCount * 100m / analysis.StudentCount, 1, MidpointRounding.AwayFromZero),
                q.IsCancelled))
            .ToList();

    /// <summary>Başarısı en düşük sorular (iptal hariç); eşitlikte küçük soru no önce.</summary>
    public static List<QuestionSuccess> MostMissed(IEnumerable<QuestionSuccess> questions, int count = MostMissedCount) =>
        questions
            .Where(q => !q.IsCancelled && q.Rate.HasValue)
            .OrderBy(q => q.Rate).ThenBy(q => q.QuestionNo)
            .Take(count)
            .ToList();

    /// <summary>
    /// Bir öğrencinin soru soru sonucu (kendi kitapçığının sırasıyla). Doğru/boş kuralı
    /// ScoringService.Score ile aynı; iptal edilen soru "İptal".
    /// </summary>
    public static List<StudentQuestionRow> BuildStudentRows(
        string booklet, string answers,
        IReadOnlyDictionary<string, List<AnswerKeyQuestion>> keys,
        IReadOnlyDictionary<string, Dictionary<int, int>> map)
    {
        var letter = (booklet ?? string.Empty).Trim().ToUpperInvariant();
        if (!keys.TryGetValue(letter, out var key))
            return [];

        return key
            .OrderBy(q => q.QuestionNo)
            .Select(q =>
            {
                var mark = ScoringService.AnswerAt(answers, q.QuestionNo);
                var status = q.IsCancelled ? AnswerStatus.Cancelled
                    : mark is null ? AnswerStatus.Blank
                    : q.CorrectAnswers.Contains(mark.Value) ? AnswerStatus.Correct
                    : AnswerStatus.Wrong;
                return new StudentQuestionRow(q.QuestionNo, LearningOutcomeService.ToAQuestionNo(map, letter, q.QuestionNo),
                    mark, q.CorrectAnswers, status);
            })
            .ToList();
    }

    // ---------- Rapor ----------

    public async Task<ExamReport> GetReportAsync(int examId, int userId, UserRole role)
    {
        var (status, access) = await CheckAccessAsync(examId, userId, role);
        if (status != ExamReportStatus.Ok)
            return new ExamReport { Status = status };

        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        var course = access!.Course!;
        var scores = await scoring.GetScoresAsync(examId, userId, role);

        List<QuestionSuccess> questions;
        List<OptionDistributionRow> options = [];
        List<int> cancelled = [];
        List<string> mapWarnings = [];
        int questionCount;

        if (exam.Format == ExamFormat.CoktanSecmeli)
        {
            var keys = AnswerKeyService.ToKeys(await db.AnswerKeyItems.AsNoTracking().Where(k => k.ExamId == examId).ToListAsync());
            var map = await LearningOutcomeService.LoadMapAsync(db, examId);
            var students = await LearningOutcomeService.LoadStudentAnswersAsync(db, examId);
            var merged = AnalyzeMerged(keys, map, students);
            questions = CalculateQuestionSuccess(keys, map, students, merged);
            options = ToOptionRows(merged);
            mapWarnings = LearningOutcomeService.FindKeyConflicts(keys, map);
            cancelled = questions.Where(q => q.IsCancelled).Select(q => q.QuestionNo).ToList();
            questionCount = exam.QuestionCount;
        }
        else
        {
            var open = await questionAnalysis.GetOpenEndedAnalysisAsync(examId, userId, role);
            questions = open.Questions.Select(q => new QuestionSuccess(q.QuestionNo, q.SuccessRate, false, null)).ToList();
            questionCount = open.Questions.Count;
        }

        return new ExamReport
        {
            Status = ExamReportStatus.Ok,
            CourseId = course.Id,
            CourseName = course.Name,
            CourseCode = course.Code,
            TermName = course.TermName,
            ExamType = exam.ExamType,
            ExamSequence = exam.Sequence,
            Format = exam.Format,
            QuestionCount = questionCount,
            MaxScore = exam.MaxScore,
            BookletCount = exam.BookletCount,
            CancelledQuestions = cancelled,
            MapKeyConflicts = mapWarnings,
            TotalStudents = scores.Rows.Count,
            Statistics = statistics.Calculate(scores.Rows),
            PassRate = statistics.CalculatePassRate(scores.Rows),
            Distribution = statistics.CalculateDistribution(scores.Rows),
            Questions = questions,
            MostMissed = MostMissed(questions),
            Options = options,
            Students = scores.Rows.Where(r => r.Attended).Select(r => new ReportStudent(r.StudentNumber, r.FullName)).ToList(),
            Outcomes = await LoadOutcomesAsync(examId, exam.CourseId, userId, role)
        };
    }

    private async Task<List<OutcomeReportRow>> LoadOutcomesAsync(int examId, int courseId, int userId, UserRole role)
    {
        var texts = (await outcomes.GetOutcomesAsync(courseId, userId, role)).Outcomes.ToDictionary(o => o.Id, o => o.Text);
        var success = await outcomes.GetOutcomeSuccessAsync(examId, userId, role) ?? [];
        // Sadece bu sınavda en az bir soruyla ilişkilendirilmiş çıktılar
        return success
            .Where(o => o.QuestionNos.Count > 0)
            .Select(o => new OutcomeReportRow(o.Number, texts.GetValueOrDefault(o.OutcomeId, string.Empty),
                o.QuestionNos, o.SuccessfulCount, o.StudentCount, o.Rate))
            .ToList();
    }

    public async Task<StudentReport> GetStudentReportAsync(int examId, string studentNumber, int userId, UserRole role)
    {
        var (status, access) = await CheckAccessAsync(examId, userId, role);
        if (status != ExamReportStatus.Ok)
            return new StudentReport { Status = status };

        var scores = await scoring.GetScoresAsync(examId, userId, role);
        var row = scores.Rows.FirstOrDefault(r => r.StudentNumber == studentNumber && r.Attended);
        if (row is null)
            return new StudentReport { Status = ExamReportStatus.NotFound };

        if (access!.Exam!.Format == ExamFormat.AcikUcLu)
        {
            var maxPoints = await db.ExamQuestions.AsNoTracking().Where(q => q.ExamId == examId).OrderBy(q => q.QuestionNo).ToListAsync();
            var points = await db.QuestionScores.AsNoTracking()
                .Where(s => s.ExamId == examId && s.StudentNumber == studentNumber)
                .ToDictionaryAsync(s => s.QuestionNo, s => s.Points);
            return new StudentReport
            {
                Status = ExamReportStatus.Ok,
                Score = row,
                Questions = maxPoints
                    .Select(q => new StudentQuestionRow(q.QuestionNo, null, null, string.Empty, AnswerStatus.Correct,
                        points.GetValueOrDefault(q.QuestionNo), q.MaxPoints))
                    .ToList()
            };
        }

        var answers = await db.ExamScores.AsNoTracking()
            .Where(s => s.ExamId == examId && s.StudentNumber == studentNumber && s.OptikRecordId != null)
            .Join(db.OptikRecords, s => s.OptikRecordId, r => r.Id, (s, r) => r.Answers)
            .FirstOrDefaultAsync();
        if (answers is null || row.Booklet is null || row.Warning is not null)
            return new StudentReport { Status = ExamReportStatus.Ok, Score = row, Warning = row.Warning ?? ScoringService.BookletWarning };

        var keys = AnswerKeyService.ToKeys(await db.AnswerKeyItems.AsNoTracking().Where(k => k.ExamId == examId).ToListAsync());
        var map = await LearningOutcomeService.LoadMapAsync(db, examId);
        return new StudentReport
        {
            Status = ExamReportStatus.Ok,
            Score = row,
            Questions = BuildStudentRows(row.Booklet, answers, keys, map)
        };
    }

    /// <summary>Yetki sunucuda: dersin eğitmeni veya bölüm başkanı; ayrıca sınav tamamlanmış olmalı.</summary>
    private async Task<(ExamReportStatus, ExamAccessResult?)> CheckAccessAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        return access.Status switch
        {
            CourseAccessStatus.NotFound => (ExamReportStatus.NotFound, null),
            CourseAccessStatus.Forbidden => (ExamReportStatus.Forbidden, null),
            _ when access.Exam!.Status != ExamStatus.Tamamlandi => (ExamReportStatus.NotCompleted, null),
            _ => (ExamReportStatus.Ok, access)
        };
    }
}
