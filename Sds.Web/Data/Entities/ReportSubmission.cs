namespace Sds.Web.Data.Entities;

/// <summary>
/// Görev 41-D (BMU Son Kontroller madde 11): dersin raporlarının Bölüm Başkanlığına gönderimi — ders + dönem bazında (ders kaydı
/// döneme bağlıdır). Kayıt yoksa durum Taslak. Bölüm Başkanı ve Dekanlık SADECE Gönderildi durumundaki raporları görür/indirir.
/// Her gönderme / revizyon isteme / yeniden gönderme işlem kaydına da yazılır.
/// </summary>
public class ReportSubmission
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public ReportSubmissionStatus Status { get; set; } = ReportSubmissionStatus.Taslak;
    /// <summary>Son gönderen (öğretim elemanı veya dersin yardımcısı) ve zamanı (UTC).</summary>
    public int? SubmittedByUserId { get; set; }
    public User? SubmittedByUser { get; set; }
    public DateTime? SubmittedAt { get; set; }
    /// <summary>Kaç kez gönderildi (yeniden gönderim sayısı + 1).</summary>
    public int SubmissionCount { get; set; }
    /// <summary>Son revizyon isteği: not (zorunlu), isteyen, zaman. Yeniden gönderilince silinmez (geçmiş işlem kaydında).</summary>
    public string? RevisionNote { get; set; }
    public int? RevisionRequestedByUserId { get; set; }
    public User? RevisionRequestedByUser { get; set; }
    public DateTime? RevisionRequestedAt { get; set; }
}

public enum ReportSubmissionStatus
{
    Taslak,
    Gonderildi,
    RevizyonIstendi
}
