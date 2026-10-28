namespace Sds.Web.Data.Entities;

/// <summary>
/// Optik form dosyasındaki sütun konumları (tek satırlık ayar tablosu).
/// Başlangıç indeksleri 0 tabanlıdır.
/// </summary>
public class OptikFormSetting
{
    public int Id { get; set; }
    public int StudentNoStart { get; set; }
    public int StudentNoLength { get; set; }
    /// <summary>Sabit 'F' alanı (uzunluk 1).</summary>
    public int ExamTypeStart { get; set; }
    public int NameStart { get; set; }
    public int NameLength { get; set; }
    public int AnswersStart { get; set; }
    public int AnswersLength { get; set; }
    /// <summary>true ise cevap alanının ilk karakteri kitapçık harfidir.</summary>
    public bool BookletInFirstChar { get; set; } = true;
}
