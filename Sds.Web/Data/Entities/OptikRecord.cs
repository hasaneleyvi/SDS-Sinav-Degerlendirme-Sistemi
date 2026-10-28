namespace Sds.Web.Data.Entities;

/// <summary>
/// Yüklenen optik dosyasının bir satırı. Cevap anahtarı satırları da burada
/// saklanır (IsKeyLine = true); öğrenci satırı işlemlerinde bunlar atlanmalıdır.
/// </summary>
public class OptikRecord
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public int LineNumber { get; set; }
    public string StudentNoRaw { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    /// <summary>Kitapçık harfi (1 karakter); yoksa boş metin.</summary>
    public string Booklet { get; set; } = string.Empty;
    /// <summary>Cevaplar; boş cevap = boşluk.</summary>
    public string Answers { get; set; } = string.Empty;
    public bool IsIgnored { get; set; }
    /// <summary>Öğrenci numarası olmayan (cevap anahtarı) satır.</summary>
    public bool IsKeyLine { get; set; }
}
