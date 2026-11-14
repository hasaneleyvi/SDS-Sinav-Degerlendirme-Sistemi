using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Veritabanısız soru analizi.</summary>
public class QuestionAnalysisTests
{
    private static List<AnswerKeyQuestion> Key(params string[] correct) =>
        correct.Select((c, i) => new AnswerKeyQuestion(i + 1, c, 10)).ToList();

    [Fact]
    public void Counts_correct_wrong_and_blank_per_question()
    {
        // Soru 1 (doğru A): A, A, B, boş (boşluk), boş (kısa dizi) — '*' artık çift işarettir (Görev 25, OptikDoubleMarkTests)
        var result = QuestionAnalysisService.Analyze("A", Key("A"), ["A", "a", "B", " ", ""]);

        var q = Assert.Single(result.Questions);
        Assert.Equal(5, result.StudentCount);
        Assert.Equal(2, q.CorrectCount);
        Assert.Equal(1, q.WrongCount);
        Assert.Equal(2, q.BlankCount);
        Assert.Equal(40m, q.CorrectRate);
    }

    [Fact]
    public void Option_percentages_use_all_students_and_mark_correct_option()
    {
        // 4 öğrenci: C, C, D, boş → C %50, D %25, boş %25
        var q = QuestionAnalysisService.Analyze("A", Key("C"), ["C", "C", "D", " "]).Questions[0];

        Assert.Equal("ABCDE", string.Concat(q.Options.Select(o => o.Option)));
        Assert.Equal([0m, 0m, 50m, 25m, 0m], q.Options.Select(o => o.Percent));
        Assert.Equal(['C'], q.Options.Where(o => o.IsCorrect).Select(o => o.Option));
        Assert.Equal('D', q.MostChosenWrong);
    }

    [Fact]
    public void Percentages_are_rounded_to_one_decimal()
    {
        var q = QuestionAnalysisService.Analyze("A", Key("A"), ["A", "B", "B"]).Questions[0];

        Assert.Equal(33.3m, q.CorrectRate);
        Assert.Equal(66.7m, q.Options.Single(o => o.Option == 'B').Percent);
    }

    [Fact]
    public void Multiple_correct_choices_are_consistent_with_scoring()
    {
        // Doğru "AC": A ve C doğru, B yanlış — ScoringService.Score ile aynı sonuç
        var answers = new List<string> { "A", "C", "B", " " };
        var q = QuestionAnalysisService.Analyze("A", Key("AC"), answers).Questions[0];
        var keys = new Dictionary<string, List<AnswerKeyQuestion>> { ["A"] = Key("AC") };

        Assert.Equal(2, q.CorrectCount);
        Assert.Equal(1, q.WrongCount);
        Assert.Equal(1, q.BlankCount);
        Assert.Equal(q.CorrectCount, answers.Sum(a => ScoringService.Score("A", a, keys, 1, 100).CorrectCount));
        Assert.Equal(['A', 'C'], q.Options.Where(o => o.IsCorrect).Select(o => o.Option));
        Assert.Equal('B', q.MostChosenWrong);
    }

    [Fact]
    public void Most_chosen_wrong_is_null_without_wrong_answers_and_alphabetical_on_tie()
    {
        var none = QuestionAnalysisService.Analyze("A", Key("A"), ["A", " "]).Questions[0];
        var tie = QuestionAnalysisService.Analyze("A", Key("A"), ["E", "B", "E", "B"]).Questions[0];

        Assert.Null(none.MostChosenWrong);
        Assert.Equal('B', tie.MostChosenWrong);
    }

    [Theory]
    [InlineData(100, 1)]
    [InlineData(80, 1)]
    [InlineData(79.9, 2)]
    [InlineData(60, 2)]
    [InlineData(59.9, 3)]
    [InlineData(40, 3)]
    [InlineData(39.9, 4)]
    [InlineData(20, 4)]
    [InlineData(19.9, 5)]
    [InlineData(0, 5)]
    public void Difficulty_level_boundaries(double rate, int expected)
    {
        Assert.Equal(expected, QuestionAnalysisService.Difficulty((decimal)rate));
    }

    [Theory]
    [InlineData(39.9, RateBand.Low)]
    [InlineData(40, RateBand.Medium)]
    [InlineData(69.9, RateBand.Medium)]
    [InlineData(70, RateBand.High)]
    public void Rate_color_band_boundaries(double rate, RateBand expected)
    {
        Assert.Equal(expected, QuestionAnalysisService.Band((decimal)rate));
    }

    [Fact]
    public void Summary_lists_3_hardest_and_3_easiest_with_question_number_on_tie()
    {
        // Doğru oranları: S1 %100, S2 %0, S3 %50, S4 %50, S5 %100, S6 %0
        var key = Key("A", "A", "A", "A", "A", "A");
        var result = QuestionAnalysisService.Analyze("A", key, ["ABAAAB", "ABBBAB"]);

        Assert.Equal([100m, 0m, 50m, 50m, 100m, 0m], result.Questions.Select(q => q.CorrectRate));
        Assert.Equal([2, 6, 3], result.Hardest.Select(q => q.QuestionNo));
        Assert.Equal([1, 5, 3], result.Easiest.Select(q => q.QuestionNo));
    }

    [Fact]
    public void Booklet_without_students_gives_zero_rates_and_empty_summary()
    {
        var result = QuestionAnalysisService.Analyze("B", Key("A", "B"), []);

        Assert.Equal(0, result.StudentCount);
        Assert.All(result.Questions, q => Assert.Equal(0m, q.CorrectRate));
        Assert.Empty(result.Hardest);
        Assert.Empty(result.Easiest);
    }
}
