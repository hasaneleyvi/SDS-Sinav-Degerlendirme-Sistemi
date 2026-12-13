namespace Sds.Web.Data.Entities;

/// <summary>
/// "Sınavın Değerlendirmesi" (Görev 28-B, Yönerge §4: öğretim elemanı öneriyi kabul eder, düzenler veya kendi değerlendirmesini yazar).
/// Sınav başına bir serbest metin; kabul edilen önerilerden taslak oluşturulabilir. Kim / ne zaman kaydettiği saklanır; her kayıt işlem
/// kaydına da yazılır. Kapalı dönemde değiştirilemez. Sınav silinince silinir.
/// Görev 43-C (madde 10): yapay zekâ taslağı (AiDraftText, model, zaman) ayrıca saklanır; kaydedilen metnin kaynağı (Source) sunucuda,
/// kayıt anında taslakla karşılaştırılarak belirlenir. Taslak tek başına hiçbir zaman değerlendirme sayılmaz (Text değişmez).
/// </summary>
public class ExamEvaluation
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public string Text { get; set; } = string.Empty;
    /// <summary>Son kayıt zamanı (UTC).</summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? UpdatedByUserId { get; set; }
    /// <summary>Kaydeden kullanıcının adı (kayıt anındaki kopya).</summary>
    public string UpdatedByName { get; set; } = string.Empty;

    /// <summary>Kaydedilen metnin kaynağı (Görev 43-C). Görev 43 öncesi kayıtlar: Öğretim elemanı.</summary>
    public ExamEvaluationSource Source { get; set; } = ExamEvaluationSource.OgretimElemani;
    /// <summary>Son yapay zekâ taslağı (kaydedilmemiş öneri; Text'ten ayrı). Yoksa null.</summary>
    public string? AiDraftText { get; set; }
    /// <summary>Taslağı üreten model ve sürüm ("demo-degerlendirme 1.0").</summary>
    public string? AiModel { get; set; }
    public DateTime? AiDraftAt { get; set; }
}

/// <summary>Kaydedilen değerlendirmenin kaynağı (rapordaki "Kaynak" satırı).</summary>
public enum ExamEvaluationSource
{
    /// <summary>Öğretim elemanı yazdı (yapay zekâ taslağı kullanılmadı).</summary>
    OgretimElemani,
    /// <summary>Yapay zekâ taslağı değiştirilmeden kabul edildi.</summary>
    YapayZeka,
    /// <summary>Yapay zekâ taslağı öğretim elemanı tarafından düzenlendi.</summary>
    YapayZekaDuzenlendi
}
