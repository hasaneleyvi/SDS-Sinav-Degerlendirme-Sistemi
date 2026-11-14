using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Veritabanısız puan hesaplama.</summary>
public class ScoringTests
{
    // Her soru eşit puanlı anahtar; "AC" gibi çoklu doğru da yazılabilir
    private static List<AnswerKeyQuestion> Key(decimal points, params string[] correct) =>
        correct.Select((c, i) => new AnswerKeyQuestion(i + 1, c, points)).ToList();

    private static Dictionary<string, List<AnswerKeyQuestion>> Keys(params (string Booklet, List<AnswerKeyQuestion> Key)[] keys) =>
        keys.ToDictionary(k => k.Booklet, k => k.Key);

    [Fact]
    public void Counts_correct_wrong_and_blank()
    {
        var keys = Keys(("A", Key(20, "A", "B", "C", "D", "E")));

        // 1 doğru, 2 yanlış, 3 doğru, 4 boş (boşluk), 5 boş (kısa dizi) — '*' artık çift işarettir (Görev 25, OptikDoubleMarkTests)
        var result = ScoringService.Score("A", "AEC ", keys, 1, 100);

        Assert.Equal(2, result.CorrectCount);
        Assert.Equal(1, result.WrongCount);
        Assert.Equal(2, result.BlankCount);
        Assert.Equal(40m, result.RawScore);
        Assert.Null(result.Warning);
    }

    [Fact]
    public void Short_answer_string_counts_missing_as_blank()
    {
        var keys = Keys(("A", Key(25, "A", "B", "C", "D")));

        var result = ScoringService.Score("A", "AB", keys, 1, 100);

        Assert.Equal(2, result.BlankCount);
        Assert.Equal(50m, result.RawScore);
    }

    [Fact]
    public void Any_of_multiple_correct_choices_is_correct()
    {
        var keys = Keys(("A", Key(50, "AC", "BD")));

        var result = ScoringService.Score("A", "CA", keys, 1, 100);

        Assert.Equal(1, result.CorrectCount);
        Assert.Equal(1, result.WrongCount);
        Assert.Equal(50m, result.RawScore);
    }

    [Fact]
    public void Booklet_B_uses_B_key()
    {
        var keys = Keys(("A", Key(50, "A", "A")), ("B", Key(50, "B", "B")));

        var result = ScoringService.Score("B", "BB", keys, 2, 100);

        Assert.Equal("B", result.Booklet);
        Assert.Equal(100m, result.RawScore);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("C")]   // anahtarı olmayan kitapçık
    public void Unreadable_booklet_gives_zero_and_warning(string booklet)
    {
        var keys = Keys(("A", Key(50, "A", "A")), ("B", Key(50, "B", "B")));

        var result = ScoringService.Score(booklet, "AA", keys, 2, 100);

        Assert.Equal(0m, result.RawScore);
        Assert.Equal(ScoringService.BookletWarning, result.Warning);
    }

    [Fact]
    public void Single_booklet_exam_always_uses_A()
    {
        var keys = Keys(("A", Key(50, "A", "A")));

        var result = ScoringService.Score("", "AA", keys, 1, 100);

        Assert.Equal("A", result.Booklet);
        Assert.Equal(100m, result.RawScore);
        Assert.Null(result.Warning);
    }

    [Fact]
    public void Score_is_capped_at_max_score_and_rounded()
    {
        var keys = Keys(("A", Key(60, "A", "A")));
        var thirds = Keys(("A", Key(33.333m, "A", "A", "A")));

        Assert.Equal(100m, ScoringService.Score("A", "AA", keys, 1, 100).RawScore);
        Assert.Equal(100m, ScoringService.Score("A", "AAA", thirds, 1, 100).RawScore);
        Assert.Equal(66.67m, ScoringService.Score("A", "AA ", thirds, 1, 100).RawScore);
    }
}
