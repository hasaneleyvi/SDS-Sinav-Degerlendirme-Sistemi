using System.Globalization;
using System.Text;

namespace Sds.Web.Services;

/// <summary>Türkçe karakter ve büyük/küçük harf duyarsız arama ("cagri" → "Çağrı" bulunur).</summary>
public static class TextSearch
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Trim().ToLower(Turkish))
        {
            builder.Append(c switch
            {
                'ç' => 'c', 'ğ' => 'g', 'ı' => 'i', 'ö' => 'o', 'ş' => 's', 'ü' => 'u',
                'â' => 'a', 'î' => 'i', 'û' => 'u',
                _ => c
            });
        }
        // "İ".ToLower(tr) = "i" olur; başka kültürden gelen birleşik nokta işareti (U+0307) atılır
        return builder.ToString().Replace("̇", string.Empty);
    }

    /// <summary>Metinlerden herhangi biri aranan ifadeyi içeriyor mu? Boş arama her şeyi bulur.</summary>
    public static bool Matches(string? term, params string?[] texts)
    {
        var normalized = Normalize(term);
        return normalized.Length == 0 || texts.Any(t => Normalize(t).Contains(normalized, StringComparison.Ordinal));
    }
}
