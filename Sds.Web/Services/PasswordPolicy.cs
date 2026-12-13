namespace Sds.Web.Services;

/// <summary>
/// Görev 42-F: kural tabanlı şifre politikası (tek yer). Kullanıcının belirlediği her yeni şifre
/// (Şifre Değiştir) sunucuda bu kurallarla denetlenir; ekrandaki kural listesi de buradan okunur.
/// Rastgele geçici şifreler (<see cref="TemporaryPasswordGenerator"/>) ve demo şifresi de bu kurala uyar.
/// </summary>
public static class PasswordPolicy
{
    public const int MinimumLength = 8;

    /// <summary>
    /// Bir kural: ekran metni, sunucu denetimi (<see cref="IsMet"/>) ve Görev 44-B anlık kontrolü için
    /// aynı kuralın tarayıcıdaki karşılığı (<see cref="ClientPattern"/>: JavaScript düzenli ifadesi, "u" bayrağıyla).
    /// İkisinin aynı sonucu verdiği testle doğrulanır; sunucu denetimi her zaman <see cref="IsMet"/>'tir.
    /// </summary>
    public sealed record Rule(string Text, Func<string, bool> IsMet, string ClientPattern);

    /// <summary>Ekranda gösterilen ve sunucuda denetlenen kurallar (sıra aynı).</summary>
    public static readonly IReadOnlyList<Rule> Rules =
    [
        new($"En az {MinimumLength} karakter", p => p.Length >= MinimumLength, "^[\\s\\S]{" + MinimumLength + ",}$"),
        new("En az bir büyük harf (A–Z)", p => p.Any(char.IsUpper), "\\p{Lu}"),
        new("En az bir küçük harf (a–z)", p => p.Any(char.IsLower), "\\p{Ll}"),
        new("En az bir rakam (0–9)", p => p.Any(char.IsDigit), "\\p{Nd}"),
        new("En az bir özel karakter (ör. * ! @ # ? -)", p => p.Any(IsSpecial), "[^\\p{L}\\p{Nd}\\s]"),
    ];

    /// <summary>Görev 44-B: "Yeni şifre (tekrar)" altındaki satırın metni.</summary>
    public const string MatchText = "Şifreler eşleşiyor";

    /// <summary>Tekrar alanı boş değilse ve yeni şifreyle aynıysa eşleşir (ekrandaki satır; sunucudaki [Compare] aynen kalır).</summary>
    public static bool Matches(string? password, string? confirm) =>
        !string.IsNullOrEmpty(confirm) && string.Equals(password, confirm, StringComparison.Ordinal);

    /// <summary>Harf, rakam ve boşluk dışındaki her karakter özel karakterdir.</summary>
    public static bool IsSpecial(char c) => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c);

    public static bool IsValid(string? password) =>
        password is not null && Rules.All(r => r.IsMet(password));

    /// <summary>Uyulmayan kuralların hata metinleri ("Yeni şifre … içermelidir.").</summary>
    public static List<string> Validate(string? password)
    {
        var value = password ?? string.Empty;
        return Rules.Where(r => !r.IsMet(value))
            .Select(r => $"Şifre kuralı sağlanmadı: {r.Text}.")
            .ToList();
    }
}
