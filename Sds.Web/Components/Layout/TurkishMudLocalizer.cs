using Microsoft.Extensions.Localization;
using MudBlazor;

namespace Sds.Web.Components.Layout;

/// <summary>
/// MudBlazor'un hazır İngilizce metinlerinin Türkçesi ("Required", sihirbaz butonları, sayı hatası...).
/// Listede olmayan anahtar için MudBlazor'un kendi metni kullanılır.
/// </summary>
public class TurkishMudLocalizer : MudLocalizer
{
    private static readonly Dictionary<string, string> Texts = new()
    {
        ["MudFormComponent_Required"] = "Bu alan zorunludur.",
        ["Converter_InvalidNumber"] = "Geçerli bir sayı girin.",
        ["Converter_InvalidBoolean"] = "Geçerli bir evet/hayır değeri değil.",
        ["Converter_InvalidDateTime"] = "Geçerli bir tarih girin.",
        ["Converter_InvalidTimeSpan"] = "Geçerli bir süre girin.",
        ["Converter_InvalidGUID"] = "Geçerli bir GUID değil.",
        ["Converter_InvalidType"] = "Geçerli bir {0} değil.",
        ["Converter_NotValueOf"] = "{0} değerlerinden biri değil.",
        ["Converter_ConversionError"] = "Dönüştürme hatası: {0}",
        ["Converter_ConversionFailed"] = "{0} türünden {1} türüne dönüştürülemedi: {2}",
        ["Converter_ConversionNotImplemented"] = "{0} türüne dönüştürme desteklenmiyor.",
        ["Converter_UnableToConvert"] = "{1} türünden {0} türüne dönüştürülemedi.",
        ["MudFileUpload_Button"] = "Dosya seç",
        ["MudFileUpload_DragAndDrop"] = "Dosyaları buraya sürükleyin veya seçmek için tıklayın",
        ["MudFileUpload_FileSizeError"] = "'{0}' dosyası izin verilen en büyük boyutu ({1} bayt) aşıyor.",
        ["MudFileUpload_MaximumFileCountExceeded"] = "{0} dosya seçildi; en fazla {1} dosya seçilebilir.",
        ["MudStepper_Previous"] = "Geri",
        ["MudStepper_Next"] = "İleri",
        ["MudStepper_Complete"] = "Tamamla",
        ["MudStepper_Reset"] = "Sıfırla",
        ["MudStepper_Skip"] = "Atla",
        ["MudTable_Loading"] = "Yükleniyor…",
        ["MudSelect_SelectAll"] = "Tümünü seç",
        ["MudInput_Clear"] = "Temizle",
        ["MudInput_Increment"] = "Artır",
        ["MudInput_Decrement"] = "Azalt",
        ["MudDialog_Close"] = "Kapat",
        ["MudAlert_Close"] = "Kapat",
        ["MudChip_Close"] = "Kapat",
        ["MudSnackbar_Close"] = "Kapat",
        ["MudTabs_ScrollLeft"] = "Sola kaydır",
        ["MudTabs_ScrollRight"] = "Sağa kaydır",
        ["MudTabs_ScrollUp"] = "Yukarı kaydır",
        ["MudTabs_ScrollDown"] = "Aşağı kaydır"
    };

    public override LocalizedString this[string key] =>
        Texts.TryGetValue(key, out var text)
            ? new LocalizedString(key, text)
            : base[key];

    public override LocalizedString this[string key, params object[] arguments] =>
        Texts.TryGetValue(key, out var text)
            ? new LocalizedString(key, string.Format(text, arguments))
            : base[key, arguments];
}
