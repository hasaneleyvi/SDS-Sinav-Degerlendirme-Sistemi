namespace Sds.Web.Data.Entities;

public class ClassListEntry
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public string StudentNumber { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
}
