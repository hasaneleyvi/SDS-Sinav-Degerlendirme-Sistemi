using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Sınava giren öğrencilerin puan özeti (2 ondalık). Liste boşsa tüm değerler 0.</summary>
public record ScoreStatistics(int Count, decimal Mean, decimal Median, decimal StdDev, decimal Min, decimal Max);

/// <summary>Puan dağılımı grafiğinde bir sütun: aralık etiketi ("10-19") ve o aralıktaki öğrenci sayısı.</summary>
public record ScoreBin(string Label, int Count);

public interface IStatisticsService
{
    /// <summary>Verilen puanların özetini hesaplar (veritabanı yok).</summary>
    ScoreStatistics Calculate(IEnumerable<decimal> scores);

    /// <summary>Sadece sınava giren (Attended) öğrencilerin ham puanlarıyla hesaplar.</summary>
    ScoreStatistics Calculate(IEnumerable<ExamScore> scores);

    /// <summary>Sadece sınava girenlerin gösterilen puanıyla (DisplayScore) hesaplar.</summary>
    ScoreStatistics Calculate(IEnumerable<ScoreRow> rows);

    /// <summary>
    /// 10'ar puanlık 10 aralık: 0-9, 10-19, …, 80-89, 90-100 (100 son aralıkta).
    /// Girmeyenler sayılmaz; liste boşsa 10 aralığın hepsi 0 döner.
    /// </summary>
    IReadOnlyList<ScoreBin> CalculateDistribution(IEnumerable<ScoreRow> rows);

    /// <summary>
    /// Başarı oranı: puanı (DisplayScore) en az passingScore olan girenlerin yüzdesi (1 ondalık).
    /// Giren yoksa 0.
    /// </summary>
    decimal CalculatePassRate(IEnumerable<ScoreRow> rows, decimal passingScore = StatisticsService.PassingScore);
}
