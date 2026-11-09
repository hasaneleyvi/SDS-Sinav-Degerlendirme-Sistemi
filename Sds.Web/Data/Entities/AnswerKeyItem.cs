namespace Sds.Web.Data.Entities;

public class AnswerKeyItem
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    /// <summary>"A", "B", ...</summary>
    public string Booklet { get; set; } = string.Empty;
    public int QuestionNo { get; set; }
    /// <summary>Doğru şık(lar), örn. "C" veya "AC".</summary>
    public string CorrectAnswers { get; set; } = string.Empty;
    public decimal Points { get; set; }
    /// <summary>
    /// İptal edilen soru (kitapçık başına ayrı: A3 iptalse karşılığı B5 de iptal edilmelidir).
    /// Doğru/Yanlış/Boş sayımına, soru analizine ve çıktı başarısına girmez.
    /// </summary>
    public bool IsCancelled { get; set; }
}
