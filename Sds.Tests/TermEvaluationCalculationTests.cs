using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Dönem değerlendirmesi saf hesaplaması: plana göre ağırlıklı ortalama, Büt'ün Final yerine geçmesi, Girmedi = 0,
/// öğrenci birleştirme, özet ve kartın açılma koşulu (eksik bileşenler).
/// </summary>
public class TermEvaluationCalculationTests
{
    private static readonly IReadOnlyList<LetterBound> Letters = GradeRules.Default.Letters;
    private static readonly IReadOnlyList<PlanComponent> DefaultPlan = AssessmentPlans.Default;

    private static readonly ExamSlot Midterm = new(ExamType.Vize, 1);
    private static readonly ExamSlot Final = new(ExamType.Final, 1);
    private static readonly ExamSlot Makeup = AssessmentPlans.MakeupSlot;

    private static TermExamScores Scores(params (string No, decimal? Score)[] rows) =>
        new(rows.ToDictionary(r => r.No, r => r.Score));

    private static List<TermStudent> Students(params string[] numbers) =>
        numbers.Select(n => new TermStudent(n, "Öğrenci " + n)).ToList();

    /// <summary>Varsayılan plan (Ara Sınav 40 + Final 60) ile hesap; null = o sınav yok.</summary>
    private static List<TermGradeRow> Calc(List<TermStudent> students, TermExamScores? midterm, TermExamScores? final,
        TermExamScores? makeup, IReadOnlyList<PlanComponent>? plan = null)
    {
        var scores = new Dictionary<ExamSlot, TermExamScores>();
        if (midterm is not null) scores[Midterm] = midterm;
        if (final is not null) scores[Final] = final;
        if (makeup is not null) scores[Makeup] = makeup;
        return TermEvaluationService.Calculate(students, plan ?? DefaultPlan, scores, Letters);
    }

    // Varsayılan planda Cells[0] = Ara Sınav, Cells[1] = Final

    [Fact]
    public void Makeup_replaces_final_even_when_lower()
    {
        var rows = Calc(Students("1"), Scores(("1", 50)), Scores(("1", 90)), Scores(("1", 30)));

        var row = Assert.Single(rows);
        Assert.True(row.UsedMakeup);
        Assert.Equal(30, row.Makeup.Score);
        Assert.Equal(90, row.Cells[1].Score);         // Final puanı görünür ama hesaba katılmaz
        Assert.Equal(38.00m, row.Average);           // 50 × 0,4 + 30 × 0,6 (Final 90 kullanılmaz)
        Assert.Equal("FF", row.Letter);
        Assert.False(row.Passed);
    }

    [Fact]
    public void Final_is_used_when_student_has_no_makeup_score()
    {
        // 2 numaralı öğrenci Büt listesinde var ama girmedi; 3 numaralı Büt listesinde hiç yok
        var rows = Calc(Students("2", "3"),
            Scores(("2", 70), ("3", 70)), Scores(("2", 80), ("3", 80)), Scores(("2", null)));

        Assert.All(rows, r => Assert.False(r.UsedMakeup));
        Assert.All(rows, r => Assert.Equal(76.00m, r.Average));
        Assert.True(rows[0].Makeup.Absent);
        Assert.False(rows[1].Makeup.Listed);
    }

    [Fact]
    public void Absent_counts_as_zero_and_is_marked()
    {
        var row = Assert.Single(Calc(Students("1"), Scores(("1", null)), Scores(("1", 80)), null));

        Assert.True(row.Cells[0].Absent);
        Assert.Equal(0, row.Cells[0].Value);
        Assert.Equal(48.00m, row.Average);           // 0 × 0,4 + 80 × 0,6
        Assert.Equal("FF", row.Letter);
    }

    [Fact]
    public void Absent_in_final_without_makeup_counts_as_zero()
    {
        var row = Assert.Single(Calc(Students("1"), Scores(("1", 72)), Scores(("1", null)), null));

        Assert.True(row.Cells[1].Absent);
        Assert.Equal(28.80m, row.Average);
    }

    [Fact]
    public void Students_are_merged_by_number_and_sorted()
    {
        // Aynı öğrenci iki kez verilirse tek satır; numara sırasıyla No 1, 2, 3
        var students = Students("233011003", "233011001", "233011002", "233011001");
        var rows = Calc(students, Scores(("233011001", 60), ("233011003", 60)), Scores(("233011002", 60)), null);

        Assert.Equal(["233011001", "233011002", "233011003"], rows.Select(r => r.StudentNumber));
        Assert.Equal([1, 2, 3], rows.Select(r => r.RowNo));
        Assert.False(rows[1].Cells[0].Listed);          // Ara Sınav listesinde yok → 0
        Assert.Equal(36.00m, rows[1].Average);
    }

    [Fact]
    public void Plan_weights_are_used()
    {
        IReadOnlyList<PlanComponent> plan = [new(ExamType.Vize, 1, 30), new(ExamType.Final, 1, 70)];
        var row = Assert.Single(Calc(Students("1"), Scores(("1", 50)), Scores(("1", 100)), null, plan));
        Assert.Equal(85.00m, row.Average);
        Assert.Equal("BA", row.Letter);
    }

    [Fact]
    public void Multi_component_plan_uses_every_weight()
    {
        // Veri Bilimi demo planı: Ara Sınav 30 + Kısa Sınav 1 10 + Proje 20 + Final 40
        IReadOnlyList<PlanComponent> plan =
            [new(ExamType.Vize, 1, 30), new(ExamType.KisaSinav, 1, 10), new(ExamType.Proje, 1, 20), new(ExamType.Final, 1, 40)];
        var scores = new Dictionary<ExamSlot, TermExamScores>
        {
            [Midterm] = Scores(("1", 60), ("2", 80)),
            [new(ExamType.KisaSinav, 1)] = Scores(("1", 90), ("2", null)),
            [new(ExamType.Proje, 1)] = Scores(("1", 75), ("2", 100)),
            [Final] = Scores(("1", 55.5m), ("2", 70)),
            [Makeup] = Scores(("2", 90))
        };

        var rows = TermEvaluationService.Calculate(Students("1", "2"), plan, scores, Letters);

        // 1: 60×0,3 + 90×0,1 + 75×0,2 + 55,5×0,4 = 18 + 9 + 15 + 22,2 = 64,20 → CC
        Assert.Equal(64.20m, rows[0].Average);
        Assert.Equal("CC", rows[0].Letter);
        Assert.Equal(4, rows[0].Cells.Count);
        // 2: Kısa sınava girmedi (0), Büt 90 Final'in yerine: 24 + 0 + 20 + 36 = 80,00 → BA
        Assert.True(rows[1].Cells[1].Absent);
        Assert.True(rows[1].UsedMakeup);
        Assert.Equal(80.00m, rows[1].Average);
        Assert.Equal("BA", rows[1].Letter);
    }

    [Fact]
    public void Single_final_plan_uses_final_or_makeup_only()
    {
        IReadOnlyList<PlanComponent> plan = [new(ExamType.Final, 1, 100)];
        var rows = Calc(Students("1", "2"), null, Scores(("1", 87.6m), ("2", 40)), Scores(("2", 65)), plan);

        Assert.Equal(87.60m, rows[0].Average);
        Assert.Equal("BA", rows[0].Letter);
        Assert.Equal(65.00m, rows[1].Average);         // Büt Final'in yerine (%100)
        Assert.Equal("CC", rows[1].Letter);
    }

    [Fact]
    public void Project_only_plan_has_no_makeup()
    {
        IReadOnlyList<PlanComponent> plan = [new(ExamType.Proje, 1, 100)];
        var scores = new Dictionary<ExamSlot, TermExamScores>
        {
            [new(ExamType.Proje, 1)] = Scores(("1", 92)),
            // Planda Final yok: Bütünleme puanı verilse bile hesaba katılmaz
            [Makeup] = Scores(("1", 10))
        };

        var row = Assert.Single(TermEvaluationService.Calculate(Students("1"), plan, scores, Letters));

        Assert.Equal(92.00m, row.Average);
        Assert.Equal("AA", row.Letter);
        Assert.False(row.UsedMakeup);
        Assert.False(row.Makeup.Listed);
    }

    [Fact]
    public void Class_average_and_success_rate_use_all_students()
    {
        var rows = Calc(Students("1", "2", "3", "4"),
            Scores(("1", 100), ("2", 60), ("3", 40), ("4", null)),
            Scores(("1", 100), ("2", 60), ("3", 40), ("4", null)), null);

        // Ortalamalar 100, 60, 40, 0 → 50; FF olmayan 2 / 4
        Assert.Equal(50.00m, TermEvaluationService.ClassAverage(rows));
        Assert.Equal(50.0m, TermEvaluationService.SuccessRate(rows));
        Assert.Null(TermEvaluationService.ClassAverage([]));
        Assert.Null(TermEvaluationService.SuccessRate([]));
    }

    // ---------- Kartın açılma koşulu ----------

    private static ExamInfo Exam(ExamType type, ExamStatus status, int sequence = 1) =>
        new(1, 1, type, ExamFormat.CoktanSecmeli, status, 5) { Sequence = sequence };

    [Fact]
    public void Card_opens_with_completed_midterm_and_final() =>
        Assert.True(TermEvaluationService.IsAvailable(DefaultPlan, [Exam(ExamType.Vize, ExamStatus.Tamamlandi), Exam(ExamType.Final, ExamStatus.Tamamlandi)]));

    [Fact]
    public void Card_opens_with_completed_midterm_and_makeup() =>
        Assert.True(TermEvaluationService.IsAvailable(DefaultPlan, [Exam(ExamType.Vize, ExamStatus.Tamamlandi), Exam(ExamType.Butunleme, ExamStatus.Tamamlandi)]));

    [Fact]
    public void Card_stays_locked_without_completed_midterm_and_final_or_makeup()
    {
        Assert.False(TermEvaluationService.IsAvailable(DefaultPlan, []));
        Assert.False(TermEvaluationService.IsAvailable(DefaultPlan, [Exam(ExamType.Vize, ExamStatus.Tamamlandi)]));
        Assert.False(TermEvaluationService.IsAvailable(DefaultPlan, [Exam(ExamType.Vize, ExamStatus.Tamamlandi), Exam(ExamType.Final, ExamStatus.Taslak)]));
        Assert.False(TermEvaluationService.IsAvailable(DefaultPlan, [Exam(ExamType.Vize, ExamStatus.Taslak), Exam(ExamType.Final, ExamStatus.Tamamlandi)]));
        // İki sınav tamamlanmış ama Ara Sınav yok
        Assert.False(TermEvaluationService.IsAvailable(DefaultPlan, [Exam(ExamType.Final, ExamStatus.Tamamlandi), Exam(ExamType.Butunleme, ExamStatus.Tamamlandi)]));
    }

    [Fact]
    public void Missing_components_are_listed_by_name()
    {
        IReadOnlyList<PlanComponent> plan =
            [new(ExamType.Vize, 1, 30), new(ExamType.KisaSinav, 1, 10), new(ExamType.Proje, 1, 20), new(ExamType.Final, 1, 40)];
        ExamInfo[] exams =
        [
            Exam(ExamType.Vize, ExamStatus.Tamamlandi),
            Exam(ExamType.KisaSinav, ExamStatus.Taslak),
            Exam(ExamType.Butunleme, ExamStatus.Tamamlandi)       // Final satırı Büt ile tamam
        ];

        Assert.Equal(["Kısa Sınav 1", "Proje"], AssessmentPlans.MissingComponents(plan, exams));
        Assert.False(TermEvaluationService.IsAvailable(plan, exams));
    }

    [Fact]
    public void Single_final_plan_opens_with_final_only() =>
        Assert.True(TermEvaluationService.IsAvailable([new PlanComponent(ExamType.Final, 1, 100)], [Exam(ExamType.Final, ExamStatus.Tamamlandi)]));
}
