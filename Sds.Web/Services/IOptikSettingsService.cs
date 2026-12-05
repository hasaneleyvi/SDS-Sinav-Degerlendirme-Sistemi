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
    /// <summary>Şablon adı (Görev 25-B; benzersiz).</summary>
    public string Name { get; set; } = string.Empty;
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

    /// <summary>
    /// Görev 34: kitapçık harfi cevaplardan AYRI bir sütundaysa o sütun (1 tabanlı, örn. Fakülte Formu 21); null = cevaplardan hemen önceki sütun.
    /// </summary>
    public int? SeparateBookletColumn { get; set; }

    /// <summary>Görev 34: dosyada sabit 'F' alanı var mı? (Fakülte Formu'nda yok.)</summary>
    public bool HasExamTypeField { get; set; } = true;

    /// <summary>Görev 34: cevap anahtarı satırlarının öğrenci numarası (varsayılan 000000000). Numarası boş satır her zaman anahtardır.</summary>
    public string KeyLineStudentNo { get; set; } = OptikFormSetting.DefaultKeyLineStudentNo;

    public int BookletColumn => SeparateBookletColumn ?? AnswersStart - 1;

    public OptikSettingsForm Copy() => (OptikSettingsForm)MemberwiseClone();
}

public class OptikSettingsResult
{
    public OptikSettingsStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public bool Ok => Status == OptikSettingsStatus.Ok;
    /// <summary>Kaydedilen / değiştirilen şablon.</summary>
    public int? TemplateId { get; init; }
    /// <summary>Düzenlemede ne oldu (yerinde / yeni sürüm / okuma ayarı aynı).</summary>
    public OptikTemplateChange Change { get; init; }
    /// <summary>Kayıttan sonraki yürürlükteki sürüm no.</summary>
    public int Version { get; init; }
    /// <summary>Yeni sürüme taşınan taslak sınav sayısı.</summary>
    public int MovedDraftCount { get; init; }
}

/// <summary>Şablon listesinin satırı (Optik Şablonlar sayfası).</summary>
public record OptikTemplateRow(
    int Id, string Name, bool IsDefault, bool IsActive, int Version, int VersionCount, int ExamCount, OptikSettingsForm Form)
{
    public string Label => OptikTemplateStore.Label(Name, Version);
}

/// <summary>Sihirbazda seçilebilen (aktif) şablon.</summary>
public record OptikTemplateOption(int Id, string Name, int Version, bool IsDefault)
{
    public string Label => OptikTemplateStore.Label(Name, Version);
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
    /// <summary>Varsayılan şablonun güncel ayarı; yetki yoksa null.</summary>
    Task<OptikSettingsForm?> GetAsync(UserRole role, int? actorUserId = null);

    OptikSettingsForm GetDefaults();

    /// <summary>Varsayılan şablonu düzenler (sürüm kuralıyla; Görev 25 öncesi tek ayar ekranının karşılığı).</summary>
    Task<OptikSettingsResult> SaveAsync(OptikSettingsForm form, UserRole role, int? actorUserId = null);

    // ---------- Görev 25-B/C: birden fazla şablon + sürümleme ----------

    /// <summary>
    /// Kullanıcının fakültesinin tüm şablonları (pasifler dahil; Görev 36: Dekanlık kendi fakültesi, bölüm başkanı bölümünün
    /// fakültesi); yetki yoksa null.
    /// </summary>
    Task<List<OptikTemplateRow>?> ListAsync(UserRole role, int? actorUserId = null);

    /// <summary>Yeni şablon (Yeni / Kopyala). Sadece Dekanlık.</summary>
    Task<OptikSettingsResult> CreateAsync(OptikSettingsForm form, UserRole role, int? actorUserId = null, string? copiedFrom = null);

    /// <summary>Şablonu düzenler: kullanılmış sürüm değişmez, yeni sürüm açılır (OptikTemplateStore). Sadece Dekanlık.</summary>
    Task<OptikSettingsResult> UpdateAsync(int templateId, OptikSettingsForm form, UserRole role, int? actorUserId = null);

    /// <summary>Pasif yap / aktif yap. Varsayılan şablon pasif yapılamaz. Sadece Dekanlık.</summary>
    Task<OptikSettingsResult> SetActiveAsync(int templateId, bool active, UserRole role, int? actorUserId = null);

    /// <summary>Varsayılan yap (aktif olmalı). Sadece Dekanlık.</summary>
    Task<OptikSettingsResult> SetDefaultAsync(int templateId, UserRole role, int? actorUserId = null);

    /// <summary>
    /// Sihirbaz için aktif şablonlar (varsayılan önce). Görev 36: courseId verilirse sadece dersin fakültesinin şablonları.
    /// Yetki: sınavı düzenleyebilen herkes (sadece ad/sürüm döner).
    /// </summary>
    Task<List<OptikTemplateOption>> ActiveTemplatesAsync(int? courseId = null);

    /// <summary>Kaydetmeden, verilen ayarla dosyanın ilk satırlarını ayrıştırır.</summary>
    OptikPreviewResult Preview(Stream optik, OptikSettingsForm form, UserRole role);

    /// <summary>Örnek dosya ile önizleme (varsayılan SampleFiles/Hoca/ornek_optik_cikti.txt; SampleFileNames'ten biri).</summary>
    OptikPreviewResult PreviewSample(OptikSettingsForm form, UserRole role, string? sampleFileName = null);
}
