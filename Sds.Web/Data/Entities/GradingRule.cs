namespace Sds.Web.Data.Entities;

/// <summary>
/// Bir akademik dönemin notlandırma kuralı: varsayılan değerlendirme planı (bileşen + ağırlık) ve harf notu alt sınırları.
/// Her dönemin kendi kuralı vardır (dönem kapanınca değişmez → geçmiş harf notları değişmez).
/// Bütünleme, Final'in yerine aynı ağırlıkla geçer; plana ayrıca eklenmez.
/// </summary>
public class GradingRule
{
    public int Id { get; set; }
    public int AcademicTermId { get; set; }
    public AcademicTerm AcademicTerm { get; set; } = null!;

    /// <summary>Varsayılan değerlendirme planı (Dekanlık). Derse özel planı olmayan dersler bunu kullanır.</summary>
    public List<DefaultPlanItem> PlanItems { get; set; } = [];

    public List<LetterGradeThreshold> Letters { get; set; } = [];
}

/// <summary>Bir harf notunun alt sınırı (ortalama ≥ alt sınır). Üst sınır, bir üstteki harfin alt sınırından hesaplanır.</summary>
public class LetterGradeThreshold
{
    public int Id { get; set; }
    public int GradingRuleId { get; set; }
    public GradingRule GradingRule { get; set; } = null!;
    /// <summary>"AA", "BA" ... "FF".</summary>
    public string Letter { get; set; } = string.Empty;
    public int MinScore { get; set; }
}
