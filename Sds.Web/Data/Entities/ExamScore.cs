namespace Sds.Web.Data.Entities;

/// <summary>Sınıf listesindeki bir öğrencinin sınav puanı (girmeyenler dahil).</summary>
public class ExamScore
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public string StudentNumber { get; set; } = string.Empty;
    public int? OptikRecordId { get; set; }
    public bool Attended { get; set; }
    public string? Booklet { get; set; }
    public int CorrectCount { get; set; }
    public int WrongCount { get; set; }
    public int BlankCount { get; set; }
    /// <summary>Ham puan (2 ondalık); sınava girmeyen için null.</summary>
    public decimal? RawScore { get; set; }
    public string? Warning { get; set; }
}
