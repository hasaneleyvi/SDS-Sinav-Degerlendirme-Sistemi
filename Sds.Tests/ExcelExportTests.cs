using ClosedXML.Excel;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>OBİS Excel dosyasının içeriği (veritabanı yok).</summary>
public class ExcelExportTests
{
    private static ScoreRow Attended(string no, string name, decimal score) =>
        new(no, name, true, "A", 0, 0, 0, score, null, score);

    private static ScoreRow Absent(string no, string name) =>
        new(no, name, false, null, 0, 0, 0, null, null, null);

    private static IXLWorksheet Read(byte[] content) =>
        new XLWorkbook(new MemoryStream(content)).Worksheet(1);

    private static readonly ScoreRow[] Rows =
    [
        Attended("233011001", "Ali Yılmaz", 85.5m),
        Absent("233011002", "Ayşe Kaya"),
        Attended("033011003", "Çağrı Öztürk", 40m)
    ];

    [Fact]
    public void Writes_obis_headers()
    {
        var sheet = Read(ExcelExportService.CreateObisWorkbook(Rows));

        Assert.Equal("OGRENCINO", sheet.Cell(1, 1).GetString());
        Assert.Equal("ADSOYAD", sheet.Cell(1, 2).GetString());
        Assert.Equal("SINAVNOTU", sheet.Cell(1, 3).GetString());
        Assert.True(sheet.Cell(1, 4).IsEmpty());
    }

    [Fact]
    public void Writes_one_row_per_listed_student_in_order()
    {
        var sheet = Read(ExcelExportService.CreateObisWorkbook(Rows));

        Assert.Equal(Rows.Length + 1, sheet.LastRowUsed()!.RowNumber());
        Assert.Equal(["233011001", "233011002", "033011003"], Enumerable.Range(2, 3).Select(r => sheet.Cell(r, 1).GetString()));
        Assert.Equal("Çağrı Öztürk", sheet.Cell(4, 2).GetString());
        Assert.Equal(85.5, sheet.Cell(2, 3).GetDouble());
    }

    [Fact]
    public void Absent_student_has_empty_score_cell()
    {
        var sheet = Read(ExcelExportService.CreateObisWorkbook(Rows));

        Assert.True(sheet.Cell(3, 3).IsEmpty());
    }

    [Fact]
    public void Student_number_is_text_and_keeps_leading_zero()
    {
        var sheet = Read(ExcelExportService.CreateObisWorkbook(Rows));

        Assert.Equal(XLDataType.Text, sheet.Cell(4, 1).DataType);
        Assert.Equal("033011003", sheet.Cell(4, 1).GetString());
    }
}
