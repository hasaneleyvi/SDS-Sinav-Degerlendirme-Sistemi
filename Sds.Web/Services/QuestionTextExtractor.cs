using DocumentFormat.OpenXml.Packaging;
using UglyToad.PdfPig;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace Sds.Web.Services;

/// <summary>Metin çıkarma sonucu. Error doluysa Text boştur.</summary>
public record ExtractedQuestionText(string Text, string? Error = null)
{
    public bool Ok => Error is null;
}

/// <summary>
/// Soru dosyasından düz metin çıkarır (Görev 26). Desteklenen: .docx (DocumentFormat.OpenXml — ClosedXML ile zaten gelir) ve
/// .pdf (PdfPig, Apache-2.0). Her paragraf/satır ayrı satırdır; görselin yeri <see cref="AiTextMarkers.Image"/> ile işaretlenir
/// (görselin içeriği OKUNMAZ, OCR yok). Word'ün otomatik numaralandırması metinde yoktur: soru numaraları yazılmış olmalıdır.
/// Taranmış (sadece resim) PDF'te metin çıkmaz → hata mesajı.
/// </summary>
public static class QuestionTextExtractor
{
    public static readonly string[] Extensions = [".pdf", ".docx"];

    public static bool IsSupported(string fileName) =>
        Extensions.Contains(Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant());

    public static string ContentType(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() == ".pdf"
        ? "application/pdf"
        : "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    public static ExtractedQuestionText Extract(byte[] content, string fileName)
    {
        if (!IsSupported(fileName))
            return new(string.Empty, "Soru dosyası PDF (.pdf) veya Word (.docx) olmalıdır.");
        string text;
        try
        {
            text = Path.GetExtension(fileName).ToLowerInvariant() == ".pdf" ? FromPdf(content) : FromDocx(content);
        }
        catch (Exception)
        {
            // Bozuk, şifreli veya uzantısı yanlış dosya: ayrıntı kullanıcıya gösterilmez
            return new(string.Empty, $"{fileName}: dosya okunamadı (bozuk, şifreli veya biçimi uzantısıyla uyuşmuyor).");
        }

        if (string.IsNullOrWhiteSpace(text.Replace(AiTextMarkers.Image, string.Empty)))
            return new(string.Empty, $"{fileName}: dosyada metin bulunamadı (taranmış görüntü olabilir; metin içeren PDF veya Word yükleyin).");
        return new(text);
    }

    private static string FromDocx(byte[] content)
    {
        using var stream = new MemoryStream(content);
        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart?.Document?.Body
            ?? throw new InvalidDataException("Belge gövdesi yok.");

        var lines = new List<string>();
        // Descendants belge sırasıyla gezer (tablo içindeki paragraflar dahil)
        foreach (var paragraph in body.Descendants<W.Paragraph>())
        {
            var parts = new List<string>();
            foreach (var element in paragraph.Descendants())
            {
                switch (element)
                {
                    case W.Text t:
                        parts.Add(t.Text);
                        break;
                    case W.TabChar:
                        parts.Add("\t");
                        break;
                    case W.Break:
                        parts.Add("\n");
                        break;
                    case W.Drawing or W.Picture:
                        parts.Add($" {AiTextMarkers.Image} ");
                        break;
                }
            }
            lines.Add(string.Concat(parts).TrimEnd());
        }
        return string.Join("\n", lines);
    }

    // PDF: kelimeler taban çizgisine göre satırlara toplanır; görseller üst kenarına göre araya yerleştirilir (yukarıdan aşağıya)
    private static string FromPdf(byte[] content)
    {
        using var document = PdfDocument.Open(content);
        var lines = new List<string>();
        foreach (var page in document.GetPages())
        {
            var items = new List<(double Top, double Left, string Text)>();
            foreach (var row in page.GetWords()
                         .GroupBy(w => Math.Round(w.BoundingBox.Bottom / 2.0))
                         .OrderByDescending(g => g.Key))
            {
                var words = row.OrderBy(w => w.BoundingBox.Left).ToList();
                items.Add((words.Max(w => w.BoundingBox.Top), words[0].BoundingBox.Left, string.Join(" ", words.Select(w => w.Text))));
            }
            foreach (var image in page.GetImages())
                items.Add((image.BoundingBox.Top, image.BoundingBox.Left, AiTextMarkers.Image));

            lines.AddRange(items.OrderByDescending(i => i.Top).ThenBy(i => i.Left).Select(i => i.Text));
        }
        return string.Join("\n", lines);
    }
}
