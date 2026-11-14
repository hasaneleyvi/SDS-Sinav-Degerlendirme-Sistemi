namespace Sds.Web.Data.Entities;

/// <summary>Yapay zekâ isteğinin sonucu (veritabanında adıyla saklanır).</summary>
public enum AiRequestStatus
{
    Basarili,
    Hata
}

/// <summary>
/// Yapay zekâ isteği kaydı (Yönerge §4 Temel ilke: kullanılan model ve sürümü kaydedilir; gönderilen veriler kimliksizleştirilir).
/// Her istekte (başarılı veya hatalı) bir satır yazılır; kayıtlar silinmez ve değiştirilmez. Dekanlık "Yapay Zekâ Kayıtları"
/// sayfasında salt okunur görür. Sınava / kullanıcıya yabancı anahtar YOK: sınav silinse de kayıt (kopyalanan adlarla) kalır.
/// Gönderilen metnin kendisi SAKLANMAZ (sadece uzunluğu ve maskelenen öğe sayısı).
/// </summary>
public class AiRequestLog
{
    public int Id { get; set; }
    /// <summary>İstek zamanı (UTC).</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? UserId { get; set; }
    /// <summary>İstek anındaki kullanıcı adı (kopya).</summary>
    public string UserName { get; set; } = string.Empty;
    public int? ExamId { get; set; }
    /// <summary>İstek anındaki sınav adı, örn. "3301767 Bulut Bilişim (2026-2027 Güz) · Ara Sınav · Kitapçık A".</summary>
    public string? ExamLabel { get; set; }
    /// <summary>Sınavın dersinin bölümü (filtre için).</summary>
    public int? DepartmentId { get; set; }
    /// <summary>Amaç, örn. "Cevap anahtarı ayrıştırma" (<c>AiPurposes</c>).</summary>
    public string Purpose { get; set; } = string.Empty;
    /// <summary>appsettings "Ai:Provider", örn. "Demo".</summary>
    public string Provider { get; set; } = string.Empty;
    public string ModelName { get; set; } = string.Empty;
    public string ModelVersion { get; set; } = string.Empty;
    /// <summary>Metin gönderilmeden önce kimliksizleştirildi mi (her zaman true; hata durumunda gönderim yapılmaz).</summary>
    public bool Anonymized { get; set; }
    /// <summary>Maskelenen öğe sayısı (e-posta + numara + ad soyad).</summary>
    public int MaskedCount { get; set; }
    /// <summary>Okunur özet, örn. "1 e-posta, 0 numara, 1 ad soyad".</summary>
    public string? MaskedSummary { get; set; }
    /// <summary>Gönderilen (kimliksizleştirilmiş) metnin karakter sayısı.</summary>
    public int InputLength { get; set; }
    /// <summary>Dönen öğe sayısı (örn. ayrıştırılan soru).</summary>
    public int ItemCount { get; set; }
    public long DurationMs { get; set; }
    public AiRequestStatus Status { get; set; }
    /// <summary>Hata mesajı (kullanıcıya gösterilebilir Türkçe metin).</summary>
    public string? ErrorMessage { get; set; }
}
