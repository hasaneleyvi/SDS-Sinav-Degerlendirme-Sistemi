namespace Sds.Web.Services;

/// <summary>
/// Görev 43-A: deneme (kurallı, gerçek yapay zekâ DEĞİL) kitapçık eşleştirici. Belirlenimcidir:
/// 1) Soru: metin normalleştirilir (<see cref="QuestionBankKeys.Normalize"/>); aynı metin → eşleşme. Aynı metin yoksa kelime
///    benzerliği (Jaccard) ≥ %60 ve ikinci adaydan açıkça yüksekse eşleşir; aksi hâlde öneri yok ("elle eşleştirin").
///    Aynı A sorusuna iki soru düşerse ikisi de önerilmez.
/// 2) Şık: her seçenek metni A sorusunun seçenekleriyle normalleştirilmiş metinle eşleştirilir; birebir (5/5) eşleşmezse şık önerisi
///    yapılmaz ve not yazılır (soru önerisi kalır, şıklar "aynı" kabul edilmez — öğretim elemanı kontrol eder).
/// </summary>
public static class DemoBookletMatcher
{
    public const string ModelName = "demo-kitapcik-eslestirici";
    public const string ModelVersion = "1.0";
    public const double MinSimilarity = 0.6;
    public const string NoSuggestion = "Eşleşen soru bulunamadı; elle eşleştirin.";
    public const string OptionsUnmatched = "Şıklar metinle eşleştirilemedi; şık sırasını elle kontrol edin.";

    public static AiBookletMapResult Suggest(AiBookletMapRequest request)
    {
        var main = request.MainQuestions.Where(q => !string.IsNullOrWhiteSpace(QuestionBankKeys.Normalize(q.Text))).ToList();
        var mainKeys = main.ToDictionary(q => q.QuestionNo, q => QuestionBankKeys.Normalize(q.Text));
        var candidates = new List<(AiBookletQuestion Question, AiBookletQuestion? Main, string? Note)>();

        foreach (var q in request.Questions.OrderBy(q => q.QuestionNo))
        {
            var key = QuestionBankKeys.Normalize(q.Text);
            if (key.Length == 0)
            {
                candidates.Add((q, null, "Soru metni okunamadı; elle eşleştirin."));
                continue;
            }
            var exact = main.Where(m => mainKeys[m.QuestionNo] == key).ToList();
            if (exact.Count == 1)
            {
                candidates.Add((q, exact[0], null));
                continue;
            }
            var scored = main.Select(m => (m, s: Similarity(key, mainKeys[m.QuestionNo]))).OrderByDescending(x => x.s).ToList();
            if (scored.Count > 0 && scored[0].s >= MinSimilarity && (scored.Count == 1 || scored[0].s - scored[1].s >= 0.15))
                candidates.Add((q, scored[0].m, $"Metin birebir aynı değil (benzerlik %{Math.Round(scored[0].s * 100)}); kontrol edin."));
            else
                candidates.Add((q, null, NoSuggestion));
        }

        // Aynı A sorusuna birden fazla soru düştüyse hiçbiri önerilmez
        var duplicates = candidates.Where(c => c.Main is not null).GroupBy(c => c.Main!.QuestionNo).Where(g => g.Count() > 1)
            .Select(g => g.Key).ToHashSet();

        var matches = candidates.Select(c =>
        {
            if (c.Main is null)
                return new AiBookletMatch(c.Question.QuestionNo, null, null, c.Note);
            if (duplicates.Contains(c.Main.QuestionNo))
                return new AiBookletMatch(c.Question.QuestionNo, null, null, $"A{c.Main.QuestionNo} birden fazla soruyla eşleşti; elle eşleştirin.");
            var (optionMap, optionNote) = MatchOptions(c.Question, c.Main);
            var note = string.Join(" ", new[] { c.Note, optionNote }.Where(n => n is not null));
            return new AiBookletMatch(c.Question.QuestionNo, c.Main.QuestionNo, optionMap, note.Length == 0 ? null : note);
        }).ToList();
        return new AiBookletMapResult(ModelName, ModelVersion, matches);
    }

    /// <summary>Şık eşlemesi: bu sorunun i. seçeneği = A sorusunun hangi seçeneği. Birebir eşleşmezse (null, not).</summary>
    public static (string? Map, string? Note) MatchOptions(AiBookletQuestion question, AiBookletQuestion main)
    {
        var mainOptions = main.Options.Select(o => QuestionBankKeys.Normalize(o)).ToList();
        // Seçenekler metinle ayırt edilemiyorsa (görsel, "-" vb.) şık sırası tahmin edilmez
        if (mainOptions.Where(o => o.Length > 0).Distinct().Count() < 2)
            return (null, OptionsUnmatched);
        var result = new char[BookletOptions.Letters.Length];
        var used = new HashSet<int>();
        for (var i = 0; i < result.Length; i++)
        {
            var text = i < question.Options.Count ? QuestionBankKeys.Normalize(question.Options[i]) : string.Empty;
            // Boş seçenek (4 şıklı soru) sadece aynı yerdeki boş seçenekle eşleşir
            var index = text.Length == 0
                ? (i < mainOptions.Count && mainOptions[i].Length == 0 ? i : -1)
                : mainOptions.FindIndex(m => m == text);
            if (index < 0 || index >= result.Length || !used.Add(index))
                return (null, OptionsUnmatched);
            result[i] = BookletOptions.Letters[index];
        }
        var (map, _) = BookletOptions.Normalize(new string(result));
        return (map, null);
    }

    // Kelime kümesi benzerliği (Jaccard)
    private static double Similarity(string a, string b)
    {
        var x = a.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var y = b.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        if (x.Count == 0 || y.Count == 0)
            return 0;
        return (double)x.Intersect(y).Count() / x.Union(y).Count();
    }
}
