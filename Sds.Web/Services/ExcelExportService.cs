using ClosedXML.Excel;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class ExcelExportService(IScoringService scoring) : IExcelExportService
{
    public static readonly string[] ObisHeaders = ["OGRENCINO", "ADSOYAD", "SINAVNOTU"];

    /// <summary>Eski sınavlarda (sayfa adı kaydedilmemiş) kullanılan sayfa adı.</summary>
    public const string DefaultSheetName = "Notlar";

    /// <summary>
    /// OBİS formatında tek sayfalık Excel üretir (veritabanı yok). Satırlar verilen sırayla (= sınıf listesindeki sıra) yazılır.
    /// <para>
    /// Görev 34: hocanın OBİS dosyasıyla aynı yapı — sayfa adı ve sütun sırası yüklenen sınıf listesinden gelir
    /// (<paramref name="sheetName"/>, <paramref name="headers"/>; verilmezse "Notlar" ve OGRENCINO, ADSOYAD, SINAVNOTU).
    /// Öğrenci no SAYI hücresi olarak yazılır (listede olduğu gibi); baştaki 0 kaybolmasın diye 0 ile başlayan veya rakam dışı
    /// karakter içeren numara metin kalır. Girmeyenin notu boş kalır (mevcut davranış).
    /// </para>
    /// </summary>
    public static byte[] CreateObisWorkbook(IEnumerable<ScoreRow> rows, string? sheetName = null, IReadOnlyList<string>? headers = null)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet(string.IsNullOrWhiteSpace(sheetName) ? DefaultSheetName : sheetName);
        var columns = ObisColumns(headers);
        for (var c = 0; c < columns.Count; c++)
            sheet.Cell(1, c + 1).Value = columns[c].Header;
        var headerRange = sheet.Range(1, 1, 1, columns.Count);
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        var r = 2;
        foreach (var row in rows)
        {
            for (var c = 0; c < columns.Count; c++)
            {
                var cell = sheet.Cell(r, c + 1);
                switch (columns[c].Kind)
                {
                    case "OGRENCINO":
                        WriteStudentNumber(cell, row.StudentNumber);
                        break;
                    case "ADSOYAD":
                        cell.SetValue(row.FullName);
                        break;
                    default:
                        // Düzeltilmiş puan (bonus, manuel düzeltme, proje oranı dahil); girmeyende boş
                        if (row.DisplayScore is decimal score)
                            cell.SetValue(score);
                        break;
                }
            }
            r++;
        }
        sheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    /// <summary>Sayı olarak yazılabilen numara: sadece rakam, 0 ile başlamıyor, en fazla 15 hane (Excel sayı duyarlılığı).</summary>
    public static bool IsNumericStudentNumber(string number) =>
        number.Length is > 0 and <= 15 && number[0] != '0' && number.All(char.IsAsciiDigit);

    private static void WriteStudentNumber(IXLCell cell, string number)
    {
        if (IsNumericStudentNumber(number))
            cell.SetValue(long.Parse(number));
        else
        {
            cell.Style.NumberFormat.Format = "@";
            cell.SetValue(number); // string → metin hücresi (baştaki 0 korunur)
        }
    }

    /// <summary>Yazılacak sütunlar: listedeki tanınan başlıklar kendi sırasıyla; eksik olan sona eklenir.</summary>
    private static List<(string Header, string Kind)> ObisColumns(IReadOnlyList<string>? headers)
    {
        var columns = new List<(string Header, string Kind)>();
        foreach (var header in headers ?? [])
        {
            var kind = new string(header.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
            if (ObisHeaders.Contains(kind) && columns.All(x => x.Kind != kind))
                columns.Add((header.Trim(), kind));
        }
        foreach (var kind in ObisHeaders.Where(k => columns.All(x => x.Kind != k)))
            columns.Add((kind, kind));
        return columns;
    }

    public async Task<ExcelFileResult> ExportObisAsync(int examId, int userId, UserRole role)
    {
        var scores = await scoring.GetScoresAsync(examId, userId, role);
        if (!scores.Ok)
            return new ExcelFileResult { Status = scores.Status };

        var headers = string.IsNullOrWhiteSpace(scores.ClassListHeaders) ? null : scores.ClassListHeaders.Split(';');
        return new ExcelFileResult
        {
            Status = ExamFileStatus.Ok,
            // Enum adı kullanılır (Vize, Final, KisaSinav1...): dosya adında Türkçe karakter olmasın
            FileName = $"SinavSonuclari_{scores.CourseCode}_{ExamLabels.FileKey(scores.ExamType, scores.ExamSequence)}.xlsx",
            Content = CreateObisWorkbook(scores.Rows, scores.ClassListSheetName, headers)
        };
    }
}
