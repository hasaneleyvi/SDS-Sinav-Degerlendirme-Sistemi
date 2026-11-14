namespace Sds.Web.Data.Entities;

/// <summary>
/// Sınavın soru dosyası (Yönerge §3 adım 1: soru dosyası PDF/Word yüklenir). Kitapçık başına en fazla bir dosya; isteğe bağlı.
/// Dosya ve çıkarılan metin sınavla saklanır (sınav silinince silinir). Yükleme/değiştirme/silme işlem kaydına yazılır.
/// Çıkarılan metin KİŞİSEL VERİ içerebilir (başlıktaki ad, e-posta): yapay zekâya gönderilmeden önce kimliksizleştirilir.
/// </summary>
public class ExamQuestionFile
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    /// <summary>"A", "B", "C" veya "D".</summary>
    public string Booklet { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public byte[] Content { get; set; } = [];
    public long SizeBytes { get; set; }
    /// <summary>Yüklemede çıkarılan düz metin (görseller <c>[GÖRSEL]</c> olarak işaretli).</summary>
    public string ExtractedText { get; set; } = string.Empty;
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
    public int? UploadedByUserId { get; set; }
}
