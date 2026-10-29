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

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
