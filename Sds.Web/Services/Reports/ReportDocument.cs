using System.Globalization;
using System.Text;

namespace Sds.Web.Services.Reports;

/// <summary>Rapor üretme sonucu (yetki ve veri durumu sunucuda belirlenir).</summary>
public enum ReportStatus { Ok, NotFound, Forbidden, NotAvailable, Invalid }

/// <summary>İndirme biçimi (Yönerge §5: raporlar PDF, Excel ve Word olarak indirilebilir).</summary>
public enum ReportFormat { Pdf, Excel, Word }

public static class ReportFormats
{
    /// <summary>Adres parçası → biçim ("pdf", "excel", "word"); tanınmazsa null.</summary>
    public static ReportFormat? Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "pdf" => ReportFormat.Pdf,
        "excel" or "xlsx" => ReportFormat.Excel,
        "word" or "docx" => ReportFormat.Word,
        _ => null
    };

    public static string Slug(ReportFormat format) => format switch
    {
        ReportFormat.Pdf => "pdf",
        ReportFormat.Excel => "excel",
        _ => "word"
    };

    public static string Name(ReportFormat format) => format switch
    {
        ReportFormat.Pdf => "PDF",
        ReportFormat.Excel => "Excel",
        _ => "Word"
    };

    public static string Extension(ReportFormat format) => format switch
    {
        ReportFormat.Pdf => ".pdf",
        ReportFormat.Excel => ".xlsx",
        _ => ".docx"
    };

    public static string ContentType(ReportFormat format) => format switch
    {
        ReportFormat.Pdf => "application/pdf",
        ReportFormat.Excel => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        _ => "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
    };
}

/// <summary>
/// Ortak rapor üst bilgisi (Yönerge §5: yıl, dönem, bölüm, ders, öğretim elemanı, sınav türü, rapor tarihi).
/// Boş alanlar (ör. bölüm raporunda ders) yazılmaz. Üç yazıcı da <see cref="Lines"/>'ı aynen yazar.
/// </summary>
public record ReportHeader
{
    public const string UniversityName = "Selçuk Üniversitesi";

    public string ReportName { get; init; } = string.Empty;
    /// <summary>Form kodu (TF-BM-SBA-01 / 02); yoksa null.</summary>
    public string? FormCode { get; init; }
    public string University { get; init; } = UniversityName;
    public string? Faculty { get; init; }
    public string? Department { get; init; }
    public string? AcademicYear { get; init; }
    public string? Semester { get; init; }
    /// <summary>"3301767 Bulut Bilişim"</summary>
    public string? Course { get; init; }
    /// <summary>"Sorumlu: … · Yardımcı: …"</summary>
    public string? Instructors { get; init; }
    /// <summary>Sınav bileşeni ve türü: "Ara Sınav · Çoktan Seçmeli".</summary>
    public string? Exam { get; init; }
    public DateTime ReportDate { get; init; } = DateTime.Now;

    public string Title => FormCode is null ? ReportName : $"{ReportName} ({FormCode})";

    /// <summary>"Sorumlu: A · Yardımcı: B" (Dönem Analiz Raporu üst bilgisiyle aynı biçim).</summary>
    public static string InstructorText(IReadOnlyCollection<string> responsible, IReadOnlyCollection<string> assistants) =>
        string.Join(" · ", new[]
        {
            responsible.Count > 0 ? $"Sorumlu: {string.Join(", ", responsible)}" : null,
            assistants.Count > 0 ? $"Yardımcı: {string.Join(", ", assistants)}" : null
        }.OfType<string>());

    public IReadOnlyList<(string Label, string Value)> Lines
    {
        get
        {
            var lines = new List<(string, string)>
            {
                ("Üniversite / Fakülte", Faculty is null ? University : $"{University} / {Faculty}")
            };
            void Add(string label, string? value)
            {
                if (!string.IsNullOrWhiteSpace(value))
                    lines.Add((label, value));
            }
            Add("Bölüm", Department);
            Add("Öğretim yılı", AcademicYear);
            Add("Dönem", Semester);
            Add("Ders", Course);
            Add("Öğretim elemanı", Instructors);
            Add("Sınav türü / bileşeni", Exam);
            Add("Rapor tarihi", ReportDate.ToString("dd.MM.yyyy HH:mm", CultureInfo.GetCultureInfo("tr-TR")));
            Add("Form kodu", FormCode);
            return lines;
        }
    }
}

/// <summary>
/// Görev 43-B: hücre / şerit rengi (MÜDEK örnek kâğıtları). Üç yazıcı aynı tonu kendi biçimine çevirir (<see cref="ReportTones"/>).
/// Success = doğru (yeşil), Error = yanlış (kırmızı), Muted = boş (gri), Warning = çift / geçersiz (turuncu);
/// High / Mid / Low = yüksek / orta / düşük başarı grubu.
/// </summary>
public enum ReportTone { None, Success, Error, Muted, Warning, High, Mid, Low }

/// <summary>Görev 43-B: tonların renkleri (hex, # olmadan). Fill: açık zemin; Text: yazı; Strong: şerit zemini (beyaz / lacivert yazı).</summary>
public static class ReportTones
{
    public static string? Fill(ReportTone tone) => tone switch
    {
        ReportTone.Success => "DFF2E1",
        ReportTone.Error => "FBE0E0",
        ReportTone.Muted => "ECECEC",
        ReportTone.Warning => "FFE9CC",
        ReportTone.High => "DFF2E1",
        ReportTone.Mid => "FFF4CC",
        ReportTone.Low => "FBE0E0",
        _ => null
    };

    public static string Text(ReportTone tone) => tone switch
    {
        ReportTone.Success or ReportTone.High => "1B5E20",
        ReportTone.Error or ReportTone.Low => "B71C1C",
        ReportTone.Muted => "616161",
        ReportTone.Warning => "E65100",
        ReportTone.Mid => "7A5B00",
        _ => "000000"
    };

    /// <summary>Grup şeridinin koyu zemini ve yazı rengi.</summary>
    public static (string Fill, string Text) Strong(ReportTone tone) => tone switch
    {
        ReportTone.High or ReportTone.Success => ("2E7D32", "FFFFFF"),
        ReportTone.Mid or ReportTone.Warning => ("EBB805", "0F1D40"),
        ReportTone.Low or ReportTone.Error => ("C62828", "FFFFFF"),
        ReportTone.Muted => ("757575", "FFFFFF"),
        _ => ("0F1D40", "FFFFFF")
    };

    /// <summary>Soru durumunun tonu: doğru yeşil, yanlış kırmızı, boş gri, çift / geçersiz turuncu, iptal gri.</summary>
    public static ReportTone Of(AnswerStatus status) => status switch
    {
        AnswerStatus.Correct => ReportTone.Success,
        AnswerStatus.Wrong => ReportTone.Error,
        AnswerStatus.Double or AnswerStatus.Invalid => ReportTone.Warning,
        _ => ReportTone.Muted
    };

    /// <summary>Örnek kâğıt grubunun tonu.</summary>
    public static ReportTone Of(SampleGroup group) => group switch
    {
        SampleGroup.High => ReportTone.High,
        SampleGroup.Middle => ReportTone.Mid,
        _ => ReportTone.Low
    };
}

/// <summary>Hücre değerinin türü: Excel'de sayı hücresi ve biçimi buna göre seçilir.</summary>
public enum ReportValueKind { Text, Integer, Points, TwoDecimals, Percent }

/// <summary>
/// Rapor hücresi: ekranda görünen METİN (Türkçe biçim: "62,74", "%82,5") + varsa sayı değeri. PDF ve Word metni yazar;
/// Excel sayıyı sayı hücresi olarak yazar (aynı değer). Biçim fonksiyonları ekrandakiyle aynıdır (<see cref="ExamLabels"/>).
/// </summary>
public record ReportCell(string Text, decimal? Number = null, ReportValueKind Kind = ReportValueKind.Text)
{
    /// <summary>Görev 43-B: hücre rengi (PDF, Excel, Word aynı). None = renksiz (önceki görünüm).</summary>
    public ReportTone Tone { get; init; }

    public static readonly ReportCell Empty = new("—");

    public static implicit operator ReportCell(string text) => new(text);

    public static ReportCell Int(int value) => new(value.ToString(CultureInfo.InvariantCulture), value, ReportValueKind.Integer);
    public static ReportCell Int(int? value) => value is int v ? Int(v) : Empty;

    /// <summary>Ekrandaki puan biçimi: "4", "62,74".</summary>
    public static ReportCell Points(decimal value) => new(ExamLabels.Points(value), value, ReportValueKind.Points);
    public static ReportCell Points(decimal? value) => value is decimal v ? Points(v) : Empty;

    /// <summary>Her zaman 2 ondalık: "63,20" (dönem ortalaması).</summary>
    public static ReportCell Two(decimal value) => new(ExamLabels.TwoDecimals(value), value, ReportValueKind.TwoDecimals);
    public static ReportCell Two(decimal? value) => value is decimal v ? Two(v) : Empty;

    /// <summary>Ekrandaki yüzde biçimi: "%82,5" (işaret önde, virgül ondalık).</summary>
    public static ReportCell Percent(decimal value) => new("%" + ExamLabels.Points(value), value, ReportValueKind.Percent);
    public static ReportCell Percent(decimal? value) => value is decimal v ? Percent(v) : Empty;
}

/// <summary>Rapor bölümündeki bir öğe.</summary>
public abstract record ReportBlock;

/// <summary>Alt başlık.</summary>
public record ReportHeading(string Text) : ReportBlock;

/// <summary>Görev 43-B: renkli şerit (örnek kâğıtta grup başlığı: yüksek yeşil, orta altın, düşük kırmızı).</summary>
public record ReportBanner(string Text, ReportTone Tone) : ReportBlock;

/// <summary>Açıklama paragrafı.</summary>
public record ReportParagraph(string Text) : ReportBlock;

/// <summary>Anahtar–değer listesi (ör. özet: Ortalama 62,74).</summary>
public record ReportKeyValues(IReadOnlyList<(string Label, ReportCell Value)> Items) : ReportBlock;

/// <summary>Tablo. Satırdaki hücre sayısı sütun sayısına eşittir.</summary>
public record ReportTable(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<ReportCell>> Rows) : ReportBlock
{
    /// <summary>Sütunların göreli genişliği (PDF / Word); null → eşit.</summary>
    public IReadOnlyList<float>? Widths { get; init; }
}

/// <summary>
/// Öğrencinin optik formu (Görev 32). PDF'te form gibi çizilir (yuvarlaklar, renkler); Word ve Excel'de aynı bilgi
/// <see cref="OptikSheets.Table"/> tablosu ve sembollerle yazılır. Üst bilgi (<see cref="OptikSheet.Summary"/>) üç biçimde de metin.
/// </summary>
public record ReportOptikSheet(OptikSheet Sheet) : ReportBlock
{
    /// <summary>Üst bilgi satırı (üç biçimde aynı metin).</summary>
    public string SummaryText => "Optik form: " + Sheet.Summary;

    /// <summary>Word / Excel karşılığı: üst bilgi + soru tablosu (semboller) + açıklama.</summary>
    public IEnumerable<ReportBlock> AsTableBlocks()
    {
        var (columns, rows) = OptikSheets.Table(Sheet);
        yield return new ReportParagraph(SummaryText);
        yield return new ReportTable(columns, rows.Select(r => (IReadOnlyList<ReportCell>)r.Select(c => new ReportCell(c)).ToList()).ToList())
        {
            Widths = [0.8f, 0.8f, .. OptikSheets.Options.Select(_ => 0.4f), 0.6f, 0.8f, 1.2f]
        };
        yield return new ReportParagraph(OptikSheets.Legend);
    }

    /// <summary>Optik bloğu Word/Excel'de tabloya açılır; diğer bloklar aynen.</summary>
    public static IEnumerable<ReportBlock> Expand(IEnumerable<ReportBlock> blocks) =>
        blocks.SelectMany(b => b is ReportOptikSheet optik ? optik.AsTableBlocks() : [b]);
}

/// <summary>Raporun bir bölümü: PDF/Word'de başlık, Excel'de ayrı sayfa (her sayfada aynı üst bilgi).</summary>
public record ReportSection(string Title, IReadOnlyList<ReportBlock> Blocks)
{
    /// <summary>PDF/Word'de bölüm yeni sayfada başlar (Görev 35: Örnek Kâğıtlar'da her öğrenci ayrı sayfada). Excel'de zaten ayrı sayfa.</summary>
    public bool StartsOnNewPage { get; init; }
}

/// <summary>
/// Ortak rapor modeli (Görev 29). Her rapor bu modeli BİR KEZ üretir; PDF, Excel ve Word aynı nesneden yazılır →
/// değerler biçimler arasında ve ekranla aynıdır (Kabul Kriteri 9).
/// </summary>
public class ReportDocument
{
    public required ReportHeader Header { get; init; }
    /// <summary>Dosya adındaki rapor kodu (Türkçe karaktersiz): "SBA01".</summary>
    public required string Code { get; init; }
    /// <summary>Dosya adındaki ders/bölüm kodu: "3301767", "BM".</summary>
    public required string Subject { get; init; }
    public List<ReportSection> Sections { get; init; } = [];
    /// <summary>Geniş tablolar için yatay sayfa (PDF / Word).</summary>
    public bool Landscape { get; init; } = true;

    /// <summary>SDS_&lt;RaporKodu&gt;_&lt;DersKodu&gt;_&lt;Dönem&gt;_&lt;tarih&gt;.uzantı (Türkçe karaktersiz).</summary>
    public string FileName(ReportFormat format)
    {
        var term = string.Join("_", new[] { Header.AcademicYear, Header.Semester }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var parts = new[] { "SDS", Code, Subject, term, Header.ReportDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture) }
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(Ascii);
        return string.Join("_", parts) + ReportFormats.Extension(format);
    }

    /// <summary>Dosya adı için Türkçe karakterleri çevirir, harf/rakam/-/_ dışındakileri atar ("2025-2026 Güz" → "2025-2026_Guz").</summary>
    public static string Ascii(string value)
    {
        var map = new Dictionary<char, string>
        {
            ['ç'] = "c", ['Ç'] = "C", ['ğ'] = "g", ['Ğ'] = "G", ['ı'] = "i", ['İ'] = "I",
            ['ö'] = "o", ['Ö'] = "O", ['ş'] = "s", ['Ş'] = "S", ['ü'] = "u", ['Ü'] = "U", ['â'] = "a", ['Â'] = "A"
        };
        var text = new StringBuilder();
        foreach (var c in value.Trim())
        {
            if (map.TryGetValue(c, out var replaced))
                text.Append(replaced);
            else if (char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
                text.Append(c);
            else if (char.IsWhiteSpace(c) || c is '.' or '/')
                text.Append('_');
        }
        return text.ToString();
    }
}

/// <summary>Bölüm içeriğini kısa yazmak için yardımcı.</summary>
public class SectionBuilder(string title)
{
    private readonly List<ReportBlock> _blocks = [];

    public SectionBuilder Heading(string text) { _blocks.Add(new ReportHeading(text)); return this; }
    public SectionBuilder Paragraph(string text) { _blocks.Add(new ReportParagraph(text)); return this; }
    public SectionBuilder Banner(string text, ReportTone tone) { _blocks.Add(new ReportBanner(text, tone)); return this; }
    public SectionBuilder Block(ReportBlock block) { _blocks.Add(block); return this; }
    public SectionBuilder Pairs(params (string Label, ReportCell Value)[] items) { _blocks.Add(new ReportKeyValues(items)); return this; }
    public SectionBuilder Pairs(IEnumerable<(string Label, ReportCell Value)> items) { _blocks.Add(new ReportKeyValues(items.ToList())); return this; }

    public SectionBuilder Table(IReadOnlyList<string> columns, IEnumerable<IReadOnlyList<ReportCell>> rows, IReadOnlyList<float>? widths = null)
    {
        _blocks.Add(new ReportTable(columns, rows.ToList()) { Widths = widths });
        return this;
    }

    public ReportSection Build() => new(title, _blocks);
}
