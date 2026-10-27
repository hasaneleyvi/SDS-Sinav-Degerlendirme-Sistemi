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

    public List<CourseInstructor> CourseInstructors { get; set; } = [];
}
