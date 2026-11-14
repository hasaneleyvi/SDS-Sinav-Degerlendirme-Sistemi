namespace Sds.Web.Data.Entities;

/// <summary>
/// "Sınavın Değerlendirmesi" (Görev 28-B, Yönerge §4: öğretim elemanı öneriyi kabul eder, düzenler veya kendi değerlendirmesini yazar).
/// Sınav başına bir serbest metin; kabul edilen önerilerden taslak oluşturulabilir. Kim / ne zaman kaydettiği saklanır; her kayıt işlem
/// kaydına da yazılır. Kapalı dönemde değiştirilemez. Sınav silinince silinir.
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
}
