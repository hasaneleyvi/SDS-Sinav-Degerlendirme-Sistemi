namespace Sds.Web.Data.Entities;

/// <summary>Yapay zekânın bir soru için ayrıştırma durumu (veritabanında adıyla saklanır).</summary>
public enum AiParseStatus
{
    /// <summary>Soru, seçenekler ve tek cevap okundu.</summary>
    Okundu,
    /// <summary>Soru veya cevap okunamadı: cevap BOŞ bırakılır (uydurulmaz), öğretim elemanı doldurmadan onaylanamaz.</summary>
    Okunamadi,
    /// <summary>Okundu ama belirsiz (birden fazla cevap işareti, eksik seçenek…): öneri var, öğretim elemanı kontrol etmeli.</summary>
    DusukGuven
}

/// <summary>
/// Bir kitapçıktaki çoktan seçmeli sorunun metni ve seçenekleri + yapay zekâ önerisi + öğretim elemanı onayı (Görev 26).
/// Yönerge §3 adım 2: yapay zekâ soru no, metin, seçenek, cevap ve puanı ayrıştırır; anahtar öğretim elemanı onaylamadan
/// kesinleşmez. ApprovedAt null = TASLAK (cevap anahtarı henüz kaydedilmedi). Onayda cevap anahtarı <see cref="AnswerKeyItem"/>'a
/// yazılır (puanlamanın tek kaynağı odur); bu satır yapay zekânın önerdiğini ve öğretim elemanının onayladığını birlikte saklar
/// ("AI: B → Öğretim elemanı: C", Kabul Kriteri 5). Soru metinleri Görev 27 (ÖÇ eşleştirme) ve Görev 30 (soru bankası) içindir.
/// Karma sınavda sadece çoktan seçmeli bölüm (1..QuestionCount).
/// </summary>
public class BookletQuestion
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public string Booklet { get; set; } = string.Empty;
    public int QuestionNo { get; set; }
    public string Text { get; set; } = string.Empty;
    public string? OptionA { get; set; }
    public string? OptionB { get; set; }
    public string? OptionC { get; set; }
    public string? OptionD { get; set; }
    public string? OptionE { get; set; }

    // ----- Yapay zekâ önerisi (ayrıştırmadan sonra değişmez) -----
    /// <summary>Önerilen cevap ("C", "AC"); okunamadıysa boş (uydurulmaz).</summary>
    public string AiAnswer { get; set; } = string.Empty;
    /// <summary>Dosyada yazan puan; yoksa null.</summary>
    public decimal? AiPoints { get; set; }
    public AiParseStatus AiStatus { get; set; }
    public string? AiNote { get; set; }
    /// <summary>Öneriyi üreten istek (model ve sürüm oradadır). Kayıtlar silinmediği için yabancı anahtar yok.</summary>
    public int? AiRequestLogId { get; set; }
    /// <summary>Öneriyi üreten model, örn. "demo-ayristirici 1.0" (kopya).</summary>
    public string? AiModel { get; set; }

    // ----- Öğretim elemanı onayı -----
    public string? ApprovedAnswer { get; set; }
    public decimal? ApprovedPoints { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? ApprovedByUserId { get; set; }

    public string?[] Options => [OptionA, OptionB, OptionC, OptionD, OptionE];

    /// <summary>Öğretim elemanı yapay zekânın önerdiği cevabı değiştirdi (okunamayan soruyu doldurmak dahil).</summary>
    public bool AnswerCorrected => ApprovedAt is not null && ApprovedAnswer != AiAnswer;

    /// <summary>Öğretim elemanı dosyada yazan puanı değiştirdi.</summary>
    public bool PointsCorrected => ApprovedAt is not null && AiPoints is not null && ApprovedPoints != AiPoints;
}
