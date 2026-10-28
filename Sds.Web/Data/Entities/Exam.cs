namespace Sds.Web.Data.Entities;

public enum ExamType
{
    Vize,
    Final,
    Butunleme
}

public enum ExamFormat
{
    CoktanSecmeli,
    AcikUcLu
}

public enum ExamStatus
{
    Taslak,
    Tamamlandi
}

public class Exam
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public ExamType ExamType { get; set; }
    public ExamFormat Format { get; set; }
    public ExamStatus Status { get; set; } = ExamStatus.Taslak;
    public int CurrentStep { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
