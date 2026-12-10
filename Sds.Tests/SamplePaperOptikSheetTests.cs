using Sds.Web.Data.Entities;
using Sds.Web.Services;
using Sds.Web.Services.Reports;

namespace Sds.Tests;

/// <summary>
/// Görev 32 (danışman 18-11): örnek kâğıt sayısını hoca seçer (1, 3, 5, 10) ve optik form görselinin verisi. Saf testler (veritabanı yok).
/// </summary>
public class SamplePaperOptikSheetTests
{
    private static ScoreRow Row(int no, decimal? score, bool attended = true) =>
        new($"2330110{no:00}", $"Öğrenci {no}", attended, "A", 0, 0, 0, score, null, score);

    /// <summary>40 kişilik sınıf: puanlar farklı ve tahmin edilebilir (no × 2,5 → 2,5 … 100).</summary>
    private static List<ScoreRow> Class40() => Enumerable.Range(1, 40).Select(i => Row(i, i * 2.5m)).ToList();

    // ---------- Örnek kâğıtlar: N = 1 / 3 / 5 ----------

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    public void Groups_have_N_papers_without_overlap_and_correct_order(int n)
    {
        var rows = Class40();
        var mean = rows.Average(r => r.DisplayScore!.Value);   // 51,25
        var selection = SamplePapers.Select(rows, mean, n);

        var high = selection.Group(SampleGroup.High);
        var middle = selection.Group(SampleGroup.Middle);
        var low = selection.Group(SampleGroup.Low);
        Assert.Equal([n, n, n], new[] { high.Count, middle.Count, low.Count });
        Assert.False(selection.Reduced);
        Assert.Null(selection.Note);
        // Çakışma yok: her öğrenci tek grupta
        Assert.Equal(3 * n, selection.Picks.Select(p => p.Row.StudentNumber).Distinct().Count());

        // En yüksek N: puan azalan, en yüksek puanlar
        Assert.Equal(rows.OrderByDescending(r => r.DisplayScore).Take(n).Select(r => r.DisplayScore), high.Select(p => p.Row.DisplayScore));
        // En düşük N: puan artan (en düşük önce), en düşük puanlar
        Assert.Equal(rows.OrderBy(r => r.DisplayScore).Take(n).Select(r => r.DisplayScore), low.Select(p => p.Row.DisplayScore));
        // Orta: kalanlar içinde ortalamaya en yakın N, yakınlık sırasıyla
        var distances = middle.Select(p => Math.Abs(p.Row.DisplayScore!.Value - mean)).ToList();
        Assert.Equal(distances.Order(), distances);
        var others = rows.Except(selection.Picks.Select(p => p.Row));
        Assert.All(others, r => Assert.True(Math.Abs(r.DisplayScore!.Value - mean) >= distances.Max()));

        // Numaralandırma: yüksek → orta → düşük (Öğrenci 1 … 3N); kimlik maskeli
        Assert.Equal(Enumerable.Range(1, 3 * n), selection.Picks.Select(p => p.Index));
        Assert.Equal("Öğrenci 1", selection.Picks[0].Title);
        Assert.Equal("Yüksek başarı", selection.Picks[0].Level);
        Assert.Equal("Düşük başarı", selection.Picks[^1].Level);
        Assert.All(selection.Picks, p => Assert.Equal("233******", p.MaskedNumber));
    }

    [Fact]
    public void N1_middle_closest_to_mean_with_ties_by_smaller_number()
    {
        // 10, 50, 60, 90: ortalama 52,5 → 50 (2,5 uzak) ve 60 (7,5) — 50 seçilir. Eşit uzaklıkta küçük numara.
        var rows = new List<ScoreRow> { Row(1, 10), Row(2, 50), Row(3, 60), Row(4, 90) };
        var selection = SamplePapers.Select(rows, 52.5m, 1);
        Assert.Equal(["233011004", "233011002", "233011001"], selection.Picks.Select(p => p.Row.StudentNumber));

        var tie = SamplePapers.Select([Row(1, 0), Row(5, 45), Row(3, 55), Row(9, 100)], 50m, 1);
        Assert.Equal("233011003", tie.Group(SampleGroup.Middle).Single().Row.StudentNumber);
    }

    [Fact]
    public void Small_class_5_students_N3_groups_do_not_overlap_and_note_is_shown()
    {
        var rows = new List<ScoreRow> { Row(1, 20), Row(2, 40), Row(3, 60), Row(4, 80), Row(5, 100), Row(6, null, attended: false) };
        var selection = SamplePapers.Select(rows, 60m, 3);

        // 5 < 9: yüksek 2, orta 1, düşük 2 — girmeyen öğrenci alınmaz, herkes tek grupta
        Assert.Equal(5, selection.Attended);
        Assert.True(selection.Reduced);
        Assert.Equal(["233011005", "233011004"], selection.Group(SampleGroup.High).Select(p => p.Row.StudentNumber));
        Assert.Equal(["233011003"], selection.Group(SampleGroup.Middle).Select(p => p.Row.StudentNumber));
        Assert.Equal(["233011001", "233011002"], selection.Group(SampleGroup.Low).Select(p => p.Row.StudentNumber));
        Assert.Equal(5, selection.Picks.Select(p => p.Row.StudentNumber).Distinct().Count());
        Assert.Contains("Sınava giren 5 öğrenci, 3 × 3 = 9 kâğıttan az", selection.Note);
        Assert.Contains("En yüksek 2 · Ortalamaya en yakın 1 · En düşük 2", selection.Note);
    }

    [Theory]
    [InlineData(0, 3, 0, 0, 0)]
    [InlineData(1, 1, 1, 0, 0)]
    [InlineData(2, 1, 1, 0, 1)]
    [InlineData(3, 1, 1, 1, 1)]
    [InlineData(5, 3, 2, 1, 2)]
    [InlineData(8, 3, 3, 2, 3)]
    [InlineData(9, 3, 3, 3, 3)]
    [InlineData(60, 10, 10, 10, 10)]
    public void Group_sizes(int attended, int n, int high, int middle, int low) =>
        Assert.Equal((high, middle, low), SamplePapers.GroupSizes(attended, n));

    [Fact]
    public void Old_three_paper_pick_is_unchanged_and_options_normalize()
    {
        // Görev 29 uyumluluğu: Pick = her gruptan 1 (yüksek, orta, düşük)
        var picks = SamplePapers.Pick(Class40(), 51.25m);
        Assert.Equal(["Yüksek başarı", "Orta başarı", "Düşük başarı"], picks.Select(p => p.Level));
        Assert.Equal([100m, 50m, 2.5m], picks.Select(p => p.Row.DisplayScore!.Value));

        // Görev 41-A: seçenekler 1–5, varsayılan 1 (önce 1/3/5/10, varsayılan 3)
        Assert.Equal([1, 2, 3, 4, 5], SamplePapers.PerGroupOptions);
        Assert.Equal(1, SamplePapers.DefaultPerGroup);
        Assert.Equal(1, SamplePapers.Normalize(null));    // eski adres (adet yok) → Görev 29'daki gibi 3 kâğıt
        Assert.Equal(3, SamplePapers.Normalize(3));
        Assert.Equal(4, SamplePapers.Normalize(4));
        Assert.Equal(1, SamplePapers.Normalize(0));
        Assert.Equal(5, SamplePapers.Normalize(99));
        // BELİRSİZ: "orta" tanımı tek yerde (varsayılan ortalama)
        Assert.Equal(SampleCenter.Mean, SamplePapers.Center);
        Assert.Equal(62.74m, SamplePapers.CenterValue(new ScoreStatistics(38, 62.74m, 64m, 1, 0, 100)));
    }

    // ---------- Optik form verisi ----------

    private static ExamReport McReport() => new() { Status = ExamReportStatus.Ok, Format = ExamFormat.CoktanSecmeli };

    private static StudentReport Student(params StudentQuestionRow[] rows) => new()
    {
        Status = ExamReportStatus.Ok,
        Score = new ScoreRow("233011001", "Ahmet Yılmaz", true, "B", 1, 1, 1, 8, null, 8) { DoubleCount = 1, InvalidCount = 1 },
        Questions = [.. rows]
    };

    [Fact]
    public void Optik_sheet_marks_correct_wrong_blank_double_invalid_and_cancelled_exactly()
    {
        var student = Student(
            new StudentQuestionRow(1, 4, 'C', "C", AnswerStatus.Correct),
            new StudentQuestionRow(2, 5, 'A', "D", AnswerStatus.Wrong),
            new StudentQuestionRow(3, 6, null, "B", AnswerStatus.Blank),
            new StudentQuestionRow(4, 7, '*', "E", AnswerStatus.Double),
            new StudentQuestionRow(5, 8, 'X', "A", AnswerStatus.Invalid),
            new StudentQuestionRow(6, 9, 'B', "B", AnswerStatus.Cancelled));
        var sheet = OptikSheets.Build(McReport(), student)!;

        Assert.Equal("B", sheet.Booklet);
        Assert.Equal(8m, sheet.Score);
        Assert.Equal((1, 1, 1, 1, 1, 1), (sheet.CorrectCount, sheet.WrongCount, sheet.BlankCount, sheet.DoubleCount, sheet.InvalidCount, sheet.CancelledCount));
        Assert.Equal("Kitapçık B · Puan 8 · Doğru 1 · Yanlış 1 · Boş 1 · Çift işaret 1 · Geçersiz 1 · İptal 1 (S6)", sheet.Summary);
        Assert.Equal(6, sheet.Rows.Count);

        string Looks(int q) => string.Concat(sheet.Rows[q - 1].Bubbles.Select(b => b.Look switch
        {
            OptikBubbleLook.MarkedCorrect => 'G',   // yeşil dolu
            OptikBubbleLook.MarkedWrong => 'R',     // kırmızı dolu
            OptikBubbleLook.CorrectAnswer => 'g',   // yeşil çerçeve
            _ => '.'
        }));
        Assert.Equal("..G..", Looks(1));   // doğru: C işaretli ve doğru
        Assert.Equal("R..g.", Looks(2));   // yanlış: A kırmızı, doğru D yeşil çerçeve
        Assert.Equal(".g...", Looks(3));   // boş: hiçbir şey dolu değil, doğru B gösterilir
        Assert.Equal("....g", Looks(4));   // çift: hangi şıklar bilinmez → dolu yuvarlak yok
        Assert.Equal("g....", Looks(5));   // geçersiz: dolu yuvarlak yok
        Assert.Equal(".G...", Looks(6));   // iptal: öğrencinin işareti gösterilir, sonuç "İptal"

        Assert.Equal(["✓", "✗", "–", "*", "?", "İ"], sheet.Rows.Select(r => r.Symbol));
        Assert.Equal(["Doğru", "Yanlış", "Boş", "Çift işaret", "Geçersiz", "İptal"], sheet.Rows.Select(r => r.StatusName));
        Assert.Equal(["C", "A", "-", "*", "X", "B"], sheet.Rows.Select(r => r.MarkText));
        Assert.True(sheet.Rows[5].IsCancelled);
        Assert.Equal([4, 5, 6, 7, 8, 9], sheet.Rows.Select(r => r.AQuestionNo!.Value));

        // Word / Excel tablosu: aynı bilgi sembollerle (● işaretli, ◎ işaretsiz doğru, ○ boş)
        var (columns, rows) = OptikSheets.Table(sheet);
        Assert.Equal(["Soru (B)", "A karşılığı", "A", "B", "C", "D", "E", "İşaret", "Doğru cevap", "Durum"], columns);
        Assert.Equal(["1", "4", "○", "○", "●", "○", "○", "C", "C", "✓ Doğru"], rows[0]);
        Assert.Equal(["2", "5", "●", "○", "○", "◎", "○", "A", "D", "✗ Yanlış"], rows[1]);
        Assert.Equal(["3", "6", "○", "◎", "○", "○", "○", "-", "B", "– Boş"], rows[2]);
        Assert.Equal(["4", "7", "○", "○", "○", "○", "◎", "*", "E", "* Çift işaret"], rows[3]);
        Assert.Equal(["5", "8", "◎", "○", "○", "○", "○", "X", "A", "? Geçersiz"], rows[4]);
        Assert.Equal(["6", "9", "○", "●", "○", "○", "○", "B", "B", "İ İptal"], rows[5]);
    }

    [Fact]
    public void Optik_sheet_question_count_is_variable_and_split_into_columns()
    {
        StudentQuestionRow Q(int no) => new(no, no, 'A', "A", AnswerStatus.Correct);
        Assert.Single(OptikSheets.Columns(OptikSheets.Build(McReport(), Student([.. Enumerable.Range(1, 15).Select(Q)]))!));
        Assert.Equal([11, 10], OptikSheets.Columns(OptikSheets.Build(McReport(), Student([.. Enumerable.Range(1, 21).Select(Q)]))!).Select(c => c.Count));
        var long60 = OptikSheets.Build(McReport(), Student([.. Enumerable.Range(1, 60).Select(Q)]))!;
        Assert.Equal(60, long60.Rows.Count);
        Assert.Equal([15, 15, 15, 15], OptikSheets.Columns(long60).Select(c => c.Count));
        Assert.Equal([20, 20, 20, 20, 20], OptikSheets.Columns(OptikSheets.Build(McReport(), Student([.. Enumerable.Range(1, 100).Select(Q)]))!).Select(c => c.Count));
        Assert.Equal([13, 13], OptikSheets.Columns(OptikSheets.Build(McReport(), Student([.. Enumerable.Range(1, 26).Select(Q)]))!).Select(c => c.Count));
    }

    [Fact]
    public void No_optik_sheet_for_open_ended_or_unread_booklet()
    {
        var open = new ExamReport { Status = ExamReportStatus.Ok, Format = ExamFormat.AcikUcLu };
        Assert.Null(OptikSheets.Build(open, Student(new StudentQuestionRow(1, null, null, string.Empty, AnswerStatus.Correct, 5, 10))));
        var warned = new StudentReport { Status = ExamReportStatus.Ok, Score = Student().Score, Warning = "Kitapçık okunamadı" };
        Assert.Null(OptikSheets.Build(McReport(), warned));
    }

    [Fact]
    public void Optik_block_expands_to_same_table_in_word_and_excel()
    {
        var sheet = OptikSheets.Build(McReport(), Student(new StudentQuestionRow(1, 1, 'C', "C", AnswerStatus.Correct)))!;
        var blocks = ReportOptikSheet.Expand([new ReportOptikSheet(sheet)]).ToList();
        Assert.Equal("Optik form: " + sheet.Summary, Assert.IsType<ReportParagraph>(blocks[0]).Text);
        var table = Assert.IsType<ReportTable>(blocks[1]);
        Assert.Equal(OptikSheets.Table(sheet).Rows[0], table.Rows[0].Select(c => c.Text));
        Assert.Equal(OptikSheets.Legend, Assert.IsType<ReportParagraph>(blocks[2]).Text);
    }
}
