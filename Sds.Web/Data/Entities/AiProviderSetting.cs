namespace Sds.Web.Data.Entities;

/// <summary>
/// Görev 42-C: Yapay zekâ sağlayıcı ayarı (tek satır, Id = 1). Rektörlük "Yapay Zekâ Ayarları" sayfasından değiştirir.
/// API anahtarı DÜZ METİN olarak SAKLANMAZ: ASP.NET Core DataProtection ile şifrelenir (<see cref="EncryptedApiKey"/>); ekranda sadece
/// son 4 karakter (<see cref="ApiKeyLast4"/>) gösterilir. Anahtar appsettings'e veya git'e yazılmaz, işlem kaydına asla girmez.
/// </summary>
public class AiProviderSetting
{
    public int Id { get; set; }

    /// <summary>"Demo" veya "Claude" (<see cref="Services.AiProviders"/>).</summary>
    public string Provider { get; set; } = "Demo";

    /// <summary>Gerçek sağlayıcının model adı (örn. "claude-opus-5-5").</summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>DataProtection ile şifrelenmiş API anahtarı (yoksa null).</summary>
    public string? EncryptedApiKey { get; set; }

    /// <summary>Anahtarın son 4 karakteri (ekranda "••••abcd").</summary>
    public string? ApiKeyLast4 { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? UpdatedByUserId { get; set; }
    public string? UpdatedByName { get; set; }
}
