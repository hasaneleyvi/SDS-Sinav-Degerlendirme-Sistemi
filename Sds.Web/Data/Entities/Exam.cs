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
    public decimal MaxScore { get; set; } = 100;
    public int BookletCount { get; set; } = 1;
    public int QuestionCount { get; set; }
    public bool DynamicScoring { get; set; } = true;
    public bool AllowMultipleCorrect { get; set; }
    /// <summary>Cevap anahtarı kaydedilmiş kitapçıklar, örn. "A,B".</summary>
    public string KeyBookletsSaved { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Proje notu yüklendiyse sınavın yüzdesi (örn. 80); proje yoksa null.</summary>
    public int? ExamWeightPercent { get; set; }
    /// <summary>Proje notu yüklendiyse projenin yüzdesi (örn. 20); proje yoksa null.</summary>
    public int? ProjectWeightPercent { get; set; }
}
