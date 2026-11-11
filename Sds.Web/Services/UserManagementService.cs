using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public partial class UserManagementService(AppDbContext db, AccountSettings settings) : IUserManagementService
{
    public const string EmailDomain = "@selcuk.edu.tr";

    /// <summary>Formdaki unvan seçenekleri (boş = unvansız).</summary>
    public static readonly string[] Titles =
        ["Prof. Dr.", "Doç. Dr.", "Dr. Öğr. Üyesi", "Öğr. Gör. Dr.", "Öğr. Gör.", "Arş. Gör. Dr.", "Arş. Gör.", ""];

    private static readonly PasswordHasher<User> _hasher = new();

    public static bool CanManageUsers(UserRole role) => role is UserRole.Admin or UserRole.BolumBaskani;

    /// <summary>İşlemi yapanın verebileceği roller: Admin hepsini, bölüm başkanı sadece öğretim üyesini.</summary>
    public static IReadOnlyList<UserRole> AssignableRoles(UserRole actorRole) => actorRole switch
    {
        UserRole.Admin => [UserRole.Admin, UserRole.BolumBaskani, UserRole.OgretimUyesi],
        UserRole.BolumBaskani => [UserRole.OgretimUyesi],
        _ => []
    };

    /// <summary>
    /// Hedef kullanıcıyı düzenleyebilir mi? Admin herkesi; bölüm başkanı öğretim üyelerini ve kendini
    /// (Admin'i ve diğer bölüm başkanlarını düzenleyemez).
    /// </summary>
    public static bool CanEditTarget(UserRole actorRole, int actorUserId, int targetId, UserRole targetRole) => actorRole switch
    {
        UserRole.Admin => true,
        UserRole.BolumBaskani => targetRole == UserRole.OgretimUyesi || targetId == actorUserId,
        _ => false
    };

    public async Task<List<UserRow>?> GetUsersAsync(string? search, int actorUserId, UserRole actorRole)
    {
        if (!CanManageUsers(actorRole))
            return null;

        var users = await db.Users.AsNoTracking()
            .Select(u => new
            {
                u.Id, u.Title, u.FirstName, u.LastName, u.FullName, u.Email, u.EmployeeNumber, u.Role, u.IsActive,
                // "Verdiği dersler": aktif dönemin dersleri
                Courses = u.CourseInstructors
                    .Where(ci => ci.Course.AcademicTerm.IsActive)
                    .Select(ci => ci.Course.Name)
                    .ToList()
            })
            .ToListAsync();

        return users
            .Where(u => TextSearch.Matches(search, u.FullName, u.Email, u.EmployeeNumber))
            .OrderBy(u => u.Role).ThenBy(u => u.LastName).ThenBy(u => u.FullName)
            .Select(u => new UserRow(u.Id, u.Title, u.FirstName, u.LastName, u.FullName, u.Email, u.EmployeeNumber,
                u.Role, u.IsActive, u.Courses.Order().ToList(),
                CanEditTarget(actorRole, actorUserId, u.Id, u.Role), u.Id == actorUserId))
            .ToList();
    }

    public async Task<UserActionResult> CreateAsync(UserForm form, int actorUserId, UserRole actorRole)
    {
        if (!CanManageUsers(actorRole) || !AssignableRoles(actorRole).Contains(form.Role))
            return Result(UserActionStatus.Forbidden);

        var (title, first, last, email, number) = Normalize(form);
        var errors = Validate(title, first, last, email, number);
        errors.AddRange(await DuplicateErrorsAsync(email, number, exceptUserId: null));
        if (errors.Count > 0)
            return new UserActionResult { Status = UserActionStatus.Invalid, Errors = errors };

        var user = new User
        {
            Title = title, FirstName = first, LastName = last,
            FullName = User.BuildFullName(title, first, last),
            Email = email, EmployeeNumber = number, Role = form.Role,
            IsActive = true, MustChangePassword = true
        };
        user.PasswordHash = _hasher.HashPassword(user, settings.DefaultPassword);
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Eşzamanlı iki istekte benzersiz indeks son savunma hattıdır
            return new UserActionResult { Status = UserActionStatus.Invalid, Errors = ["Bu e-posta veya sicil no zaten kayıtlı."] };
        }
        return new UserActionResult { Status = UserActionStatus.Ok, UserId = user.Id };
    }

    public async Task<UserActionResult> UpdateAsync(int userId, UserForm form, int actorUserId, UserRole actorRole)
    {
        var (user, error) = await FindEditableAsync(userId, actorUserId, actorRole);
        if (user is null)
            return error!;

        if (form.Role != user.Role)
        {
            // Son aktif Admin'in rolü düşürülemez (kendi hesabı olsa da önce bu kural söylenir)
            if (user.Role == UserRole.Admin && user.IsActive && await IsLastActiveAdminAsync(user.Id))
                return Result(UserActionStatus.LastAdmin);
            if (user.Id == actorUserId)
                return SelfAction("Kendi rolünüzü değiştiremezsiniz.");
            if (!AssignableRoles(actorRole).Contains(form.Role))
                return Result(UserActionStatus.Forbidden);
        }

        var (title, first, last, email, number) = Normalize(form);
        var errors = Validate(title, first, last, email, number);
        errors.AddRange(await DuplicateErrorsAsync(email, number, exceptUserId: user.Id));
        if (errors.Count > 0)
            return new UserActionResult { Status = UserActionStatus.Invalid, Errors = errors };

        user.Title = title;
        user.FirstName = first;
        user.LastName = last;
        user.FullName = User.BuildFullName(title, first, last);
        user.Email = email;
        user.EmployeeNumber = number;
        user.Role = form.Role;
        await db.SaveChangesAsync();
        return new UserActionResult { Status = UserActionStatus.Ok, UserId = user.Id };
    }

    public async Task<UserActionResult> SetActiveAsync(int userId, bool isActive, int actorUserId, UserRole actorRole)
    {
        var (user, error) = await FindEditableAsync(userId, actorUserId, actorRole);
        if (user is null)
            return error!;
        if (user.IsActive == isActive)
            return new UserActionResult { Status = UserActionStatus.Ok, UserId = user.Id };

        if (!isActive)
        {
            if (user.Role == UserRole.Admin && await IsLastActiveAdminAsync(user.Id))
                return Result(UserActionStatus.LastAdmin);
            if (user.Id == actorUserId)
                return SelfAction("Kendi hesabınızı pasifleştiremezsiniz.");
        }

        user.IsActive = isActive;
        await db.SaveChangesAsync();
        return new UserActionResult { Status = UserActionStatus.Ok, UserId = user.Id };
    }

    public async Task<UserActionResult> ResetPasswordAsync(int userId, int actorUserId, UserRole actorRole)
    {
        var (user, error) = await FindEditableAsync(userId, actorUserId, actorRole);
        if (user is null)
            return error!;
        if (user.Id == actorUserId)
            return SelfAction("Kendi şifrenizi \"Şifre Değiştir\" sayfasından değiştirin.");

        user.PasswordHash = _hasher.HashPassword(user, settings.DefaultPassword);
        user.MustChangePassword = true;
        await db.SaveChangesAsync();
        return new UserActionResult { Status = UserActionStatus.Ok, UserId = user.Id };
    }

    // ---------- Yardımcılar ----------

    private async Task<(User? User, UserActionResult? Error)> FindEditableAsync(int userId, int actorUserId, UserRole actorRole)
    {
        if (!CanManageUsers(actorRole))
            return (null, Result(UserActionStatus.Forbidden));
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return (null, Result(UserActionStatus.NotFound));
        if (!CanEditTarget(actorRole, actorUserId, user.Id, user.Role))
            return (null, Result(UserActionStatus.Forbidden));
        return (user, null);
    }

    private async Task<bool> IsLastActiveAdminAsync(int adminId) =>
        !await db.Users.AnyAsync(u => u.Id != adminId && u.Role == UserRole.Admin && u.IsActive);

    private static (string Title, string First, string Last, string Email, string Number) Normalize(UserForm form) =>
        ((form.Title ?? string.Empty).Trim(),
         (form.FirstName ?? string.Empty).Trim(),
         (form.LastName ?? string.Empty).Trim(),
         (form.Email ?? string.Empty).Trim().ToLowerInvariant(),
         (form.EmployeeNumber ?? string.Empty).Trim());

    private static List<string> Validate(string title, string first, string last, string email, string number)
    {
        var errors = new List<string>();
        if (!Titles.Contains(title))
            errors.Add("Unvan geçersiz.");
        if (first.Length == 0)
            errors.Add("Ad zorunludur.");
        else if (first.Length > 100)
            errors.Add("Ad en fazla 100 karakter olabilir.");
        if (last.Length == 0)
            errors.Add("Soyad zorunludur.");
        else if (last.Length > 100)
            errors.Add("Soyad en fazla 100 karakter olabilir.");
        if (email.Length == 0)
            errors.Add("E-posta zorunludur.");
        else if (!EmailRegex().IsMatch(email))
            errors.Add($"E-posta {EmailDomain} uzantılı olmalıdır (örn. akaya{EmailDomain}).");
        if (number.Length == 0)
            errors.Add("Sicil no zorunludur.");
        else if (!number.All(char.IsAsciiDigit) || number.Length > 20)
            errors.Add("Sicil no sadece rakamlardan oluşmalıdır.");
        return errors;
    }

    private async Task<List<string>> DuplicateErrorsAsync(string email, string number, int? exceptUserId)
    {
        var errors = new List<string>();
        if (email.Length > 0 && await db.Users.AnyAsync(u => u.Email == email && u.Id != exceptUserId))
            errors.Add("Bu e-posta adresi başka bir kullanıcıda kayıtlı.");
        if (number.Length > 0 && await db.Users.AnyAsync(u => u.EmployeeNumber == number && u.Id != exceptUserId))
            errors.Add("Bu sicil no başka bir kullanıcıda kayıtlı.");
        return errors;
    }

    private static UserActionResult Result(UserActionStatus status) => new() { Status = status };

    private static UserActionResult SelfAction(string message) =>
        new() { Status = UserActionStatus.SelfAction, Errors = [message] };

    // Küçük harf, rakam, nokta, tire, alt çizgi + @selcuk.edu.tr (Normalize küçük harfe çevirir)
    [GeneratedRegex(@"^[a-z0-9._-]+@selcuk\.edu\.tr$")]
    private static partial Regex EmailRegex();
}
