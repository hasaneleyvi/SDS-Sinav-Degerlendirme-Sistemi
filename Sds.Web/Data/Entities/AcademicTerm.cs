namespace Sds.Web.Data.Entities;

public class AcademicTerm
{
    public int Id { get; set; }
    public string Year { get; set; } = string.Empty; // örn. "2026-2027"
    public Semester Semester { get; set; }
    public bool IsActive { get; set; }

    public List<Course> Courses { get; set; } = [];
}
