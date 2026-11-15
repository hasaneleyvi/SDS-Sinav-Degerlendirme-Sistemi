using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Sds.Web.Services.Reports;

/// <summary>
/// Ortak rapor modelini PDF'e yazar (QuestPDF, Community lisansı). Varsayılan yazı tipi paketle gelen Lato (Türkçe karakterler: ı, ş, ğ, İ).
/// İlk sayfada üst bilgi tablosu, her sayfada rapor adı ve sayfa numarası. Metinler ekrandaki biçimle (ReportCell.Text) yazılır.
/// </summary>
public static class PdfReportWriter
{
    private const string HeadFill = "#E8EEF7";
    private const string Line = "#A0A0A0";

    static PdfReportWriter() => QuestPDF.Settings.License = LicenseType.Community;

    public static byte[] Write(ReportDocument document)
    {
        var header = document.Header;
        return Document.Create(container => container.Page(page =>
        {
            page.Size(document.Landscape ? PageSizes.A4.Landscape() : PageSizes.A4);
            page.Margin(1.5f, Unit.Centimetre);
            page.DefaultTextStyle(x => x.FontSize(9));

            page.Header().PaddingBottom(6).BorderBottom(0.5f).BorderColor(Line).Row(row =>
            {
                row.RelativeItem().Text(header.Title).SemiBold().FontSize(10);
                row.AutoItem().Text($"{header.University} · SDS").FontSize(8).FontColor(Colors.Grey.Darken1);
            });

            page.Content().PaddingTop(8).Column(column =>
            {
                column.Spacing(6);
                column.Item().Text(header.Title).Bold().FontSize(15);
                column.Item().Element(c => KeyValues(c, header.Lines.Select(l => (l.Label, l.Value)).ToList()));

                foreach (var section in document.Sections)
                {
                    column.Item().PaddingTop(10).Text(section.Title).Bold().FontSize(12.5f);
                    foreach (var block in section.Blocks)
                    {
                        switch (block)
                        {
                            case ReportHeading heading:
                                column.Item().PaddingTop(4).Text(heading.Text).SemiBold().FontSize(10.5f);
                                break;
                            case ReportParagraph paragraph:
                                column.Item().Text(paragraph.Text).FontSize(8.5f);
                                break;
                            case ReportKeyValues pairs:
                                column.Item().Element(c => KeyValues(c, pairs.Items.Select(i => (i.Label, i.Value.Text)).ToList()));
                                break;
                            case ReportTable table:
                                column.Item().Element(c => DataTable(c, table));
                                break;
                        }
                    }
                }
            });

            page.Footer().AlignCenter().Text(text =>
            {
                text.DefaultTextStyle(x => x.FontSize(8).FontColor(Colors.Grey.Darken1));
                text.Span("Sayfa ");
                text.CurrentPageNumber();
                text.Span(" / ");
                text.TotalPages();
            });
        })).GeneratePdf();
    }

    private static void KeyValues(IContainer container, IReadOnlyList<(string Label, string Value)> items) =>
        container.Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.ConstantColumn(150);
                c.RelativeColumn();
            });
            foreach (var (label, value) in items)
            {
                table.Cell().Element(CellBox).Background(HeadFill).Text(label).SemiBold();
                table.Cell().Element(CellBox).Text(value);
            }
        });

    private static void DataTable(IContainer container, ReportTable source)
    {
        var size = source.Columns.Count > 9 ? 7f : source.Columns.Count > 6 ? 8f : 9f;
        container.DefaultTextStyle(x => x.FontSize(size)).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                for (var i = 0; i < source.Columns.Count; i++)
                    c.RelativeColumn(source.Widths is { } w && w.Count == source.Columns.Count ? w[i] : 1);
            });
            table.Header(head =>
            {
                foreach (var column in source.Columns)
                    head.Cell().Element(CellBox).Background(HeadFill).Text(column).SemiBold();
            });
            foreach (var values in source.Rows)
                for (var c = 0; c < source.Columns.Count; c++)
                    table.Cell().Element(CellBox).Text(c < values.Count ? values[c].Text : string.Empty);
        });
    }

    private static IContainer CellBox(IContainer container) =>
        container.Border(0.5f).BorderColor(Line).PaddingVertical(2).PaddingHorizontal(3);
}

/// <summary>Biçime göre doğru yazıcıyı seçer.</summary>
public static class ReportWriter
{
    public static byte[] Write(ReportDocument document, ReportFormat format) => format switch
    {
        ReportFormat.Pdf => PdfReportWriter.Write(document),
        ReportFormat.Excel => ExcelReportWriter.Write(document),
        _ => WordReportWriter.Write(document)
    };
}
