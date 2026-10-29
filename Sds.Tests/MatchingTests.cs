using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Veritabanısız eşleştirme kuralları.</summary>
public class MatchingTests
{
    private static AutoMatchResult Match(string[] optik, params string[] list) =>
        MatchingService.AutoMatch(optik.Select((no, i) => new MatchInputRow(i + 1, no)).ToList(), list);

    [Fact]
    public void Same_number_is_exact_match()
    {
        var result = Match([" 233011001 "], "233011001");

        var match = Assert.Single(result.Matches);
        Assert.Equal(new AutoMatch(1, "233011001", MatchMethod.Exact), match);
    }

    [Fact]
    public void First_digit_difference_is_suggested()
    {
        var result = Match(["033011017"], "233011017", "233011018");

        Assert.Equal(new AutoMatch(1, "233011017", MatchMethod.Suggested), Assert.Single(result.Matches));
    }

    [Fact]
    public void Last_digit_difference_is_suggested()
    {
        var result = Match(["233011019"], "233011018", "233011028");

        Assert.Equal(new AutoMatch(1, "233011018", MatchMethod.Suggested), Assert.Single(result.Matches));
    }

    [Fact]
    public void Middle_digit_difference_is_not_suggested()
    {
        var result = Match(["233019017"], "233011017");

        Assert.Empty(result.Matches);
    }

    [Fact]
    public void Two_candidates_give_no_suggestion()
    {
        // Son hane farkıyla iki öğrenci aday: hangisi olduğu bilinemez
        var result = Match(["233011010"], "233011011", "233011012");

        Assert.Empty(result.Matches);
    }

    [Fact]
    public void Already_matched_student_is_not_a_candidate()
    {
        // 233011011 birebir eşleşti; 233011010 için tek aday 233011012 kalır
        var result = Match(["233011010", "233011011"], "233011011", "233011012");

        Assert.Contains(new AutoMatch(1, "233011012", MatchMethod.Suggested), result.Matches);
        Assert.Contains(new AutoMatch(2, "233011011", MatchMethod.Exact), result.Matches);
    }

    [Fact]
    public void Students_not_in_optik_are_absent()
    {
        var list = new[] { "1001", "1002", "1003", "1004" };

        var result = Match(["1001", "1003"], list);

        var absent = list.Except(result.Matches.Select(m => m.StudentNumber));
        Assert.Equal(["1002", "1004"], absent);
    }

    [Fact]
    public void Duplicate_number_matches_only_first_row()
    {
        var result = Match(["233011001", "233011001"], "233011001", "233011002");

        Assert.Equal(new AutoMatch(1, "233011001", MatchMethod.Exact), Assert.Single(result.Matches));
        Assert.Equal([2], result.DuplicateIds);
    }

    [Fact]
    public void Ignored_rows_are_not_matched()
    {
        var rows = new List<MatchInputRow> { new(1, "233011001", IsIgnored: true) };

        var result = MatchingService.AutoMatch(rows, ["233011001"]);

        Assert.Empty(result.Matches);
    }
}
