namespace Sds.Web.Data.Entities;

/// <summary>
/// Sınav seviyesinde öğrenme çıktısı ↔ soru ilişkisi. Soru numarası her zaman A kitapçığındaki
/// numaradır; diğer kitapçıklar BookletQuestionMap ile A'ya çevrilir.
/// </summary>
public class OutcomeQuestion
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public int LearningOutcomeId { get; set; }
    public LearningOutcome LearningOutcome { get; set; } = null!;
    /// <summary>A kitapçığındaki soru numarası.</summary>
    public int QuestionNo { get; set; }
}
