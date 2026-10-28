using ClosedXML.Excel;

namespace Sds.Web.Services;

public class ClassListReader : IClassListReader
{
    private const string NumberHeader = "OGRENCINO";
    private const string NameHeader = "ADSOYAD";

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
            catch (Exception)
            {
                result.Errors.Add($"Dosya {fileIndex}: Excel dosyası okunamadı (geçerli bir .xlsx değil).");
            }
        }

        return result;
    }

    private static void ReadWorkbook(XLWorkbook workbook, int fileIndex, ClassListResult result, HashSet<string> seen)
    {
        var sheet = workbook.Worksheets.FirstOrDefault();
        var used = sheet?.RangeUsed();
        if (sheet == null || used == null)
        {
            result.Errors.Add($"Dosya {fileIndex}: Sayfa boş.");
            return;
        }

        // Başlık satırını bul (büyük/küçük harf ve boşluk duyarsız)
        int headerRow = 0, numberCol = 0, nameCol = 0;
        foreach (var row in used.Rows())
        {
            int n = 0, a = 0;
            foreach (var cell in row.Cells())
            {
                var key = Normalize(cell.GetString());
                if (key == NumberHeader) n = cell.Address.ColumnNumber;
                else if (key == NameHeader) a = cell.Address.ColumnNumber;
            }
            if (n > 0 && a > 0)
            {
                headerRow = row.RowNumber();
                numberCol = n;
                nameCol = a;
                break;
            }
        }

        if (headerRow == 0)
        {
            result.Errors.Add($"Dosya {fileIndex}: {NumberHeader} ve {NameHeader} sütunları bulunamadı.");
            return;
        }

        for (var r = headerRow + 1; r <= used.LastRow().RowNumber(); r++)
        {
            // Sayısal hücrelerde bile metin olarak oku
            var number = sheet.Cell(r, numberCol).GetFormattedString().Trim();
            var name = sheet.Cell(r, nameCol).GetString().Trim();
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

    private static string Normalize(string value) =>
        new string(value.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
}
