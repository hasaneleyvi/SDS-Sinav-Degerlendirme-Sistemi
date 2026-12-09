using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Yeni kullanıcı / düzenleme formu.</summary>
public class UserForm
{
    public string Title { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    /// <summary>Görev 40-B: sadece gösterim; sunucu bu değeri KULLANMAZ (yeni kullanıcıda otomatik verir, düzenlemede değişmez).</summary>
    public string EmployeeNumber { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.OgretimUyesi;
    /// <summary>Kullanıcının bölümü. Admin için boş; bölüm başkanının eklediği kullanıcıda sunucu kendi bölümünü kullanır.</summary>
    public int? DepartmentId { get; set; }
}

/// <summary>Kullanıcı listesinin bir satırı. CanEdit/IsSelf işlemi yapan kullanıcıya göre hesaplanır.</summary>
public record UserRow(
    int Id, string Title, string FirstName, string LastName, string FullName,
    string Email, string EmployeeNumber, UserRole Role, bool IsActive,
    List<string> Courses, bool CanEdit, bool IsSelf,
    int? DepartmentId = null, string? DepartmentName = null,
    /// <summary>Görev 36: Dekanlık hesabının atandığı fakülte (atanmamışsa null).</summary>
    string? DeanOfFaculty = null);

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
    /// <summary>Yeni kullanıcı ve "Şifreyi Sıfırla" sonrası rastgele geçici şifre. Sadece bir kez, ekranda gösterilir.</summary>
    public string? TemporaryPassword { get; init; }
    /// <summary>İşlem yapılan kullanıcının (normalize edilmiş) e-posta adresi; geçici şifre e-postası için.</summary>
    public string? Email { get; init; }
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
/// Kullanıcı yönetimi (Dekanlık ve bölüm başkanı). Tüm kurallar sunucuda uygulanır:
/// Admin tüm bölümleri yönetir; bölüm başkanı sadece kendi bölümünün öğretim üyelerini ekler/düzenler;
/// Bölüm Başkanı rolü sadece Bölümler sayfasından verilir; kimse kendini pasifleştiremez veya kendi rolünü
/// değiştiremez; en az bir aktif Admin kalır. Silme yoktur (sınav verileri kullanıcıya bağlıdır), pasifleştirme vardır.
/// </summary>
public interface IUserManagementService
{
    /// <summary>
    /// Kullanıcılar (Türkçe karakter duyarsız arama). Başkan sadece kendi bölümünü görür; Admin departmentId ile süzebilir.
    /// Yetki yoksa null.
    /// </summary>
    Task<List<UserRow>?> GetUsersAsync(string? search, int actorUserId, UserRole actorRole, int? departmentId = null);

    /// <summary>Yeni kullanıcı; rastgele geçici şifre sonuçta bir kez döner (veritabanında sadece hash).</summary>
    Task<UserActionResult> CreateAsync(UserForm form, int actorUserId, UserRole actorRole);

    Task<UserActionResult> UpdateAsync(int userId, UserForm form, int actorUserId, UserRole actorRole);

    Task<UserActionResult> SetActiveAsync(int userId, bool isActive, int actorUserId, UserRole actorRole);

    /// <summary>Rastgele yeni geçici şifre verir (sonuçta bir kez döner); ilk girişte değiştirme zorunlu olur.</summary>
    Task<UserActionResult> ResetPasswordAsync(int userId, int actorUserId, UserRole actorRole);
}
