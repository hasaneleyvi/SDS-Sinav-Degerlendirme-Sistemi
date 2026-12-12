namespace Sds.Web.Services;

/// <summary>
/// Görev 42-F: kural tabanlı şifre politikası (tek yer). Kullanıcının belirlediği her yeni şifre
/// (Şifre Değiştir) sunucuda bu kurallarla denetlenir; ekrandaki kural listesi de buradan okunur.
/// Rastgele geçici şifreler (<see cref="TemporaryPasswordGenerator"/>) ve demo şifresi de bu kurala uyar.
/// </summary>
public static class PasswordPolicy
{
    public const int MinimumLength = 8;

    public sealed record Rule(string Text, Func<string, bool> IsMet);

    /// <summary>Ekranda gösterilen ve sunucuda denetlenen kurallar (sıra aynı).</summary>
    public static readonly IReadOnlyList<Rule> Rules =
    [
        new($"En az {MinimumLength} karakter", p => p.Length >= MinimumLength),
        new("En az bir büyük harf (A–Z)", p => p.Any(char.IsUpper)),
        new("En az bir küçük harf (a–z)", p => p.Any(char.IsLower)),
        new("En az bir rakam (0–9)", p => p.Any(char.IsDigit)),
        new("En az bir özel karakter (ör. * ! @ # ? -)", p => p.Any(IsSpecial)),
    ];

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
