using ClosedXML.Excel;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Adım 4 "Soru Analizi" tablosunun Excel'i (Görev 25-A). Ekrandaki tabloyla AYNI QuestionAnalysisResult nesnesinden yazılır:
/// her kitapçık ayrı sayfa; sütunlar ekrandakiyle aynı (Çift her zaman, Geçersiz sadece geçersiz işaret varsa).
/// </summary>
public static class QuestionAnalysisExcel
{
    public static string FileName(string courseCode, ExamType examType, int sequence) =>
        $"SoruAnalizi_{courseCode}_{ExamLabels.FileKey(examType, sequence)}.xlsx";

    /// <summary>Başlık satırı (testler ve ekranla karşılaştırma için).</summary>
    public static List<string> Headers(bool hasInvalid)
    {
        var headers = new List<string> { "Soru No", "Doğru Cevap", "Doğru", "Yanlış", "Boş", "Çift" };
        if (hasInvalid)
            headers.Add("Geçersiz");
        headers.Add("Doğru Oranı (%)");
        headers.AddRange(QuestionAnalysisService.Choices.Select(c => $"{c} (%)"));
        headers.AddRange(["En Çok Seçilen Yanlış", "Zorluk"]);
        return headers;
    }

    public static byte[] Create(QuestionAnalysisResult result, string title)
    {
        using var workbook = new XLWorkbook();
        var hasInvalid = result.HasInvalid;
        var headers = Headers(hasInvalid);

        foreach (var booklet in result.Booklets)
        {
            var sheet = workbook.AddWorksheet($"{booklet.Booklet} Kitapçığı");
            sheet.Cell(1, 1).Value = title;
            sheet.Cell(1, 1).Style.Font.Bold = true;
            sheet.Cell(2, 1).Value = $"{booklet.Booklet} kitapçığı · {booklet.StudentCount} öğrenci";

            const int headerRow = 4;
            for (var c = 0; c < headers.Count; c++)
                sheet.Cell(headerRow, c + 1).Value = headers[c];
            sheet.Row(headerRow).Style.Font.Bold = true;

            var r = headerRow + 1;
            foreach (var q in booklet.Questions)
            {
                var col = 1;
                sheet.Cell(r, col++).Value = q.QuestionNo;
                sheet.Cell(r, col++).Value = q.CorrectAnswers;
                if (q.IsCancelled)
                {
                    sheet.Cell(r, col).Value = "İptal";
                    r++;
                    continue;
                }
                sheet.Cell(r, col++).Value = q.CorrectCount;
                sheet.Cell(r, col++).Value = q.WrongCount;
                sheet.Cell(r, col++).Value = q.BlankCount;
                sheet.Cell(r, col++).Value = q.DoubleCount;
                if (hasInvalid)
                    sheet.Cell(r, col++).Value = q.InvalidCount;
                sheet.Cell(r, col++).Value = q.CorrectRate;
                foreach (var option in q.Options)
                    sheet.Cell(r, col++).Value = option.Percent;
                sheet.Cell(r, col++).Value = q.MostChosenWrong?.ToString() ?? "-";
                sheet.Cell(r, col).Value = $"{QuestionAnalysisService.DifficultyLabel(q.Difficulty)} ({q.Difficulty})";
                r++;
            }
            sheet.Columns().AdjustToContents();
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
