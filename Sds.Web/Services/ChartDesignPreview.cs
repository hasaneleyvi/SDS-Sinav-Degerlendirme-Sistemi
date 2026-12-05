namespace Sds.Web.Services;

/// <summary>
/// GEÇİCİ (Görev 33-B, Not 27): Puan Dağılımı grafiğinde iki tasarımı karşılaştırma anahtarı.
/// Sadece Development'ta görünür; seçim devre (circuit) boyunca kalır, sayfa yenilenince varsayılana (Tasarım 1) döner,
/// veritabanına yazılmaz. Tasarım seçilince bu sınıf, anahtar ve kullanılmayan CSS kaldırılacak.
/// </summary>
public class ChartDesignPreview
{
    public int Design { get; set; } = 1;
}
