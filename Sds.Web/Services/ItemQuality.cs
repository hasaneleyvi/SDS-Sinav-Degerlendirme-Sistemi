namespace Sds.Web.Services;

/// <summary>
/// Görev 51-B: soru güçlüğü ve ayırt edicilik SINIFI — TEK yer. Madde Güçlük ve Ayırt Edicilik tablosu (ekran + PDF/Excel/Word),
/// İyileştirme Önerileri, yapay zekâya giden veri metni ve sınavın genel değerlendirmesi taslağı aynı fonksiyonu ve AYNI kelimeleri kullanır.
/// <para>Güçlük (başarı oranından): ≥ %80 Çok Kolay · ≥ %60 Kolay · ≥ %40 Orta · ≥ %20 Zor · altı Çok Zor.</para>
/// <para>Ayırt edicilik (D): &lt; 0 Ters ayırt ediyor · &lt; 0,20 Zayıf · &lt; 0,30 Düzeltilebilir · &lt; 0,40 İyi · üstü Çok iyi.</para>
/// </summary>
public static class ItemQuality
{
    /// <summary>Başarı oranından güçlük düzeyi: 1 Çok Kolay … 5 Çok Zor.</summary>
    public static int DifficultyLevel(decimal successRate) => successRate switch
    {
        >= 80 => 1,
        >= 60 => 2,
        >= 40 => 3,
        >= 20 => 4,
        _ => 5
    };

    /// <summary>Güçlük düzeyinin etiketi ("Kolay").</summary>
    public static string DifficultyName(int level) => level switch
    {
        1 => "Çok Kolay",
        2 => "Kolay",
        3 => "Orta",
        4 => "Zor",
        _ => "Çok Zor"
    };

    /// <summary>Başarı oranından güçlük etiketi ("%81,6" → "Çok Kolay").</summary>
    public static string Difficulty(decimal successRate) => DifficultyName(DifficultyLevel(successRate));

    /// <summary>Ayırt edicilik etiketi ("-0,10" → "Ters ayırt ediyor").</summary>
    public static string Discrimination(decimal d) => d switch
    {
        < 0 => "Ters ayırt ediyor",
        < ItemDiscrimination.WeakBelow => "Zayıf",
        < 0.30m => "Düzeltilebilir",
        < 0.40m => "İyi",
        _ => "Çok iyi"
    };
}
