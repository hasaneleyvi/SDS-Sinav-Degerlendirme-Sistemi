namespace Sds.Web.Data.Entities;

/// <summary>
/// Görev 33 (Hızlı Tur): kullanıcının bir rol turunu gördüğü bilgisi. Kullanıcı + tur anahtarı başına bir satır
/// (<see cref="Sds.Web.Services.QuickTours"/>: Rektorluk, Dekanlik, BolumBaskani, OgretimUyesi, Yardimci).
/// Bölüm Başkanı'nın Yönetim ve Derslerim görünümleri ayrı anahtardır. Satır yoksa tur ilk girişte otomatik açılır.
/// </summary>
public class UserTourView
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public string TourKey { get; set; } = string.Empty;
    public DateTime SeenAt { get; set; } = DateTime.UtcNow;
}
