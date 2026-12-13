namespace Sds.Web.Data.Entities;

/// <summary>
/// Kitapçık soru eşleştirmesi: B/C/D kitapçığındaki bir sorunun A kitapçığındaki karşılığı.
/// A kitapçığı için kayıt tutulmaz (A soru no = kendisi).
/// </summary>
public class BookletQuestionMap
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    /// <summary>"B", "C" veya "D".</summary>
    public string Booklet { get; set; } = string.Empty;
    /// <summary>Bu kitapçıktaki soru numarası.</summary>
    public int QuestionNo { get; set; }
    /// <summary>A kitapçığındaki karşılığı.</summary>
    public int AQuestionNo { get; set; }
    /// <summary>
    /// Görev 43-A: şık eşlemesi (5 harf; i. karakter = bu kitapçıktaki "ABCDE"[i] şıkkının A kitapçığındaki karşılığı, örn. "CABDE").
    /// null = şıklar aynı sırada (eski kayıtlar). Kural tek yerde: Services/BookletOptions.
    /// </summary>
    public string? OptionMap { get; set; }
}
