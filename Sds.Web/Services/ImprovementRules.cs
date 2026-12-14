using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

// ---------- Yapay zekâya giden veri: SADECE toplu istatistik (öğrenci adı / numarası / tek tek cevap YOK) ----------

/// <summary>Bir şıkkın seçilme yüzdesi (A'ya göre birleştirilmiş Şık Dağılımı ile aynı).</summary>
public record AiOptionShare(char Option, decimal Percent, bool IsCorrect);

/// <summary>
/// Bir sorunun toplu istatistiği (Sınav Başarı Analiz Raporu ile aynı sayılar). Label: ekrandaki etiket ("S7"; karmada açık uçlu "S26").
/// SuccessRate: Soru Bazlı Başarı; Options/BlankPercent: Şık Dağılımı (açık uçluda boş); Discrimination: ayırt edicilik D.
/// OutcomeCodes: soruyu ölçen çıktılar ("ÖÇ1").
/// </summary>
/// <param name="PreviousRate">Görev 32: soru bankasında aynı sorunun önceki sınavlardaki başarı ortalaması (yoksa null; <see cref="RepeatTrend"/>).</param>
/// <param name="PreviousCount">Önceki ortalamaya giren kullanım sayısı.</param>
public record AiImprovementQuestion(
    int QuestionNo, string Label, bool IsOpen, bool IsCancelled, decimal? SuccessRate, string? Difficulty, decimal? Discrimination,
    string? CorrectAnswers, IReadOnlyList<AiOptionShare> Options, decimal? BlankPercent, IReadOnlyList<string> OutcomeCodes,
    decimal? PreviousRate = null, int PreviousCount = 0);

/// <summary>Bir çıktının sınavdaki sonucu (rapordaki Öğrenme Çıktıları tablosu). SuccessRate: başarılı / ölçülen öğrenci (%).</summary>
public record AiImprovementOutcome(
    string Code, string Text, string Status, decimal? SuccessRate, int Successful, int Total, IReadOnlyList<int> QuestionNos);

/// <summary>İyileştirme önerisi isteği (Görev 28). OutcomeThresholdPercent: öğrencinin çıktıyı başarmış sayılma eşiği.
/// RepeatDropThresholdPoints (Görev 32): tekrarlanan soruda belirgin düşüş eşiği (puan, Notlandırma Kuralları).</summary>
public record AiImprovementRequest(
    string ExamName, string Format, int Participants, decimal Mean, decimal Median, decimal StdDev, decimal PassRate,
    int OutcomeThresholdPercent, IReadOnlyList<AiImprovementQuestion> Questions, IReadOnlyList<AiImprovementOutcome> Outcomes,
    int RepeatDropThresholdPoints = RepeatTrends.DefaultDropThresholdPoints);

/// <summary>
/// Önerinin kanıtı: öneri metnindeki her sayı buradan gelmeli ve sunucuda analizle karşılaştırılır (Kabul Kriteri 8).
/// Threshold: önerinin dayandığı kural eşiği (yüzde veya ayırt edicilikte D).
/// </summary>
public record ImprovementEvidence
{
    public int? QuestionNo { get; init; }
    public string? QuestionLabel { get; init; }
    public decimal? QuestionRate { get; init; }
    public char? Option { get; init; }
    public decimal? OptionPercent { get; init; }
    public string? CorrectAnswers { get; init; }
    public decimal? CorrectPercent { get; init; }
    public decimal? Discrimination { get; init; }
    public string? OutcomeCode { get; init; }
    public decimal? OutcomeRate { get; init; }
    public int? OutcomeSuccessful { get; init; }
    public int? OutcomeTotal { get; init; }
    public decimal? Threshold { get; init; }
    /// <summary>Görev 32: tekrarlanan sorunun önceki başarı ortalaması (%) ve düşüş (puan = önceki − bu sınav).</summary>
    public decimal? PreviousRate { get; init; }
    public decimal? Drop { get; init; }
    public IReadOnlyList<int> RelatedQuestions { get; init; } = [];
    public IReadOnlyList<string> RelatedOutcomes { get; init; } = [];
}

/// <summary>Sağlayıcının bir önerisi.</summary>
public record AiImprovementItem(ImprovementKind Kind, ImprovementPriority Priority, string Text, string Rationale, ImprovementEvidence Evidence);

public record AiImprovementResult(string ModelName, string ModelVersion, IReadOnlyList<AiImprovementItem> Items);

/// <summary>
/// İyileştirme önerisi kuralları, eşikleri (ayar sabitleri) ve biçimleri — Görev 28. Demo sağlayıcı (<see cref="DemoImprovementAdvisor"/>)
/// bu eşiklerle öneri üretir; doğrulama (<see cref="ImprovementVerifier"/>) sağlayıcıdan bağımsızdır.
/// Eşikler BİZİM EKLEME (yönerge sayı vermiyor); hoca farklı isterse sadece bu sabitler değişir.
/// </summary>
public static class ImprovementRules
{
    /// <summary>
    /// Görev 51-A: çıktı başarı oranı (başarılı öğrenci / ölçülen) bu yüzdenin altındaysa "çıktıya daha fazla süre" önerilir. Sabit DEĞİL:
    /// Notlandırma Kuralları'ndaki "Öğrenme Çıktısı Başarı Eşiği" (ÖÇ tablosuyla aynı ayar; istekte <see cref="AiImprovementRequest.OutcomeThresholdPercent"/>).
    /// Önceden ayrı bir sabit %70 vardı (ÖÇ tablosu %50 derken öneri "hedef %70" diyordu).
    /// </summary>
    public static decimal OutcomeTarget(AiImprovementRequest request) => request.OutcomeThresholdPercent;
    /// <summary>Soru başarısı bunun altındaysa "konu tekrarı / örnek çözüm" (öncelik Yüksek).</summary>
    public const decimal QuestionLowRate = 40m;
    /// <summary>Soru başarısı bunun altındaysa (yarıdan azı) "konu tekrarı" (öncelik Orta).</summary>
    public const decimal QuestionWeakRate = 50m;
    /// <summary>Bir yanlış şıkkı seçenlerin oranı en az bu yüzdeyse (veya doğru şıkkın oranına eşit/fazlaysa) "çeldiriciyi inceleyin".</summary>
    public const decimal DistractorPercent = 20m;
    /// <summary>Ayırt edicilik bunun altındaysa "soruyu gözden geçirin" (negatifse öncelik Yüksek).</summary>
    public const decimal DiscriminationLow = ItemDiscrimination.WeakBelow;

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Yüzde biçimi: ekrandaki ile aynı ("%47,4").</summary>
    public static string Percent(decimal value) => "%" + value.ToString("0.#", Tr);

    /// <summary>Ayırt edicilik biçimi: ekrandaki ile aynı ("-0,10").</summary>
    public static string Discrimination(decimal value) => value.ToString("0.00", Tr);

    public static string KindName(ImprovementKind kind) => kind switch
    {
        ImprovementKind.CiktiDusuk => "Çıktı başarısı düşük",
        ImprovementKind.SoruDusuk => "Soru başarısı düşük",
        ImprovementKind.Celdirici => "Çeldirici / soru ifadesi",
        ImprovementKind.TekrarDusus => "Tekrarlanan soru başarısı düştü",
        _ => "Ayırt edicilik düşük"
    };

    /// <summary>Düşüş/puan biçimi: "15,8".</summary>
    public static string PointsText(decimal value) => value.ToString("0.#", Tr);

    public static string PriorityName(ImprovementPriority priority) => priority switch
    {
        ImprovementPriority.Yuksek => "Yüksek",
        ImprovementPriority.Orta => "Orta",
        _ => "Düşük"
    };

    public static string StatusName(ImprovementSuggestionStatus status) => status switch
    {
        ImprovementSuggestionStatus.Bekliyor => "Karar bekliyor",
        ImprovementSuggestionStatus.Kabul => "Kabul edildi",
        ImprovementSuggestionStatus.Duzenlendi => "Düzenlendi",
        _ => "Reddedildi"
    };

    /// <summary>Kanıtın okunur özeti, örn. "S9 · B şıkkı %23,7 · doğru D %60,5 · eşik %20".</summary>
    public static string EvidenceSummary(ImprovementEvidence e)
    {
        var parts = new List<string>();
        if (e.PreviousRate is decimal prev && e.QuestionLabel is { } label && e.QuestionRate is decimal now)
        {
            // Görev 32: "S4 önceki %81,6 → bu sınav %65,8 · düşüş 15,8 puan · eşik 10 puan"
            parts.Add($"{label} önceki {Percent(prev)} → bu sınav {Percent(now)}");
            if (e.Drop is decimal drop)
                parts.Add($"düşüş {PointsText(drop)} puan");
            if (e.RelatedOutcomes.Count > 0)
                parts.Add("ilgili çıktı: " + string.Join(", ", e.RelatedOutcomes));
            if (e.Threshold is decimal th)
                parts.Add($"eşik {PointsText(th)} puan");
            return string.Join(" · ", parts);
        }
        if (e.QuestionLabel is { } q)
            parts.Add(q + (e.QuestionRate is decimal r ? $" başarı {Percent(r)}" : string.Empty));
        if (e.Option is char o && e.OptionPercent is decimal op)
            parts.Add($"{o} şıkkı {Percent(op)}" + (e.CorrectAnswers is { } c && e.CorrectPercent is decimal cp ? $" (doğru {c}: {Percent(cp)})" : string.Empty));
        if (e.Discrimination is decimal d)
            parts.Add($"D = {Discrimination(d)}");
        if (e.OutcomeCode is { } code)
            parts.Add(code + (e.OutcomeRate is decimal or ? $" {Percent(or)} ({e.OutcomeSuccessful}/{e.OutcomeTotal})" : string.Empty));
        if (e.RelatedOutcomes.Count > 0 && e.OutcomeCode is null)
            parts.Add("ilgili çıktı: " + string.Join(", ", e.RelatedOutcomes));
        if (e.RelatedQuestions.Count > 0)
            parts.Add("sorular: " + string.Join(", ", e.RelatedQuestions.Select(n => $"S{n}")));
        if (e.Threshold is decimal t)
            parts.Add("eşik " + (e.Discrimination is not null ? Discrimination(t) : Percent(t)));
        return string.Join(" · ", parts);
    }

    public static string Serialize(ImprovementEvidence evidence) => JsonSerializer.Serialize(evidence);

    public static ImprovementEvidence Deserialize(string? json)
    {
        try
        {
            return string.IsNullOrWhiteSpace(json) ? new ImprovementEvidence() : JsonSerializer.Deserialize<ImprovementEvidence>(json) ?? new ImprovementEvidence();
        }
        catch (JsonException)
        {
            return new ImprovementEvidence();
        }
    }

    /// <summary>
    /// Analiz verisinin özeti (SHA-256, sadece SAYILAR; metinler hariç). Önerinin üretildiği andaki özet farklıysa (ör. not düzeltmesi,
    /// cevap anahtarı değişikliği, çıktı eşleştirmesi) öneri "Güncel değil — veriler değişti" olur.
    /// </summary>
    public static string Fingerprint(AiImprovementRequest request)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{request.Participants}|{request.Mean}|{request.Median}|{request.StdDev}|{request.PassRate}|{request.OutcomeThresholdPercent}\n");
        foreach (var q in request.Questions)
        {
            text.Append(CultureInfo.InvariantCulture, $"Q{q.QuestionNo}|{q.IsCancelled}|{q.SuccessRate}|{q.Discrimination}|{q.CorrectAnswers}|{q.BlankPercent}|");
            text.Append(string.Join(",", q.Options.Select(o => string.Create(CultureInfo.InvariantCulture, $"{o.Option}{o.Percent}{(o.IsCorrect ? "*" : "")}"))));
            text.Append('|').Append(string.Join(",", q.OutcomeCodes));
            // Görev 32: önceki başarı sadece varsa eklenir → önceki kullanımı olmayan sınavların özeti Görev 28'dekiyle aynı kalır
            if (q.PreviousRate is decimal previous)
                text.Append(CultureInfo.InvariantCulture, $"|P{previous}/{q.PreviousCount}/{request.RepeatDropThresholdPoints}");
            text.Append('\n');
        }
        foreach (var o in request.Outcomes)
            text.Append(CultureInfo.InvariantCulture, $"{o.Code}|{o.Status}|{o.SuccessRate}|{o.Successful}|{o.Total}|{string.Join(",", o.QuestionNos)}\n");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    /// <summary>
    /// Kullanıcıya gösterilen (ve sağlayıcıya giden) metin: sadece toplu istatistik. Öğrenci adı/numarası içermez.
    /// </summary>
    public static string Describe(AiImprovementRequest r)
    {
        var text = new StringBuilder();
        text.Append("SINAV ÖZETİ\n");
        text.Append($"{r.ExamName} · {r.Format} · giren {r.Participants} · ortalama {r.Mean.ToString("0.##", Tr)} · medyan {r.Median.ToString("0.##", Tr)}")
            .Append($" · std. sapma {r.StdDev.ToString("0.##", Tr)} · başarı oranı (≥ 50) {Percent(r.PassRate)}\n");
        // Görev 51-A: tek eşik (Notlandırma Kuralları): öğrencinin ÖÇ puanı ≥ eşik → başarılı; çıktının başarı oranı < eşik → zayıf çıktı
        text.Append($"Öğrenme çıktısı başarı eşiği (Notlandırma Kuralları): {Percent(r.OutcomeThresholdPercent)} — öğrencinin ÖÇ puanı bu eşiğe ")
            .Append("ulaşırsa başarılı; çıktının başarı oranı bu eşiğin altındaysa çıktı zayıf sayılır\n\nÖĞRENME ÇIKTILARI\n");
        foreach (var o in r.Outcomes)
        {
            text.Append($"{o.Code}: {o.Text} — {o.Status}");
            if (o.SuccessRate is decimal rate)
                text.Append($", başarı {Percent(rate)} ({o.Successful}/{o.Total})");
            if (o.QuestionNos.Count > 0)
                text.Append(", sorular: ").Append(string.Join(", ", o.QuestionNos.Select(n => $"S{n}")));
            text.Append('\n');
        }
        text.Append("\nSORULAR (A kitapçığı numarasıyla)\n");
        foreach (var q in r.Questions)
        {
            text.Append(q.Label).Append(": ");
            if (q.IsCancelled)
            {
                text.Append("iptal\n");
                continue;
            }
            text.Append($"başarı {Percent(q.SuccessRate ?? 0)} ({q.Difficulty})");
            text.Append(q.Discrimination is decimal d ? $", ayırt edicilik {Discrimination(d)} ({ItemQuality.Discrimination(d)})" : ", ayırt edicilik -");
            if (!q.IsOpen)
            {
                text.Append($", doğru {q.CorrectAnswers}; şıklar: ")
                    .Append(string.Join(" ", q.Options.Select(o => $"{o.Option} {Percent(o.Percent)}")))
                    .Append($" boş {Percent(q.BlankPercent ?? 0)}");
            }
            if (q.OutcomeCodes.Count > 0)
                text.Append("; çıktı: ").Append(string.Join(", ", q.OutcomeCodes));
            if (q.PreviousRate is decimal previous)
                text.Append($"; soru bankası: önceki {q.PreviousCount} kullanımın ortalaması {Percent(previous)}");
            text.Append('\n');
        }
        if (r.Questions.Any(q => q.PreviousRate is not null))
            text.Append($"\nTekrarlanan soruda belirgin düşüş eşiği: {r.RepeatDropThresholdPoints} puan\n");
        return text.ToString();
    }

    /// <summary>Sıralama: öncelik (Yüksek önce), tür, soru no, çıktı kodu.</summary>
    public static IEnumerable<T> Order<T>(IEnumerable<T> items, Func<T, AiImprovementItem> item) =>
        items.OrderBy(x => item(x).Priority).ThenBy(x => item(x).Kind)
            .ThenBy(x => item(x).Evidence.QuestionNo ?? 0).ThenBy(x => item(x).Evidence.OutcomeCode, StringComparer.Ordinal);
}

/// <summary>
/// Deneme sağlayıcının iyileştirme önericisi (gerçek yapay zekâ DEĞİL): <see cref="ImprovementRules"/> eşikleriyle kurallı ve
/// belirlenimci. Aynı istek → aynı öneriler. Öneri metnindeki her sayı kanıttan (yani isteğin kendisinden) gelir.
/// </summary>
public static class DemoImprovementAdvisor
{
    public const string ModelName = "demo-iyilestirme";
    public const string ModelVersion = "1.0";

    public static List<AiImprovementItem> Suggest(AiImprovementRequest request)
    {
        var items = new List<AiImprovementItem>();
        string P(decimal v) => ImprovementRules.Percent(v);

        // 1) Çıktı başarısı eşiğin altında (eşik: Notlandırma Kuralları, Görev 51-A)
        var target = ImprovementRules.OutcomeTarget(request);
        foreach (var o in request.Outcomes.Where(o => o.Status == OutcomeAnalysis.StatusName(OutcomeMeasureStatus.Olculdu)
                                                      && o.SuccessRate < target))
        {
            var rate = o.SuccessRate!.Value;
            var questions = string.Join(", ", o.QuestionNos.Select(n => $"S{n}"));
            items.Add(new AiImprovementItem(ImprovementKind.CiktiDusuk,
                rate < 50 ? ImprovementPriority.Yuksek : ImprovementPriority.Orta,
                $"{o.Code} çıktısına daha fazla ders süresi ayırın ve bu çıktıya yönelik örnek soru çözümünü artırın.",
                $"{o.Code} başarı oranı {P(rate)} ({o.Successful}/{o.Total} öğrenci), başarı eşiği {P(target)} altında. İlgili sorular: {questions}.",
                new ImprovementEvidence
                {
                    OutcomeCode = o.Code, OutcomeRate = rate, OutcomeSuccessful = o.Successful, OutcomeTotal = o.Total,
                    Threshold = target, RelatedQuestions = o.QuestionNos
                }));
        }

        foreach (var q in request.Questions.Where(q => !q.IsCancelled && q.SuccessRate is not null))
        {
            var rate = q.SuccessRate!.Value;
            var outcomes = q.OutcomeCodes.Count == 0 ? string.Empty : $" ({string.Join(", ", q.OutcomeCodes)})";

            // 2) Soru başarısı düşük → konu tekrarı / örnek çözüm
            if (rate < ImprovementRules.QuestionWeakRate)
            {
                var threshold = rate < ImprovementRules.QuestionLowRate ? ImprovementRules.QuestionLowRate : ImprovementRules.QuestionWeakRate;
                items.Add(new AiImprovementItem(ImprovementKind.SoruDusuk,
                    rate < ImprovementRules.QuestionLowRate ? ImprovementPriority.Yuksek : ImprovementPriority.Orta,
                    $"{q.Label} sorusunun konusunu{outcomes} derste tekrar edin ve örnek soru çözümü gösterin.",
                    $"{q.Label} başarısı {P(rate)}, {P(threshold)} eşiğinin altında.",
                    new ImprovementEvidence
                    {
                        QuestionNo = q.QuestionNo, QuestionLabel = q.Label, QuestionRate = rate, Threshold = threshold,
                        RelatedOutcomes = q.OutcomeCodes
                    }));
            }

            // 3) Çeldirici: en çok seçilen yanlış şık eşiği geçiyor veya doğru şık kadar seçilmiş
            var correctPercent = q.Options.Where(o => o.IsCorrect).Sum(o => o.Percent);
            var wrong = q.Options.Where(o => !o.IsCorrect && o.Percent > 0)
                .OrderByDescending(o => o.Percent).ThenBy(o => o.Option).FirstOrDefault();
            if (!q.IsOpen && wrong is not null
                && (wrong.Percent >= ImprovementRules.DistractorPercent || wrong.Percent >= correctPercent))
            {
                var near = wrong.Percent >= correctPercent;
                items.Add(new AiImprovementItem(ImprovementKind.Celdirici,
                    near ? ImprovementPriority.Yuksek : ImprovementPriority.Orta,
                    $"{q.Label} sorusunun ifadesini ve {wrong.Option} şıkkını (çeldirici) inceleyin; öğrencileri yanıltan bir kavram yanılgısı olabilir.",
                    $"Öğrencilerin {P(wrong.Percent)} kadarı yanlış {wrong.Option} şıkkını seçti (doğru {q.CorrectAnswers}: {P(correctPercent)})" +
                    (near ? "; yanlış şık doğru şık kadar seçilmiş." : $"; eşik {P(ImprovementRules.DistractorPercent)}."),
                    new ImprovementEvidence
                    {
                        QuestionNo = q.QuestionNo, QuestionLabel = q.Label, Option = wrong.Option, OptionPercent = wrong.Percent,
                        CorrectAnswers = q.CorrectAnswers, CorrectPercent = correctPercent,
                        Threshold = near ? null : ImprovementRules.DistractorPercent, RelatedOutcomes = q.OutcomeCodes
                    }));
            }

            // 4) Ayırt edicilik düşük / negatif → soruyu gözden geçirin
            if (q.Discrimination is decimal d && d < ImprovementRules.DiscriminationLow)
            {
                items.Add(new AiImprovementItem(ImprovementKind.AyirtEdicilikDusuk,
                    d < 0 ? ImprovementPriority.Yuksek : ImprovementPriority.Orta,
                    d < 0
                        ? $"{q.Label} sorusunu gözden geçirin: başarılı öğrenciler bu soruda daha çok yanlış yapmış (cevap anahtarı, ifade veya şıklar)."
                        : $"{q.Label} sorusunu gözden geçirin: soru, başarılı ve başarısız öğrencileri yeterince ayırt etmiyor.",
                    $"{q.Label} ayırt edicilik indeksi {ImprovementRules.Discrimination(d)} ({ItemQuality.Discrimination(d)}), eşik {ImprovementRules.Discrimination(ImprovementRules.DiscriminationLow)} (üst ve alt grup farkı); başarı {P(rate)}.",
                    new ImprovementEvidence
                    {
                        QuestionNo = q.QuestionNo, QuestionLabel = q.Label, QuestionRate = rate, Discrimination = d,
                        Threshold = ImprovementRules.DiscriminationLow, RelatedOutcomes = q.OutcomeCodes
                    }));
            }

            // 5) Görev 32: tekrarlanan soru — önceki kullanımların ortalamasına göre belirgin düşüş (eşik: Notlandırma Kuralları)
            if (q.PreviousRate is decimal previous && previous - rate >= request.RepeatDropThresholdPoints)
            {
                var drop = previous - rate;
                items.Add(new AiImprovementItem(ImprovementKind.TekrarDusus, ImprovementPriority.Orta,
                    $"{q.Label} sorusunun konusunu{outcomes} gözden geçirin: soru önceki dönemlerde daha başarılıydı; konunun anlatımını, " +
                    "ayrılan ders süresini ve soru ifadesinde bir değişiklik olup olmadığını kontrol edin.",
                    $"{q.Label} başarısı önceki {q.PreviousCount} kullanımın ortalamasında {P(previous)} iken bu sınavda {P(rate)}; " +
                    $"düşüş {ImprovementRules.PointsText(drop)} puan, eşik {request.RepeatDropThresholdPoints} puan.",
                    new ImprovementEvidence
                    {
                        QuestionNo = q.QuestionNo, QuestionLabel = q.Label, QuestionRate = rate, PreviousRate = previous, Drop = drop,
                        Threshold = request.RepeatDropThresholdPoints, RelatedOutcomes = q.OutcomeCodes
                    }));
            }
        }
        return ImprovementRules.Order(items, i => i).ToList();
    }
}

/// <summary>
/// Kabul Kriteri 8 — "Yapay zekâ önerileri gerçek sayısal analizlerle tutarlıdır". SAĞLAYICIDAN BAĞIMSIZ sunucu doğrulaması:
/// kanıttaki her sayı aynı analiz isteğindeki değerle aynı olmalı, öneri iddiası (eşiğin altında/üstünde) sayılarla tutmalı ve öneri
/// metni ile gerekçedeki her yüzde, ayırt edicilik, oran (a/b), soru (S7) ve çıktı (ÖÇ3) kanıtta bulunmalıdır. Tutmayan öneri kaydedilmez.
/// </summary>
public static partial class ImprovementVerifier
{
    [GeneratedRegex(@"%\s?(-?\d+(?:,\d+)?)")]
    private static partial Regex PercentToken();

    [GeneratedRegex(@"(?<![%\d,])(-?\d+,\d\d)(?!\d)")]
    private static partial Regex DecimalToken();

    [GeneratedRegex(@"(?<![\p{L}\d])(\d+)\s?/\s?(\d+)")]
    private static partial Regex RatioToken();

    [GeneratedRegex(@"(?<![\p{L}\d])S(\d+)(?!\d)")]
    private static partial Regex QuestionToken();

    [GeneratedRegex(@"ÖÇ\s?(\d+)")]
    private static partial Regex OutcomeToken();

    [GeneratedRegex(@"(?<![%\d,])(-?\d+(?:,\d+)?)\s?puan")]
    private static partial Regex PointsToken();

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Tutarsızlıklar (boşsa öneri tutarlı). Mesajlar Türkçe; işlem kaydına yazılır.</summary>
    public static List<string> Verify(AiImprovementItem item, AiImprovementRequest request)
    {
        var errors = new List<string>();
        var e = item.Evidence;
        var questions = request.Questions.ToDictionary(q => q.QuestionNo);
        var outcomes = request.Outcomes.GroupBy(o => OutcomeKey(o.Code)).ToDictionary(g => g.Key, g => g.First());

        AiImprovementQuestion? question = null;
        if (e.QuestionNo is int no)
        {
            if (!questions.TryGetValue(no, out question) || question.IsCancelled)
                errors.Add($"S{no}: analizde böyle bir soru yok (veya iptal).");
            else
            {
                if (e.QuestionRate is decimal rate && rate != question.SuccessRate)
                    errors.Add($"{question.Label}: başarı {Show(rate)} ≠ analiz {Show(question.SuccessRate)}.");
                if (e.Discrimination is decimal d && d != question.Discrimination)
                    errors.Add($"{question.Label}: ayırt edicilik {ImprovementRules.Discrimination(d)} ≠ analiz {(question.Discrimination is decimal qd ? ImprovementRules.Discrimination(qd) : "-")}.");
                if (e.Option is char option)
                {
                    var share = question.Options.FirstOrDefault(o => o.Option == option);
                    if (share is null || share.IsCorrect)
                        errors.Add($"{question.Label}: {option} şıkkı yanlış şık değil.");
                    else if (e.OptionPercent != share.Percent)
                        errors.Add($"{question.Label}: {option} şıkkı {Show(e.OptionPercent)} ≠ analiz {Show(share.Percent)}.");
                }
                if (e.CorrectAnswers is { } correct && correct != question.CorrectAnswers)
                    errors.Add($"{question.Label}: doğru cevap {correct} ≠ analiz {question.CorrectAnswers}.");
                if (e.CorrectPercent is decimal cp && cp != question.Options.Where(o => o.IsCorrect).Sum(o => o.Percent))
                    errors.Add($"{question.Label}: doğru şık oranı {Show(cp)} analizle aynı değil.");
                if (e.RelatedOutcomes.Any(c => !question.OutcomeCodes.Select(OutcomeKey).Contains(OutcomeKey(c))))
                    errors.Add($"{question.Label}: ilgili çıktı analizdeki eşleştirmeyle aynı değil.");
                if (e.PreviousRate is decimal previous && previous != question.PreviousRate)
                    errors.Add($"{question.Label}: önceki başarı {Show(previous)} ≠ soru bankası {Show(question.PreviousRate)}.");
                if (e.Drop is decimal drop && (e.PreviousRate is null || e.QuestionRate is null || drop != e.PreviousRate - e.QuestionRate))
                    errors.Add($"{question.Label}: düşüş {ImprovementRules.PointsText(drop)} puan, önceki − bu sınav farkıyla aynı değil.");
            }
        }

        AiImprovementOutcome? outcome = null;
        if (e.OutcomeCode is { } code)
        {
            if (!outcomes.TryGetValue(OutcomeKey(code), out outcome))
                errors.Add($"{code}: analizde böyle bir çıktı yok.");
            else
            {
                if (e.OutcomeRate != outcome.SuccessRate)
                    errors.Add($"{code}: başarı {Show(e.OutcomeRate)} ≠ analiz {Show(outcome.SuccessRate)}.");
                if ((e.OutcomeSuccessful is int s && s != outcome.Successful) || (e.OutcomeTotal is int t && t != outcome.Total))
                    errors.Add($"{code}: öğrenci sayıları ({e.OutcomeSuccessful}/{e.OutcomeTotal}) analizle ({outcome.Successful}/{outcome.Total}) aynı değil.");
                if (e.RelatedQuestions.Any(q => !outcome.QuestionNos.Contains(q)))
                    errors.Add($"{code}: ilgili sorular analizdeki eşleştirmeyle aynı değil.");
            }
        }

        // İddia sayılarla tutmalı (öneri türüne göre)
        switch (item.Kind)
        {
            case ImprovementKind.CiktiDusuk when outcome is null || e.OutcomeRate is null || e.Threshold is null || e.OutcomeRate >= e.Threshold:
                errors.Add("Çıktı önerisi: başarı oranı eşiğin altında değil (veya kanıt eksik).");
                break;
            // Görev 51-A: çıktı eşiği Notlandırma Kuralları'ndaki "Öğrenme Çıktısı Başarı Eşiği" ile aynı olmalı
            case ImprovementKind.CiktiDusuk when e.Threshold != ImprovementRules.OutcomeTarget(request):
                errors.Add($"Çıktı önerisi: eşik {Show(e.Threshold)}, Notlandırma Kuralları'ndaki öğrenme çıktısı başarı eşiği ({Show(ImprovementRules.OutcomeTarget(request))}) ile aynı değil.");
                break;
            case ImprovementKind.SoruDusuk when question is null || e.QuestionRate is null || e.Threshold is null || e.QuestionRate >= e.Threshold:
                errors.Add("Soru önerisi: soru başarısı eşiğin altında değil (veya kanıt eksik).");
                break;
            case ImprovementKind.Celdirici when question is null || e.OptionPercent is null
                                               || !(e.OptionPercent >= (e.Threshold ?? decimal.MaxValue) || e.OptionPercent >= e.CorrectPercent):
                errors.Add("Çeldirici önerisi: yanlış şık oranı eşiğin altında (veya kanıt eksik).");
                break;
            case ImprovementKind.AyirtEdicilikDusuk when question is null || e.Discrimination is null || e.Threshold is null || e.Discrimination >= e.Threshold:
                errors.Add("Ayırt edicilik önerisi: indeks eşiğin altında değil (veya kanıt eksik).");
                break;
            case ImprovementKind.TekrarDusus when question is null || e.PreviousRate is null || e.QuestionRate is null || e.Drop is null
                                                 || e.Threshold != request.RepeatDropThresholdPoints || e.Drop < e.Threshold:
                errors.Add("Tekrarlanan soru önerisi: düşüş eşiğin altında veya eşik Notlandırma Kuralları'ndakiyle aynı değil (veya kanıt eksik).");
                break;
        }

        // Metindeki her sayı / soru / çıktı kanıtta olmalı (sağlayıcı kanıtta olmayan bir sayı yazamaz)
        var text = $"{item.Text}\n{item.Rationale}";
        var percents = new[] { e.QuestionRate, e.OptionPercent, e.CorrectPercent, e.OutcomeRate, e.Threshold, e.PreviousRate }.OfType<decimal>().ToHashSet();
        foreach (Match m in PercentToken().Matches(text))
            if (!Parse(m.Groups[1].Value, out var v) || !percents.Contains(v))
                errors.Add($"Metindeki %{m.Groups[1].Value} kanıtta yok.");
        var decimals = new[] { e.Discrimination, e.Threshold }.OfType<decimal>().ToHashSet();
        foreach (Match m in DecimalToken().Matches(text))
            if (!Parse(m.Groups[1].Value, out var v) || !decimals.Contains(v))
                errors.Add($"Metindeki {m.Groups[1].Value} kanıtta yok.");
        foreach (Match m in RatioToken().Matches(text))
            if (m.Groups[1].Value != e.OutcomeSuccessful?.ToString(CultureInfo.InvariantCulture) || m.Groups[2].Value != e.OutcomeTotal?.ToString(CultureInfo.InvariantCulture))
                errors.Add($"Metindeki {m.Value} kanıtta yok.");
        var questionNos = e.RelatedQuestions.Concat(e.QuestionNo is int qn ? [qn] : []).ToHashSet();
        foreach (Match m in QuestionToken().Matches(text))
            if (!int.TryParse(m.Groups[1].Value, out var n) || !questionNos.Contains(n))
                errors.Add($"Metindeki S{m.Groups[1].Value} kanıtta yok.");
        // Görev 32: tekrarlanan soru önerisinde "15,8 puan" / "10 puan" de kanıtta olmalı (düşüş veya eşik)
        if (item.Kind == ImprovementKind.TekrarDusus)
        {
            var points = new[] { e.Drop, e.Threshold }.OfType<decimal>().ToHashSet();
            foreach (Match m in PointsToken().Matches(text))
                if (!Parse(m.Groups[1].Value, out var v) || !points.Contains(v))
                    errors.Add($"Metindeki {m.Groups[1].Value} puan kanıtta yok.");
        }
        var outcomeKeys = e.RelatedOutcomes.Concat(e.OutcomeCode is { } oc ? [oc] : []).Select(OutcomeKey).ToHashSet();
        foreach (Match m in OutcomeToken().Matches(text))
            if (!outcomeKeys.Contains("ÖÇ" + m.Groups[1].Value))
                errors.Add($"Metindeki ÖÇ{m.Groups[1].Value} kanıtta yok.");

        return errors.Distinct().ToList();
    }

    private static bool Parse(string value, out decimal result) =>
        decimal.TryParse(value, NumberStyles.Number | NumberStyles.AllowLeadingSign, Tr, out result);

    private static string Show(decimal? value) => value is decimal v ? ImprovementRules.Percent(v) : "-";

    /// <summary>"ÖÇ3 (s2)" → "ÖÇ3".</summary>
    private static string OutcomeKey(string code) =>
        OutcomeToken().Match(code) is { Success: true } m ? "ÖÇ" + m.Groups[1].Value : code.Trim();
}
