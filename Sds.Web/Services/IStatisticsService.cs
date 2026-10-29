using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Sınava giren öğrencilerin puan özeti (2 ondalık). Liste boşsa tüm değerler 0.</summary>
public record ScoreStatistics(int Count, decimal Mean, decimal Median, decimal StdDev, decimal Min, decimal Max);

public interface IStatisticsService
{
    /// <summary>Verilen puanların özetini hesaplar (veritabanı yok).</summary>
    ScoreStatistics Calculate(IEnumerable<decimal> scores);

    /// <summary>Sadece sınava giren (Attended) öğrencilerin ham puanlarıyla hesaplar.</summary>
    ScoreStatistics Calculate(IEnumerable<ExamScore> scores);
}
