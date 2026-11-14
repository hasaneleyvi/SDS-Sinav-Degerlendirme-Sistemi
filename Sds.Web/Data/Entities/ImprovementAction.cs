namespace Sds.Web.Data.Entities;

/// <summary>İyileştirme eyleminin durumu (veritabanında adıyla saklanır).</summary>
public enum ImprovementActionStatus
{
    Planlandi,
    Uygulandi,
    EtkisiOlculdu
}

/// <summary>
/// Sürekli iyileştirme eylemi (Görev 28-C, Yönerge §5 "Kararlaştırılan önlemler ve sonraki dönemlerdeki etkileri kaydedilir (MÜDEK)").
/// Eylem, KARAR verildiği dönemdeki ders kaydına (<see cref="CourseId"/>) bağlıdır ve <see cref="ApplyTermId"/> döneminde uygulanır.
/// Ders her dönem ayrı kayıt olduğundan eylemler ders KODU + bölüm ile listelenir (Sürekli İyileştirme sayfası).
/// <para>Etki kaydedilmez, her açılışta hesaplanır: karar dönemindeki ÖÇ başarısı → uygulama dönemindeki aynı KODLU ÖÇ başarısı
/// (Dönem Analiz Raporu hesabı). ÖÇ kodu kalıcıdır (sürümden bağımsız); tanım değiştiyse ekranda belirtilir.</para>
/// <para>Program çıktısı (PÇ) hazırlığı: eylem çıktıyı veritabanı kimliğiyle değil kalıcı KODLA (<see cref="OutcomeCode"/>) gösterir.
/// İleride ÖÇ ↔ PÇ eşleştirmesi (ör. <c>ProgramOutcome</c> + <c>OutcomeProgramLink(LearningOutcomeId, ProgramOutcomeId, katkı)</c>) eklendiğinde
/// eylem etkisi bu kod üzerinden PÇ'ye toplanabilir; bu tabloda değişiklik gerekmez.</para>
/// </summary>
public class ImprovementAction
{
    public int Id { get; set; }
    /// <summary>Kararın alındığı dönemdeki ders kaydı (karar dönemi = bu dersin dönemi).</summary>
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    /// <summary>Uygulanacak dönem (karar döneminden önce olamaz).</summary>
    public int ApplyTermId { get; set; }
    public AcademicTerm ApplyTerm { get; set; } = null!;

    public string Text { get; set; } = string.Empty;
    /// <summary>İlgili öğrenme çıktısının kalıcı kodu ("ÖÇ3"); boş olabilir (o zaman etki ölçülmez).</summary>
    public string? OutcomeCode { get; set; }
    /// <summary>İlgili soru(lar), örn. "2, 9" (bilgi amaçlı).</summary>
    public string? QuestionNos { get; set; }
    public ImprovementActionStatus Status { get; set; } = ImprovementActionStatus.Planlandi;
    public string? Responsible { get; set; }
    public string? Notes { get; set; }

    /// <summary>Kaynak: "Elle" veya "Yapay zekâ önerisi (… ) → kabul" (öneri yeniden üretilse de metin burada kalır).</summary>
    public string Source { get; set; } = string.Empty;
    /// <summary>Öneriden dönüştürüldüyse sınav (sınav silinirse boşalır).</summary>
    public int? SourceExamId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = string.Empty;
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedByName { get; set; }
}
