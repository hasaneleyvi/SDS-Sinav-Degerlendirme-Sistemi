using Sds.Web.Components.Layout;

namespace Sds.Tests;

/// <summary>MudBlazor hazır metinlerinin Türkçesi.</summary>
public class TurkishMudLocalizerTests
{
    private readonly TurkishMudLocalizer _localizer = new();

    [Theory]
    [InlineData("MudFormComponent_Required", "Bu alan zorunludur.")]
    [InlineData("Converter_InvalidNumber", "Geçerli bir sayı girin.")]
    [InlineData("MudStepper_Next", "İleri")]
    [InlineData("MudStepper_Previous", "Geri")]
    public void Known_texts_are_turkish(string key, string expected)
    {
        Assert.Equal(expected, _localizer[key].Value);
    }

    [Fact]
    public void Texts_with_arguments_are_formatted()
    {
        Assert.Equal("12 dosya seçildi; en fazla 10 dosya seçilebilir.",
            _localizer["MudFileUpload_MaximumFileCountExceeded", 12, 10].Value);
    }

    [Fact]
    public void Unknown_key_is_reported_as_not_found()
    {
        // ResourceNotFound = true olunca MudBlazor kendi (İngilizce) metnini kullanır
        Assert.True(_localizer["MudTable_SelectRow"].ResourceNotFound);
        Assert.False(_localizer["MudFormComponent_Required"].ResourceNotFound);
    }
}
