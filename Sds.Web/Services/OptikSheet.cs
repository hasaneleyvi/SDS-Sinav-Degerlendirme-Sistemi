namespace Sds.Web.Services;

/// <summary>Optik formdaki bir yuvarlak: şık, öğrenci işaretledi mi, bu şık doğru cevap mı.</summary>
public record OptikBubble(char Option, bool Marked, bool IsCorrectAnswer)
{
    /// <summary>Görünüm: doğru işaret yeşil dolu, yanlış işaret kırmızı dolu, işaretlenmemiş doğru cevap yeşil çerçeve, diğerleri boş.</summary>
    public OptikBubbleLook Look => (Marked, IsCorrectAnswer) switch
    {
        (true, true) => OptikBubbleLook.MarkedCorrect,
        (true, false) => OptikBubbleLook.MarkedWrong,
        (false, true) => OptikBubbleLook.CorrectAnswer,
        _ => OptikBubbleLook.Empty
    };

    /// <summary>Word/Excel sembolü: işaretli ●, işaretsiz doğru cevap ◎, boş ○.</summary>
    public string Symbol => Look switch
    {
        OptikBubbleLook.MarkedCorrect or OptikBubbleLook.MarkedWrong => OptikSheets.MarkedSymbol,
        OptikBubbleLook.CorrectAnswer => OptikSheets.CorrectSymbol,
        _ => OptikSheets.EmptySymbol
    };
}

public enum OptikBubbleLook { Empty, MarkedCorrect, MarkedWrong, CorrectAnswer }

/// <summary>
/// Optik formun bir satırı (bir soru, öğrencinin KENDİ kitapçığındaki numarayla). Mark: dosyadaki işaret (A–E; çift '*', geçersiz
/// karakter kendisi; boşta null). İptal edilen soruda yuvarlaklar gösterilir ama sonuç "İptal".
/// </summary>
public record OptikSheetRow(int QuestionNo, int? AQuestionNo, char? Mark, string CorrectAnswers, AnswerStatus Status, IReadOnlyList<OptikBubble> Bubbles)
{
    /// <summary>Durum simgesi (ekran, PDF, Word, Excel aynı): ✓ doğru, ✗ yanlış, – boş, * çift, ? geçersiz, İ iptal.</summary>
    public string Symbol => OptikSheets.StatusSymbol(Status);
    public string StatusName => OptikSheets.StatusName(Status);
    public bool IsCancelled => Status == AnswerStatus.Cancelled;
    /// <summary>Çift / geçersiz satırda dosyadaki karakter (ör. "*", "X").</summary>
    public string MarkText => Mark?.ToString().Trim() is { Length: > 0 } m ? m : "-";
}

/// <summary>
/// Öğrencinin optik formu (Görev 32, danışman 18-11: "öğrencinin verdiği cevaplar optik üzerinde olsun"). Ekran
/// (<c>OptikSheetView</c>), PDF (çizim), Word ve Excel (tablo + semboller) AYNI nesneden yazılır → değerler birebir aynı.
/// Soru sayısı ve kitapçık sınavdan gelir (Fakülte Formu, Standart/Alternatif Form aynı kodla).
/// </summary>
public record OptikSheet(
    string Booklet, decimal Score, int CorrectCount, int WrongCount, int BlankCount, int DoubleCount, int InvalidCount,
    IReadOnlyList<OptikSheetRow> Rows)
{
    public int CancelledCount => Rows.Count(r => r.IsCancelled);
    public IReadOnlyList<int> CancelledQuestions => Rows.Where(r => r.IsCancelled).Select(r => r.QuestionNo).ToList();

    /// <summary>Üst bilgi: "Kitapçık A · Puan 72 · Doğru 18 · Yanlış 5 · Boş 2" (+ çift / geçersiz / iptal varsa).</summary>
    public string Summary
    {
        get
        {
            var parts = new List<string>
            {
                $"Kitapçık {Booklet}", $"Puan {ExamLabels.Points(Score)}",
                $"Doğru {CorrectCount}", $"Yanlış {WrongCount}", $"Boş {BlankCount}"
            };
            if (DoubleCount > 0) parts.Add($"Çift işaret {DoubleCount}");
            if (InvalidCount > 0) parts.Add($"Geçersiz {InvalidCount}");
            if (CancelledCount > 0) parts.Add($"İptal {CancelledCount} ({string.Join(", ", CancelledQuestions.Select(q => $"S{q}"))})");
            return string.Join(" · ", parts);
        }
    }
}

/// <summary>Optik formu kurallar ve simgeler — TEK yer (ekran, PDF, Word, Excel).</summary>
public static class OptikSheets
{
    public const string MarkedSymbol = "●";
    public const string CorrectSymbol = "◎";
    public const string EmptySymbol = "○";

    /// <summary>Bir sütundaki hedef soru sayısı (form birkaç sütuna bölünür; 25 soru → 13 + 12).</summary>
    public const int RowsPerColumn = 15;

    /// <summary>En fazla sütun (yatay A4 genişliği); daha uzun sınavda sütunlar uzar.</summary>
    public const int MaxColumns = 5;

    /// <summary>Görünen yuvarlak sayısı = şık sayısı (A–E; <see cref="QuestionAnalysisService.Choices"/>).</summary>
    public static IReadOnlyList<char> Options { get; } = QuestionAnalysisService.Choices.ToCharArray();

    public const string Legend =
        "● işaretlenen şık (yeşil = doğru, kırmızı = yanlış) · ◎ işaretlenmeyen doğru cevap · ○ boş yuvarlak · " +
        "Durum: ✓ doğru, ✗ yanlış, – boş (gri), * çift işaret, ? geçersiz karakter, İ iptal edilen soru.";

    public static string StatusSymbol(AnswerStatus status) => status switch
    {
        AnswerStatus.Correct => "✓",
        AnswerStatus.Wrong => "✗",
        AnswerStatus.Blank => "–",
        AnswerStatus.Double => "*",
        AnswerStatus.Invalid => "?",
        _ => "İ"
    };

    public static string StatusName(AnswerStatus status) => status switch
    {
        AnswerStatus.Correct => "Doğru",
        AnswerStatus.Wrong => "Yanlış",
        AnswerStatus.Blank => "Boş",
        AnswerStatus.Double => "Çift işaret",
        AnswerStatus.Invalid => "Geçersiz",
        _ => "İptal"
    };

    /// <summary>
    /// Öğrenci raporundan optik formu. Çoktan seçmeli bölümü olmayan sınavda veya optik tablosu yoksa (kitapçık okunamadı,
    /// karmada optik kaydı yok) null. Satırlar ve durumlar <see cref="IExamReportService.GetStudentReportAsync"/>'in AYNI satırları
    /// (puanlamayla aynı kural: <c>LearningOutcomeService.StatusOf</c>).
    /// </summary>
    public static OptikSheet? Build(ExamReport report, StudentReport student)
    {
        if (!report.IsMultipleChoice || !student.Ok || student.Score is not { } score || student.Warning is not null
            || student.Questions.Count == 0 || score.Booklet is null)
            return null;
        var rows = student.Questions.Select(q =>
        {
            // Çift / geçersizde hangi şıkların işaretlendiği bilinmez (dosyada tek karakter) → yuvarlak dolmaz, simgeyle gösterilir.
            // İptal edilen soruda öğrencinin işareti yine gösterilir (sonuç "İptal").
            var marked = q.Status is AnswerStatus.Correct or AnswerStatus.Wrong or AnswerStatus.Cancelled
                         && q.Answer is char a && Options.Contains(char.ToUpperInvariant(a))
                ? char.ToUpperInvariant(a) : (char?)null;
            var bubbles = Options.Select(o => new OptikBubble(o, marked == o, q.CorrectAnswers.Contains(o))).ToList();
            char? mark = q.Status is AnswerStatus.Blank ? null : q.Answer;
            return new OptikSheetRow(q.QuestionNo, q.AQuestionNo, mark, q.CorrectAnswers, q.Status, bubbles);
        }).ToList();
        return new OptikSheet(score.Booklet, score.DisplayScore ?? 0, score.CorrectCount, score.WrongCount, score.BlankCount,
            score.DoubleCount, score.InvalidCount, rows);
    }

    /// <summary>Sütunlara bölme: en fazla 15 soruluk eşit sütunlar, en çok 5 sütun (ekran ve PDF aynı).</summary>
    public static List<IReadOnlyList<OptikSheetRow>> Columns(OptikSheet sheet)
    {
        var columnCount = Math.Clamp((int)Math.Ceiling(sheet.Rows.Count / (double)RowsPerColumn), 1, MaxColumns);
        var perColumn = (int)Math.Ceiling(sheet.Rows.Count / (double)columnCount);
        return sheet.Rows.Chunk(Math.Max(1, perColumn)).Select(c => (IReadOnlyList<OptikSheetRow>)c).ToList();
    }

    /// <summary>Word / Excel tablosu: Soru, A karşılığı, A–E sembolleri, işaret, doğru cevap, durum (simge + ad).</summary>
    public static (IReadOnlyList<string> Columns, List<IReadOnlyList<string>> Rows) Table(OptikSheet sheet)
    {
        var columns = new List<string> { $"Soru ({sheet.Booklet})", "A karşılığı" };
        columns.AddRange(Options.Select(o => o.ToString()));
        columns.AddRange(["İşaret", "Doğru cevap", "Durum"]);
        var rows = sheet.Rows.Select(r =>
        {
            var cells = new List<string> { r.QuestionNo.ToString(), r.AQuestionNo?.ToString() ?? "-" };
            cells.AddRange(r.Bubbles.Select(b => b.Symbol));
            cells.AddRange([r.MarkText, r.CorrectAnswers, $"{r.Symbol} {r.StatusName}"]);
            return (IReadOnlyList<string>)cells;
        }).ToList();
        return (columns, rows);
    }
}
