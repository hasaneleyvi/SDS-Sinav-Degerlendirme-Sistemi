using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Yeni kullanıcı / düzenleme formu.</summary>
public class UserForm
{
    public string Title { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string EmployeeNumber { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.OgretimUyesi;
}

/// <summary>Kullanıcı listesinin bir satırı. CanEdit/IsSelf işlemi yapan kullanıcıya göre hesaplanır.</summary>
public record UserRow(
    int Id, string Title, string FirstName, string LastName, string FullName,
    string Email, string EmployeeNumber, UserRole Role, bool IsActive,
    List<string> Courses, bool CanEdit, bool IsSelf);

public enum UserActionStatus
{
    Ok,
    Forbidden,
    NotFound,
    /// <summary>Form hatası; Errors listesine bakın.</summary>
    Invalid,
    /// <summary>Kendini pasifleştirme, kendi rolünü değiştirme veya kendi şifresini sıfırlama.</summary>
    SelfAction,
    /// <summary>Sistemde en az bir aktif Admin kalmalı.</summary>
    LastAdmin
}

public class UserActionResult
{
    public UserActionStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public int UserId { get; init; }
    public bool Ok => Status == UserActionStatus.Ok;

    /// <summary>Ekranda gösterilecek tek metin.</summary>
    public string Message => Status switch
    {
        UserActionStatus.Ok => string.Empty,
        UserActionStatus.Invalid => string.Join(" ", Errors),
        UserActionStatus.NotFound => "Kullanıcı bulunamadı.",
        UserActionStatus.SelfAction => Errors.FirstOrDefault() ?? "Bu işlemi kendi hesabınızda yapamazsınız.",
        UserActionStatus.LastAdmin => "Sistemde en az bir aktif Admin kalmalıdır.",
        _ => "Bu işlem için yetkiniz yok."
    };
}

/// <summary>
/// Kullanıcı yönetimi (Admin ve bölüm başkanı). Tüm kurallar sunucuda uygulanır:
/// Admin rolünü sadece Admin verir/alır; bölüm başkanı sadece öğretim üyesi ekler/düzenler;
/// kimse kendini pasifleştiremez veya kendi rolünü değiştiremez; en az bir aktif Admin kalır.
/// Silme yoktur (sınav verileri kullanıcıya bağlıdır), pasifleştirme vardır.
/// </summary>
public interface IUserManagementService
{
    /// <summary>Kullanıcılar (Türkçe karakter duyarsız arama). Yetki yoksa null.</summary>
    Task<List<UserRow>?> GetUsersAsync(string? search, int actorUserId, UserRole actorRole);

    Task<UserActionResult> CreateAsync(UserForm form, int actorUserId, UserRole actorRole);

    Task<UserActionResult> UpdateAsync(int userId, UserForm form, int actorUserId, UserRole actorRole);

    Task<UserActionResult> SetActiveAsync(int userId, bool isActive, int actorUserId, UserRole actorRole);

    /// <summary>Şifreyi varsayılan şifreye döndürür; ilk girişte değiştirme zorunlu olur.</summary>
    Task<UserActionResult> ResetPasswordAsync(int userId, int actorUserId, UserRole actorRole);
}
