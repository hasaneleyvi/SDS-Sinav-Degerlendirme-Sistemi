using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Dönem değerlendirmesi saf hesaplaması: etkin sınav, Girmedi = 0, öğrenci birleştirme, özet ve kartın açılma koşulu.</summary>
public class TermEvaluationCalculationTests
{
    private static readonly GradingRuleData Rule = GradeRules.Default;

    private static TermExamScores Scores(params (string No, decimal? Score)[] rows) =>
        new(rows.ToDictionary(r => r.No, r => r.Score));

    private static List<TermStudent> Students(params string[] numbers) =>
        numbers.Select(n => new TermStudent(n, "Öğrenci " + n)).ToList();

    [Fact]
    public void Makeup_replaces_final_even_when_lower()
    {
        var rows = TermEvaluationService.Calculate(Students("1"),
            Scores(("1", 50)), Scores(("1", 90)), Scores(("1", 30)), Rule);

        var row = Assert.Single(rows);
        Assert.Equal(ExamType.Butunleme, row.EffectiveExam);
        Assert.Equal(30, row.Effective.Score);
        Assert.Equal(38.00m, row.Average);          // 50 × 0,4 + 30 × 0,6 (Final 90 kullanılmaz)
        Assert.Equal("FF", row.Letter);
        Assert.False(row.Passed);
    }

    [Fact]
    public void Final_is_used_when_student_has_no_makeup_score()
    {
        // 2 numaralı öğrenci Büt listesinde var ama girmedi; 3 numaralı Büt listesinde hiç yok
        var rows = TermEvaluationService.Calculate(Students("2", "3"),
            Scores(("2", 70), ("3", 70)), Scores(("2", 80), ("3", 80)), Scores(("2", null)), Rule);

        Assert.All(rows, r => Assert.Equal(ExamType.Final, r.EffectiveExam));
        Assert.All(rows, r => Assert.Equal(76.00m, r.Average));
        Assert.True(rows[0].Makeup.Absent);
        Assert.False(rows[1].Makeup.Listed);
    }

    [Fact]
    public void Absent_counts_as_zero_and_is_marked()
    {
        var rows = TermEvaluationService.Calculate(Students("1"),
            Scores(("1", null)), Scores(("1", 80)), null, Rule);

        var row = Assert.Single(rows);
        Assert.True(row.Midterm.Absent);
        Assert.Equal(0, row.Midterm.Value);
        Assert.Equal(48.00m, row.Average);           // 0 × 0,4 + 80 × 0,6
        Assert.Equal("FF", row.Letter);
    }

    [Fact]
    public void Absent_in_final_without_makeup_counts_as_zero()
    {
        var row = Assert.Single(TermEvaluationService.Calculate(Students("1"),
            Scores(("1", 72)), Scores(("1", null)), null, Rule));

        Assert.True(row.Effective.Absent);
        Assert.Equal(28.80m, row.Average);
    }

    [Fact]
    public void Students_are_merged_by_number_and_sorted()
    {
        // Aynı öğrenci iki kez verilirse tek satır; numara sırasıyla No 1, 2, 3
        var students = Students("233011003", "233011001", "233011002", "233011001");
        var rows = TermEvaluationService.Calculate(students,
            Scores(("233011001", 60), ("233011003", 60)), Scores(("233011002", 60)), null, Rule);

        Assert.Equal(["233011001", "233011002", "233011003"], rows.Select(r => r.StudentNumber));
        Assert.Equal([1, 2, 3], rows.Select(r => r.RowNo));
        Assert.False(rows[1].Midterm.Listed);          // Vize listesinde yok → 0
        Assert.Equal(36.00m, rows[1].Average);
    }

    [Fact]
    public void Rule_weights_are_used()
    {
        var rule = GradeRules.Default with { MidtermPercent = 30, FinalPercent = 70 };
        var row = Assert.Single(TermEvaluationService.Calculate(Students("1"), Scores(("1", 50)), Scores(("1", 100)), null, rule));
        Assert.Equal(85.00m, row.Average);
        Assert.Equal("BA", row.Letter);
    }

    [Fact]
    public void Class_average_and_success_rate_use_all_students()
    {
        var rows = TermEvaluationService.Calculate(Students("1", "2", "3", "4"),
            Scores(("1", 100), ("2", 60), ("3", 40), ("4", null)),
            Scores(("1", 100), ("2", 60), ("3", 40), ("4", null)), null, Rule);

        // Ortalamalar 100, 60, 40, 0 → 50; FF olmayan 2 / 4
        Assert.Equal(50.00m, TermEvaluationService.ClassAverage(rows));
        Assert.Equal(50.0m, TermEvaluationService.SuccessRate(rows));
        Assert.Null(TermEvaluationService.ClassAverage([]));
        Assert.Null(TermEvaluationService.SuccessRate([]));
    }

    // ---------- Kartın açılma koşulu ----------

    private static ExamInfo Exam(ExamType type, ExamStatus status) => new(1, 1, type, ExamFormat.CoktanSecmeli, status, 5);

    [Fact]
    public void Card_opens_with_completed_midterm_and_final() =>
        Assert.True(TermEvaluationService.IsAvailable([Exam(ExamType.Vize, ExamStatus.Tamamlandi), Exam(ExamType.Final, ExamStatus.Tamamlandi)]));

    [Fact]
    public void Card_opens_with_completed_midterm_and_makeup() =>
        Assert.True(TermEvaluationService.IsAvailable([Exam(ExamType.Vize, ExamStatus.Tamamlandi), Exam(ExamType.Butunleme, ExamStatus.Tamamlandi)]));

    [Fact]
    public void Card_stays_locked_without_completed_midterm_and_final_or_makeup()
    {
        Assert.False(TermEvaluationService.IsAvailable([]));
        Assert.False(TermEvaluationService.IsAvailable([Exam(ExamType.Vize, ExamStatus.Tamamlandi)]));
        Assert.False(TermEvaluationService.IsAvailable([Exam(ExamType.Vize, ExamStatus.Tamamlandi), Exam(ExamType.Final, ExamStatus.Taslak)]));
        Assert.False(TermEvaluationService.IsAvailable([Exam(ExamType.Vize, ExamStatus.Taslak), Exam(ExamType.Final, ExamStatus.Tamamlandi)]));
        // İki sınav tamamlanmış ama Vize yok
        Assert.False(TermEvaluationService.IsAvailable([Exam(ExamType.Final, ExamStatus.Tamamlandi), Exam(ExamType.Butunleme, ExamStatus.Tamamlandi)]));
    }
}
