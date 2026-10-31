using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class ScoringService(AppDbContext db, IExamService examService) : IScoringService
{
    public const string BookletWarning = "Kitapçık türü okunamadı";

    /// <summary>
    /// Bir optik satırını puanlar (veritabanı yok). Boş / boşluk / '*' = boş cevap;
    /// doğru şıklardan biri işaretlenmişse doğru (çoklu doğru dahil); diğerleri yanlış (ceza yok).
    /// </summary>
    public static ScoreOutcome Score(
        string? booklet, string answers,
        IReadOnlyDictionary<string, List<AnswerKeyQuestion>> keys, int bookletCount, decimal maxScore)
    {
        // Tek kitapçıklı sınavda öğrencinin işaretlediği harfe bakılmaz
        var effective = bookletCount == 1 ? "A" : (booklet ?? string.Empty).Trim().ToUpperInvariant();
        if (effective.Length == 0 || !keys.TryGetValue(effective, out var key))
            return new ScoreOutcome(effective.Length == 0 ? null : effective, 0, 0, 0, 0, BookletWarning);

        int correct = 0, wrong = 0, blank = 0;
        decimal total = 0;
        foreach (var question in key)
        {
            var c = AnswerAt(answers, question.QuestionNo);
            if (c is null)
                blank++;
            else if (question.CorrectAnswers.Contains(c.Value))
            {
                correct++;
                total += question.Points;
            }
            else
                wrong++;
        }

        var raw = Math.Min(Math.Round(total, 2, MidpointRounding.AwayFromZero), maxScore);
        return new ScoreOutcome(effective, correct, wrong, blank, raw, null);
    }

    /// <summary>
    /// Sorunun işaretlenen şıkkı (büyük harf). Boş / boşluk / '*' veya cevap dizisi kısaysa null.
    /// Puanlama ve soru analizi aynı kuralı kullanır.
    /// </summary>
    public static char? AnswerAt(string answers, int questionNo)
    {
        var index = questionNo - 1;
        var c = index >= 0 && index < answers.Length ? char.ToUpperInvariant(answers[index]) : ' ';
        return char.IsWhiteSpace(c) || c == '*' ? null : c;
    }

    public async Task<ScoringResult> ScoreExamAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new ScoringResult { Status = ExamFileService.MapStatus(access.Status) };

        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        var keys = (await db.AnswerKeyItems.AsNoTracking()
                .Where(k => k.ExamId == examId)
                .OrderBy(k => k.QuestionNo)
                .ToListAsync())
            .GroupBy(k => k.Booklet)
            .ToDictionary(g => g.Key, g => g.Select(k => new AnswerKeyQuestion(k.QuestionNo, k.CorrectAnswers, k.Points)).ToList());
        if (keys.Count == 0)
            return new ScoringResult { Status = ExamFileStatus.Invalid, Errors = ["Cevap anahtarı kaydedilmemiş."] };

        // Sadece onaylı eşleşmeler; anahtar satırları ve göz ardı edilen satırlar puanlanmaz
        var matched = await db.StudentMatches.AsNoTracking()
            .Where(m => m.ExamId == examId && m.Confirmed && !m.OptikRecord.IsKeyLine && !m.OptikRecord.IsIgnored)
            .Select(m => new { m.StudentNumber, m.OptikRecord })
            .ToDictionaryAsync(m => m.StudentNumber, m => m.OptikRecord);
        var students = await db.ClassListEntries.AsNoTracking()
            .Where(c => c.ExamId == examId)
            .Select(c => c.StudentNumber)
            .ToListAsync();

        var scores = new List<ExamScore>();
        foreach (var number in students)
        {
            if (!matched.TryGetValue(number, out var record))
            {
                scores.Add(new ExamScore { ExamId = examId, StudentNumber = number, Attended = false });
                continue;
            }

            var outcome = Score(record.Booklet, record.Answers, keys, exam.BookletCount, exam.MaxScore);
            scores.Add(new ExamScore
            {
                ExamId = examId,
                StudentNumber = number,
                OptikRecordId = record.Id,
                Attended = true,
                Booklet = outcome.Booklet,
                CorrectCount = outcome.CorrectCount,
                WrongCount = outcome.WrongCount,
                BlankCount = outcome.BlankCount,
                RawScore = outcome.RawScore,
                Warning = outcome.Warning
            });
        }

        // Tekrar çalıştırılabilir: önce eski puanlar silinir
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.ExamScores.Where(s => s.ExamId == examId).ExecuteDeleteAsync();
        db.ExamScores.AddRange(scores);
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        return new ScoringResult
        {
            Status = ExamFileStatus.Ok,
            AttendedCount = scores.Count(s => s.Attended),
            AbsentCount = scores.Count(s => !s.Attended),
            WarningCount = scores.Count(s => s.Warning != null)
        };
    }

    public async Task<ExamScoresResult> GetScoresAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new ExamScoresResult { Status = ExamFileService.MapStatus(access.Status) };

        var scores = await db.ExamScores.AsNoTracking()
            .Where(s => s.ExamId == examId)
            .ToDictionaryAsync(s => s.StudentNumber);
        // Id sırası = sınıf listesi dosyasındaki sıra
        var students = await db.ClassListEntries.AsNoTracking()
            .Where(c => c.ExamId == examId)
            .OrderBy(c => c.Id)
            .ToListAsync();

        var rows = students.Select(c => scores.TryGetValue(c.StudentNumber, out var s) && s.Attended
                ? new ScoreRow(c.StudentNumber, c.FullName, true, s.Booklet, s.CorrectCount, s.WrongCount, s.BlankCount, s.RawScore, s.Warning)
                : new ScoreRow(c.StudentNumber, c.FullName, false, null, 0, 0, 0, null, null))
            .ToList();

        return new ExamScoresResult
        {
            Status = ExamFileStatus.Ok,
            CourseCode = access.Course!.Code,
            ExamType = access.Exam!.ExamType,
            Rows = rows
        };
    }

    public async Task<bool> HasScoresAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        return access.Status == CourseAccessStatus.Allowed
            && await db.ExamScores.AnyAsync(s => s.ExamId == examId);
    }
}
