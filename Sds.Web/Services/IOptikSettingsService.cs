using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public enum OptikSettingsStatus
{
    Ok,
    Forbidden,
    /// <summary>Ayar veya dosya hatası; Errors listesine bakın.</summary>
    Invalid
}

/// <summary>
/// Ekrandaki optik ayar formu. Sütun numaraları kullanıcıya gösterildiği gibi 1'den başlar
/// (veritabanında 0 tabanlı saklanır). Kitapçık harfi cevaplardan hemen önceki sütundadır.
/// </summary>
public class OptikSettingsForm
{
    public int StudentNoStart { get; set; }
    public int StudentNoLength { get; set; }
    /// <summary>Sabit 'F' alanı (uzunluk 1).</summary>
    public int ExamTypeStart { get; set; }
    public int NameStart { get; set; }
    public int NameLength { get; set; }
    public bool HasBooklet { get; set; }
    public int AnswersStart { get; set; }
    public int QuestionCount { get; set; }

    /// <summary>Boş sayılan karakterler (boşluk her zaman boştur, burada yazılmaz), örn. "-".</summary>
    public string BlankChars { get; set; } = "-";
    /// <summary>Çift işaret karakteri, örn. "*".</summary>
    public string DoubleMarkChar { get; set; } = OptikMarks.DefaultDoubleChar;

    public int BookletColumn => AnswersStart - 1;

    public OptikSettingsForm Copy() => (OptikSettingsForm)MemberwiseClone();
}

public class OptikSettingsResult
{
    public OptikSettingsStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public bool Ok => Status == OptikSettingsStatus.Ok;
}

/// <summary>Önizleme tablosunun bir satırı. Cevaplarda boş cevap '·' ile gösterilir.</summary>
public record OptikPreviewRow(int LineNumber, bool IsKeyLine, string StudentNo, string Name, string Booklet, string Answers);

public class OptikPreviewResult
{
    public OptikSettingsStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public List<OptikPreviewRow> Rows { get; init; } = [];
    public List<string> Warnings { get; init; } = [];
    public int RecordCount { get; init; }
    public int KeyLineCount { get; init; }
}

public interface IOptikSettingsService
{
    /// <summary>Kayıtlı ayar; yetki yoksa null.</summary>
    Task<OptikSettingsForm?> GetAsync(UserRole role);

    OptikSettingsForm GetDefaults();

    Task<OptikSettingsResult> SaveAsync(OptikSettingsForm form, UserRole role, int? actorUserId = null);

    /// <summary>Kaydetmeden, verilen ayarla dosyanın ilk satırlarını ayrıştırır.</summary>
    OptikPreviewResult Preview(Stream optik, OptikSettingsForm form, UserRole role);

    /// <summary>SampleFiles/optik-ornek.txt ile önizleme.</summary>
    OptikPreviewResult PreviewSample(OptikSettingsForm form, UserRole role);
}
