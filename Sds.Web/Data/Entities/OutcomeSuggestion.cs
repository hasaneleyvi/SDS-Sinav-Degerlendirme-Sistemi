namespace Sds.Web.Data.Entities;

/// <summary>Yapay zekâ soru–çıktı önerisinin durumu (veritabanında adıyla saklanır).</summary>
public enum OutcomeSuggestionStatus
{
    /// <summary>Öğretim elemanı henüz karar vermedi (öneri ilişkilere YAZILMADI).</summary>
    Bekliyor,
    /// <summary>Değiştirilmeden kabul edildi → ilişkiler "Yapay zekâ" kaynağıyla yazıldı.</summary>
    Kabul,
    /// <summary>Öğretim elemanı düzenleyerek uyguladı → ilişkiler "Öğretim elemanı" kaynağıyla yazıldı (AI → öğretim elemanı kaydı).</summary>
    Duzenlendi,
    /// <summary>Öğretim elemanı öneriyi sildi (ilişkiler değişmedi).</summary>
    Silindi
}

/// <summary>
/// Yapay zekânın bir soru için soru–çıktı önerisi (Görev 27, Yönerge §3 adım 5 ve §4). Öneri TASLAKTIR: öğretim elemanı kabul
/// etmeden <see cref="OutcomeQuestion"/> yazılmaz. Karar (kabul / düzenleme / silme) bu satırda saklanır; düzenlenen satırda
/// "AI: ÖÇ1 Birincil %100 → Öğretim elemanı: ÖÇ1 Birincil %70 + ÖÇ2 İkincil %30" (Görev 26'daki cevap anahtarı düzeltmesi gibi).
/// Yeniden öneri istenince sınavın önceki önerileri silinir (kararlar işlem kaydında kalır).
/// </summary>
public class OutcomeSuggestion
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    /// <summary>A kitapçığındaki soru no.</summary>
    public int QuestionNo { get; set; }

    /// <summary>Önerilen ilişkiler: "çıktıId:Rol:ağırlık;…" (OutcomeSuggestionCodec). Boş = öneri yok.</summary>
    public string SuggestedLinks { get; set; } = string.Empty;
    /// <summary>Okunur öneri, örn. "ÖÇ2 Birincil %70 + ÖÇ3 İkincil %30" (öneri anındaki etiketlerle).</summary>
    public string? SuggestedSummary { get; set; }
    public string? Rationale { get; set; }
    /// <summary>Öneri yoksa nedeni ("Öneri yok, elle eşleştirin.").</summary>
    public string? Note { get; set; }
    public int? AiRequestLogId { get; set; }
    /// <summary>"demo-eslestirici 1.0".</summary>
    public string? AiModel { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public OutcomeSuggestionStatus Status { get; set; } = OutcomeSuggestionStatus.Bekliyor;
    /// <summary>Uygulanan ilişkiler (düzenlendiyse öğretim elemanının hali), aynı biçim.</summary>
    public string? AppliedLinks { get; set; }
    /// <summary>"AI: … → Öğretim elemanı: …" (sadece düzenlenen satırda).</summary>
    public string? CorrectionLabel { get; set; }
    public DateTime? DecidedAt { get; set; }
    public int? DecidedByUserId { get; set; }
}
