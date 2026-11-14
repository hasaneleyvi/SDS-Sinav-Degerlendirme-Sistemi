namespace Sds.Web.Data.Entities;

/// <summary>
/// Optik şablonunun bir SÜRÜMÜ: dosyadaki sütun konumları ve işaret karakterleri (Görev 25-C).
/// Başlangıç indeksleri 0 tabanlıdır. Tamamlanmış sınavda veya kapalı dönemde kullanılmış sürüm değiştirilmez;
/// düzenlenince emekli edilir (RetiredAt) ve Version+1 yeni kayıt açılır (kural: Services/OptikTemplateStore).
/// </summary>
public class OptikFormSetting
{
    public int Id { get; set; }
    /// <summary>Şablon. Eski (Görev 25 öncesi) kayıtta başlangıçta boştur; açılışta "Standart Form"a bağlanır.</summary>
    public int? OptikTemplateId { get; set; }
    public OptikTemplate? OptikTemplate { get; set; }
    /// <summary>Sürüm no (1, 2, ...).</summary>
    public int Version { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Yeni sürüm açılınca dolar; yürürlükteki sürümde null.</summary>
    public DateTime? RetiredAt { get; set; }
    public bool IsCurrent => RetiredAt is null;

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

    /// <summary>Boş sayılan karakterler (boşluk her zaman boştur), örn. " -". Kural: Services/OptikMarks.</summary>
    public string BlankChars { get; set; } = " -";
    /// <summary>Çift işaret karakteri (tek karakter), örn. "*".</summary>
    public string DoubleMarkChar { get; set; } = "*";
}
