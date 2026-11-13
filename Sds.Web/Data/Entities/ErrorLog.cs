namespace Sds.Web.Data.Entities;

/// <summary>
/// Uygulamada yakalanmayan hata. Kullanıcıya sadece genel bir Türkçe mesaj gösterilir;
/// ayrıntı (stack trace) sadece burada saklanır ve sadece Dekanlık görür.
/// </summary>
public class ErrorLog
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Hata anında giriş yapmış kullanıcı (yoksa null).</summary>
    public int? UserId { get; set; }
    /// <summary>Hatanın olduğu adres, örn. "/sinav/5/giris".</summary>
    public string? Path { get; set; }
    public string Message { get; set; } = string.Empty;
    /// <summary>Hata türü ve stack trace.</summary>
    public string? Detail { get; set; }
    /// <summary>"Error" veya "Critical".</summary>
    public string Level { get; set; } = "Error";
}
