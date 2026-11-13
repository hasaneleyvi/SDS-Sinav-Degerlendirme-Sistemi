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

    public List<CourseInstructor> CourseInstructors { get; set; } = [];

    /// <summary>Derse özel değerlendirme planı. Boşsa dönemin varsayılan planı kullanılır.</summary>
    public List<CoursePlanItem> PlanItems { get; set; } = [];
}
