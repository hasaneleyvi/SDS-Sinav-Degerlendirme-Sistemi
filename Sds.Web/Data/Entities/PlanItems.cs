namespace Sds.Web.Data.Entities;

/// <summary>
/// Dönemin varsayılan değerlendirme planındaki bir satır (Dekanlık belirler), örn. Ara Sınav %40.
/// Dönemin notlandırma kuralına bağlıdır; dönem kapanınca değişmez.
/// </summary>
public class DefaultPlanItem
{
    public int Id { get; set; }
    public int GradingRuleId { get; set; }
    public GradingRule GradingRule { get; set; } = null!;
    public ExamType Component { get; set; }
    /// <summary>Aynı bileşenden birden fazla satır varsa sıra no (1, 2...).</summary>
    public int Sequence { get; set; } = 1;
    public int WeightPercent { get; set; }
}

/// <summary>
/// Derse özel değerlendirme planındaki bir satır (dersin sorumlu öğretim elemanı belirler).
/// Ders döneme bağlı olduğu için plan da dönem bazındadır. Dersin hiç satırı yoksa varsayılan plan kullanılır.
/// </summary>
public class CoursePlanItem
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public ExamType Component { get; set; }
    public int Sequence { get; set; } = 1;
    public int WeightPercent { get; set; }
}
