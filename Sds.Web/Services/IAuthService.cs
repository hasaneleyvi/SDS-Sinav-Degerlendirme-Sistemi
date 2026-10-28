namespace Sds.Web.Services;

// Giriş doğrulama sözleşmesi. İleride üniversitenin Bilgi İşlem girişine geçilirse
// bu arayüzün yeni bir uygulaması yazılıp Program.cs'teki kayıt değiştirilir;
// sayfalar ve cookie mantığı aynı kalır.
public interface IAuthService
{
    Task<AuthResult> LoginAsync(string email, string password);
    Task<ChangePasswordResult> ChangePasswordAsync(int userId, string currentPassword, string newPassword);
}
