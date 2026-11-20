namespace Sds.Web.Data.Entities;

/// <summary>
/// Optik form şablonu (Görev 25-B; Yönerge §3 adım 3 "yeni optik form şablonları kod değişikliği gerektirmeden tanımlanabilir").
/// Okuma ayarları şablonun SÜRÜMLERİNDE (OptikFormSetting) tutulur; şablon sadece ad, aktiflik ve varsayılan bilgisidir.
/// Şablonlar silinmez, pasif yapılır. Sürümleme kuralı: Services/OptikTemplateStore.
/// </summary>
public class OptikTemplate
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Pasif şablon sihirbazda seçilemez; eski sınavlar onu kullanmaya devam eder.</summary>
    public bool IsActive { get; set; } = true;
    /// <summary>Sihirbazda varsayılan seçili şablon (tek bir şablon; aktif olmalı).</summary>
    public bool IsDefault { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>
    /// Görev 36: şablonun fakültesi (her fakültenin kendi şablonları ve kendi varsayılanı; ad fakülte içinde benzersiz). Mevcut şablonlar
    /// migration'da ilk fakülteye (Teknoloji Fakültesi) bağlandı. null = fakülteye bağlanmamış eski kayıt (sadece hiç fakülte yokken oluşur).
    /// </summary>
    public int? FacultyId { get; set; }
    public Faculty? Faculty { get; set; }
    public List<OptikFormSetting> Versions { get; set; } = [];
}
