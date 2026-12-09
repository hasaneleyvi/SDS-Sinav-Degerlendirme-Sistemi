using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 33: Not 27 (grafik geçen/kalan = rapordaki ≥ 50), Not 29 (kitapçık "Hızlı doldur" döngüsel kaydırma).
/// Not 28 testleri GradeChangeLogTests'te (taslak + gerekçe). Görev 40-A: Hızlı Tur ve testleri kaldırıldı.
/// </summary>
public sealed class Gorev33Tests
{
    // ---------- Not 27: grafik etiketleri ----------

    [Fact]
    public void Chart_pass_count_matches_pass_rate_threshold()
    {
        var statistics = new StatisticsService();
        decimal[] scores = [12, 49.99m, 50, 59.5m, 72, 100, 30, 0];
        var rows = scores.Select((s, i) => new ScoreRow($"23301100{i}", "Öğrenci", true, "A", 0, 0, 0, s, null, s))
            .Append(new ScoreRow("233011099", "Girmedi", false, null, 0, 0, 0, null, null, null))
            .ToList();

        var bins = statistics.CalculateDistribution(rows);
        var pass = bins.Where(b => StatisticsService.IsPassingBin(b)).Sum(b => b.Count);
        var fail = bins.Where(b => !StatisticsService.IsPassingBin(b)).Sum(b => b.Count);

        Assert.Equal(scores.Count(s => s >= StatisticsService.PassingScore), pass);
        Assert.Equal(4, pass);
        Assert.Equal(4, fail);
        Assert.Equal(statistics.CalculatePassRate(rows), Math.Round(pass * 100m / (pass + fail), 1));
        Assert.False(StatisticsService.IsPassingBin(new ScoreBin("40-49", 3)));
        Assert.True(StatisticsService.IsPassingBin(new ScoreBin("90-100", 1)));
    }

    // ---------- Not 29: Hızlı doldur ----------

    [Fact]
    public void Quick_fill_shifts_cyclically()
    {
        var row = BookletMapQuickFill.Shift(25, 3);

        Assert.Equal(25, row.Length);
        Assert.Equal(4, row[0]);    // A1 → 4
        Assert.Equal(25, row[21]);  // A22 → 25
        Assert.Equal(1, row[22]);   // A23 → 1
        Assert.Equal(2, row[23]);   // A24 → 2
        Assert.Equal(3, row[24]);   // A25 → 3
        Assert.Equal(Enumerable.Range(1, 25), row.Select(v => v!.Value).Order());
        Assert.Equal(25, BookletMapQuickFill.FilledCount(row));
    }

    [Fact]
    public void Quick_fill_zero_is_identity_and_large_or_negative_k_wraps()
    {
        Assert.Equal(Enumerable.Range(1, 10).Select(i => (int?)i), BookletMapQuickFill.Shift(10, 0));
        Assert.Equal(BookletMapQuickFill.Shift(10, 3), BookletMapQuickFill.Shift(10, 13));
        Assert.Equal(BookletMapQuickFill.Shift(10, 9), BookletMapQuickFill.Shift(10, -1));
        Assert.Empty(BookletMapQuickFill.Shift(0, 3));
        Assert.Equal(2, BookletMapQuickFill.FilledCount([1, null, 3, null]));
    }
}
