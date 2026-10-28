using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

// SDS'nin kendi veritabanındaki kullanıcılarla giriş (PasswordHasher, ASP.NET Identity yok)
public class AuthService(AppDbContext db) : IAuthService
{
    private const string InvalidCredentialsMessage = "E-posta adresi veya şifre hatalı.";

    private readonly PasswordHasher<User> _hasher = new();

    public async Task<AuthResult> LoginAsync(string email, string password)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);
        if (user is null)
            return AuthResult.Fail(InvalidCredentialsMessage);

        var verification = _hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (verification == PasswordVerificationResult.Failed)
            return AuthResult.Fail(InvalidCredentialsMessage);

        // Pasif bilgisi sadece şifre doğruysa gösterilir (hesabın varlığı dışarı sızmasın)
        if (!user.IsActive)
            return AuthResult.Fail("Hesabınız pasif durumda. Lütfen yönetici ile iletişime geçin.");

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _hasher.HashPassword(user, password);
            await db.SaveChangesAsync();
        }

        return AuthResult.Success(ToAuthenticatedUser(user));
    }

    public async Task<ChangePasswordResult> ChangePasswordAsync(int userId, string currentPassword, string newPassword)
    {
        var user = await db.Users.FindAsync(userId);
        if (user is null || !user.IsActive)
            return ChangePasswordResult.Fail("Kullanıcı bulunamadı.");

        if (_hasher.VerifyHashedPassword(user, user.PasswordHash, currentPassword) == PasswordVerificationResult.Failed)
            return ChangePasswordResult.Fail("Mevcut şifreniz hatalı.");

        var errors = ValidateNewPassword(currentPassword, newPassword);
        if (errors.Count > 0)
            return ChangePasswordResult.Fail(errors);

        user.PasswordHash = _hasher.HashPassword(user, newPassword);
        user.MustChangePassword = false;
        await db.SaveChangesAsync();

        return ChangePasswordResult.Success(ToAuthenticatedUser(user));
    }

    // Yeni şifre kuralları: en az 8 karakter, en az bir harf ve bir rakam, eski şifreden farklı
    public static List<string> ValidateNewPassword(string currentPassword, string newPassword)
    {
        var errors = new List<string>();
        if (newPassword.Length < 8)
            errors.Add("Yeni şifre en az 8 karakter olmalıdır.");
        if (!newPassword.Any(char.IsLetter))
            errors.Add("Yeni şifre en az bir harf içermelidir.");
        if (!newPassword.Any(char.IsDigit))
            errors.Add("Yeni şifre en az bir rakam içermelidir.");
        if (newPassword == currentPassword)
            errors.Add("Yeni şifre mevcut şifrenizle aynı olamaz.");
        return errors;
    }

    private static AuthenticatedUser ToAuthenticatedUser(User user) =>
        new(user.Id, user.Email, user.FullName, user.Role, user.MustChangePassword);
}
