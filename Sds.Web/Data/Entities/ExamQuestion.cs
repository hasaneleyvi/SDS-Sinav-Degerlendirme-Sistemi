namespace Sds.Web.Data.Entities;

/// <summary>
/// Açık uçlu sınavın bir sorusu ve maksimum puanı (Adım 2 Soru Ayarları).
/// Soruların puan toplamı Exam.MaxScore'a eşit olmalıdır.
/// </summary>
public class ExamQuestion
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    /// <summary>1'den başlayan soru numarası (S1, S2…).</summary>
    public int QuestionNo { get; set; }
    public decimal MaxPoints { get; set; }
}
