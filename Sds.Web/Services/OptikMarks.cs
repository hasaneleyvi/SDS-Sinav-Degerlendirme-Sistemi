namespace Sds.Web.Services;

/// <summary>Bir sorudaki işaretin türü.</summary>
public enum MarkKind
{
    /// <summary>Geçerli şık (A–E).</summary>
    Answer,
    Blank,
    /// <summary>Birden fazla şık işaretlenmiş (optik okuyucu çift işaret karakteri yazar).</summary>
    Double,
    /// <summary>A–E, boş ve çift dışındaki karakter.</summary>
    Invalid
}

/// <summary>
/// Optik işaret kuralları — TEK yer (Görev 25-A; Yönerge §3 adım 3 "boş ve çift işaretler işlenir", Kabul kriteri 4).
/// <para>
/// Okurken (OptikParser) şablonun karakterleri STANDART karakterlere çevrilir ve sınava böyle kaydedilir:
/// boşluk ve şablonun "boş işaret karakterleri" → ' ', şablonun "çift işaret karakteri" → '*', diğerleri aynen
/// (A–E dışındaysa geçersiz). Ham dosyada '*' var ama şablonun çift karakteri başka ise '*' geçersizdir ve '?' olarak saklanır.
/// </para>
/// <para>
/// Puanlama ve analiz sadece standart karakterlere bakar (<see cref="Classify"/>); böylece şablon sonradan değişse de
/// daha önce yüklenmiş sınavların sonucu değişmez. Çift ve geçersiz işaret 0 puandır ("Birden fazla şıkkı doğru kabul et"
/// ayarı bunu değiştirmez: o ayar cevap anahtarında birden çok doğru şık tanımlar, öğrencinin çift işaretini doğru saymaz).
/// </para>
/// </summary>
public static class OptikMarks
{
    /// <summary>Geçerli şıklar.</summary>
    public const string Choices = "ABCDE";

    /// <summary>Kayıtlı cevaplarda boş.</summary>
    public const char StoredBlank = ' ';
    /// <summary>Kayıtlı cevaplarda çift işaret.</summary>
    public const char StoredDouble = '*';
    /// <summary>Ham '*' çift karakteri değilse geçersiz olarak bu karakterle saklanır.</summary>
    public const char StoredInvalidStar = '?';

    /// <summary>Varsayılan boş işaret karakterleri: boşluk ve '-'.</summary>
    public const string DefaultBlankChars = " -";
    /// <summary>Varsayılan çift işaret karakteri.</summary>
    public const string DefaultDoubleChar = "*";

    /// <summary>Okurken: ham karakter → kayıtlı (standart) karakter. Boşluk her zaman boştur.</summary>
    public static char Normalize(char raw, string? blankChars, string? doubleChar)
    {
        if (char.IsWhiteSpace(raw) || (blankChars ?? DefaultBlankChars).Contains(raw))
            return StoredBlank;
        var doubleMark = string.IsNullOrEmpty(doubleChar) ? DefaultDoubleChar[0] : doubleChar[0];
        if (raw == doubleMark)
            return StoredDouble;
        return raw == StoredDouble ? StoredInvalidStar : raw;
    }

    /// <summary>Kayıtlı karakterin türü (puanlama, soru analizi, çıktı başarısı ve uyarı listesi aynı kuralı kullanır).</summary>
    public static MarkKind Classify(char stored)
    {
        if (char.IsWhiteSpace(stored))
            return MarkKind.Blank;
        if (stored == StoredDouble)
            return MarkKind.Double;
        return Choices.Contains(char.ToUpperInvariant(stored)) ? MarkKind.Answer : MarkKind.Invalid;
    }

    /// <summary>Kayıtlı cevap dizisinde sorunun karakteri (dizi kısaysa boş).</summary>
    public static char StoredAt(string answers, int questionNo)
    {
        var index = questionNo - 1;
        return index >= 0 && index < answers.Length ? answers[index] : StoredBlank;
    }

    /// <summary>
    /// Şablon alanlarının doğrulaması (Türkçe hata listesi). Boş karakterleri: harf A–E ve çift karakteri içeremez.
    /// Çift karakteri: tek karakter, boşluk veya A–E olamaz.
    /// </summary>
    public static List<string> Validate(string? blankChars, string? doubleChar)
    {
        var errors = new List<string>();
        var blanks = (blankChars ?? string.Empty).Where(c => !char.IsWhiteSpace(c)).ToList();
        if (string.IsNullOrEmpty(doubleChar) || doubleChar.Length != 1 || char.IsWhiteSpace(doubleChar[0]))
            errors.Add("Çift işaret karakteri tek bir karakter olmalıdır (boşluk olamaz).");
        else if (Choices.Contains(char.ToUpperInvariant(doubleChar[0])))
            errors.Add("Çift işaret karakteri A–E şıklarından biri olamaz.");
        else if (blanks.Contains(doubleChar[0]))
            errors.Add("Çift işaret karakteri boş işaret karakterleri arasında olamaz.");

        if (blanks.Any(c => Choices.Contains(char.ToUpperInvariant(c))))
            errors.Add("Boş işaret karakterleri A–E şıklarını içeremez.");
        if (blanks.Count > 10)
            errors.Add("En fazla 10 boş işaret karakteri tanımlanabilir.");
        return errors;
    }

    /// <summary>Kaydedilecek biçim: boşluk her zaman başta, tekrarsız (örn. " -").</summary>
    public static string NormalizeBlankChars(string? blankChars) =>
        " " + new string((blankChars ?? string.Empty).Where(c => !char.IsWhiteSpace(c)).Distinct().ToArray());

    /// <summary>Ekranda gösterim: "boşluk, -".</summary>
    public static string DescribeBlankChars(string? blankChars)
    {
        var visible = (blankChars ?? DefaultBlankChars).Where(c => !char.IsWhiteSpace(c)).Select(c => $"'{c}'");
        return string.Join(", ", new[] { "boşluk" }.Concat(visible));
    }

    public static string KindName(MarkKind kind) => kind switch
    {
        MarkKind.Answer => "Cevap",
        MarkKind.Blank => "Boş",
        MarkKind.Double => "Çift",
        _ => "Geçersiz"
    };
}
