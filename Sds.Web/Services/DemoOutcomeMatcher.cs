using System.Globalization;
using System.Text;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Deneme sağlayıcının soru–çıktı eşleştiricisi (gerçek yapay zekâ DEĞİL; Görev 27). Belirlenimci anahtar kelime benzerliği:
/// <list type="number">
/// <item>Metinler küçük harfe çevrilir (Türkçe), harf/rakam dışı karakterler ayırıcıdır; 3 harften kısa kelimeler ve
/// yaygın kelimeler (hangisidir, olarak, için…) atlanır. Türkçe ekler için kelimenin ilk 5 harfi "kök" sayılır
/// (sanallaştırma ~ sanal makine, konteyner ~ konteynerlerin, ölçeklenebilir ~ ölçekleme).</item>
/// <item>Soru kökleri: soru metni + doğru seçenek (yanlış seçenekler alınmaz; çeldiriciler yanlış ipucu verir).</item>
/// <item>Bir çıktının puanı = ortak köklerin ağırlık toplamı; kök ağırlığı = 1 / (o kökü içeren çıktı sayısı)
/// ("bulut" gibi birçok çıktıda geçen kelime daha az belirleyicidir).</item>
/// <item>En yüksek puan ≥ 1 → Birincil. İkinci çıktının puanı ≥ 1 ise İkincil (B %70 / İ %30). En yüksek iki puan eşitse
/// veya hiç ortak kavram yoksa öneri yok ("emin değil").</item>
/// </list>
/// Gerekçe: "Ortak kavramlar: ÖÇ1: hizmet, model · ÖÇ3: uygulama".
/// </summary>
public static class DemoOutcomeMatcher
{
    public const string ModelName = "demo-eslestirici";
    public const string ModelVersion = "1.0";
    public const int StemLength = 5;
    public const decimal MinScore = 1m;
    public const string NoSuggestion = "Öneri yok, elle eşleştirin.";

    private static readonly CultureInfo Turkish = new("tr-TR");

    // Yaygın kelimelerin kökleri (ilk 5 harf). Soru kalıpları ve bağlaçlar eşleşme sayılmaz.
    private static readonly HashSet<string> StopStems = new(StringComparer.Ordinal)
    {
        "hangi", "nedir", "denir", "veril", "olara", "olan", "için", "ile", "birde", "fazla", "temel", "neyi", "ifade", "eder",
        "daha", "kadar", "gibi", "aynı", "yeni", "her", "zaman", "ad", "bir", "iki", "kendi", "üzeri", "yerin", "sağla",
        "kulla", "olmas", "olduğ", "değil", "ve", "veya", "ya", "da", "de", "mi", "çok", "sayıd", "türü", "amacı", "açıkl",
        "karşı", "tasar", "uygun", "anlat", "belir", "tanım", "örnek", "seçen", "doğru", "yanlı", "soru", "puan", "görse"
    };

    /// <summary>Metindeki kelimeler (yazıldığı gibi) ve kökleri (küçük harf, ilk 5 harf), sırayla.</summary>
    public static List<(string Word, string Stem)> Tokens(string? text)
    {
        var result = new List<(string, string)>();
        var builder = new StringBuilder();
        void Flush()
        {
            if (builder.Length >= 3)
            {
                var word = builder.ToString();
                var lower = word.ToLower(Turkish);
                var stem = lower.Length > StemLength ? lower[..StemLength] : lower;
                if (!StopStems.Contains(stem))
                    result.Add((word, stem));
            }
            builder.Clear();
        }
        foreach (var c in text ?? string.Empty)
        {
            if (char.IsLetterOrDigit(c))
                builder.Append(c);
            else
                Flush();
        }
        Flush();
        return result;
    }

    public static List<AiOutcomeSuggestion> Suggest(AiOutcomeRequest request)
    {
        var outcomes = request.Outcomes.Select(o => (o.Code, Stems: Tokens(o.Text).Select(t => t.Stem).ToHashSet())).ToList();
        var frequency = outcomes.SelectMany(o => o.Stems).GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());
        return request.Questions.Select(q => SuggestOne(q, outcomes, frequency)).ToList();
    }

    private static AiOutcomeSuggestion SuggestOne(
        AiOutcomeQuestion question, List<(string Code, HashSet<string> Stems)> outcomes, Dictionary<string, int> frequency)
    {
        if (string.IsNullOrWhiteSpace(question.Text) || question.Text.Trim() == AiTextMarkers.Image)
            return new AiOutcomeSuggestion(question.QuestionNo, [], null, $"Soru metni okunamadı. {NoSuggestion}");
        if (outcomes.Count == 0)
            return new AiOutcomeSuggestion(question.QuestionNo, [], null, $"Dersin öğrenme çıktısı yok. {NoSuggestion}");

        var tokens = Tokens(question.Text);
        foreach (var letter in (question.CorrectAnswer ?? string.Empty).ToUpperInvariant())
        {
            var index = "ABCDE".IndexOf(letter);
            if (index >= 0 && index < question.Options.Count)
                tokens.AddRange(Tokens(question.Options[index]));
        }
        var words = tokens.GroupBy(t => t.Stem).ToDictionary(g => g.Key, g => g.First().Word);

        var scored = outcomes
            .Select((o, order) =>
            {
                var shared = words.Keys.Where(o.Stems.Contains).ToList();
                return (o.Code, Order: order, Score: shared.Sum(s => 1m / frequency[s]),
                    Words: shared.Select(s => words[s]).ToList());
            })
            .OrderByDescending(s => s.Score).ThenBy(s => s.Order)
            .ToList();

        var best = scored[0];
        if (best.Score < MinScore)
            return new AiOutcomeSuggestion(question.QuestionNo, [], null, $"Çıktılarla belirgin ortak kavram bulunamadı. {NoSuggestion}");
        if (scored.Count > 1 && scored[1].Score == best.Score)
            return new AiOutcomeSuggestion(question.QuestionNo, [], null,
                $"{best.Code} ve {scored[1].Code} eşit benzerlikte; emin değil. {NoSuggestion}");

        var second = scored.Count > 1 && scored[1].Score >= MinScore ? scored[1] : default;
        var matches = second.Code is null
            ? new List<AiOutcomeMatch> { new(best.Code, OutcomeLinkRole.Birincil, OutcomeWeights.Total) }
            : [new(best.Code, OutcomeLinkRole.Birincil, OutcomeWeights.DefaultPrimary),
               new(second.Code, OutcomeLinkRole.Ikincil, OutcomeWeights.DefaultSecondaryTotal)];
        var rationale = "Ortak kavramlar: " + string.Join(" · ",
            new[] { best, second }.Where(s => s.Code is not null).Select(s => $"{s.Code}: {string.Join(", ", s.Words)}"));
        return new AiOutcomeSuggestion(question.QuestionNo, matches, rationale, null);
    }
}
