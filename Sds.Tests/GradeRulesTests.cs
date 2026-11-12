using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Notlandırma kuralları (saf): ağırlık doğrulama, harf sınırları, yuvarlamasız harf, ağırlıklı ortalama.</summary>
public class GradeRulesTests
{
    private static readonly IReadOnlyList<LetterBound> Default = GradeRules.Default.Letters;

    // ---------- Ağırlıklar ----------

    [Theory]
    [InlineData(40, 60)]
    [InlineData(0, 100)]
    [InlineData(50, 50)]
    public void Weights_summing_to_100_are_valid(int midterm, int final) =>
        Assert.Null(GradeRules.ValidateWeights(midterm, final));

    [Theory]
    [InlineData(40, 50)]
    [InlineData(50, 60)]
    [InlineData(-10, 110)]
    [InlineData(101, -1)]
    public void Weights_not_summing_to_100_or_out_of_range_are_rejected(int midterm, int final) =>
        Assert.NotNull(GradeRules.ValidateWeights(midterm, final));

    // ---------- Harf sınırları (yuvarlama yok) ----------

    [Theory]
    [InlineData(100, "AA")]
    [InlineData(88, "AA")]
    [InlineData(87.99, "BA")]
    [InlineData(87.6, "BA")]
    [InlineData(80, "BA")]
    [InlineData(79.99, "BB")]
    [InlineData(73, "BB")]
    [InlineData(66, "CB")]
    [InlineData(60, "CC")]
    [InlineData(59.99, "DC")]
    [InlineData(50, "DC")]
    [InlineData(49.99, "FF")]
    [InlineData(49.6, "FF")]
    [InlineData(0, "FF")]
    public void Letter_uses_lower_bound_without_rounding(decimal average, string expected) =>
        Assert.Equal(expected, GradeRules.LetterFor(average, Default));

    [Fact]
    public void Only_FF_is_failing() =>
        Assert.Equal(["FF"], GradeRules.LetterOrder.Where(l => !GradeRules.IsPassing(l)));

    [Fact]
    public void Default_rule_is_valid_and_matches_table()
    {
        Assert.Empty(GradeRules.Validate(GradeRules.Default));
        Assert.Equal((40, 60), (GradeRules.Default.MidtermPercent, GradeRules.Default.FinalPercent));
        Assert.Equal([88, 80, 73, 66, 60, 50, 0], Default.Select(l => l.MinScore));
    }

    [Fact]
    public void Upper_bounds_are_derived_from_next_lower_bound()
    {
        Assert.Equal(100m, GradeRules.UpperBound(Default, 0));      // AA 88 – 100
        Assert.Equal(87.99m, GradeRules.UpperBound(Default, 1));    // BA 80 – 87,99
        Assert.Equal(49.99m, GradeRules.UpperBound(Default, 6));    // FF 0 – 49,99
    }

    [Fact]
    public void Non_decreasing_lower_bounds_are_rejected()
    {
        var letters = Default.Select(l => l.Letter == "BA" ? l with { MinScore = 88 } : l).ToList();   // AA = BA = 88 (çakışma)
        var errors = GradeRules.ValidateLetters(letters);
        Assert.Contains(errors, e => e.Contains("BA alt sınırı"));

        var reversed = Default.Select(l => l.Letter == "CC" ? l with { MinScore = 70 } : l).ToList();  // CC 70 > CB 66
        Assert.NotEmpty(GradeRules.ValidateLetters(reversed));
    }

    [Fact]
    public void FF_must_start_at_zero()
    {
        var letters = Default.Select(l => l.Letter == "FF" ? l with { MinScore = 10 } : l).ToList();
        Assert.Contains("FF alt sınırı 0 olmalıdır.", GradeRules.ValidateLetters(letters));
    }

    [Fact]
    public void Letter_table_must_have_all_seven_letters_in_order()
    {
        Assert.NotEmpty(GradeRules.ValidateLetters(Default.Take(6).ToList()));
        Assert.NotEmpty(GradeRules.ValidateLetters(Default.Reverse().ToList()));
    }

    [Fact]
    public void Lower_bound_above_100_is_rejected()
    {
        var letters = Default.Select(l => l.Letter == "AA" ? l with { MinScore = 101 } : l).ToList();
        Assert.NotEmpty(GradeRules.ValidateLetters(letters));
    }

    [Fact]
    public void Custom_bounds_change_the_letter()
    {
        var letters = Default.Select(l => l.Letter == "AA" ? l with { MinScore = 90 } : l).ToList();
        Assert.Empty(GradeRules.ValidateLetters(letters));
        Assert.Equal("BA", GradeRules.LetterFor(89, letters));
    }

    // ---------- Ağırlıklı ortalama ----------

    [Theory]
    [InlineData(72, 88, 81.60)]
    [InlineData(52, 48, 49.60)]
    [InlineData(0, 0, 0)]
    [InlineData(100, 100, 100)]
    public void Weighted_average_is_midterm_40_final_60(decimal midterm, decimal final, decimal expected) =>
        Assert.Equal(expected, GradeRules.WeightedAverage(midterm, final, 40, 60));

    [Fact]
    public void Weighted_average_is_truncated_to_two_decimals_not_rounded_up()
    {
        // 87,99 × 0,4 + 88 × 0,6 = 87,996 → 87,99 (BA); yukarı yuvarlansaydı 88,00 (AA) görünürdü
        var average = GradeRules.WeightedAverage(87.99m, 88m, 40, 60);
        Assert.Equal(87.99m, average);
        Assert.Equal("BA", GradeRules.LetterFor(average, Default));
    }
}
