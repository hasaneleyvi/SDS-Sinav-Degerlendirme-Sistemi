namespace Sds.Web.Services;

/// <summary>
/// Görev 43-A (Yönerge / BMU Son Kontroller madde 9): kitapçıklar arası ŞIK eşleştirmesi — TEK kural yeri.
/// Bir kitapçık sorusunun şık eşlemesi 5 harflik metindir: i. karakter = bu kitapçıktaki "ABCDE"[i] şıkkının A (ana) kitapçığındaki
/// karşılığı. Örnek "CABDE": B kitapçığında bu sorunun A şıkkı = A kitapçığındaki karşılık sorunun C şıkkı, B şıkkı = A şıkkı…
/// null = şıklar aynı sırada (eski kayıtlar, şık karıştırılmamış sınav) → tüm eski değerler AYNEN kalır.
/// Puanlama bunu KULLANMAZ (her kitapçık kendi anahtarıyla puanlanır); sadece birleştirilmiş analiz (şık dağılımı, çeldirici,
/// en çok seçilen yanlış şık) ve anahtar uyuşmazlığı uyarısı öğrencinin işaretini ana kitapçığın şıkkına çevirir.
/// Boş / çift (*) / geçersiz (?) işaretler çevrilmez.
/// </summary>
public static class BookletOptions
{
    public const string Letters = OptikMarks.Choices;   // "ABCDE"
    public const string Identity = "ABCDE";

    /// <summary>
    /// Kullanıcının yazdığı eşlemeyi doğrular ve saklanacak biçime çevirir. Boş veya "ABCDE" → (null, null) (şıklar aynı).
    /// 4 harf (A–D permütasyonu) kabul edilir, E aynı kalır. Hata: Türkçe mesaj.
    /// </summary>
    public static (string? Value, string? Error) Normalize(string? input)
    {
        var text = new string((input ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c is not ',' and not '-').ToArray())
            .ToUpperInvariant();
        if (text.Length == 0)
            return (null, null);
        if (text.Length == 4)
            text += "E";
        if (text.Length != Letters.Length || text.Any(c => !Letters.Contains(c)) || text.Distinct().Count() != Letters.Length)
            return (null, $"Şık eşlemesi \"{input}\" geçersiz: A–E harflerinin her biri bir kez yazılmalı (örn. CABDE).");
        return (text == Identity ? null : text, null);
    }

    /// <summary>Bu kitapçıktaki şık harfini ana (A) kitapçığın şıkkına çevirir. Şık harfi değilse (boş, *, ?) aynen döner.</summary>
    public static char ToA(char mark, string? map)
    {
        if (string.IsNullOrEmpty(map))
            return mark;
        var index = Letters.IndexOf(mark);
        return index < 0 || index >= map.Length ? mark : map[index];
    }

    /// <summary>Ana kitapçık şıkkını bu kitapçıktaki harfe çevirir (ToA'nın tersi).</summary>
    public static char FromA(char aMark, string? map)
    {
        if (string.IsNullOrEmpty(map))
            return aMark;
        var index = map.IndexOf(aMark);
        return index < 0 ? aMark : Letters[index];
    }

    /// <summary>Doğru şık metnini ("AC") ana kitapçığın şıklarına çevirir ve sıralar.</summary>
    public static string AnswersToA(string answers, string? map) =>
        string.Concat((answers ?? string.Empty).Select(c => ToA(c, map)).Order());

    /// <summary>Ekranda gösterim: "CABDE" → "A→C, B→A, C→B" (aynı kalanlar yazılmaz); null → "aynı".</summary>
    public static string Describe(string? map)
    {
        if (string.IsNullOrEmpty(map))
            return "aynı";
        var changed = Letters.Select((c, i) => (c, a: map[i])).Where(p => p.c != p.a).Select(p => $"{p.c}→{p.a}").ToList();
        return changed.Count == 0 ? "aynı" : string.Join(", ", changed);
    }

    /// <summary>Kitapçık → (bu kitapçıktaki soru no → şık eşlemesi). A ve eşlemesi olmayan soru: null (aynı).</summary>
    public static string? MapFor(IReadOnlyDictionary<string, Dictionary<int, string>>? options, string booklet, int questionNo) =>
        options is not null && options.TryGetValue(booklet, out var byQuestion) && byQuestion.TryGetValue(questionNo, out var map) ? map : null;
}
