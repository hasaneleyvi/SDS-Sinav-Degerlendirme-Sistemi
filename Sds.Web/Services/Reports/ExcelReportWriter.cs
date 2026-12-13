using ClosedXML.Excel;

namespace Sds.Web.Services.Reports;

/// <summary>
/// Ortak rapor modelini Excel'e yazar (ClosedXML). Her bölüm ayrı sayfa; her sayfanın üstünde aynı üst bilgi.
/// Sayılar sayı hücresi olarak yazılır (değer ekrandakiyle aynı), metin hücreleri ekrandaki metindir.
/// </summary>
public static class ExcelReportWriter
{
    public static byte[] Write(ReportDocument document)
    {
        using var workbook = new XLWorkbook();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in document.Sections)
        {
            var sheet = workbook.AddWorksheet(SheetName(section.Title, names));
            var row = WriteHeader(sheet, document.Header);
            var maxColumns = 2;
            row++;
            sheet.Cell(row, 1).Value = section.Title;
            sheet.Cell(row, 1).Style.Font.Bold = true;
            sheet.Cell(row, 1).Style.Font.FontSize = 12;
            row += 2;
            foreach (var block in ReportOptikSheet.Expand(section.Blocks))
            {
                switch (block)
                {
                    case ReportHeading heading:
                        sheet.Cell(row, 1).Value = heading.Text;
                        sheet.Cell(row, 1).Style.Font.Bold = true;
                        row++;
                        break;
                    case ReportParagraph paragraph:
                        sheet.Cell(row, 1).Value = paragraph.Text;
                        row += 2;
                        break;
                    case ReportBanner banner:
                        // Görev 43-B: renkli grup şeridi (6 sütun genişliğinde)
                        var (bannerFill, bannerText) = ReportTones.Strong(banner.Tone);
                        var range = sheet.Range(row, 1, row, 6);
                        range.Merge();
                        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#" + bannerFill);
                        range.Style.Font.FontColor = XLColor.FromHtml("#" + bannerText);
                        range.Style.Font.Bold = true;
                        sheet.Cell(row, 1).Value = banner.Text;
                        row += 2;
                        break;
                    case ReportKeyValues pairs:
                        foreach (var (label, value) in pairs.Items)
                        {
                            sheet.Cell(row, 1).Value = label;
                            sheet.Cell(row, 1).Style.Font.Bold = true;
                            SetCell(sheet.Cell(row, 2), value);
                            row++;
                        }
                        row++;
                        break;
                    case ReportTable table:
                        maxColumns = Math.Max(maxColumns, table.Columns.Count);
                        for (var c = 0; c < table.Columns.Count; c++)
                        {
                            var cell = sheet.Cell(row, c + 1);
                            cell.Value = table.Columns[c];
                            cell.Style.Font.Bold = true;
                            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8EEF7");
                            cell.Style.Alignment.WrapText = true;
                        }
                        foreach (var values in table.Rows)
                        {
                            row++;
                            for (var c = 0; c < values.Count; c++)
                                SetCell(sheet.Cell(row, c + 1), values[c]);
                        }
                        row += 2;
                        break;
                }
            }
            sheet.Columns(1, maxColumns).AdjustToContents();
            foreach (var column in sheet.Columns(1, maxColumns))
            {
                if (column.Width > 60)
                {
                    column.Width = 60;
                    column.Style.Alignment.WrapText = true;
                }
            }
            sheet.Column(1).Width = Math.Max(sheet.Column(1).Width, 22);
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    /// <summary>Üst bilgi: başlık + ortak satırlar. Dönen değer: son yazılan satır.</summary>
    private static int WriteHeader(IXLWorksheet sheet, ReportHeader header)
    {
        sheet.Cell(1, 1).Value = header.Title;
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        var row = 1;
        foreach (var (label, value) in header.Lines)
        {
            row++;
            sheet.Cell(row, 1).Value = label;
            sheet.Cell(row, 1).Style.Font.Bold = true;
            sheet.Cell(row, 2).Value = value;
        }
        return row;
    }

    // Sayı varsa sayı hücresi (biçim ekrandaki gösterime yakın); yoksa ekrandaki metin
    private static void SetCell(IXLCell cell, ReportCell value)
    {
        // Görev 43-B: renkli hücre
        if (ReportTones.Fill(value.Tone) is { } fill)
        {
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#" + fill);
            cell.Style.Font.FontColor = XLColor.FromHtml("#" + ReportTones.Text(value.Tone));
            cell.Style.Font.Bold = true;
        }
        if (value.Number is not decimal number)
        {
            cell.Value = value.Text;
            return;
        }
        cell.Value = number;
        cell.Style.NumberFormat.Format = value.Kind switch
        {
            ReportValueKind.Integer => "0",
            ReportValueKind.TwoDecimals => "0.00",
            ReportValueKind.Percent => "\"%\"General",
            _ => "General"
        };
    }

    // Excel sayfa adı: en fazla 31 karakter, : \ / ? * [ ] yok, benzersiz
    private static string SheetName(string title, HashSet<string> used)
    {
        var clean = new string(title.Where(c => c is not (':' or '\\' or '/' or '?' or '*' or '[' or ']')).ToArray()).Trim();
        if (clean.Length == 0)
            clean = "Sayfa";
        if (clean.Length > 31)
            clean = clean[..31].Trim();
        var name = clean;
        for (var i = 2; !used.Add(name); i++)
        {
            var suffix = $" ({i})";
            name = (clean.Length + suffix.Length > 31 ? clean[..(31 - suffix.Length)] : clean) + suffix;
        }
        return name;
    }
}
