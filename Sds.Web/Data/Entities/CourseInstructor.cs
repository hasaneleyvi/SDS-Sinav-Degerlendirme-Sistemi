namespace Sds.Web.Data.Entities;

/// <summary>
/// Dersin eğitmeni. Rol ders bazındadır (global rol değildir): ders döneme bağlı olduğu için
/// yardımcılık sadece o ders ve dönem için geçerlidir.
/// </summary>
public class CourseInstructor
{
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public InstructorRole Role { get; set; } = InstructorRole.Sorumlu;
}

public enum InstructorRole
{
    /// <summary>Sorumlu öğretim elemanı: yardımcı ekleyip kaldırabilir.</summary>
    Sorumlu,
    /// <summary>Yardımcı öğretim elemanı: sınav, puanlama, eşleştirme, analiz ve raporda sorumlu ile aynı yetki; yardımcı atayamaz.</summary>
    Yardimci
}
