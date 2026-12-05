using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class StatisticsService : IStatisticsService
{
    public ScoreStatistics Calculate(IEnumerable<decimal> scores)
    {
        var sorted = scores.OrderBy(s => s).ToList();
        var n = sorted.Count;
        if (n == 0)
            return new ScoreStatistics(0, 0, 0, 0, 0, 0);

        var mean = sorted.Sum() / n;
        var median = n % 2 == 1
            ? sorted[n / 2]
            : (sorted[n / 2 - 1] + sorted[n / 2]) / 2;

        // Örneklem standart sapması (n-1 ile bölünür), Excel'deki STDEV / STDEV.S ile aynı.
        // Tek öğrencide sapma tanımsızdır; hata yerine 0 gösterilir.
        decimal stdDev = 0;
        if (n > 1)
        {
            var variance = sorted.Sum(s => (s - mean) * (s - mean)) / (n - 1);
            stdDev = (decimal)Math.Sqrt((double)variance);
        }

        return new ScoreStatistics(n, Round(mean), Round(median), Round(stdDev), sorted[0], sorted[^1]);
    }

    public ScoreStatistics Calculate(IEnumerable<ExamScore> scores) =>
        Calculate(scores.Where(s => s.Attended && s.RawScore.HasValue).Select(s => s.RawScore!.Value));

    public ScoreStatistics Calculate(IEnumerable<ScoreRow> rows) => Calculate(AttendedScores(rows));

    private const int BinCount = 10;

    public IReadOnlyList<ScoreBin> CalculateDistribution(IEnumerable<ScoreRow> rows)
    {
        var counts = new int[BinCount];
        foreach (var score in AttendedScores(rows))
        {
            // 0–9,99 → 1. sütun, 10–19,99 → 2. sütun ... 90 ve üstü (100 dahil) → son sütun
            var index = (int)Math.Floor(score / 10);
            counts[Math.Clamp(index, 0, BinCount - 1)]++;
        }

        return Enumerable.Range(0, BinCount)
            .Select(i => new ScoreBin(i == BinCount - 1 ? "90-100" : $"{i * 10}-{i * 10 + 9}", counts[i]))
            .ToList();
    }

    /// <summary>
    /// Görev 33 (Not 27): puan aralığı "geçen" mi? Aralığın alt sınırı ≥ <see cref="PassingScore"/> (CalculateDistribution
    /// aralıkları 10'ar puan ve 50'den bölündüğü için "Geçen" sayısı CalculatePassRate'teki ≥ 50 sayısıyla aynıdır).
    /// </summary>
    public static bool IsPassingBin(ScoreBin bin, decimal passingScore = PassingScore)
    {
        var head = bin.Label.Split('-')[0];
        return int.TryParse(head, out var lower) && lower >= passingScore;
    }

    /// <summary>Analiz raporundaki başarı eşiği (puan ≥ 50).</summary>
    public const decimal PassingScore = 50;

    public decimal CalculatePassRate(IEnumerable<ScoreRow> rows, decimal passingScore = PassingScore)
    {
        var scores = AttendedScores(rows).ToList();
        return scores.Count == 0
            ? 0
            : Math.Round(scores.Count(s => s >= passingScore) * 100m / scores.Count, 1, MidpointRounding.AwayFromZero);
    }

    // Sadece sınava girenler; puan tek yerden (ScoreRow.DisplayScore) alınır
    private static IEnumerable<decimal> AttendedScores(IEnumerable<ScoreRow> rows) =>
        rows.Where(r => r.Attended && r.DisplayScore.HasValue).Select(r => r.DisplayScore!.Value);

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
