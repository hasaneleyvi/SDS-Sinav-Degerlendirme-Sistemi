using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Rastgele geçici şifre (Görev 21-B): uzunluk, karakter grupları, karışan karakterler, her üretim farklı.</summary>
public class TemporaryPasswordTests
{
    [Fact]
    public void Password_has_min_length_and_all_character_groups()
    {
        for (var i = 0; i < 200; i++)
        {
            var password = TemporaryPasswordGenerator.Generate();

            Assert.True(password.Length >= 12);
            Assert.Contains(password, char.IsUpper);
            Assert.Contains(password, char.IsLower);
            Assert.Contains(password, char.IsDigit);
            Assert.Contains(password, c => TemporaryPasswordGenerator.Symbols.Contains(c));
        }
    }

    [Fact]
    public void Password_never_contains_ambiguous_characters()
    {
        for (var i = 0; i < 500; i++)
        {
            var password = TemporaryPasswordGenerator.Generate();
            Assert.DoesNotContain(password, c => "0O1lI".Contains(c));
        }
    }

    [Fact]
    public void Two_generations_are_different()
    {
        var passwords = Enumerable.Range(0, 100).Select(_ => TemporaryPasswordGenerator.Generate()).ToList();

        Assert.NotEqual(passwords[0], passwords[1]);
        Assert.Equal(passwords.Count, passwords.Distinct().Count());
    }

    [Fact]
    public void Shorter_than_twelve_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TemporaryPasswordGenerator.Generate(11));
        Assert.Equal(20, TemporaryPasswordGenerator.Generate(20).Length);
    }
}
