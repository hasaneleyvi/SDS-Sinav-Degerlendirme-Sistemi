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
                    if (section.StartsOnNewPage)
                    {
                        // Görev 35: Örnek Kâğıtlar'da her öğrenci yeni sayfada başlar. Görev 31 (Not 1): öğrencinin kâğıdı TEK sayfadır —
                        // bölüm ScaleToFit ile sayfaya sığdırılır (sığıyorsa ölçek 1; önceden ÖÇ tablosunun son satırı tek başına yeni
                        // sayfaya geçip 10 yerine 19 sayfa oluyordu)
                        column.Item().PageBreak();
                        column.Item().ScaleToFit().Column(single =>
                        {
                            single.Spacing(4);
                            Section(single, section, compact: true);
                        });
                    }
                    else
                        Section(column, section, compact: false);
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

    /// <summary>Bir bölümün başlığı ve blokları. compact: tek sayfaya sığdırılan bölüm (Örnek Kâğıtlar) — boşluklar biraz daha dar.</summary>
    private static void Section(ColumnDescriptor column, ReportSection section, bool compact)
    {
        column.Item().PaddingTop(compact ? 2 : 10).Text(section.Title).Bold().FontSize(12.5f);
        for (var i = 0; i < section.Blocks.Count; i++)
        {
            var block = section.Blocks[i];
            // Görev 35: optik çizimden hemen önceki başlık ("Cevaplar (optik form)") çizimle aynı blokta kalır;
            // önceden başlık sayfa sonunda tek başına kalıp çizim sonraki sayfaya geçebiliyordu
            string? optikHeading = null;
            if (block is ReportHeading before && i + 1 < section.Blocks.Count && section.Blocks[i + 1] is ReportOptikSheet)
            {
                optikHeading = before.Text;
                block = section.Blocks[++i];
            }
            switch (block)
            {
                case ReportHeading heading:
                    column.Item().PaddingTop(compact ? 2 : 4).Text(heading.Text).SemiBold().FontSize(10.5f);
                    break;
                case ReportParagraph paragraph:
                    column.Item().Text(paragraph.Text).FontSize(8.5f);
                    break;
                case ReportBanner banner:
                    // Görev 43-B: renkli grup şeridi
                    var (bannerFill, bannerText) = ReportTones.Strong(banner.Tone);
                    column.Item().PaddingTop(compact ? 2 : 4).Background("#" + bannerFill).PaddingVertical(4).PaddingHorizontal(6)
                        .Text(banner.Text).Bold().FontSize(11).FontColor("#" + bannerText);
                    break;
                case ReportKeyValues pairs:
                    column.Item().Element(c => KeyValues(c, pairs.Items.Select(p => (p.Label, p.Value.Text)).ToList()));
                    break;
                case ReportTable table:
                    column.Item().Element(c => DataTable(c, table));
                    break;
                case ReportOptikSheet optik:
                    // Başlık + üst bilgi + form + açıklama birlikte (sığmazsa birlikte sonraki sayfaya geçer)
                    column.Item().PreventPageBreak().Column(optikColumn =>
                    {
                        optikColumn.Spacing(4);
                        if (optikHeading is not null)
                            optikColumn.Item().PaddingTop(compact ? 2 : 4).Text(optikHeading).SemiBold().FontSize(10.5f);
                        optikColumn.Item().Text(optik.SummaryText).SemiBold().FontSize(9);
                        optikColumn.Item().Element(c => OptikForm(c, optik.Sheet));
                        optikColumn.Item().Text(PdfLegend).FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                    });
                    break;
            }
        }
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
                {
                    var value = c < values.Count ? values[c] : ReportCell.Empty with { Text = string.Empty };
                    // Görev 43-B: renkli hücre (doğru yeşil, yanlış kırmızı, boş gri…); renksiz hücre eskisi gibi
                    if (ReportTones.Fill(value.Tone) is { } fill)
                        table.Cell().Background("#" + fill).Element(CellBox).Text(value.Text).FontColor("#" + ReportTones.Text(value.Tone)).SemiBold();
                    else
                        table.Cell().Element(CellBox).Text(value.Text);
                }
        });
    }

    // ---------- Optik form çizimi (Görev 32): ekrandaki OptikSheetView ile aynı renkler ve aynı OptikSheet nesnesi ----------

    private const string White = "#FFFFFF";
    private const string Green = "#2E7D32";
    private const string Red = "#C62828";
    private const string Grey = "#9E9E9E";
    private const string LightGrey = "#EEEEEE";
    private const string Purple = "#6A1B9A";
    private const string Orange = "#E65100";

    /// <summary>PDF açıklaması (yazı tipinde ✓/✗ simgeleri olmadığı için durum adıyla).</summary>
    private const string PdfLegend =
        "Yeşil dolu: işaretlenen doğru şık · Kırmızı dolu: işaretlenen yanlış şık · Yeşil çerçeve: işaretlenmeyen doğru cevap · " +
        "Gri satır: boş soru · Çift (*): birden fazla işaret · Geçersiz: okunamayan karakter · İptal: iptal edilen soru (puanlanmaz).";

    private static void OptikForm(IContainer container, OptikSheet sheet)
    {
        var columns = OptikSheets.Columns(sheet);
        container.Border(0.8f).BorderColor(Grey).Padding(6).Row(row =>
        {
            row.Spacing(10);
            foreach (var rows in columns)
                row.RelativeItem().Element(c => OptikColumn(c, sheet, rows));
            // Az sütunlu formda yuvarlaklar çok genişlemesin
            for (var i = columns.Count; i < OptikSheets.MaxColumns; i++)
                row.RelativeItem();
        });
    }

    private static void OptikColumn(IContainer container, OptikSheet sheet, IReadOnlyList<OptikSheetRow> rows) =>
        container.DefaultTextStyle(x => x.FontSize(7)).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.ConstantColumn(22);
                foreach (var _ in OptikSheets.Options)
                    c.ConstantColumn(15);
                c.RelativeColumn();
            });
            table.Header(head =>
            {
                head.Cell().AlignCenter().Text("No").SemiBold();
                foreach (var option in OptikSheets.Options)
                    head.Cell().AlignCenter().Text(option.ToString()).SemiBold();
                head.Cell().PaddingLeft(3).Text("Durum").SemiBold();
            });
            foreach (var r in rows)
            {
                var rowFill = r.Status is AnswerStatus.Blank or AnswerStatus.Cancelled ? LightGrey : White;
                table.Cell().Background(rowFill).PaddingVertical(1.5f).AlignCenter().AlignMiddle().Text(r.QuestionNo.ToString()).SemiBold();
                foreach (var bubble in r.Bubbles)
                    table.Cell().Background(rowFill).PaddingVertical(1.5f).AlignCenter().AlignMiddle().Element(c => Bubble(c, bubble, r.IsCancelled));
                var (status, color) = r.Status switch
                {
                    AnswerStatus.Correct => ("Doğru", Green),
                    AnswerStatus.Wrong => ("Yanlış", Red),
                    AnswerStatus.Blank => ("Boş", Grey),
                    AnswerStatus.Double => ($"Çift ({r.MarkText})", Purple),
                    AnswerStatus.Invalid => ($"Geçersiz ({r.MarkText})", Orange),
                    _ => ("İptal", Grey)
                };
                table.Cell().Background(rowFill).PaddingVertical(1.5f).PaddingLeft(3).AlignMiddle().Text(status).FontColor(color).SemiBold();
            }
        });

    private static void Bubble(IContainer container, OptikBubble bubble, bool cancelled)
    {
        var (border, fill, text) = cancelled
            ? (Grey, bubble.Marked ? Grey : White, bubble.Marked ? White : Grey)
            : bubble.Look switch
            {
                OptikBubbleLook.MarkedCorrect => (Green, Green, White),
                OptikBubbleLook.MarkedWrong => (Red, Red, White),
                OptikBubbleLook.CorrectAnswer => (Green, White, Green),
                _ => (Grey, White, Grey)
            };
        var width = bubble.Look == OptikBubbleLook.CorrectAnswer && !cancelled ? 1.4f : 0.7f;
        container.Width(11).Height(11).Border(width).BorderColor(border).Background(fill).CornerRadius(5.5f)
            .AlignCenter().AlignMiddle().Text(bubble.Option.ToString()).FontSize(6).FontColor(text);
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
