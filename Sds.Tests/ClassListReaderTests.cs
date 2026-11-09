using ClosedXML.Excel;
using Sds.Web.Data;
using Sds.Web.Services;

namespace Sds.Tests;

public class ClassListReaderTests
{
    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "SampleFiles", name);

    private static MemoryStream Workbook(Action<IXLWorksheet> fill)
    {
        using var wb = new XLWorkbook();
        fill(wb.AddWorksheet("Liste"));
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public void Reads_40_students_from_sample()
    {
        using var file = File.OpenRead(Sample("sinif-listesi-ornek.xlsx"));

        var result = new ClassListReader().Read([file]);

        Assert.Equal(40, result.Students.Count);
        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
        Assert.Equal(SeedData.StudentNames[4], result.Students[4].FullName);
        Assert.Equal("233011005", result.Students[4].StudentNumber);
    }

    [Fact]
    public void Merges_two_files_into_45()
    {
        using var a = File.OpenRead(Sample("sinif-listesi-ornek.xlsx"));
        using var b = File.OpenRead(Sample("sinif-listesi-2.xlsx"));

        var result = new ClassListReader().Read([a, b]);

        Assert.Equal(45, result.Students.Count);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Header_is_case_and_space_insensitive()
    {
        using var file = Workbook(ws =>
        {
            ws.Cell(1, 1).Value = " ogrenci No ";
            ws.Cell(1, 2).Value = "Ad Soyad";
            ws.Cell(2, 1).Value = "233011001";
            ws.Cell(2, 2).Value = "  Ahmet Yılmaz  ";
        });

        var result = new ClassListReader().Read([file]);

        var student = Assert.Single(result.Students);
        Assert.Equal("Ahmet Yılmaz", student.FullName);
    }

    [Fact]
    public void Numeric_cells_are_read_as_text_with_leading_zeros()
    {
        using var file = Workbook(ws =>
        {
            ws.Cell(1, 1).Value = "OGRENCINO";
            ws.Cell(1, 2).Value = "ADSOYAD";
            ws.Cell(2, 1).Value = 12345;                         // gerçek sayı hücresi
            ws.Cell(2, 1).Style.NumberFormat.Format = "000000000";
            ws.Cell(2, 2).Value = "Test Öğrenci";
        });

        var result = new ClassListReader().Read([file]);

        Assert.Equal("000012345", Assert.Single(result.Students).StudentNumber);
    }

    [Fact]
    public void Sample_numbers_are_stored_as_text()
    {
        using var wb = new XLWorkbook(Sample("sinif-listesi-ornek.xlsx"));
        Assert.Equal(XLDataType.Text, wb.Worksheet(1).Cell(2, 1).DataType);
    }

    [Fact]
    public void Blank_rows_are_skipped()
    {
        using var file = Workbook(ws =>
        {
            ws.Cell(1, 1).Value = "OGRENCINO";
            ws.Cell(1, 2).Value = "ADSOYAD";
            ws.Cell(2, 1).Value = "1"; ws.Cell(2, 2).Value = "A";
            ws.Cell(4, 1).Value = "2"; ws.Cell(4, 2).Value = "B";
        });

        var result = new ClassListReader().Read([file]);

        Assert.Equal(2, result.Students.Count);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Duplicate_number_gives_warning()
    {
        using var a = File.OpenRead(Sample("sinif-listesi-ornek.xlsx"));
        using var b = File.OpenRead(Sample("sinif-listesi-ornek.xlsx"));

        var result = new ClassListReader().Read([a, b]);

        Assert.Equal(40, result.Students.Count);
        Assert.Equal(40, result.Warnings.Count);
        Assert.Contains("yinelenen", result.Warnings[0]);
    }

    [Fact]
    public void Missing_column_gives_error_without_throwing()
    {
        using var file = Workbook(ws =>
        {
            ws.Cell(1, 1).Value = "OGRENCINO";
            ws.Cell(2, 1).Value = "1";
        });

        var result = new ClassListReader().Read([file]);

        Assert.Empty(result.Students);
        Assert.Contains("sütunları bulunamadı", Assert.Single(result.Errors));
    }

    [Fact]
    public void Invalid_file_gives_error_without_throwing()
    {
        using var file = new MemoryStream([1, 2, 3, 4]);

        var result = new ClassListReader().Read([file]);

        Assert.Single(result.Errors);
    }

    [Fact]
    public void Reads_project_sample_as_score_list()
    {
        using var file = File.OpenRead(Sample("proje-notlari-ornek.xlsx"));

        var result = new ClassListReader().ReadScoreList(file);

        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
        Assert.Equal(40, result.Entries.Count);
        Assert.DoesNotContain(result.Entries, e => e.StudentNumber == "233011015");
        Assert.Contains(result.Entries, e => e.StudentNumber == "233011099");
        Assert.All(result.Entries, e => Assert.InRange(e.Score, 50m, 100m));
    }

    [Fact]
    public void Score_list_without_score_column_is_an_error()
    {
        using var file = Workbook(ws =>
        {
            ws.Cell(1, 1).Value = "OGRENCINO";
            ws.Cell(1, 2).Value = "ADSOYAD";
            ws.Cell(2, 1).Value = "233011001";
        });

        var result = new ClassListReader().ReadScoreList(file);

        Assert.Contains("SINAVNOTU", Assert.Single(result.Errors));
    }
}
