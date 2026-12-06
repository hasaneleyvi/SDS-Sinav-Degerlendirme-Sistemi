using MudBlazor;

namespace Sds.Web.Components.Layout;

// MainLayout ve AuthLayout aynı renkleri kullansın diye tek yerde.
// Altın (Secondary) sadece çizgi, rozet ve vurgu içindir; beyaz üzerinde gövde metni olarak okunmaz.
public static class SdsTheme
{
    public static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#0F1D40",
            Secondary = "#EBB805",
            SecondaryContrastText = "#0F1D40",
            Info = "#1E6FD9",
            Success = "#2E7D32",
            Warning = "#ED6C02",
            Error = "#D32F2F",
            Background = "#F8F9FA",
            Surface = "#FFFFFF",
            TextPrimary = "#1F2937",
            TextSecondary = "#5F6B7A",
            AppbarBackground = "#0F1D40",
            DrawerBackground = "#FFFFFF",
            DrawerText = "#1F2937",
            DrawerIcon = "#5F6B7A",
            TableStriped = "#F1F4F9",
            TableHover = "#EEF2F8"
        },
        // Buton metinleri büyük harfe çevrilmesin ("Yeni Sınav Girişi" yazıldığı gibi görünsün)
        Typography = new Typography
        {
            Button = new ButtonTypography { TextTransform = "none" }
        }
    };
}
