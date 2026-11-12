using System.Security.Cryptography;

namespace Sds.Web.Services;

/// <summary>
/// Tahmin edilemeyen geçici şifre (yeni kullanıcı, "Şifreyi Sıfırla" ve "Şifremi Unuttum" onayı).
/// Kriptografik rastgele sayı üreteci kullanılır (<see cref="RandomNumberGenerator"/>; Random DEĞİL).
/// En az bir büyük harf, küçük harf, rakam ve sembol içerir. Elle yazarken karışan karakterler
/// (0/O, 1/l/I) kullanılmaz. Şifre sadece bir kez gösterilir; veritabanında sadece hash'i saklanır.
/// </summary>
public static class TemporaryPasswordGenerator
{
    public const int MinimumLength = 12;
    public const int DefaultLength = 14;

    public const string Uppercase = "ABCDEFGHJKLMNPQRSTUVWXYZ";   // I ve O yok
    public const string Lowercase = "abcdefghijkmnopqrstuvwxyz";  // l yok
    public const string Digits = "23456789";                      // 0 ve 1 yok
    public const string Symbols = "!@#$%*?+=-";

    /// <summary>Karışabileceği için hiç kullanılmayan karakterler.</summary>
    public const string Ambiguous = "0O1lI";

    private static readonly string AllCharacters = Uppercase + Lowercase + Digits + Symbols;

    public static string Generate(int length = DefaultLength)
    {
        if (length < MinimumLength)
            throw new ArgumentOutOfRangeException(nameof(length), $"Geçici şifre en az {MinimumLength} karakter olmalıdır.");

        var chars = new char[length];
        // Her gruptan en az bir karakter, gerisi tüm karakterlerden
        chars[0] = Pick(Uppercase);
        chars[1] = Pick(Lowercase);
        chars[2] = Pick(Digits);
        chars[3] = Pick(Symbols);
        for (var i = 4; i < length; i++)
            chars[i] = Pick(AllCharacters);

        // Zorunlu karakterler hep başta kalmasın: Fisher-Yates karıştırma (yine kriptografik rastgele)
        for (var i = length - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }
        return new string(chars);
    }

    private static char Pick(string source) => source[RandomNumberGenerator.GetInt32(source.Length)];
}
