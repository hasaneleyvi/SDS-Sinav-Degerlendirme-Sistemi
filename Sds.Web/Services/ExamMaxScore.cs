namespace Sds.Web.Services;

/// <summary>
/// Görev 31-B (Not 26a, hoca sözlü — ZORUNLU): sınavın maksimum puanı sabit 100'dür; sihirbaz Adım 2'de sadece gösterilir.
/// Sunucu 100 dışını reddeder. Tek istisna: bu kuraldan ÖNCE başka bir maksimum puanla kaydedilmiş eski sınav aynı değerle
/// yeniden kaydedilebilir (eski sınavlar bozulmasın; yeni sınavın varsayılanı zaten 100 olduğu için yeni değer girilemez).
/// Karma sınavdaki "Çoktan Seçmeli Bölüm Puanı" maksimum puan değildir (bölüm payı); serbest kalır, toplam yine 100.
/// </summary>
public static class ExamMaxScore
{
    public const decimal Fixed = 100;

    public const string Message = "Maksimum puan 100'dür ve değiştirilemez.";

    /// <summary>İstenen maksimum puan kabul edilir mi: 100 veya sınavda zaten kayıtlı (eski) değer. Hata yoksa null.</summary>
    public static string? Validate(decimal requested, decimal stored) =>
        requested == Fixed || requested == stored ? null : Message;
}
