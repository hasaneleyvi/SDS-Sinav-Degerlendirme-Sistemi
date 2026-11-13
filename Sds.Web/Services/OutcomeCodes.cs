using System.Text.RegularExpressions;

namespace Sds.Web.Services;

/// <summary>
/// Öğrenme çıktısı kodları ve metin karşılaştırması (Görev 24) — tek yer. Kod ("ÖÇ1", "ÖÇ2"…) çıktının kalıcı kimliğidir:
/// Bologna aktarımı ve dönemler arası "Değişen Çıktı Tanımları" kodla eşleşir.
/// </summary>
public static partial class OutcomeCodes
{
    public const string Prefix = "ÖÇ";
    public const int MaxCodeLength = 20;

    [GeneratedRegex(@"(\d+)\s*$")]
    private static partial Regex TrailingNumber();

    /// <summary>Koddaki sondaki sayı ("ÖÇ12" → 12); sayı yoksa null.</summary>
    public static int? NumberOf(string? code) =>
        code is not null && TrailingNumber().Match(code) is { Success: true } m && int.TryParse(m.Groups[1].Value, out var n) ? n : null;

    /// <summary>Elle eklenen yeni çıktının kodu: dersteki (eski sürümler dahil) en büyük numara + 1. Silinen kod tekrar kullanılmaz.</summary>
    public static string Next(IEnumerable<string> existingCodes) =>
        $"{Prefix}{existingCodes.Select(c => NumberOf(c) ?? 0).DefaultIfEmpty(0).Max() + 1}";

    /// <summary>Kod karşılaştırması: büyük/küçük harf ve boşluk farkı yok sayılır ("öç1" = "ÖÇ1").</summary>
    public static string Key(string? code) =>
        string.Concat((code ?? string.Empty).Where(c => !char.IsWhiteSpace(c))).ToUpper(new System.Globalization.CultureInfo("tr-TR"));

    /// <summary>Metin karşılaştırması: baş/son ve çoklu boşluk farkı yok sayılır.</summary>
    public static string NormalizeText(string? text) =>
        string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Ekrandaki etiket: ilk sürüm "ÖÇ3"; 2. sürümden itibaren veya eski (emekli) sürümse "ÖÇ3 (s2)".</summary>
    public static string Label(string code, int version, bool retired) =>
        version > 1 || retired ? $"{code} (s{version})" : code;

    public static bool SameText(string? a, string? b) => NormalizeText(a) == NormalizeText(b);
}
