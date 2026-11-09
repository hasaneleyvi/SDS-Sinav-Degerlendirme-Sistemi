using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Veritabanısız özet istatistikler.</summary>
public class StatisticsTests
{
    private readonly StatisticsService _service = new();

    [Fact]
    public void Odd_count_median_is_middle_value()
    {
        var stats = _service.Calculate([30m, 10m, 20m]);

        Assert.Equal(3, stats.Count);
        Assert.Equal(20m, stats.Mean);
        Assert.Equal(20m, stats.Median);
        Assert.Equal(10m, stats.StdDev); // Excel: STDEV(10;20;30) = 10
        Assert.Equal(10m, stats.Min);
        Assert.Equal(30m, stats.Max);
    }

    [Fact]
    public void Even_count_median_is_average_of_two_middle_values()
    {
        var stats = _service.Calculate([2m, 4m, 4m, 4m, 5m, 5m, 7m, 9m]);

        Assert.Equal(5m, stats.Mean);
        Assert.Equal(4.5m, stats.Median);
        // Örneklem (n-1): sqrt(32 / 7) = 2,138...; popülasyon (n) olsaydı 2 çıkardı
        Assert.Equal(2.14m, stats.StdDev);
    }

    [Fact]
    public void Values_are_rounded_to_two_decimals()
    {
        var stats = _service.Calculate([10m, 20m, 20m]);

        Assert.Equal(16.67m, stats.Mean);
        Assert.Equal(5.77m, stats.StdDev); // Excel: STDEV(10;20;20) = 5,7735
    }

    [Fact]
    public void Empty_list_returns_zeros()
    {
        var stats = _service.Calculate(Array.Empty<decimal>());

        Assert.Equal(new ScoreStatistics(0, 0, 0, 0, 0, 0), stats);
    }

    [Fact]
    public void Single_value_has_zero_std_dev()
    {
        var stats = _service.Calculate([72.5m]);

        Assert.Equal(new ScoreStatistics(1, 72.5m, 72.5m, 0, 72.5m, 72.5m), stats);
    }

    [Fact]
    public void Only_attended_students_are_counted()
    {
        ExamScore[] scores =
        [
            new() { Attended = true, RawScore = 40 },
            new() { Attended = true, RawScore = 80 },
            new() { Attended = false, RawScore = null }
        ];

        var stats = _service.Calculate(scores);

        Assert.Equal(2, stats.Count);
        Assert.Equal(60m, stats.Mean);
        Assert.Equal(40m, stats.Min);
    }

    // ---- Puan dağılımı ----

    private static ScoreRow Row(decimal? score, bool attended = true) =>
        new("233011001", "Deneme Öğrenci", attended, "A", 0, 0, 0, score, null, score);

    [Fact]
    public void Distribution_has_ten_bins_with_labels()
    {
        var bins = _service.CalculateDistribution([]);

        Assert.Equal(
            ["0-9", "10-19", "20-29", "30-39", "40-49", "50-59", "60-69", "70-79", "80-89", "90-100"],
            bins.Select(b => b.Label));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(9, 0)]
    [InlineData(9.99, 0)]
    [InlineData(10, 1)]
    [InlineData(89, 8)]
    [InlineData(90, 9)]
    [InlineData(100, 9)] // 100 son aralığa (90-100) dahil
    public void Distribution_bin_boundaries(decimal score, int expectedBin)
    {
        var bins = _service.CalculateDistribution([Row(score)]);

        Assert.Equal(1, bins[expectedBin].Count);
        Assert.Equal(1, bins.Sum(b => b.Count));
    }

    [Fact]
    public void Distribution_excludes_absent_students()
    {
        ScoreRow[] rows = [Row(45), Row(47.5m), Row(null, attended: false), Row(null, attended: false)];

        var bins = _service.CalculateDistribution(rows);

        Assert.Equal(2, bins.Sum(b => b.Count));
        Assert.Equal(2, bins[4].Count);
    }

    [Fact]
    public void Distribution_of_empty_list_is_all_zero()
    {
        var bins = _service.CalculateDistribution([]);

        Assert.Equal(10, bins.Count);
        Assert.All(bins, b => Assert.Equal(0, b.Count));
    }

    [Fact]
    public void Row_statistics_use_only_attended_students()
    {
        var stats = _service.Calculate((IEnumerable<ScoreRow>)[Row(40), Row(80), Row(null, attended: false)]);

        Assert.Equal(2, stats.Count);
        Assert.Equal(60m, stats.Mean);
    }
}
