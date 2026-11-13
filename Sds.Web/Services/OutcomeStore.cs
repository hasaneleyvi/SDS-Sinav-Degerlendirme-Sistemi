using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Öğrenme çıktısı yazma işlemleri ve SÜRÜMLEME KURALI — TEK yer (Görev 24-B; Yönerge Bölüm 6 "Bologna çıktıları sürümlenir",
/// Kabul kriteri 3 "Bologna değişiklikleri eski kayıtları bozmaz"). Bologna aktarımı ve Adım 5'teki elle düzenleme aynı kuralı kullanır:
/// <list type="bullet">
/// <item>Bir ÖÇ kaydı hiç DEĞİŞTİRİLMEZ ve SİLİNMEZ. Metin değişince eski kayıt emekli edilir (RetiredAt), aynı kodla Version+1 yeni kayıt açılır.</item>
/// <item>Çıkarılan ÖÇ emekli edilir.</item>
/// <item>TAMAMLANMIŞ sınavların soru bağlantıları (OutcomeQuestion) eski sürümde kalır → eski analizler, Dönem Değerlendirme,
/// Dönem Analiz Raporu ve kapalı dönemler aynı sonucu verir.</item>
/// <item>TASLAK sınavların bağlantıları yeni sürüme taşınır (aynı kod); karşılığı olmayan (çıkarılan ÖÇ) bağlantı kaldırılır ve bildirilir.</item>
/// </list>
/// Yetki kontrolü çağırandadır.
/// </summary>
public static class OutcomeStore
{
    /// <summary>Yürürlükteki (emekli edilmemiş) çıktılar.</summary>
    public static IQueryable<LearningOutcome> Current(IQueryable<LearningOutcome> outcomes) => outcomes.Where(o => o.RetiredAt == null);

    /// <summary>Yeni çıktı ekler (sürüm 1; kaydetmez).</summary>
    public static LearningOutcome Add(AppDbContext db, int courseId, string code, string text, int orderNo, OutcomeSource source)
    {
        var outcome = new LearningOutcome
        {
            CourseId = courseId, Code = code.Trim(), Text = text.Trim(), OrderNo = orderNo, Source = source,
            Version = 1, CreatedAt = DateTime.UtcNow
        };
        db.LearningOutcomes.Add(outcome);
        return outcome;
    }

    /// <summary>
    /// Metni değiştirir: eski kayıt emekli edilir, yeni sürüm oluşturulur, taslak sınav bağlantıları yeni sürüme taşınır.
    /// Dönen Outcome yeni (yürürlükteki) kayıttır; Notes kullanıcıya bildirilecek notlardır.
    /// </summary>
    public static async Task<(LearningOutcome Outcome, List<string> Notes)> ChangeTextAsync(
        AppDbContext db, LearningOutcome outcome, string newText, OutcomeSource source)
    {
        if (!outcome.IsCurrent)
            throw new InvalidOperationException("Emekli edilmiş çıktı sürümü değiştirilemez.");

        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        var now = DateTime.UtcNow;
        outcome.RetiredAt = now;
        var next = new LearningOutcome
        {
            CourseId = outcome.CourseId, Code = outcome.Code, OrderNo = outcome.OrderNo, Text = newText.Trim(), Source = source,
            Version = outcome.Version + 1, CreatedAt = now
        };
        db.LearningOutcomes.Add(next);
        await db.SaveChangesAsync();

        // Taslak sınavlar yeni sürümle devam eder (kod aynı); tamamlanmış sınavlar eski sürümde kalır
        var drafts = await DraftLinksAsync(db, outcome.Id);
        await db.OutcomeQuestions
            .Where(q => q.LearningOutcomeId == outcome.Id && q.Exam.Status != ExamStatus.Tamamlandi)
            .ExecuteUpdateAsync(s => s.SetProperty(q => q.LearningOutcomeId, next.Id));
        if (tx is not null)
            await tx.CommitAsync();

        var notes = drafts.Select(d => $"{d.Course} · {d.Exam} (taslak): {outcome.Code} bağlantıları yeni sürüme taşındı ({d.Count} soru).").ToList();
        return (next, notes);
    }

    /// <summary>
    /// Çıktıyı emekli eder (silmez). Tamamlanmış sınav bağlantıları kalır; taslak sınav bağlantıları kaldırılır ve
    /// dönen notlarla bildirilir.
    /// </summary>
    public static async Task<List<string>> RemoveAsync(AppDbContext db, LearningOutcome outcome)
    {
        if (!outcome.IsCurrent)
            return [];
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        outcome.RetiredAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var drafts = await DraftLinksAsync(db, outcome.Id);
        await db.OutcomeQuestions
            .Where(q => q.LearningOutcomeId == outcome.Id && q.Exam.Status != ExamStatus.Tamamlandi)
            .ExecuteDeleteAsync();
        if (tx is not null)
            await tx.CommitAsync();

        return drafts.Select(d => $"{d.Course} · {d.Exam} (taslak): {outcome.Code} çıkarıldığı için {d.Count} soru bağlantısı kaldırıldı.").ToList();
    }

    // Taslak sınavlardaki bağlantılar: sınav bazında soru sayısı (bildirim için)
    private static async Task<List<(string Course, string Exam, int Count)>> DraftLinksAsync(AppDbContext db, int outcomeId)
    {
        var rows = await db.OutcomeQuestions.AsNoTracking()
            .Where(q => q.LearningOutcomeId == outcomeId && q.Exam.Status != ExamStatus.Tamamlandi)
            .GroupBy(q => new { q.Exam.Course.Code, q.Exam.ExamType, q.Exam.Sequence })
            .Select(g => new { g.Key.Code, g.Key.ExamType, g.Key.Sequence, Count = g.Count() })
            .ToListAsync();
        return rows.OrderBy(r => r.ExamType).ThenBy(r => r.Sequence)
            .Select(r => (r.Code, ExamLabels.ExamName(r.ExamType, r.Sequence), r.Count)).ToList();
    }
}
