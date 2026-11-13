using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Sds.Web.Services;

namespace Sds.Web.Components.Shared;

/// <summary>
/// Blazor ekranlarında yakalanmayan hata (buton tıklaması, sayfa yükleme): ayrıntı ErrorLog'a yazılır,
/// kullanıcı genel Türkçe mesajı görür (MainLayout'taki ErrorContent). Oturum (circuit) kapanmaz.
/// Flutter'daki ErrorWidget.builder / FlutterError.onError'a benzer.
/// </summary>
public class SdsErrorBoundary : ErrorBoundary
{
    [Inject] private IErrorLogService Errors { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    [CascadingParameter] private Task<AuthenticationState>? AuthState { get; set; }

    protected override async Task OnErrorAsync(Exception exception)
    {
        await base.OnErrorAsync(exception);   // uygulama loguna da yazılır

        int? userId = null;
        try
        {
            if (AuthState is not null)
            {
                var user = (await AuthState).User;
                if (user.Identity?.IsAuthenticated == true)
                    userId = user.GetUserId();
            }
        }
        catch
        {
            // Kullanıcı okunamasa da hata kaydedilir
        }
        var path = "/" + Navigation.ToBaseRelativePath(Navigation.Uri).Split('?')[0];
        await Errors.LogAsync(exception, path, userId);
    }
}
