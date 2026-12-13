using System.Globalization;
using System.Text.RegularExpressions;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Yapay zekâya giden metindeki işaretler (metin çıkarılırken eklenir).</summary>
public static class AiTextMarkers
{
    /// <summary>Görselin metindeki yeri: görselin içeriği okunmaz, sadece "burada görsel var" bilgisi gider.</summary>
    public const string Image = "[GÖRSEL]";
}

/// <summary>Yapay zekâ isteklerinin amacı (AiRequestLog.Purpose).</summary>
public static class AiPurposes
{
    public const string AnswerKeyParsing = "Cevap anahtarı ayrıştırma";
    public const string OutcomeMatching = "Soru–çıktı eşleştirme";
    public const string Improvement = "İyileştirme önerisi";
    public const string BookletMatching = "Kitapçık eşleştirme";
    public const string ExamEvaluation = "Sınav değerlendirmesi taslağı";
}

/// <summary>Eşleştirilecek soru (KİMLİKSİZLEŞTİRİLMİŞ metin). Options A–E; CorrectAnswer: onaylı (yoksa önerilen) cevap, örn. "C".</summary>
public record AiOutcomeQuestion(int QuestionNo, string Text, IReadOnlyList<string?> Options, string? CorrectAnswer = null);

/// <summary>Dersin öğrenme çıktısı: Code ekrandaki etiket ("ÖÇ2"); veritabanı kimliği sağlayıcıya gitmez.</summary>
public record AiOutcomeDefinition(string Code, string Text);

/// <summary>Soru–çıktı eşleştirme isteği (Görev 27, Yönerge §3 adım 5).</summary>
public record AiOutcomeRequest(IReadOnlyList<AiOutcomeQuestion> Questions, IReadOnlyList<AiOutcomeDefinition> Outcomes);

/// <summary>Önerilen bir çıktı: kod, rol ve ağırlık (%).</summary>
public record AiOutcomeMatch(string OutcomeCode, OutcomeLinkRole Role, int WeightPercent);

/// <summary>Bir sorunun önerisi. Matches boşsa öneri yok (Note nedenini yazar); emin olmadığı soruda sağlayıcı öneri vermez.</summary>
public record AiOutcomeSuggestion(int QuestionNo, IReadOnlyList<AiOutcomeMatch> Matches, string? Rationale, string? Note);

public record AiOutcomeResult(string ModelName, string ModelVersion, IReadOnlyList<AiOutcomeSuggestion> Suggestions);

/// <summary>Cevap anahtarı ayrıştırma isteği. Text: KİMLİKSİZLEŞTİRİLMİŞ soru dosyası metni (<see cref="Anonymizer"/>).</summary>
public record AiAnswerKeyRequest(string Text, int QuestionCount, bool AllowMultipleCorrect = false);

/// <summary>
/// Ayrıştırılan bir soru. Options: A–E sırasıyla (okunamayan seçenek null). SuggestedAnswer: "C" / "AC"; okunamadıysa null.
/// Points: dosyada yazan puan (yoksa null).
/// </summary>
public record AiParsedQuestion(
    int QuestionNo, string Text, IReadOnlyList<string?> Options, string? SuggestedAnswer, decimal? Points,
    AiParseStatus Status, string? Note);

/// <summary>Ayrıştırma sonucu: her sonuç modeli ve sürümünü döndürür (Yönerge §4: model ve sürüm kaydedilir).</summary>
public record AiAnswerKeyResult(string ModelName, string ModelVersion, IReadOnlyList<AiParsedQuestion> Questions);

/// <summary>Görev 43-A: kitapçık sorusu (KİMLİKSİZLEŞTİRİLMİŞ metin + A–E seçenekleri).</summary>
public record AiBookletQuestion(int QuestionNo, string Text, IReadOnlyList<string?> Options);

/// <summary>Görev 43-A: ana (A) kitapçık ile bir diğer kitapçığın soru + şık eşleştirme isteği.</summary>
public record AiBookletMapRequest(string Booklet, IReadOnlyList<AiBookletQuestion> MainQuestions, IReadOnlyList<AiBookletQuestion> Questions);

/// <summary>
/// Görev 43-A: bir kitapçık sorusunun önerilen karşılığı. AQuestionNo null = öneri yok (Note nedeni). OptionMap: 5 harf, i. karakter =
/// bu kitapçıktaki "ABCDE"[i] şıkkının A kitapçığındaki karşılığı (null = şıklar aynı veya eşleştirilemedi; Note yazar).
/// </summary>
public record AiBookletMatch(int QuestionNo, int? AQuestionNo, string? OptionMap, string? Note);

public record AiBookletMapResult(string ModelName, string ModelVersion, IReadOnlyList<AiBookletMatch> Matches);

/// <summary>
/// Görev 43-C (madde 10): sınavın genel değerlendirmesi taslağı isteği. Data: Sınav Başarı Analiz Raporu'nun TOPLU sayıları (iyileştirme önerisiyle
/// aynı istek, öğrenci kimliği yok); AcceptedImprovements: öğretim elemanının kabul ettiği iyileştirme önerileri (geçerli metin).
/// </summary>
public record AiEvaluationRequest(AiImprovementRequest Data, IReadOnlyList<string> AcceptedImprovements);

/// <summary>Değerlendirme taslağının bir bölümü (başlık → metin) veya bir sorunun kısa değerlendirmesi (Heading = "S7").</summary>
public record AiEvaluationSection(string Heading, string Text);

/// <summary>Taslak: başlıklara göre bölümler + soru bazlı kısa değerlendirmeler. Sadece ÖNERİ: öğretim elemanı düzenler / siler / yeniden yazar.</summary>
public record AiEvaluationResult(string ModelName, string ModelVersion, IReadOnlyList<AiEvaluationSection> Sections,
    IReadOnlyList<AiEvaluationSection> QuestionNotes);

/// <summary>Sağlayıcı hatası (bağlantı, kota, biçim). Mesaj kullanıcıya gösterilebilir (Türkçe).</summary>
public class AiException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Yapay zekâ sağlayıcısı (Yönerge §3 adım 2, §4). Gerçek sağlayıcı henüz belli değil (anahtar ~28-11-2026); şimdilik
/// <see cref="DemoAiService"/>. Gerçek sağlayıcı gelince sadece bu arayüzü uygulayan yeni bir sınıf yazılır ve appsettings
/// "Ai:Provider" değiştirilir (<see cref="IBolognaService"/> ile aynı yaklaşım). Sağlayıcı SADECE öneri üretir: veritabanına
/// yazmaz, kimliksizleştirme ve kayıt <see cref="AiAnswerKeyService"/>'tedir. Okuyamadığı kısmı uydurmaz: cevabı null bırakır.
/// </summary>
public interface IAiService
{
    /// <summary>Sağlayıcı adı (appsettings "Ai:Provider"), örn. "Demo".</summary>
    string ProviderName { get; }

    /// <summary>Soru dosyası metninden soru no, metin, seçenekler, cevap ve puanları ayrıştırır. Hata: <see cref="AiException"/>.</summary>
    Task<AiAnswerKeyResult> ParseAnswerKeyAsync(AiAnswerKeyRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Her soru için birincil (ve varsa ikincil) öğrenme çıktısı + gerekçe önerir (Görev 27). Sadece ÖNERİ: kaydetmez;
    /// öğretim elemanı kabul eder, düzenler veya siler. Emin olmadığı soruda öneri vermez. Hata: <see cref="AiException"/>.
    /// </summary>
    Task<AiOutcomeResult> SuggestOutcomesAsync(AiOutcomeRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sınavın TOPLU istatistiklerinden iyileştirme önerileri (Görev 28, Yönerge §4). Her öneri kanıtıyla (soru, oran, şık, çıktı, eşik)
    /// döner; sunucu kanıtı analizle doğrular (Kabul Kriteri 8). Sadece ÖNERİ: hiçbir notu değiştirmez. Hata: <see cref="AiException"/>.
    /// </summary>
    Task<AiImprovementResult> SuggestImprovementsAsync(AiImprovementRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Görev 43-A: kitapçıklar arası soru + şık eşleştirmesi önerir (soru ve seçenek metinlerinden). Sadece ÖNERİ: ekrana gelir, öğretim
    /// elemanı "Kaydet" ile onaylamadan yazılmaz. Varsayılan uygulama kurallı deneme eşleştiricidir (<see cref="DemoBookletMatcher"/>).
    /// </summary>
    Task<AiBookletMapResult> SuggestBookletMapAsync(AiBookletMapRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(DemoBookletMatcher.Suggest(request));
    }

    /// <summary>
    /// Görev 43-C: sınavın genel değerlendirmesi taslağı (genel başarı, zorlanılan sorular, başarılı ÖÇ'ler, eksik kazanımlar, iyileştirme
    /// önerileri + soru bazlı kısa değerlendirme). Sadece toplu sayılar gider. Varsayılan: kurallı deneme yazıcı (<see cref="DemoEvaluationWriter"/>).
    /// </summary>
    Task<AiEvaluationResult> DraftExamEvaluationAsync(AiEvaluationRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(DemoEvaluationWriter.Write(request));
    }
}

/// <summary>appsettings → "Ai" bölümü.</summary>
public sealed record AiSettings(string Provider)
{
    public const string SectionName = "Ai";
    public const string DemoProvider = "Demo";

    public static AiSettings FromConfiguration(IConfiguration configuration)
    {
        var provider = configuration.GetSection(SectionName)["Provider"];
        return new AiSettings(string.IsNullOrWhiteSpace(provider) ? DemoProvider : provider);
    }
}

/// <summary>
/// Deneme sağlayıcı (gerçek yapay zekâ DEĞİL): kurala dayalı, belirlenimci ayrıştırıcı. Beklenen metin biçimi:
/// "7. Soru metni (4 puan)" · "A) seçenek" (satır başında; aynı satırda birden çok "B) …" olabilir) · "Cevap: C".
/// Görsel, metin çıkarılırken <see cref="AiTextMarkers.Image"/> ile işaretlenir; görsel OKUNMAZ.
/// Kurallar: metni ve seçeneği olmayan soru → Okunamadı (cevap boş); "Cevap" satırı yok → Okunamadı; birden fazla harf,
/// "veya"/"ya da"/"?" → Düşük güven (ilk harf önerilir); eksik seçenek → Düşük güven.
/// </summary>
public class DemoAiService : IAiService
{
    public const string ModelName = "demo-ayristirici";
    public const string ModelVersion = "1.0";
    private const string Letters = "ABCDE";

    private static readonly CultureInfo Turkish = new("tr-TR");
    private static readonly Regex QuestionStart = new(@"^\s*(?:Soru\s*)?(\d{1,3})\s*[.)]\s*(.*)$", RegexOptions.IgnoreCase);
    private static readonly Regex OptionStart = new(@"^\s*([A-Ea-e])\s*[).]\s*(.*)$");
    private static readonly Regex InlineOption = new(@"\s([A-E])\)\s");
    private static readonly Regex AnswerLine = new(@"^\s*(?:Doğru\s+)?Cevap\s*[:：]\s*(.*)$", RegexOptions.IgnoreCase);
    private static readonly Regex PointsInText = new(@"\(\s*(\d+(?:[.,]\d+)?)\s*puan\s*\)", RegexOptions.IgnoreCase);
    private static readonly Regex PointsLine = new(@"^\s*Puan\s*[:：]\s*(\d+(?:[.,]\d+)?)\s*$", RegexOptions.IgnoreCase);
    private static readonly Regex AnswerLetter = new(@"(?<!\p{L})[A-E](?!\p{L})");
    private static readonly Regex Uncertain = new(@"\?|(?<!\p{L})(veya|ya\s*da|yahut)(?!\p{L})", RegexOptions.IgnoreCase);

    public string ProviderName => AiSettings.DemoProvider;

    public Task<AiAnswerKeyResult> ParseAnswerKeyAsync(AiAnswerKeyRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var questions = Split(request.Text).Select(b => Interpret(b, request.AllowMultipleCorrect)).ToList();
        return Task.FromResult(new AiAnswerKeyResult(ModelName, ModelVersion, questions));
    }

    /// <summary>Soru–çıktı eşleştirme: anahtar kelime benzerliği (<see cref="DemoOutcomeMatcher"/>), belirlenimci.</summary>
    public Task<AiOutcomeResult> SuggestOutcomesAsync(AiOutcomeRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new AiOutcomeResult(DemoOutcomeMatcher.ModelName, DemoOutcomeMatcher.ModelVersion,
            DemoOutcomeMatcher.Suggest(request)));
    }

    /// <summary>İyileştirme önerisi: <see cref="ImprovementRules"/> eşikleriyle kurallı (<see cref="DemoImprovementAdvisor"/>), belirlenimci.</summary>
    public Task<AiImprovementResult> SuggestImprovementsAsync(AiImprovementRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new AiImprovementResult(DemoImprovementAdvisor.ModelName, DemoImprovementAdvisor.ModelVersion,
            DemoImprovementAdvisor.Suggest(request)));
    }

    private sealed class Block
    {
        public int No { get; init; }
        public List<string> TextLines { get; } = [];
        public string?[] Options { get; } = new string?[5];
        public int LastOption { get; set; } = -1;
        public string? AnswerText { get; set; }
        public decimal? Points { get; set; }
        public bool HasImage { get; set; }
    }

    // Satırları soru bloklarına ayırır; ilk sorudan önceki satırlar (başlık) atlanır
    private static List<Block> Split(string text)
    {
        var blocks = new List<Block>();
        Block? current = null;
        foreach (var rawLine in (text ?? string.Empty).Replace("\r", string.Empty).Split('\n'))
        {
            var line = rawLine;
            if (line.Contains(AiTextMarkers.Image))
            {
                if (current is not null) current.HasImage = true;
                line = line.Replace(AiTextMarkers.Image, " ");
            }
            if (string.IsNullOrWhiteSpace(line))
                continue;

            // Yeni soru: numara bir öncekinden büyük olmalı (başlıktaki "1." gibi sayılar sırayı bozmasın)
            var start = QuestionStart.Match(line);
            if (start.Success && int.TryParse(start.Groups[1].Value, out var no) && no > (current?.No ?? 0) && no <= 500)
            {
                current = new Block { No = no, HasImage = rawLine.Contains(AiTextMarkers.Image) };
                blocks.Add(current);
                AddText(current, start.Groups[2].Value);
                continue;
            }
            if (current is null)
                continue;

            var answer = AnswerLine.Match(line);
            if (answer.Success)
            {
                current.AnswerText = answer.Groups[1].Value.Trim();
                continue;
            }
            var points = PointsLine.Match(line);
            if (points.Success)
            {
                current.Points = ParseDecimal(points.Groups[1].Value);
                continue;
            }
            var option = OptionStart.Match(line);
            if (option.Success)
            {
                AddOptions(current, char.ToUpperInvariant(option.Groups[1].Value[0]), option.Groups[2].Value);
                continue;
            }
            // Seçeneklerden sonra gelen satır son seçeneğin devamıdır; önce gelen satır soru metnidir
            if (current.LastOption >= 0)
                current.Options[current.LastOption] = $"{current.Options[current.LastOption]} {line.Trim()}".Trim();
            else
                AddText(current, line);
        }
        return blocks;
    }

    private static void AddText(Block block, string line)
    {
        var points = PointsInText.Match(line);
        if (points.Success)
        {
            block.Points ??= ParseDecimal(points.Groups[1].Value);
            line = PointsInText.Replace(line, " ");
        }
        if (!string.IsNullOrWhiteSpace(line))
            block.TextLines.Add(line.Trim());
    }

    // "A) bir   B) iki" → A ve B
    private static void AddOptions(Block block, char first, string rest)
    {
        var parts = new List<(char Letter, string Text)>();
        var letter = first;
        var remaining = " " + rest + " ";
        while (true)
        {
            var next = InlineOption.Match(remaining);
            if (!next.Success)
            {
                parts.Add((letter, remaining.Trim()));
                break;
            }
            parts.Add((letter, remaining[..next.Index].Trim()));
            letter = next.Groups[1].Value[0];
            remaining = " " + remaining[(next.Index + next.Length)..];
        }
        foreach (var (l, t) in parts)
        {
            var index = Letters.IndexOf(l);
            block.Options[index] = t.Length == 0 ? null : t;
            block.LastOption = index;
        }
    }

    private static AiParsedQuestion Interpret(Block block, bool allowMultiple)
    {
        var text = string.Join(" ", block.TextLines).Trim();
        // "(4" ve "puan)" iki satıra bölünmüş olabilir (PDF satır kaydırma): birleşik metinde de aranır
        var points = PointsInText.Match(text);
        if (points.Success)
        {
            block.Points ??= ParseDecimal(points.Groups[1].Value);
            text = Regex.Replace(PointsInText.Replace(text, " "), @"\s+", " ").Trim();
        }
        var optionCount = block.Options.Count(o => o is not null);
        var letters = block.AnswerText is null
            ? []
            : AnswerLetter.Matches(block.AnswerText.ToUpper(Turkish)).Select(m => m.Value[0]).Distinct().ToList();
        var uncertain = block.AnswerText is not null && Uncertain.IsMatch(block.AnswerText);

        AiParsedQuestion Result(string? answer, AiParseStatus status, string? note) =>
            new(block.No, text, block.Options.ToList(), answer, block.Points, status, note);

        // Okunamayan kısım uydurulmaz: cevap boş
        if (text.Length == 0 && optionCount == 0)
            return Result(null, AiParseStatus.Okunamadi, block.HasImage
                ? "Soru sadece görselden oluşuyor; metin ve cevap okunamadı."
                : "Soru metni okunamadı.");
        if (letters.Count == 0)
            return Result(null, AiParseStatus.Okunamadi, "Dosyada bu sorunun cevabı bulunamadı.");

        if (uncertain || (letters.Count > 1 && !allowMultiple))
            return Result(letters[0].ToString(), AiParseStatus.DusukGuven,
                $"Cevap belirsiz (\"{block.AnswerText}\"); ilk işaret ({letters[0]}) önerildi, kontrol edin.");

        var answer = new string(letters.OrderBy(c => c).ToArray());
        if (text.Length == 0)
            return Result(answer, AiParseStatus.DusukGuven, "Soru metni okunamadı; seçenekler ve cevap okundu.");
        if (optionCount < Letters.Length)
            return Result(answer, AiParseStatus.DusukGuven, $"Seçenek eksik ({optionCount}/{Letters.Length} okundu).");
        return Result(answer, AiParseStatus.Okundu, block.HasImage ? "Soruda görsel var (görsel okunmadı)." : null);
    }

    private static decimal? ParseDecimal(string value) =>
        decimal.TryParse(value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
}
