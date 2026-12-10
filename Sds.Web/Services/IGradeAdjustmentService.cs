using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class AdjustmentResult
{
    public ExamFileStatus Status { get; init; }
    /// <summary>Ayarlamanın uygulandığı öğrenci sayısı.</summary>
    public int AffectedCount { get; init; }
    public List<string> Errors { get; init; } = [];
    /// <summary>Görev 41-C: başarılı işlemde ek bilgi (örn. "3 öğrencinin notu 100 ile sınırlandı"). Yoksa null.</summary>
    public string? Info { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
}

public class ProjectImportResult
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    /// <summary>Okuma uyarıları (boş/geçersiz not, yinelenen numara).</summary>
    public List<string> Warnings { get; init; } = [];
    /// <summary>Sınıf listesiyle eşleşip kaydedilen proje notu sayısı.</summary>
    public int ImportedCount { get; init; }
    /// <summary>Numarası sınıf listesinde olmayan Excel satırları (kaydedilmedi).</summary>
    public List<ScoreListEntry> Unmatched { get; init; } = [];
    /// <summary>Sınava girip proje notu olmayan öğrenciler (hesapta proje notu 0).</summary>
    public List<string> MissingStudents { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>
/// Adım 4 (Not Düzenleme) ayarlamaları: bonus, manuel düzeltme (itiraz), proje notu.
/// Hesaplama burada değil, ScoringService.CalculateAdjustedScore içindedir.
/// Her işlemde kullanıcının dersin eğitmeni olduğu sunucuda kontrol edilir.
/// </summary>
public interface IGradeAdjustmentService
{
    /// <summary>Bonus ekler (eksi olabilir, mevcut bonusa eklenir). studentNumbers null ise tüm girenlere; girmeyenler atlanır.</summary>
    Task<AdjustmentResult> AddBonusAsync(int examId, decimal amount, IReadOnlyCollection<string>? studentNumbers, int userId, UserRole role, string? reason = null);

    /// <summary>Bonusu sıfırlar. studentNumbers null ise tüm öğrencilerde.</summary>
    Task<AdjustmentResult> RemoveBonusAsync(int examId, IReadOnlyCollection<string>? studentNumbers, int userId, UserRole role, string? reason = null);

    /// <summary>Öğrencinin sınav puanını elle girer (0 - MaxPuan); açıklama isteğe bağlı.</summary>
    Task<AdjustmentResult> SetManualScoreAsync(int examId, string studentNumber, decimal score, string? note, int userId, UserRole role, string? reason = null);

    /// <summary>Manuel puanı kaldırır; puan yeniden ham puan + bonus olur.</summary>
    Task<AdjustmentResult> ResetManualScoreAsync(int examId, string studentNumber, int userId, UserRole role, string? reason = null);

    /// <summary>Proje notlarını Excel'den yükler (öncekilerin yerine) ve oranları kaydeder. Oranların toplamı 100 olmalı.</summary>
    Task<ProjectImportResult> ImportProjectScoresAsync(int examId, ExamUploadFile file, int examPercent, int projectPercent, int userId, UserRole role, string? reason = null);

    /// <summary>Tüm proje notlarını ve oranları kaldırır.</summary>
    Task<AdjustmentResult> RemoveProjectScoresAsync(int examId, int userId, UserRole role, string? reason = null);
}
