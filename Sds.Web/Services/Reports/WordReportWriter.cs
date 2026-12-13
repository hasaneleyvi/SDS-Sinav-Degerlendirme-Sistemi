using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Sds.Web.Services.Reports;

/// <summary>
/// Ortak rapor modelini Word'e (.docx) yazar (DocumentFormat.OpenXml; ClosedXML ile zaten gelir, yeni paket yok).
/// Üst bilgi tablosu, bölüm başlıkları, paragraflar ve kenarlıklı tablolar. Metinler ekrandaki biçimle (ReportCell.Text) yazılır.
/// </summary>
public static class WordReportWriter
{
    private const string Font = "Calibri";

    public static byte[] Write(ReportDocument document)
    {
        using var stream = new MemoryStream();
        using (var word = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var main = word.AddMainDocumentPart();
            var body = new Body();
            main.Document = new Document(body);

            var header = document.Header;
            body.Append(TextParagraph(header.Title, bold: true, size: 32));
            body.Append(KeyValueTable(header.Lines.Select(l => (l.Label, l.Value)).ToList()));

            foreach (var section in document.Sections)
            {
                // Görev 35: Örnek Kâğıtlar'da her öğrenci yeni sayfada (PDF ile aynı)
                if (section.StartsOnNewPage)
                    body.Append(new Paragraph(new Run(new Break { Type = BreakValues.Page })));
                body.Append(TextParagraph(section.Title, bold: true, size: 28, spaceBefore: 360));
                foreach (var block in ReportOptikSheet.Expand(section.Blocks))
                {
                    switch (block)
                    {
                        case ReportHeading heading:
                            body.Append(TextParagraph(heading.Text, bold: true, size: 22, spaceBefore: 200));
                            break;
                        case ReportParagraph paragraph:
                            body.Append(TextParagraph(paragraph.Text, size: 18));
                            break;
                        case ReportBanner banner:
                            body.Append(BannerParagraph(banner));
                            break;
                        case ReportKeyValues pairs:
                            body.Append(KeyValueTable(pairs.Items.Select(i => (i.Label, i.Value.Text)).ToList()));
                            body.Append(TextParagraph(string.Empty, size: 10));
                            break;
                        case ReportTable table:
                            body.Append(DataTable(table, document.Landscape));
                            body.Append(TextParagraph(string.Empty, size: 10));
                            break;
                    }
                }
            }

            // Sayfa: A4, geniş raporlarda yatay; kenar boşlukları 1,5 cm
            var size = document.Landscape
                ? new PageSize { Width = 16838U, Height = 11906U, Orient = PageOrientationValues.Landscape }
                : new PageSize { Width = 11906U, Height = 16838U };
            body.Append(new SectionProperties(size,
                new PageMargin { Top = 850, Bottom = 850, Left = 850U, Right = 850U, Header = 400U, Footer = 400U }));
            main.Document.Save();
        }
        return stream.ToArray();
    }

    private static Paragraph TextParagraph(string text, bool bold = false, int size = 18, int spaceBefore = 0)
    {
        var properties = new RunProperties(new RunFonts { Ascii = Font, HighAnsi = Font, ComplexScript = Font }, new FontSize { Val = size.ToString() });
        if (bold)
            properties.Append(new Bold());
        return new Paragraph(
            new ParagraphProperties(new SpacingBetweenLines { Before = spaceBefore.ToString(), After = "80" }),
            new Run(properties, new Text(text) { Space = SpaceProcessingModeValues.Preserve }));
    }

    private static Table KeyValueTable(IReadOnlyList<(string Label, string Value)> items)
    {
        var table = NewTable();
        foreach (var (label, value) in items)
            table.Append(new TableRow(Cell(label, bold: true, shade: true, width: 1800), Cell(value, width: 3200)));
        return table;
    }

    private static Table DataTable(ReportTable source, bool landscape)
    {
        var table = NewTable();
        // Genişlikler beşte bir yüzde (pct) olarak: toplam 5000 = %100
        var weights = source.Widths is { } w && w.Count == source.Columns.Count ? w : source.Columns.Select(_ => 1f).ToList();
        var total = weights.Sum();
        var widths = weights.Select(x => (int)Math.Round(5000 * x / total)).ToList();
        var size = source.Columns.Count > 8 || !landscape && source.Columns.Count > 5 ? 14 : 16;

        var head = new TableRow(new TableRowProperties(new TableHeader()));
        for (var c = 0; c < source.Columns.Count; c++)
            head.Append(Cell(source.Columns[c], bold: true, shade: true, width: widths[c], size: size));
        table.Append(head);
        foreach (var values in source.Rows)
        {
            var row = new TableRow();
            for (var c = 0; c < source.Columns.Count; c++)
                row.Append(c < values.Count
                    ? Cell(values[c].Text, width: widths[c], size: size, tone: values[c].Tone)
                    : Cell(string.Empty, width: widths[c], size: size));
            table.Append(row);
        }
        return table;
    }

    private static Table NewTable()
    {
        static BorderType Border<T>() where T : BorderType, new() => new T { Val = BorderValues.Single, Size = 4, Color = "A0A0A0" };
        return new Table(new TableProperties(
            new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
            new TableLayout { Type = TableLayoutValues.Fixed },
            new TableBorders(Border<TopBorder>(), Border<BottomBorder>(), Border<LeftBorder>(), Border<RightBorder>(),
                Border<InsideHorizontalBorder>(), Border<InsideVerticalBorder>())));
    }

    /// <summary>Görev 43-B: renkli grup şeridi (paragraf zemini koyu renk, yazı beyaz / lacivert).</summary>
    private static Paragraph BannerParagraph(ReportBanner banner)
    {
        var (fill, text) = ReportTones.Strong(banner.Tone);
        var properties = new RunProperties(new RunFonts { Ascii = Font, HighAnsi = Font, ComplexScript = Font }, new Bold(),
            new Color { Val = text }, new FontSize { Val = "24" });
        return new Paragraph(
            new ParagraphProperties(new Shading { Val = ShadingPatternValues.Clear, Fill = fill, Color = "auto" },
                new SpacingBetweenLines { Before = "160", After = "80" }),
            new Run(properties, new Text(banner.Text) { Space = SpaceProcessingModeValues.Preserve }));
    }

    private static TableCell Cell(string text, bool bold = false, bool shade = false, int width = 0, int size = 18, ReportTone tone = ReportTone.None)
    {
        var properties = new TableCellProperties();
        if (width > 0)
            properties.Append(new TableCellWidth { Width = width.ToString(), Type = TableWidthUnitValues.Pct });
        var fill = shade ? "E8EEF7" : ReportTones.Fill(tone);
        if (fill is not null)
            properties.Append(new Shading { Val = ShadingPatternValues.Clear, Fill = fill, Color = "auto" });
        var run = new RunProperties(new RunFonts { Ascii = Font, HighAnsi = Font, ComplexScript = Font }, new FontSize { Val = size.ToString() });
        if (bold || tone != ReportTone.None)
            run.Append(new Bold());
        if (tone != ReportTone.None)
            run.Append(new Color { Val = ReportTones.Text(tone) });
        return new TableCell(properties, new Paragraph(
            new ParagraphProperties(new SpacingBetweenLines { Before = "20", After = "20" }),
            new Run(run, new Text(text) { Space = SpaceProcessingModeValues.Preserve })));
    }
}
