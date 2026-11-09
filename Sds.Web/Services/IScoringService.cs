using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Tek öğrencinin puanlama sonucu.</summary>
public record ScoreOutcome(string? Booklet, int CorrectCount, int WrongCount, int BlankCount, decimal RawScore, string? Warning);

public class ScoringResult
{
    public ExamFileStatus Status { get; init; }
    public int AttendedCount { get; init; }
    public int AbsentCount { get; init; }
    public int WarningCount { get; init; }
    public List<string> Errors { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>Not Düzenleme tablosu ve Excel için bir öğrenci satırı (sınıf listesindeki sırayla).</summary>
public record ScoreRow(
    string StudentNumber, string FullName, bool Attended, string? Booklet,
    int CorrectCount, int WrongCount, int BlankCount, decimal? RawScore, string? Warning)
{
    /// <summary>
    /// Ekranda gösterilen ve istatistik/grafikte kullanılan puan (tek yer).
    /// Şimdilik ham puan; Düzeltilmiş Puan (bonus, iptal soru) gelince sadece burası değişecek.
    /// </summary>
    public decimal? DisplayScore => RawScore;
}

public class ExamScoresResult
{
    public ExamFileStatus Status { get; init; }
    public string CourseCode { get; init; } = string.Empty;
    public ExamType ExamType { get; init; }
    /// <summary>Sınıf listesindeki tüm öğrenciler; puanı olmayan "girmedi" sayılır.</summary>
    public List<ScoreRow> Rows { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

public interface IScoringService
{
    /// <summary>Hesaplanmış puanları sınıf listesindeki adlarla birlikte döner.</summary>
    Task<ExamScoresResult> GetScoresAsync(int examId, int userId, UserRole role);

    /// <summary>Sınavın puanlarını yeniden hesaplar (önce eski ExamScore kayıtlarını siler).</summary>
    Task<ScoringResult> ScoreExamAsync(int examId, int userId, UserRole role);

    /// <summary>Sınav için hesaplanmış puan var mı?</summary>
    Task<bool> HasScoresAsync(int examId, int userId, UserRole role);
}
