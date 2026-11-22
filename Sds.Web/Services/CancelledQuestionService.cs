using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// İptal edilen sorular (Adım 2). İptal işaretleri kitapçık başına AnswerKeyItem.IsCancelled'da,
/// yöntem Exam.CancelMethod'da tutulur. Her işlemde sunucuda ders eğitmeni kontrolü yapılır.
/// </summary>
public class CancelledQuestionService(AppDbContext db, IExamService examService, IScoringService scoring,
    IGradeHistoryService? history = null, IAuditService? audit = null) : ICancelledQuestionService
{
    // Görev 31 (Not 19): iptal soru değişikliği işlem kaydına yazılır (taslak sınav dahil)
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    // Not geçmişi (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IGradeHistoryService _history = history ?? new GradeHistoryService(db, examService);

    /// <summary>
    /// İptalleri doğrular (veritabanı yok): numaralar 1..N, her kitapçıkta iptal sayısı aynı,
    /// en az bir soru iptal dışı kalmalı. Listede olmayan kitapçık = 0 iptal.
    /// </summary>
    public static List<string> Validate(
        int bookletCount, int questionCount, IReadOnlyDictionary<string, IReadOnlyCollection<int>> cancelled)
    {
        var errors = new List<string>();
        var letters = "ABCD".Take(bookletCount).Select(c => c.ToString()).ToList();
        if (cancelled.Keys.Any(k => !letters.Contains(k)))
            errors.Add("Geçersiz kitapçık.");

        var counts = letters.ToDictionary(l => l, l => cancelled.TryGetValue(l, out var q) ? q.Distinct().Count() : 0);
        foreach (var (booklet, questions) in cancelled)
        {
            if (questions.Any(q => q < 1 || q > questionCount))
                errors.Add($"{booklet} kitapçığında geçersiz soru numarası var.");
        }
        if (counts.Values.Distinct().Count() > 1)
            errors.Add("Her kitapçıkta iptal edilen soru sayısı aynı olmalıdır ("
                + string.Join(", ", counts.Select(c => $"{c.Key}: {c.Value}")) + ").");
        if (questionCount > 0 && counts.Values.Any(c => c >= questionCount))
            errors.Add("Tüm sorular iptal edilemez.");
        return errors;
    }

    /// <summary>
    /// İptallerin kitapçık eşleştirmesiyle çeliştiği yerler (veritabanı yok).
    /// map: kitapçık → (o kitapçıktaki soru no → A soru no). Örn. A3 iptal ama karşılığı B5 iptal değil.
    /// </summary>
    public static List<string> FindMapConflicts(
        IReadOnlyDictionary<string, IReadOnlyCollection<int>> cancelled,
        IReadOnlyDictionary<string, Dictionary<int, int>> map)
    {
        var aCancelled = cancelled.TryGetValue("A", out var a) ? a : [];
        var conflicts = new List<string>();
        foreach (var (booklet, questions) in map.OrderBy(m => m.Key))
        {
            var bookletCancelled = cancelled.TryGetValue(booklet, out var c) ? c : [];
            foreach (var (questionNo, aQuestionNo) in questions.OrderBy(q => q.Value))
            {
                var inA = aCancelled.Contains(aQuestionNo);
                var inBooklet = bookletCancelled.Contains(questionNo);
                if (inA && !inBooklet)
                    conflicts.Add($"A{aQuestionNo} iptal ama karşılığı {booklet}{questionNo} iptal değil.");
                else if (!inA && inBooklet)
                    conflicts.Add($"{booklet}{questionNo} iptal ama karşılığı A{aQuestionNo} iptal değil.");
            }
        }
        return conflicts;
    }

    /// <summary>Kayıtlı iptaller: kitapçık → iptal soru numaraları.</summary>
    public static async Task<Dictionary<string, IReadOnlyCollection<int>>> LoadCancelledAsync(AppDbContext db, int examId) =>
        (await db.AnswerKeyItems.AsNoTracking()
            .Where(k => k.ExamId == examId && k.IsCancelled)
            .Select(k => new { k.Booklet, k.QuestionNo })
            .ToListAsync())
        .GroupBy(k => k.Booklet)
        .ToDictionary(g => g.Key, g => (IReadOnlyCollection<int>)g.Select(k => k.QuestionNo).ToHashSet());

    public async Task<CancelSaveResult> SaveAsync(
        int examId, IReadOnlyDictionary<string, IReadOnlyCollection<int>> cancelled, CancelMethod method,
        int userId, UserRole role, string? reason = null)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new CancelSaveResult { Status = ExamFileService.MapStatus(access.Status) };

        var exam = await db.Exams.FirstAsync(e => e.Id == examId);
        var letters = "ABCD".Take(exam.BookletCount).Select(c => c.ToString()).ToList();
        var saved = exam.KeyBookletsSaved.Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (!letters.All(saved.Contains))
            return Invalid("Önce tüm kitapçıkların cevap anahtarını kaydedin.");

        var errors = Validate(exam.BookletCount, exam.QuestionCount, cancelled);
        if (errors.Count > 0)
            return Invalid([.. errors]);

        // Tamamlanmış sınavda iptal değişikliği toplu yeniden puanlamadır: tek gerekçe zorunlu
        var scope = await _history.BeginAsync(examId, reason);
        if (scope.Error is not null)
            return Invalid(scope.Error);

        var items = await db.AnswerKeyItems.Where(k => k.ExamId == examId).ToListAsync();
        foreach (var item in items)
            item.IsCancelled = cancelled.TryGetValue(item.Booklet, out var q) && q.Contains(item.QuestionNo);
        exam.CancelMethod = method;
        await db.SaveChangesAsync();

        // Puanlar hesaplanmışsa (Adım 3 tamamlandıysa) yeniden puanla. ExamScore yeniden yazılır;
        // ScoreAdjustment ayrı tabloda olduğu için bonus/manuel puan/proje notu korunur.
        var rescored = false;
        if (await db.ExamScores.AnyAsync(s => s.ExamId == examId))
        {
            var result = await scoring.ScoreExamAsync(examId, userId, role);
            if (!result.Ok)
                return new CancelSaveResult { Status = result.Status, Errors = result.Errors };
            rescored = true;
        }
        var changed = await _history.CompleteAsync(scope, GradeChangeKind.CancelledQuestions, userId);
        var cancelledText = string.Join("; ", cancelled.Where(c => c.Value.Count > 0).OrderBy(c => c.Key)
            .Select(c => $"Kitapçık {c.Key}: {string.Join(", ", c.Value.Order())}"));
        await _audit.LogExamAsync(AuditAction.CancelledQuestionsChanged, userId, examId, ExamAudit.WithReason(
            cancelledText.Length == 0 ? "iptal edilen soru kalmadı." : $"iptal edilen sorular ({(method == CancelMethod.Redistribute ? "puan diğer sorulara dağıtılır" : "herkese tam puan")}): {cancelledText}.", reason));

        var map =(await db.BookletQuestionMaps.AsNoTracking().Where(m => m.ExamId == examId).ToListAsync())
            .GroupBy(m => m.Booklet)
            .ToDictionary(g => g.Key, g => g.ToDictionary(m => m.QuestionNo, m => m.AQuestionNo));
        return new CancelSaveResult
        {
            Status = ExamFileStatus.Ok,
            Rescored = rescored,
            ChangedStudents = changed,
            Warnings = FindMapConflicts(cancelled, map)
        };
    }

    private static CancelSaveResult Invalid(params string[] errors) =>
        new() { Status = ExamFileStatus.Invalid, Errors = [.. errors] };
}
