namespace Sds.Web.Data.Entities;

/// <summary>
/// Bir öğrencinin sınav puanına yapılan elle ayarlamalar (bonus, manuel düzeltme, proje notu).
/// ExamScore'dan ayrı tutulur: yeniden puanlama ExamScore kayıtlarını silip yazdığı için ayarlamalar kaybolmaz.
/// </summary>
public class ScoreAdjustment
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public string StudentNumber { get; set; } = string.Empty;
    /// <summary>Toplam bonus (eksi olabilir); eklenen bonuslar toplanır.</summary>
    public decimal Bonus { get; set; }
    /// <summary>İtiraz sonrası elle girilen sınav puanı; varsa ham puan + bonus yerine kullanılır.</summary>
    public decimal? ManualScore { get; set; }
    public string? ManualNote { get; set; }
    /// <summary>Excel'den yüklenen proje notu (0-100).</summary>
    public decimal? ProjectScore { get; set; }
}
