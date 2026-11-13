namespace Sds.Web.Data.Entities;

/// <summary>Değişen alan (Yönerge Bölüm 3 madde 4: eski/yeni değer saklanır).</summary>
public enum GradeField
{
    /// <summary>Toplam bonus (ScoreAdjustment.Bonus).</summary>
    Bonus,
    /// <summary>İtiraz sonrası elle girilen sınav puanı (null = yok).</summary>
    ManualScore,
    /// <summary>Proje notu (null = yok).</summary>
    ProjectScore,
    /// <summary>Açık uçlu sınavda bir sorunun puanı (QuestionNo dolu; null = boş hücre).</summary>
    QuestionScore,
    /// <summary>Ham puan (null = sınava girmedi). Toplu yeniden puanlamada kullanılır.</summary>
    RawScore
}

/// <summary>Değişikliği yapan işlem. Toplu işlemlerin satırları geri alınamaz.</summary>
public enum GradeChangeKind
{
    Bonus,
    ManualScore,
    ProjectScores,
    OpenEndedGrades,
    AnswerKey,
    CancelledQuestions,
    Matching,
    Revert
}

/// <summary>
/// Not değişikliği geçmişi: sınav Tamamlandı olduktan sonra yapılan HER not değişikliği için bir satır
/// (öğrenci × alan). Gerekçe zorunludur. Kayıtlar silinmez (sadece sınav silinirse onunla silinir).
/// </summary>
public class GradeChangeLog
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    /// <summary>Öğrenci numarası (sistemde öğrenciler numarayla tanınır).</summary>
    public string StudentNumber { get; set; } = string.Empty;
    public GradeField Field { get; set; }
    /// <summary>Sadece QuestionScore alanında: soru numarası.</summary>
    public int? QuestionNo { get; set; }
    public decimal? OldValue { get; set; }
    public decimal? NewValue { get; set; }
    /// <summary>Değişiklikten önceki nihai puan (ekrandaki Düzeltilmiş Puan = ScoreRow.DisplayScore).</summary>
    public decimal? OldFinalScore { get; set; }
    public decimal? NewFinalScore { get; set; }
    public int UserId { get; set; }
    /// <summary>İşlem anındaki ad (kopyalanır).</summary>
    public string UserName { get; set; } = string.Empty;
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
    public string Reason { get; set; } = string.Empty;
    /// <summary>Aynı işlemde (örn. 5 öğrenciye bonus, cevap anahtarı değişikliği) yazılan satırlar aynı grubu paylaşır.</summary>
    public Guid OperationGroupId { get; set; }
    public GradeChangeKind Kind { get; set; }
    /// <summary>Toplu yeniden puanlama veya proje dosyası: bu satırlar tek tek geri alınamaz.</summary>
    public bool IsBulk { get; set; }
    /// <summary>Bu satır bir geri alma ise, geri alınan kaydın Id'si.</summary>
    public int? RevertedLogId { get; set; }
}
