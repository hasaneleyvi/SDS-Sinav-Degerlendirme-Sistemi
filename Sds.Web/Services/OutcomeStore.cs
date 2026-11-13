using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Öğrenme çıktısı yazma işlemleri — TEK yer (Bologna aktarımı ve Adım 5'teki elle düzenleme aynı kuralı kullanır).
/// Yetki kontrolü çağırandadır; SaveChanges çağırandadır (Add hariç hepsi gerekirse kendi içinde kaydeder).
/// </summary>
public static class OutcomeStore
{
    /// <summary>Dersin güncel (yürürlükteki) çıktıları.</summary>
    public static IQueryable<LearningOutcome> Current(IQueryable<LearningOutcome> outcomes) => outcomes;

    /// <summary>Yeni çıktı ekler (kaydetmez).</summary>
    public static LearningOutcome Add(AppDbContext db, int courseId, string code, string text, int orderNo, OutcomeSource source)
    {
        var outcome = new LearningOutcome { CourseId = courseId, Code = code.Trim(), Text = text.Trim(), OrderNo = orderNo, Source = source };
        db.LearningOutcomes.Add(outcome);
        return outcome;
    }

    /// <summary>
    /// Metni değiştirir. Dönen Outcome yürürlükteki kayıttır; Notes kullanıcıya bildirilecek bağlantı notlarıdır.
    /// </summary>
    public static async Task<(LearningOutcome Outcome, List<string> Notes)> ChangeTextAsync(
        AppDbContext db, LearningOutcome outcome, string newText, OutcomeSource source)
    {
        outcome.Text = newText.Trim();
        outcome.Source = source;
        await db.SaveChangesAsync();
        return (outcome, []);
    }

    /// <summary>Çıktıyı kaldırır. Dönen liste kullanıcıya bildirilecek notlardır (kaldırılan sınav bağlantıları).</summary>
    public static async Task<List<string>> RemoveAsync(AppDbContext db, LearningOutcome outcome)
    {
        // İlişkiler veritabanında cascade ile silinir
        db.LearningOutcomes.Remove(outcome);
        await db.SaveChangesAsync();
        return [];
    }
}
