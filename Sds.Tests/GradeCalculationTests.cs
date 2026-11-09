using ClosedXML.Excel;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Düzeltilmiş puan hesaplama sırası ve DisplayScore kullanımı (veritabanı yok).</summary>
public class GradeCalculationTests
{
    private static readonly ProjectWeights Weights8020 = new(80, 20);

    private static decimal? Adjusted(decimal raw, decimal bonus = 0, decimal? manual = null,
        ProjectWeights? project = null, decimal? projectScore = null, bool attended = true, decimal max = 100) =>
        ScoringService.CalculateAdjustedScore(attended, raw, bonus, manual, max, project, projectScore);

    [Fact]
    public void Without_adjustments_adjusted_equals_raw() => Assert.Equal(64m, Adjusted(64));

    [Fact]
    public void Bonus_is_added() => Assert.Equal(69m, Adjusted(64, bonus: 5));

    [Fact]
    public void Bonus_is_capped_at_max_score() => Assert.Equal(100m, Adjusted(98, bonus: 5));

    [Fact]
    public void Cap_uses_exam_max_score() => Assert.Equal(50m, Adjusted(48, bonus: 5, max: 50));

    [Fact]
    public void Negative_bonus_never_goes_below_zero() => Assert.Equal(0m, Adjusted(3, bonus: -5));

    [Fact]
    public void Manual_score_has_priority_over_bonus() => Assert.Equal(75m, Adjusted(40, bonus: 10, manual: 75));

    [Fact]
    public void Manual_zero_is_used_not_ignored() => Assert.Equal(0m, Adjusted(40, bonus: 10, manual: 0));

    [Fact]
    public void Project_is_weighted() =>
        // 70 × 0,8 + 90 × 0,2 = 56 + 18 = 74
        Assert.Equal(74m, Adjusted(70, project: Weights8020, projectScore: 90));

    [Fact]
    public void Bonus_cap_is_applied_before_project_weight() =>
        // min(98+5, 100) = 100 → 100 × 0,8 + 50 × 0,2 = 90
        Assert.Equal(90m, Adjusted(98, bonus: 5, project: Weights8020, projectScore: 50));

    [Fact]
    public void Manual_score_is_used_in_project_formula() =>
        // 60 × 0,7 + 80 × 0,3 = 42 + 24 = 66
        Assert.Equal(66m, Adjusted(20, bonus: 5, manual: 60, project: new ProjectWeights(70, 30), projectScore: 80));

    [Fact]
    public void Missing_project_score_counts_as_zero() =>
        Assert.Equal(56m, Adjusted(70, project: Weights8020, projectScore: null));

    [Fact]
    public void Result_is_rounded_to_two_decimals() =>
        // 66,67 × 0,67 + 55,5 × 0,33 = 44,6689 + 18,315 = 62,9839 → 62,98
        Assert.Equal(62.98m, Adjusted(66.67m, project: new ProjectWeights(67, 33), projectScore: 55.5m));

    [Fact]
    public void Absent_student_gets_no_score_even_with_bonus_and_project() =>
        Assert.Null(ScoringService.CalculateAdjustedScore(false, null, 10, null, 100, Weights8020, 100));

    [Theory]
    [InlineData(80, 20, true)]
    [InlineData(100, 0, true)]
    [InlineData(70, 20, false)]
    [InlineData(80, 30, false)]
    [InlineData(120, -20, false)]
    public void Weights_must_sum_to_100(int exam, int project, bool valid) =>
        Assert.Equal(valid, GradeAdjustmentService.ValidateWeights(exam, project) is null);

    [Fact]
    public void Display_score_is_adjusted_score_and_null_for_absent()
    {
        var attended = new ScoreRow("1", "A", true, "A", 0, 0, 0, 40, null, 45);
        var absent = new ScoreRow("2", "B", false, null, 0, 0, 0, null, null, 45);

        Assert.Equal(45m, attended.DisplayScore);
        Assert.Null(absent.DisplayScore);
    }

    // Ham puan 40 ve 60, düzeltilmiş 50 ve 70: istatistik düzeltilmişle hesaplanmalı
    private static readonly ScoreRow[] AdjustedRows =
    [
        new("233011001", "Ali Yılmaz", true, "A", 0, 0, 0, 40, null, 50),
        new("233011002", "Ayşe Kaya", true, "A", 0, 0, 0, 60, null, 70),
        new("233011003", "Can Demir", false, null, 0, 0, 0, null, null, null)
    ];

    [Fact]
    public void Statistics_use_display_score()
    {
        var stats = new StatisticsService().Calculate(AdjustedRows);

        Assert.Equal(2, stats.Count);
        Assert.Equal(60m, stats.Mean);
        Assert.Equal(50m, stats.Min);
        Assert.Equal(70m, stats.Max);
    }

    [Fact]
    public void Distribution_uses_display_score()
    {
        var bins = new StatisticsService().CalculateDistribution(AdjustedRows);

        Assert.Equal(1, bins.Single(b => b.Label == "50-59").Count);
        Assert.Equal(1, bins.Single(b => b.Label == "70-79").Count);
        Assert.Equal(0, bins.Single(b => b.Label == "40-49").Count);
    }

    [Fact]
    public void Obis_excel_uses_display_score()
    {
        var sheet = new XLWorkbook(new MemoryStream(ExcelExportService.CreateObisWorkbook(AdjustedRows))).Worksheet(1);

        Assert.Equal(50, sheet.Cell(2, 3).GetDouble());
        Assert.Equal(70, sheet.Cell(3, 3).GetDouble());
        Assert.True(sheet.Cell(4, 3).IsEmpty());
    }

    [Fact]
    public void Signed_points_shows_plus_for_bonus()
    {
        Assert.Equal("+5", ExamLabels.SignedPoints(5));
        Assert.Equal("-2,5", ExamLabels.SignedPoints(-2.5m));
    }
}
