namespace Sds.Web.Data.Entities;

public class Course
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int AcademicTermId { get; set; }
    public AcademicTerm AcademicTerm { get; set; } = null!;
    public EducationType EducationType { get; set; }
    public int ClassLevel { get; set; }

    /// <summary>Dersin bölümü (zorunlu). Bölüm başkanı sadece kendi bölümünün derslerini görür.</summary>
    public int DepartmentId { get; set; }
    public Department Department { get; set; } = null!;

    /// <summary>Müfredattaki yarıyıl (1–8). Bologna'dan gelir; eski derslerde boş olabilir (Görev 24).</summary>
    public int? CurriculumSemester { get; set; }
    /// <summary>Ulusal kredi. Bologna'dan gelir; boş olabilir.</summary>
    public int? Credit { get; set; }
    /// <summary>AKTS. Bologna'dan gelir; boş olabilir.</summary>
    public int? Ects { get; set; }
    /// <summary>Ders türü (Zorunlu / Seçmeli). Bologna'dan gelir (Görev 43-D, madde 5); eski derslerde boş olabilir.</summary>
    public CourseKind? Kind { get; set; }

    public List<CourseInstructor> CourseInstructors { get; set; } = [];

    /// <summary>Derse özel değerlendirme planı. Boşsa dönemin varsayılan planı kullanılır.</summary>
    public List<CoursePlanItem> PlanItems { get; set; } = [];
}

/// <summary>Ders türü (Görev 43-D: Bologna'dan gelir).</summary>
public enum CourseKind
{
    Zorunlu,
    Secmeli
}

public static class CourseKinds
{
    public static string Label(CourseKind kind) => kind == CourseKind.Secmeli ? "Seçmeli" : "Zorunlu";

    /// <summary>Bologna metnini çevirir ("Zorunlu", "Seçmeli", "secmeli", "S"…); tanınmazsa null.</summary>
    public static CourseKind? Parse(string? text)
    {
        var value = (text ?? string.Empty).Trim().ToLower(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"))
            .Replace("\u0307", "").Replace('ç', 'c').Replace('ş', 's').Replace('ı', 'i');
        return value switch
        {
            "zorunlu" or "z" or "compulsory" => CourseKind.Zorunlu,
            "secmeli" or "s" or "elective" => CourseKind.Secmeli,
            _ => null
        };
    }
}
