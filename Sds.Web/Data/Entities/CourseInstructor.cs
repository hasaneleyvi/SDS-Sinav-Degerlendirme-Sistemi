namespace Sds.Web.Data.Entities;

public class CourseInstructor
{
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public int UserId { get; set; }
    public User User { get; set; } = null!;
}
