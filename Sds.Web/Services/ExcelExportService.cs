using ClosedXML.Excel;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class ExcelExportService(IScoringService scoring) : IExcelExportService
{
    public static readonly string[] ObisHeaders = ["OGRENCINO", "ADSOYAD", "SINAVNOTU"];

    /// <summary>
    /// OBİS formatında tek sayfalık Excel üretir (veritabanı yok). Satırlar verilen sırayla yazılır;
    /// öğrenci no metin olarak yazılır (baştaki 0 kaybolmasın), girmeyenin notu boş kalır.
    /// </summary>
    public static byte[] CreateObisWorkbook(IEnumerable<ScoreRow> rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Notlar");
        for (var c = 0; c < ObisHeaders.Length; c++)
            sheet.Cell(1, c + 1).Value = ObisHeaders[c];
        sheet.Row(1).Style.Font.Bold = true;
        sheet.Column(1).Style.NumberFormat.Format = "@";

        var r = 2;
        foreach (var row in rows)
        {
            sheet.Cell(r, 1).SetValue(row.StudentNumber); // string → metin hücresi
            sheet.Cell(r, 2).SetValue(row.FullName);
            // Düzeltilmiş puan (bonus, manuel düzeltme, proje oranı dahil); girmeyende null
            if (row.DisplayScore is decimal score)
                sheet.Cell(r, 3).SetValue(score);
            r++;
        }
        sheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public async Task<ExcelFileResult> ExportObisAsync(int examId, int userId, UserRole role)
    {
        var scores = await scoring.GetScoresAsync(examId, userId, role);
        if (!scores.Ok)
            return new ExcelFileResult { Status = scores.Status };

        return new ExcelFileResult
        {
            Status = ExamFileStatus.Ok,
            // Enum adı kullanılır (Vize, Final, KisaSinav1...): dosya adında Türkçe karakter olmasın
            FileName = $"SinavSonuclari_{scores.CourseCode}_{ExamLabels.FileKey(scores.ExamType, scores.ExamSequence)}.xlsx",
            Content = CreateObisWorkbook(scores.Rows)
        };
    }
}
