using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

// SDS'nin kendi veritabanındaki kullanıcılarla giriş (PasswordHasher, ASP.NET Identity yok)
public class AuthService(AppDbContext db) : IAuthService
{
    private const string InvalidCredentialsMessage = "E-posta adresi veya şifre hatalı.";
    public const string InactiveAccountMessage = "Hesabınız pasif. Bölüm başkanı ile iletişime geçin.";

    private static readonly PasswordHasher<User> _hasher = new();

    /// <summary>
    /// Şifre doğrulamanın TEK yeri: giriş, şifre değiştirme ve sınav silme aynı kuralı kullanır.
    /// Parametre sırası: (kullanıcı, kayıtlı hash, girilen şifre).
    /// </summary>
    public static PasswordVerificationResult VerifyPassword(User user, string? password) =>
        string.IsNullOrEmpty(password) || string.IsNullOrEmpty(user.PasswordHash)
            ? PasswordVerificationResult.Failed
            : _hasher.VerifyHashedPassword(user, user.PasswordHash, password);

    public static bool IsPasswordCorrect(User user, string? password) =>
        VerifyPassword(user, password) != PasswordVerificationResult.Failed;

    public async Task<AuthResult> LoginAsync(string email, string password)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);
        if (user is null)
            return AuthResult.Fail(InvalidCredentialsMessage);

        var verification = VerifyPassword(user, password);
        if (verification == PasswordVerificationResult.Failed)
            return AuthResult.Fail(InvalidCredentialsMessage);

        // Pasif bilgisi sadece şifre doğruysa gösterilir (hesabın varlığı dışarı sızmasın)
        if (!user.IsActive)
            return AuthResult.Fail(InactiveAccountMessage);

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

        if (!IsPasswordCorrect(user, currentPassword))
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
