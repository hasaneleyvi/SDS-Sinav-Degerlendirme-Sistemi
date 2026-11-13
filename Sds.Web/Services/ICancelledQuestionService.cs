using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class CancelSaveResult
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    /// <summary>Kaydı engellemeyen uyarılar (örn. iptaller kitapçık eşleştirmesiyle çelişiyor).</summary>
    public List<string> Warnings { get; init; } = [];
    /// <summary>Puanlar vardı ve yeniden hesaplandı.</summary>
    public bool Rescored { get; init; }
    /// <summary>Tamamlanmış sınavda nihai puanı değişen öğrenci sayısı (not geçmişine yazıldı).</summary>
    public int ChangedStudents { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
}

public interface ICancelledQuestionService
{
    /// <summary>
    /// Tüm kitapçıkların iptal edilen sorularını ve yöntemi birlikte kaydeder.
    /// cancelled: kitapçık → o kitapçıktaki iptal soru numaraları (A3 = B5 olabilir).
    /// Her kitapçıkta iptal sayısı aynı olmalıdır. Puanlar varsa sınav yeniden puanlanır;
    /// bonus, manuel düzeltme ve proje notu (ScoreAdjustment) korunur.
    /// </summary>
    Task<CancelSaveResult> SaveAsync(
        int examId, IReadOnlyDictionary<string, IReadOnlyCollection<int>> cancelled, CancelMethod method,
        int userId, UserRole role, string? reason = null);
}
