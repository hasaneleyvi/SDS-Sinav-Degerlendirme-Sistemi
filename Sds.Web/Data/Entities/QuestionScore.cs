namespace Sds.Web.Data.Entities;

/// <summary>
/// Açık uçlu sınavda bir öğrencinin bir sorudan aldığı puan (Adım 3 Not Girişi).
/// Boş bırakılan hücre için kayıt tutulmaz (toplamda 0 sayılır).
/// Ham puan bu kayıtların toplamıdır ve ExamScore.RawScore'a yazılır.
/// </summary>
public class QuestionScore
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public string StudentNumber { get; set; } = string.Empty;
    public int QuestionNo { get; set; }
    public decimal Points { get; set; }
}
