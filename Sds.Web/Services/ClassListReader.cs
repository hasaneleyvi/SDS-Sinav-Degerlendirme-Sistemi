using System.Globalization;
using ClosedXML.Excel;

namespace Sds.Web.Services;

public class ClassListReader : IClassListReader
{
    private const string NumberHeader = "OGRENCINO";
    private const string NameHeader = "ADSOYAD";
    private const string ScoreHeader = "SINAVNOTU";

    public ClassListResult Read(IEnumerable<Stream> streams)
    {
        var result = new ClassListResult();
        var seen = new HashSet<string>();
        var fileIndex = 0;

        foreach (var stream in streams)
        {
            fileIndex++;
            try
            {
                using var workbook = new XLWorkbook(stream);
                ReadWorkbook(workbook, fileIndex, result, seen);
            }
            catch (Exception ex)
            {
                var message = $"Dosya {fileIndex}: Excel dosyası okunamadı (geçerli bir .xlsx değil).";
                result.Errors.Add(message);
                result.ReadFailures.Add((message, ex));
            }
        }

        return result;
    }

    public ScoreListResult ReadScoreList(Stream stream)
    {
        var result = new ScoreListResult();
        try
        {
            using var workbook = new XLWorkbook(stream);
            ReadScoreWorkbook(workbook, result);
        }
        catch (Exception)
        {
            result.Errors.Add("Excel dosyası okunamadı (geçerli bir .xlsx değil).");
        }
        return result;
    }

    public QuestionScoreListResult ReadQuestionScoreList(Stream stream, int questionCount, int firstQuestionNo = 1)
    {
        var result = new QuestionScoreListResult();
        try
        {
            using var workbook = new XLWorkbook(stream);
            ReadQuestionScoreWorkbook(workbook, questionCount, firstQuestionNo, result);
        }
        catch (Exception)
        {
            result.Errors.Add("Excel dosyası okunamadı (geçerli bir .xlsx değil).");
        }
        return result;
    }

    /// <summary>Açık uçlu şablondaki soru sütun başlıkları: S1, S2, …</summary>
    public static string QuestionHeader(int questionNo) => $"S{questionNo}";

    private static void ReadQuestionScoreWorkbook(XLWorkbook workbook, int questionCount, int firstQuestionNo, QuestionScoreListResult result)
    {
        string[] headers = [NumberHeader, NameHeader, .. Enumerable.Range(firstQuestionNo, questionCount).Select(QuestionHeader)];
        var columns = FindHeader(workbook, headers, out var sheet, out var headerRow, out var lastRow, out var error);
        if (columns is null)
        {
            result.Errors.Add(error!);
            return;
        }

        var seen = new HashSet<string>();
        for (var r = headerRow + 1; r <= lastRow; r++)
        {
            var (number, name) = ReadNumberAndName(sheet!, r, columns[0], columns[1]);
            var cells = columns.Skip(2).Select(c => sheet!.Cell(r, c)).ToList();
            if (number.Length == 0 && name.Length == 0 && cells.All(c => c.IsEmpty()))
                continue;

            if (number.Length == 0)
            {
                result.Warnings.Add($"Satır {r}: Öğrenci numarası boş; atlandı.");
                continue;
            }
            if (!seen.Add(number))
            {
                result.Warnings.Add($"Satır {r}: {number} numarası daha önce geçti; yinelenen kayıt atlandı.");
                continue;
            }

            var scores = new decimal?[questionCount];
            for (var q = 0; q < questionCount; q++)
            {
                var value = ParseScore(cells[q]);
                if (value is null && !cells[q].IsEmpty())
                    result.Warnings.Add($"Satır {r}: {number} için {QuestionHeader(firstQuestionNo + q)} sayı değil; boş kabul edildi.");
                scores[q] = value is null ? null : Math.Round(value.Value, 2, MidpointRounding.AwayFromZero);
            }
            result.Entries.Add(new QuestionScoreListEntry(r, number, name, scores));
        }
    }

    private static void ReadWorkbook(XLWorkbook workbook, int fileIndex, ClassListResult result, HashSet<string> seen)
    {
        var columns = FindHeader(workbook, [NumberHeader, NameHeader], out var sheet, out var headerRow, out var lastRow, out var error);
        if (columns is null)
        {
            result.Errors.Add($"Dosya {fileIndex}: {error}");
            return;
        }

        // Görev 34: OBİS çıktısı yüklenen listeyle aynı yapıda olsun (ilk dosyanın sayfa adı ve başlık sırası)
        if (result.SheetName is null)
        {
            result.SheetName = sheet!.Name;
            string[] known = [NumberHeader, NameHeader, ScoreHeader];
            result.Headers.AddRange(sheet.Row(headerRow).CellsUsed()
                .Where(c => known.Contains(Normalize(c.GetString())))
                .OrderBy(c => c.Address.ColumnNumber)
                .Select(c => c.GetString().Trim()));
        }

        for (var r = headerRow + 1; r <= lastRow; r++)
        {
            var (number, name) = ReadNumberAndName(sheet!, r, columns[0], columns[1]);
            if (number.Length == 0 && name.Length == 0)
                continue;

            if (number.Length == 0)
            {
                result.Warnings.Add($"Dosya {fileIndex}, satır {r}: Öğrenci numarası boş; atlandı.");
                continue;
            }

            if (!seen.Add(number))
            {
                result.Warnings.Add($"Dosya {fileIndex}, satır {r}: {number} numarası daha önce geçti; yinelenen kayıt atlandı.");
                continue;
            }

            result.Students.Add(new ClassListStudent(number, name));
        }
    }

    private static void ReadScoreWorkbook(XLWorkbook workbook, ScoreListResult result)
    {
        var columns = FindHeader(workbook, [NumberHeader, NameHeader, ScoreHeader], out var sheet, out var headerRow, out var lastRow, out var error);
        if (columns is null)
        {
            result.Errors.Add(error!);
            return;
        }

        var seen = new HashSet<string>();
        for (var r = headerRow + 1; r <= lastRow; r++)
        {
            var (number, name) = ReadNumberAndName(sheet!, r, columns[0], columns[1]);
            var scoreCell = sheet!.Cell(r, columns[2]);
            if (number.Length == 0 && name.Length == 0 && scoreCell.IsEmpty())
                continue;

            if (number.Length == 0)
            {
                result.Warnings.Add($"Satır {r}: Öğrenci numarası boş; atlandı.");
                continue;
            }

            var score = ParseScore(scoreCell);
            if (score is null)
            {
                result.Warnings.Add($"Satır {r}: {number} için not boş veya geçersiz; atlandı.");
                continue;
            }
            if (score < 0 || score > 100)
            {
                result.Warnings.Add($"Satır {r}: {number} için not 0-100 arasında olmalı; atlandı.");
                continue;
            }

            if (!seen.Add(number))
            {
                result.Warnings.Add($"Satır {r}: {number} numarası daha önce geçti; yinelenen kayıt atlandı.");
                continue;
            }

            result.Entries.Add(new ScoreListEntry(r, number, name, Math.Round(score.Value, 2, MidpointRounding.AwayFromZero)));
        }
    }

    /// <summary>
    /// İlk sayfada istenen tüm başlıkların bulunduğu satırı arar (büyük/küçük harf ve boşluk duyarsız).
    /// Bulursa sütun numaralarını başlık sırasıyla döner; bulamazsa null ve hata mesajı.
    /// Sınıf listesi ve notlu liste (proje notu) aynı kuralı kullanır.
    /// </summary>
    private static int[]? FindHeader(XLWorkbook workbook, string[] headers,
        out IXLWorksheet? sheet, out int headerRow, out int lastRow, out string? error)
    {
        sheet = workbook.Worksheets.FirstOrDefault();
        headerRow = 0;
        lastRow = 0;
        error = null;
        var used = sheet?.RangeUsed();
        if (sheet == null || used == null)
        {
            error = "Sayfa boş.";
            return null;
        }

        lastRow = used.LastRow().RowNumber();
        foreach (var row in used.Rows())
        {
            var columns = new int[headers.Length];
            foreach (var cell in row.Cells())
            {
                var index = Array.IndexOf(headers, Normalize(cell.GetString()));
                if (index >= 0) columns[index] = cell.Address.ColumnNumber;
            }
            if (columns.All(c => c > 0))
            {
                headerRow = row.RowNumber();
                return columns;
            }
        }

        error = $"{string.Join(", ", headers[..^1])} ve {headers[^1]} sütunları bulunamadı.";
        return null;
    }

    // Sayısal hücrelerde bile numara metin olarak okunur
    private static (string Number, string Name) ReadNumberAndName(IXLWorksheet sheet, int row, int numberCol, int nameCol) =>
        (sheet.Cell(row, numberCol).GetFormattedString().Trim(), sheet.Cell(row, nameCol).GetString().Trim());

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    // Sayı hücresi doğrudan okunur; metin hücresi "85,5" (Türkçe) veya "85.5" olabilir
    private static decimal? ParseScore(IXLCell cell)
    {
        if (cell.IsEmpty())
            return null;
        if (cell.DataType == XLDataType.Number)
            return (decimal)cell.GetDouble();

        var text = cell.GetString().Trim();
        var culture = text.Contains(',') ? Turkish : CultureInfo.InvariantCulture;
        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, culture, out var value)
            ? value
            : null;
    }

    private static string Normalize(string value) =>
        new string(value.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
}
