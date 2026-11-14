using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class QuestionAnalysisService(AppDbContext db, IExamService examService) : IQuestionAnalysisService
{
    public const string Choices = "ABCDE";
    private const int SummarySize = 3;

    /// <summary>Doğru oranına göre zorluk: ≥80 → 1, ≥60 → 2, ≥40 → 3, ≥20 → 4, altı → 5.</summary>
    public static int Difficulty(decimal correctRate) => correctRate switch
    {
        >= 80 => 1,
        >= 60 => 2,
        >= 40 => 3,
        >= 20 => 4,
        _ => 5
    };

    public static string DifficultyLabel(int difficulty) => difficulty switch
    {
        1 => "Çok Kolay",
        2 => "Kolay",
        3 => "Orta",
        4 => "Zor",
        _ => "Çok Zor"
    };

    /// <summary>Renk bandı: &lt; 40 kırmızı, 40–69,9 turuncu, ≥ 70 yeşil (sihirbaz ve analiz raporu aynı).</summary>
    public static RateBand Band(decimal correctRate) =>
        correctRate < 40 ? RateBand.Low : correctRate >= 70 ? RateBand.High : RateBand.Medium;

    /// <summary>
    /// Bir kitapçığın sorularını analiz eder (veritabanı yok). answers: o kitapçığı kullanan
    /// öğrencilerin cevap dizileri. Doğru/boş kuralı ScoringService.Score ile aynıdır
    /// (çoklu doğru şıktan biri işaretlenmişse doğru).
    /// </summary>
    public static BookletAnalysis Analyze(string booklet, IReadOnlyList<AnswerKeyQuestion> key, IReadOnlyList<string> answers)
    {
        var n = answers.Count;
        var questions = new List<QuestionStat>();
        foreach (var question in key.OrderBy(q => q.QuestionNo))
        {
            // İptal edilen soru analiz edilmez; tabloda "İptal" etiketiyle gösterilir, özetlere girmez
            if (question.IsCancelled)
            {
                questions.Add(new QuestionStat(question.QuestionNo, question.CorrectAnswers, 0, 0, 0, 0, [], null, 0) { IsCancelled = true });
                continue;
            }

            var marks = answers.Select(a => ScoringService.AnswerAt(a, question.QuestionNo)).ToList();
            var kinds = answers.Select(a => ScoringService.MarkAt(a, question.QuestionNo)).ToList();
            var blank = kinds.Count(k => k == MarkKind.Blank);
            var doubles = kinds.Count(k => k == MarkKind.Double);
            var invalid = kinds.Count(k => k == MarkKind.Invalid);
            var correct = marks.Count(m => m is not null && question.CorrectAnswers.Contains(m.Value));
            var rate = Percent(correct, n);

            var options = Choices
                .Select(o =>
                {
                    var count = marks.Count(m => m == o);
                    return new OptionShare(o, count, Percent(count, n), question.CorrectAnswers.Contains(o));
                })
                .ToList();
            // Eşitlikte alfabetik ilk şık
            var mostWrong = options
                .Where(o => !o.IsCorrect && o.Count > 0)
                .OrderByDescending(o => o.Count).ThenBy(o => o.Option)
                .Select(o => (char?)o.Option)
                .FirstOrDefault();

            questions.Add(new QuestionStat(question.QuestionNo, question.CorrectAnswers,
                correct, n - correct - blank - doubles - invalid, blank, rate, options, mostWrong, Difficulty(rate))
            {
                DoubleCount = doubles,
                InvalidCount = invalid
            });
        }

        // Öğrenci yoksa oranlar anlamsız; özet boş kalır
        var active = questions.Where(q => !q.IsCancelled).ToList();
        var hardest = n == 0 ? [] : active.OrderBy(q => q.CorrectRate).ThenBy(q => q.QuestionNo).Take(SummarySize).ToList();
        var easiest = n == 0 ? [] : active.OrderByDescending(q => q.CorrectRate).ThenBy(q => q.QuestionNo).Take(SummarySize).ToList();
        return new BookletAnalysis(booklet, n, questions, hardest, easiest);
    }

    public async Task<QuestionAnalysisResult> GetAnalysisAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new QuestionAnalysisResult { Status = ExamFileService.MapStatus(access.Status) };

        var keys = AnswerKeyService.ToKeys(await db.AnswerKeyItems.AsNoTracking()
            .Where(k => k.ExamId == examId)
            .ToListAsync());

        // ExamScore sadece onaylı eşleşmesi olan, göz ardı edilmeyen giren öğrencilerde dolu;
        // Booklet puanlamadaki geçerli kitapçıktır (tek kitapçıklı sınavda hep "A").
        var attended = await db.ExamScores.AsNoTracking()
            .Where(s => s.ExamId == examId && s.Attended && s.OptikRecordId != null && s.Booklet != null)
            .Join(db.OptikRecords, s => s.OptikRecordId, r => r.Id, (s, r) => new { s.Booklet, r.Answers })
            .ToListAsync();

        var booklets = keys
            .Select(k => Analyze(k.Key, k.Value, attended.Where(a => a.Booklet == k.Key).Select(a => a.Answers).ToList()))
            .ToList();

        return new QuestionAnalysisResult { Status = ExamFileStatus.Ok, Booklets = booklets };
    }

    /// <summary>
    /// Açık uçlu soru analizi (veritabanı yok). students: sınava giren her öğrencinin
    /// soru no → puan sözlüğü (boş hücre yok = 0). Öğrenci yoksa değerler 0.
    /// </summary>
    public static List<OpenQuestionStat> AnalyzeOpenEnded(
        IReadOnlyList<OpenQuestionInfo> questions, IReadOnlyList<IReadOnlyDictionary<int, decimal>> students)
    {
        var result = new List<OpenQuestionStat>();
        foreach (var question in questions)
        {
            var points = students.Select(s => s.TryGetValue(question.QuestionNo, out var p) ? p : 0).ToList();
            if (points.Count == 0)
            {
                result.Add(new OpenQuestionStat(question.QuestionNo, question.MaxPoints, 0, 0, 0, 0, Difficulty(0)));
                continue;
            }
            var mean = points.Sum() / points.Count;
            var rate = question.MaxPoints <= 0 ? 0 : Math.Round(mean * 100 / question.MaxPoints, 1, MidpointRounding.AwayFromZero);
            result.Add(new OpenQuestionStat(question.QuestionNo, question.MaxPoints,
                Math.Round(mean, 2, MidpointRounding.AwayFromZero), rate, points.Min(), points.Max(), Difficulty(rate)));
        }
        return result;
    }

    public async Task<OpenQuestionAnalysisResult> GetOpenEndedAnalysisAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new OpenQuestionAnalysisResult { Status = ExamFileService.MapStatus(access.Status) };

        var questions = (await db.ExamQuestions.AsNoTracking().Where(q => q.ExamId == examId).OrderBy(q => q.QuestionNo).ToListAsync())
            .Select(q => new OpenQuestionInfo(q.QuestionNo, q.MaxPoints))
            .ToList();
        var students = await LoadOpenEndedScoresAsync(db, examId);
        return new OpenQuestionAnalysisResult
        {
            Status = ExamFileStatus.Ok,
            StudentCount = students.Count,
            Questions = AnalyzeOpenEnded(questions, students)
        };
    }

    /// <summary>Sınava giren her öğrencinin soru puanları (soru no → puan). Çıktı başarısı da bunu kullanır.</summary>
    internal static async Task<List<IReadOnlyDictionary<int, decimal>>> LoadOpenEndedScoresAsync(AppDbContext db, int examId)
    {
        var attended = await db.ExamScores.AsNoTracking()
            .Where(s => s.ExamId == examId && s.Attended)
            .OrderBy(s => s.StudentNumber)
            .Select(s => s.StudentNumber)
            .ToListAsync();
        var scores = (await db.QuestionScores.AsNoTracking().Where(s => s.ExamId == examId).ToListAsync())
            .GroupBy(s => s.StudentNumber)
            .ToDictionary(g => g.Key, g => g.ToDictionary(s => s.QuestionNo, s => s.Points));
        return attended
            .Select(n => (IReadOnlyDictionary<int, decimal>)(scores.TryGetValue(n, out var d) ? d : new Dictionary<int, decimal>()))
            .ToList();
    }

    private static decimal Percent(int count, int total) =>
        total == 0 ? 0 : Math.Round(count * 100m / total, 1, MidpointRounding.AwayFromZero);
}
