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

public interface IScoringService
{
    /// <summary>Sınavın puanlarını yeniden hesaplar (önce eski ExamScore kayıtlarını siler).</summary>
    Task<ScoringResult> ScoreExamAsync(int examId, int userId, UserRole role);

    /// <summary>Sınav için hesaplanmış puan var mı?</summary>
    Task<bool> HasScoresAsync(int examId, int userId, UserRole role);
}
