namespace Sds.Web.Data.Entities;

/// <summary>Öğrenme çıktısının nereden geldiği (Görev 24): Bologna aktarımı veya elle ekleme.</summary>
public enum OutcomeSource
{
    Manuel,
    Bologna
}

/// <summary>Dersin öğrenme çıktısı (ÖÇ). Ders seviyesinde saklanır; dersin tüm sınavlarında kullanılır.</summary>
public class LearningOutcome
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    /// <summary>Sıralama için (Bologna'daki sıra veya ekleme sırası).</summary>
    public int OrderNo { get; set; }
    /// <summary>
    /// Kalıcı çıktı kodu ("ÖÇ1", "ÖÇ2"…). Bologna aktarımında ve dönemler arası karşılaştırmada eşleştirme koduyla yapılır;
    /// bir çıktı silinince diğerlerinin kodu DEĞİŞMEZ (Görev 24).
    /// </summary>
    public string Code { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public OutcomeSource Source { get; set; } = OutcomeSource.Manuel;

    /// <summary>
    /// Sürüm no (1, 2…). Metin değişince ESKİ kayıt değiştirilmez: emekli edilir ve aynı kodla Version+1 yeni kayıt açılır (Görev 24-B).
    /// Tamamlanmış sınavların bağlantıları eski sürümde kalır → eski analizler aynen korunur. Kural tek yerde: OutcomeStore.
    /// </summary>
    public int Version { get; set; } = 1;
    /// <summary>Kaydın oluşturulma zamanı (UTC; sürümün yürürlüğe girişi).</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Yürürlükten kalkma zamanı (UTC). Null = geçerli (güncel) sürüm. Emekli kayıt silinmez ve değişmez.</summary>
    public DateTime? RetiredAt { get; set; }

    public bool IsCurrent => RetiredAt is null;
}
