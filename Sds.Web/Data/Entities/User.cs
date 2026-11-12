namespace Sds.Web.Data.Entities;

public class User
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    /// <summary>Unvan, örn. "Prof. Dr." (boş olabilir).</summary>
    public string Title { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    /// <summary>Ekranda gösterilen tam ad: "Unvan Ad Soyad". Kullanıcı kaydedilirken <see cref="BuildFullName"/> ile oluşturulur.</summary>
    public string FullName { get; set; } = string.Empty;
    public string EmployeeNumber { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public bool MustChangePassword { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Kullanıcının bölümü. Admin (Dekanlık) için null.</summary>
    public int? DepartmentId { get; set; }
    public Department? Department { get; set; }

    public List<CourseInstructor> CourseInstructors { get; set; } = [];

    public static string BuildFullName(string? title, string? firstName, string? lastName) =>
        string.Join(' ', new[] { title, firstName, lastName }
            .Select(p => p?.Trim())
            .Where(p => !string.IsNullOrEmpty(p)));
}
