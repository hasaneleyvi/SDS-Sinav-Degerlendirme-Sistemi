using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Doğru oranının renk bandı: &lt; %40 düşük, %40–70 orta, &gt; %70 yüksek.</summary>
public enum RateBand
{
    Low,
    Medium,
    High
}

/// <summary>Bir şıkkın seçilme sayısı ve yüzdesi (kitapçıktaki tüm öğrencilere göre).</summary>
public record OptionShare(char Option, int Count, decimal Percent, bool IsCorrect);

/// <summary>
/// Bir sorunun analizi. CorrectRate yüzde (1 ondalık).
/// Difficulty: 1 Çok Kolay … 5 Çok Zor. MostChosenWrong: hiç yanlış yoksa null.
/// </summary>
public record QuestionStat(
    int QuestionNo, string CorrectAnswers, int CorrectCount, int WrongCount, int BlankCount,
    decimal CorrectRate, List<OptionShare> Options, char? MostChosenWrong, int Difficulty)
{
    /// <summary>İptal edilen soru: sayımlar boş, En Zor/En Kolay özetlerine girmez.</summary>
    public bool IsCancelled { get; init; }
}

/// <summary>Bir kitapçığın soru analizi; Hardest / Easiest en fazla 3 soru.</summary>
public record BookletAnalysis(
    string Booklet, int StudentCount, List<QuestionStat> Questions,
    List<QuestionStat> Hardest, List<QuestionStat> Easiest);

public class QuestionAnalysisResult
{
    public ExamFileStatus Status { get; init; }
    /// <summary>Cevap anahtarı olan her kitapçık (A, B, ...), öğrencisi olmasa da.</summary>
    public List<BookletAnalysis> Booklets { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>
/// Açık uçlu sınavda bir sorunun analizi (sadece sınava girenler; boş hücre 0).
/// SuccessRate = ortalama / soru puanı (yüzde, 1 ondalık). Difficulty çoktan seçmeliyle aynı ölçek.
/// </summary>
public record OpenQuestionStat(int QuestionNo, decimal MaxPoints, decimal Mean, decimal SuccessRate, decimal Min, decimal Max, int Difficulty);

public class OpenQuestionAnalysisResult
{
    public ExamFileStatus Status { get; init; }
    public int StudentCount { get; init; }
    public List<OpenQuestionStat> Questions { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

public interface IQuestionAnalysisService
{
    /// <summary>Açık uçlu sınavın soru bazlı analizi (kayıtlı soru puanlarından).</summary>
    Task<OpenQuestionAnalysisResult> GetOpenEndedAnalysisAsync(int examId, int userId, UserRole role);

    /// <summary>
    /// Kayıtlı puanlardan kitapçık bazında soru analizi. Sadece sınava giren, eşleşmesi onaylı
    /// ve kitapçığı okunabilen öğrenciler sayılır.
    /// </summary>
    Task<QuestionAnalysisResult> GetAnalysisAsync(int examId, int userId, UserRole role);
}
