namespace Sds.Web.Services;

/// <summary>Bir harfin alt sınırı: ağırlıklı ortalama ≥ MinScore ise bu harf (üstteki harfler önce denenir).</summary>
public record LetterBound(string Letter, int MinScore);

/// <summary>Bir dönemin notlandırma kuralı (veritabanından bağımsız; hesaplamada kullanılır).</summary>
public record GradingRuleData(int MidtermPercent, int FinalPercent, IReadOnlyList<LetterBound> Letters);

/// <summary>
/// Notlandırma kurallarının TEK yeri (veritabanı yok, saf fonksiyonlar): varsayılanlar, doğrulama,
/// ağırlıklı ortalama ve harf notu. Hoca kuralı değiştirmek isterse sadece bu dosya değişir.
/// </summary>
public static class GradeRules
{
    /// <summary>Harfler büyükten küçüğe; son harf (FF) her zaman 0'dan başlar.</summary>
    public static readonly IReadOnlyList<string> LetterOrder = ["AA", "BA", "BB", "CB", "CC", "DC", "FF"];

    public const string FailLetter = "FF";
    public const int DefaultMidtermPercent = 40;
    public const int DefaultFinalPercent = 60;

    public static GradingRuleData Default { get; } = new(DefaultMidtermPercent, DefaultFinalPercent,
    [
        new("AA", 88), new("BA", 80), new("BB", 73), new("CB", 66),
        new("CC", 60), new("DC", 50), new("FF", 0)
    ]);

    // ---------- Doğrulama (arayüz ve sunucu aynı metodu çağırır) ----------

    /// <summary>Vize ve Final ağırlıkları 0-100 arasında ve toplamı 100 olmalı. Hata yoksa null.</summary>
    public static string? ValidateWeights(int midtermPercent, int finalPercent)
    {
        if (midtermPercent is < 0 or > 100 || finalPercent is < 0 or > 100)
            return "Ağırlıklar 0 ile 100 arasında olmalıdır.";
        if (midtermPercent + finalPercent != 100)
            return $"Vize ve Final ağırlıklarının toplamı 100 olmalıdır (şu an {midtermPercent + finalPercent}).";
        return null;
    }

    /// <summary>
    /// Harf tablosu: 7 harf doğru sırada, alt sınırlar 0-100 arasında ve kesin azalan, FF = 0.
    /// Üst sınırlar alt sınırlardan hesaplandığı için boşluk ve çakışma oluşamaz.
    /// </summary>
    public static List<string> ValidateLetters(IReadOnlyList<LetterBound> letters)
    {
        var errors = new List<string>();
        if (letters.Count != LetterOrder.Count || !letters.Select(l => l.Letter).SequenceEqual(LetterOrder))
        {
            errors.Add("Harf tablosu AA, BA, BB, CB, CC, DC, FF harflerinden oluşmalıdır.");
            return errors;
        }

        for (var i = 0; i < letters.Count; i++)
        {
            var current = letters[i];
            if (current.MinScore is < 0 or > 100)
                errors.Add($"{current.Letter} alt sınırı 0 ile 100 arasında olmalıdır.");
            else if (i > 0 && current.MinScore >= letters[i - 1].MinScore)
                errors.Add($"{current.Letter} alt sınırı, {letters[i - 1].Letter} alt sınırından ({letters[i - 1].MinScore}) küçük olmalıdır.");
        }
        if (letters[^1].MinScore != 0)
            errors.Add("FF alt sınırı 0 olmalıdır.");
        return errors;
    }

    public static List<string> Validate(GradingRuleData rule)
    {
        var errors = new List<string>();
        if (ValidateWeights(rule.MidtermPercent, rule.FinalPercent) is { } weightError)
            errors.Add(weightError);
        errors.AddRange(ValidateLetters(rule.Letters));
        return errors;
    }

    // ---------- Hesaplama ----------

    /// <summary>
    /// Ağırlıklı ortalama = Vize × Vize% + EtkinSınav × Final%. 2 ondalığa KESİLİR (yukarı yuvarlanmaz):
    /// ekranda görünen değer ile harf notu her zaman tutarlıdır (87,996 → 87,99 → BA).
    /// </summary>
    public static decimal WeightedAverage(decimal midterm, decimal effectiveExam, int midtermPercent, int finalPercent)
    {
        var value = midterm * midtermPercent / 100m + effectiveExam * finalPercent / 100m;
        return Math.Truncate(value * 100m) / 100m;
    }

    /// <summary>
    /// Harf notu: ortalama ≥ alt sınır olan ilk (en yüksek) harf. YUVARLAMA YOK: 87,6 → BA, 49,99 → FF.
    /// Kural değişirse (örn. yuvarlama istenirse) sadece burası değişir.
    /// </summary>
    public static string LetterFor(decimal average, IReadOnlyList<LetterBound> letters)
    {
        foreach (var bound in letters.OrderByDescending(l => l.MinScore))
        {
            if (average >= bound.MinScore)
                return bound.Letter;
        }
        return FailLetter;
    }

    /// <summary>Başarılı = harf FF değil.</summary>
    public static bool IsPassing(string letter) => letter != FailLetter;

    /// <summary>
    /// Ekranda gösterilen üst sınır: AA için 100, diğerleri için bir üstteki harfin alt sınırının hemen altı
    /// (yuvarlama olmadığı için 2 ondalıkla, örn. BA: 80 – 87,99).
    /// </summary>
    public static decimal UpperBound(IReadOnlyList<LetterBound> letters, int index) =>
        index == 0 ? 100m : letters[index - 1].MinScore - 0.01m;
}
