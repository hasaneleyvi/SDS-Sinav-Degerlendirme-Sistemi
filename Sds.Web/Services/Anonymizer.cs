using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;

namespace Sds.Web.Services;

/// <summary>Kimliksizleştirilmiş metin ve maskelenen öğe sayıları.</summary>
public record AnonymizedText(string Text, int EmailCount, int NumberCount, int NameCount)
{
    public int Total => EmailCount + NumberCount + NameCount;

    /// <summary>"1 e-posta, 0 numara, 1 ad soyad".</summary>
    public string Summary => $"{EmailCount} e-posta, {NumberCount} numara, {NameCount} ad soyad";
}

/// <summary>
/// Kimliksizleştirme kuralı — TEK yer (Yönerge §4: yapay zekâya gönderilen veriler kimliksizleştirilir; öğrenci adı/numarası gitmez).
/// Metin yapay zekâya gitmeden ÖNCE: e-posta adresleri → [E-POSTA], 9 haneli sayılar (öğrenci no benzeri) → [NUMARA],
/// verilen ad-soyadlar (sistemdeki kullanıcılar ve öğrenciler) → [AD SOYAD]. Ad eşleşmesi büyük/küçük harf ve Türkçe karakter
/// duyarsızdır ("ŞÜKRÜ AYDOĞAN" = "Şükrü Aydoğan"), ad ile soyad arasındaki boşluk sayısı önemsizdir; kelimenin bir parçası
/// eşleşmez. Tek kelimelik adlar kullanılmaz (sıradan kelimeleri maskelemesin diye).
/// </summary>
public static class Anonymizer
{
    public const string EmailMask = "[E-POSTA]";
    public const string NumberMask = "[NUMARA]";
    public const string NameMask = "[AD SOYAD]";

    private static readonly CultureInfo Turkish = new("tr-TR");
    private static readonly Regex EmailPattern = new(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.Compiled);
    private static readonly Regex NumberPattern = new(@"(?<!\d)\d{9}(?!\d)", RegexOptions.Compiled);

    public static AnonymizedText Mask(string text, IEnumerable<string> names)
    {
        var emails = 0;
        var numbers = 0;
        var result = EmailPattern.Replace(text ?? string.Empty, _ => { emails++; return EmailMask; });
        result = NumberPattern.Replace(result, _ => { numbers++; return NumberMask; });

        // Adlar: harf harf büyütülmüş kopyada aranır (uzunluk aynı kalır → konumlar asıl metinle aynı)
        var upper = ToUpperSameLength(result);
        var spans = new List<(int Start, int End)>();
        foreach (var pattern in NamePatterns(names))
        {
            foreach (Match match in pattern.Matches(upper))
                spans.Add((match.Index, match.Index + match.Length));
        }

        var merged = Merge(spans);
        var builder = new StringBuilder(result);
        // Sondan başa: önceki konumlar kaymasın
        foreach (var (start, end) in merged.OrderByDescending(s => s.Start))
        {
            builder.Remove(start, end - start);
            builder.Insert(start, NameMask);
        }
        return new AnonymizedText(builder.ToString(), emails, numbers, merged.Count);
    }

    private static IEnumerable<Regex> NamePatterns(IEnumerable<string> names) =>
        names
            .Select(n => n.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => ToUpperSameLength(p.Trim().TrimEnd('.', ','))).Where(p => p.Length > 0).ToArray())
            .Where(parts => parts.Length >= 2)
            .Select(parts => string.Join(@"\s+", parts.Select(Regex.Escape)))
            .Distinct()
            .Select(body => new Regex($@"(?<!\p{{L}}){body}(?!\p{{L}})", RegexOptions.CultureInvariant));

    private static string ToUpperSameLength(string value)
    {
        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
            chars[i] = char.ToUpper(chars[i], Turkish);
        return new string(chars);
    }

    // Çakışan/iç içe eşleşmeler tek maske olur ("Ahmet Yılmaz" ve "Ahmet Yılmaz Kaya" aynı yerde)
    private static List<(int Start, int End)> Merge(List<(int Start, int End)> spans)
    {
        var merged = new List<(int Start, int End)>();
        foreach (var span in spans.OrderBy(s => s.Start).ThenByDescending(s => s.End))
        {
            if (merged.Count > 0 && span.Start < merged[^1].End)
                merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, span.End));
            else
                merged.Add(span);
        }
        return merged;
    }
}

/// <summary>Kimliksizleştirme için sistemdeki adları veritabanından okur (kullanıcılar, öğrenciler, yüklenen sınıf listeleri).</summary>
public class AnonymizationService(AppDbContext db)
{
    public async Task<AnonymizedText> AnonymizeAsync(string text) => Anonymizer.Mask(text, await NamesAsync());

    /// <summary>Çok parçalı metin için (Görev 27: her soru ve çıktı ayrı): adlar bir kez okunur, her parça aynı kuralla maskelenir.</summary>
    public async Task<Func<string, AnonymizedText>> CreateMaskerAsync()
    {
        var names = await NamesAsync();
        return text => Anonymizer.Mask(text, names);
    }

    private async Task<List<string>> NamesAsync()
    {
        var users = await db.Users.AsNoTracking()
            .Select(u => new { u.FirstName, u.LastName, u.FullName })
            .ToListAsync();
        var names = users.Select(u => string.IsNullOrWhiteSpace(u.FirstName) || string.IsNullOrWhiteSpace(u.LastName)
                ? u.FullName
                : $"{u.FirstName} {u.LastName}")
            .ToList();
        names.AddRange(await db.Students.AsNoTracking().Select(s => s.FullName).ToListAsync());
        names.AddRange(await db.ClassListEntries.AsNoTracking().Select(c => c.FullName).Distinct().ToListAsync());
        return names;
    }
}
