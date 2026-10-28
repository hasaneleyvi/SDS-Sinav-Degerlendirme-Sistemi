using MudBlazor;

namespace Sds.Web.Components.Layout;

// MainLayout ve AuthLayout aynı renkleri kullansın diye tek yerde
public static class SdsTheme
{
    public static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#1B2A4A",
            Secondary = "#E8A317",
            AppbarBackground = "#1B2A4A"
        }
    };
}
