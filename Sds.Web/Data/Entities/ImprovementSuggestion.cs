namespace Sds.Web.Data.Entities;

/// <summary>İyileştirme önerisinin türü (Yönerge §4 örnekleri; veritabanında adıyla saklanır).</summary>
public enum ImprovementKind
{
    /// <summary>Öğrenme çıktısı başarısı hedefin altında → çıktıya daha fazla ders süresi / örnek soru.</summary>
    CiktiDusuk,
    /// <summary>Soru başarısı düşük → konu tekrarı / örnek çözüm.</summary>
    SoruDusuk,
    /// <summary>Çok sayıda öğrenci aynı yanlış şıkkı seçmiş → soru ifadesini / çeldiriciyi inceleyin.</summary>
    Celdirici,
    /// <summary>Ayırt edicilik çok düşük veya negatif → soruyu gözden geçirin.</summary>
    AyirtEdicilikDusuk,
    /// <summary>Görev 32: tekrarlanan sorunun başarısı önceki kullanımlara göre belirgin düştü → konuyu / soruyu gözden geçirin.</summary>
    TekrarDusus
}

public enum ImprovementPriority
{
    Yuksek,
    Orta,
    Dusuk
}

/// <summary>Öğretim elemanının kararı (Yönerge §4: kabul eder, düzenler veya kendi değerlendirmesini yazar).</summary>
public enum ImprovementSuggestionStatus
{
    /// <summary>Karar verilmedi.</summary>
    Bekliyor,
    /// <summary>Yapay zekâ metni değiştirilmeden kabul edildi.</summary>
    Kabul,
    /// <summary>Öğretim elemanı metni düzenleyerek kabul etti (AI → Öğretim elemanı).</summary>
    Duzenlendi,
    /// <summary>Reddedildi.</summary>
    Reddedildi
}

/// <summary>
/// Yapay zekânın sınav için iyileştirme önerisi (Görev 28, Yönerge §4 "İyileştirme önerileri", Kabul Kriteri 8). Öneri, Sınav Başarı
/// Analiz Raporu'nun TOPLU istatistiklerinden üretilir (öğrenci verisi gitmez) ve kaydedilmeden önce sunucuda aynı analizle
/// doğrulanır (<c>ImprovementVerifier</c>): kanıttaki her sayı analizle aynı olmalıdır. Öneri hiçbir notu değiştirmez.
/// <para>DataFingerprint: üretim anındaki analiz verisinin özeti; not düzeltmesi vb. sonrası farklıysa öneri "Güncel değil".</para>
/// Yeniden üretilince sınavın önceki önerileri silinir (kararlar işlem kaydında; eyleme dönüştürülen öneri eylemde kopyalanmıştır).
/// </summary>
public class ImprovementSuggestion
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    /// <summary>Ekrandaki sıra (öncelik, tür, soru no).</summary>
    public int OrderNo { get; set; }
    public ImprovementKind Kind { get; set; }
    public ImprovementPriority Priority { get; set; }
    /// <summary>Yapay zekânın öneri metni (değişmez).</summary>
    public string AiText { get; set; } = string.Empty;
    /// <summary>Yapay zekânın gerekçesi (soru, oran, çıktı).</summary>
    public string Rationale { get; set; } = string.Empty;
    /// <summary>Kanıt (JSON, <c>ImprovementEvidence</c>): soru no, oran, şık, ÖÇ, eşik…</summary>
    public string EvidenceJson { get; set; } = "{}";
    /// <summary>"demo-iyilestirme 1.0".</summary>
    public string? AiModel { get; set; }
    public int? AiRequestLogId { get; set; }
    /// <summary>Üretim anındaki analiz verisinin SHA-256 özeti (<c>ImprovementRules.Fingerprint</c>).</summary>
    public string DataFingerprint { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ImprovementSuggestionStatus Status { get; set; } = ImprovementSuggestionStatus.Bekliyor;
    /// <summary>Öğretim elemanının düzenlediği metin (sadece Düzenlendi).</summary>
    public string? EditedText { get; set; }
    public DateTime? DecidedAt { get; set; }
    public int? DecidedByUserId { get; set; }
    /// <summary>Karar anındaki kullanıcı adı (kopya).</summary>
    public string? DecidedByName { get; set; }

    /// <summary>Geçerli metin: düzenlendiyse öğretim elemanınınki, değilse yapay zekânınki.</summary>
    public string FinalText => Status == ImprovementSuggestionStatus.Duzenlendi && !string.IsNullOrWhiteSpace(EditedText) ? EditedText! : AiText;
}
