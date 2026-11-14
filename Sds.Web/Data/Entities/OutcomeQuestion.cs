namespace Sds.Web.Data.Entities;

/// <summary>Sorunun bir öğrenme çıktısıyla ilişkisindeki rolü (Yönerge §4: birincil / ikincil). Veritabanında adıyla saklanır.</summary>
public enum OutcomeLinkRole
{
    Birincil,
    Ikincil
}

/// <summary>İlişkiyi kim belirledi (Görev 27). Veritabanında adıyla saklanır.</summary>
public enum OutcomeLinkSource
{
    /// <summary>Öğretim elemanı elle işaretledi veya yapay zekâ önerisini değiştirerek uyguladı.</summary>
    OgretimElemani,
    /// <summary>Yapay zekâ önerisi öğretim elemanınca DEĞİŞTİRİLMEDEN kabul edildi.</summary>
    YapayZeka
}

/// <summary>
/// Sınav seviyesinde öğrenme çıktısı ↔ soru ilişkisi. Soru numarası her zaman A kitapçığındaki
/// numaradır; diğer kitapçıklar BookletQuestionMap ile A'ya çevrilir.
/// Görev 27 (Yönerge §4 "Soru–çıktı eşleştirmesi"): rol (birincil/ikincil), ağırlık (%), gerekçe ve kaynak.
/// Bir sorunun tüm çıktı ağırlıklarının toplamı 100'dür (soru puanı çıktılara bölünür → çift sayım yok);
/// her soruda en fazla bir birincil çıktı. Kurallar tek yerde: <c>OutcomeWeights</c>.
/// </summary>
public class OutcomeQuestion
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public int LearningOutcomeId { get; set; }
    public LearningOutcome LearningOutcome { get; set; } = null!;
    /// <summary>A kitapçığındaki soru numarası.</summary>
    public int QuestionNo { get; set; }

    public OutcomeLinkRole Role { get; set; } = OutcomeLinkRole.Birincil;
    /// <summary>Sorunun puanından bu çıktıya düşen pay (%, 1–100). Tek çıktılı soruda 100.</summary>
    public int WeightPercent { get; set; } = 100;
    /// <summary>Neden bu çıktı (yapay zekâ gerekçesi veya öğretim elemanının notu); boş olabilir.</summary>
    public string? Rationale { get; set; }
    public OutcomeLinkSource Source { get; set; } = OutcomeLinkSource.OgretimElemani;
}
