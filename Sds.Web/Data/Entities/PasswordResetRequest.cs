namespace Sds.Web.Data.Entities;

public enum PasswordResetStatus
{
    Bekliyor,
    Onaylandi,
    Reddedildi
}

/// <summary>"Şifremi Unuttum" talebi. Bölüm başkanı onaylar veya reddeder.</summary>
public class PasswordResetRequest
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public PasswordResetStatus Status { get; set; } = PasswordResetStatus.Bekliyor;
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Onay/red tarihi ve işlemi yapan bölüm başkanı (bekleyende boş).</summary>
    public DateTime? ProcessedAt { get; set; }
    public int? ProcessedByUserId { get; set; }
    public User? ProcessedBy { get; set; }
}
