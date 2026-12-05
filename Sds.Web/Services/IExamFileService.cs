using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Kullanıcının yüklediği dosya (ad + içerik).</summary>
public record ExamUploadFile(string FileName, Stream Content);

public enum ExamFileStatus
{
    Ok,
    NotFound,
    Forbidden,
    /// <summary>Dosya/ayar hatası; Errors listesine bakın.</summary>
    Invalid
}

public class ExamFileUploadResult
{
    public ExamFileStatus Status { get; init; }
    /// <summary>Kaydedilen öğrenci satırı sayısı (anahtar satırları hariç).</summary>
    public int OptikRecordCount { get; init; }
    /// <summary>Kaydedilen cevap anahtarı satırı sayısı.</summary>
    public int KeyLineCount { get; init; }
    public int StudentCount { get; init; }
    public List<string> Warnings { get; init; } = [];
    public List<string> Errors { get; init; } = [];
}

public record ExamFileSummary(ExamFileStatus Status, int OptikRecordCount, int KeyLineCount, int StudentCount)
{
    public bool HasFiles => OptikRecordCount > 0 && StudentCount > 0;
    /// <summary>Yüklenen optik dosyasının adı (eski kayıtlarda null).</summary>
    public string? OptikFileName { get; init; }
    /// <summary>Yüklenen sınıf listelerinin adları (eski kayıtlarda null).</summary>
    public string? ClassListFileNames { get; init; }
    /// <summary>Optik dosyasını okuyan şablon sürümü, örn. "Fakülte Formu (2026) (Sürüm 1)"; yüklenmemişse null (Görev 25-C).</summary>
    public string? OptikTemplateLabel { get; init; }
    /// <summary>Sınavın kullandığı şablon (yeniden yüklemede önceden seçili gelir).</summary>
    public int? OptikTemplateId { get; init; }
    /// <summary>Görev 36: sınavın dersi (sihirbazda sadece dersin fakültesinin şablonları listelenir).</summary>
    public int? CourseId { get; init; }
}

public interface IExamFileService
{
    /// <summary>
    /// Optik dosyasını ve sınıf listelerini ayrıştırıp sınava kaydeder (öncekini siler). optikTemplateId: Adım 1'de seçilen
    /// (aktif) şablon; null ise varsayılan şablon. Sınava şablonun o anki SÜRÜMÜ yazılır.
    /// </summary>
    Task<ExamFileUploadResult> UploadAsync(int examId, ExamUploadFile optik, IReadOnlyList<ExamUploadFile> classLists, int userId, UserRole role,
        int? optikTemplateId = null);

    /// <summary>Adım 1: seçilen şablonla optik dosyasının ilk satırları (kaydetmeden). Yetki: sınavı düzenleyebilen.</summary>
    Task<OptikPreviewResult> PreviewOptikAsync(int examId, Stream optik, int? optikTemplateId, int userId, UserRole role);

    /// <summary>Sınava daha önce kaydedilmiş dosya özeti.</summary>
    Task<ExamFileSummary> GetSummaryAsync(int examId, int userId, UserRole role);
}
