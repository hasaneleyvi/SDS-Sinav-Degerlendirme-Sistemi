namespace Sds.Web.Data.Entities;

/// <summary>
/// Bir akademik dönemin notlandırma kuralı: Vize/Final ağırlıkları ve harf notu alt sınırları.
/// Her dönemin kendi kuralı vardır (dönem kapanınca değişmez → geçmiş harf notları değişmez).
/// Bütünleme, Final'in yerine aynı ağırlıkla geçer; ayrı ağırlığı yoktur.
/// </summary>
public class GradingRule
{
    public int Id { get; set; }
    public int AcademicTermId { get; set; }
    public AcademicTerm AcademicTerm { get; set; } = null!;
    /// <summary>Vize ağırlığı (%), örn. 40.</summary>
    public int MidtermPercent { get; set; }
    /// <summary>Final (veya Bütünleme) ağırlığı (%), örn. 60. Vize + Final = 100.</summary>
    public int FinalPercent { get; set; }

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
