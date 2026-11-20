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

    /// <summary>
    /// Görev 36: kuralın fakültesi (her fakültenin kendi kuralı; dönem + fakülte benzersiz). Mevcut kurallar migration'da ilk fakülteye
    /// (Teknoloji Fakültesi) bağlandı. null = fakülteye bağlanmamış eski kayıt (sadece hiç fakülte yokken oluşur; tüm fakültelere geçerli).
    /// Fakültenin o dönem için kuralı yoksa varsayılan kural (GradeRules.Default) kullanılır.
    /// </summary>
    public int? FacultyId { get; set; }
    public Faculty? Faculty { get; set; }

    /// <summary>Varsayılan değerlendirme planı (Dekanlık). Derse özel planı olmayan dersler bunu kullanır.</summary>
    public List<DefaultPlanItem> PlanItems { get; set; } = [];

    public List<LetterGradeThreshold> Letters { get; set; } = [];

    /// <summary>
    /// Öğrenme çıktısı başarı eşiği (%), Dekanlık varsayılanı (Görev 27, Yönerge §5 "eşik ayarlanabilir"): öğrencinin ÖÇ puanı
    /// (ağırlıklı) bu yüzdenin altında değilse o çıktıda başarılıdır. Dönem bazında → kapalı dönemin sonuçları değişmez.
    /// </summary>
    public int OutcomeThresholdPercent { get; set; } = 50;

    /// <summary>
    /// Tekrarlanan soruda belirgin başarı düşüşü eşiği (puan; Görev 32, danışman 18-11): soru bankasındaki önceki başarı ortalaması −
    /// bu sınavın başarısı bu değere eşit veya büyükse analiz sayfasında ↓ ve uyarı. Dönem bazında (Dekanlık), varsayılan 10.
    /// </summary>
    public int RepeatDropThresholdPoints { get; set; } = 10;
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
