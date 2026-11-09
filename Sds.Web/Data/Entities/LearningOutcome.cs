namespace Sds.Web.Data.Entities;

/// <summary>Dersin öğrenme çıktısı (ÖÇ). Ders seviyesinde saklanır; dersin tüm sınavlarında kullanılır.</summary>
public class LearningOutcome
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    /// <summary>Sıralama için; ekranda ÖÇ1, ÖÇ2… sıradaki yerine göre gösterilir.</summary>
    public int OrderNo { get; set; }
    public string Text { get; set; } = string.Empty;
}
