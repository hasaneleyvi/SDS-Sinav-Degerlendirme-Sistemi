using System.Globalization;

namespace Sds.Web.Services;

/// <summary>
/// Görev 43-C (madde 10): sınavın genel değerlendirmesi taslağının başlıkları — TEK yer. Yapay zekâ taslağı, boş şablon ve rapor aynı başlıkları kullanır.
/// </summary>
public static class EvaluationHeadings
{
    public const string General = "Genel başarı durumu";
    public const string Difficult = "Öğrencilerin zorlandığı konular / sorular";
    public const string Achieved = "Başarılı öğrenme çıktıları";
    public const string Missing = "Eksik kalan kazanımlar";
    public const string Improvements = "Öğretim sürecine iyileştirme önerileri";
    public const string Questions = "Soru bazlı kısa değerlendirme";

    /// <summary>Taslaktaki sıra (soru bazlı bölüm en sonda).</summary>
    public static IReadOnlyList<string> Main { get; } = [General, Difficult, Achieved, Missing, Improvements];

    /// <summary>Başlık satırı: "1. Genel başarı durumu".</summary>
    public static string Line(int index, string heading) => $"{index}. {heading}";

    /// <summary>"1. Genel başarı durumu" gibi numaralı başlık satırı mı? (Rapor alt başlığı; kaynak karşılaştırmasında içerik sayılmaz.)</summary>
    public static bool IsHeadingLine(string line)
    {
        line = line.Trim();
        var dot = line.IndexOf(". ", StringComparison.Ordinal);
        return dot is > 0 and < 3 && int.TryParse(line[..dot], out _)
               && Main.Append(Questions).Contains(line[(dot + 2)..].Trim(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Öğretim elemanının kendisi yazması için boş şablon (başlıklar + boş satır).</summary>
    public static string EmptyTemplate()
    {
        var all = Main.Append(Questions).ToList();
        return string.Join("\n\n", all.Select((h, i) => Line(i + 1, h) + "\n"));
    }
}

/// <summary>
/// Görev 43-C: deneme (kurallı, gerçek yapay zekâ DEĞİL) değerlendirme yazıcısı. Belirlenimcidir; SADECE istekteki toplu sayıları kullanır
/// (Sınav Başarı Analiz Raporu ile aynı sayılar, <see cref="ImprovementService.BuildRequest"/>). Eşikler <see cref="ImprovementRules"/> ile aynı:
/// soru başarısı &lt; %50 zorlanılan soru; ÖÇ eşiği = Notlandırma Kuralları'ndaki "Öğrenme Çıktısı Başarı Eşiği" (istekteki
/// <see cref="AiImprovementRequest.OutcomeThresholdPercent"/>, Görev 51-A); güçlük ve ayırt edicilik sınıfı <see cref="ItemQuality"/> (Görev 51-B,
/// Madde Güçlük ve Ayırt Edicilik tablosuyla aynı kelimeler). Uydurmaz: veri yoksa "ölçülmedi" yazar.
/// </summary>
public static class DemoEvaluationWriter
{
    public const string ModelName = "demo-degerlendirme";
    public const string ModelVersion = "1.0";
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private static string Pct(decimal value) => ImprovementRules.Percent(value);
    private static string Num(decimal value) => value.ToString("0.##", Tr);

    public static AiEvaluationResult Write(AiEvaluationRequest request)
    {
        var d = request.Data;
        var sections = new List<AiEvaluationSection>();

        // 1) Genel başarı durumu
        var level = d.Mean >= 70 ? "iyi" : d.Mean >= 50 ? "orta" : "düşük";
        sections.Add(new(EvaluationHeadings.General,
            $"{d.Participants} öğrenci sınava girdi. Ortalama {Num(d.Mean)}, medyan {Num(d.Median)}, standart sapma {Num(d.StdDev)}; " +
            $"başarı oranı (≥ 50) {Pct(d.PassRate)}. Sınıfın genel başarısı {level} düzeydedir."));

        // 2) Zorlanılan sorular (başarı < %50, en düşükten)
        var measured = d.Questions.Where(q => !q.IsCancelled && q.SuccessRate is not null).ToList();
        var difficult = measured.Where(q => q.SuccessRate < ImprovementRules.QuestionWeakRate).OrderBy(q => q.SuccessRate).ThenBy(q => q.QuestionNo).ToList();
        sections.Add(new(EvaluationHeadings.Difficult, difficult.Count == 0
            ? $"Başarı oranı {Pct(ImprovementRules.QuestionWeakRate)}'in altında soru yok."
            : "Başarı oranı " + Pct(ImprovementRules.QuestionWeakRate) + "'in altındaki sorular: " +
              string.Join("; ", difficult.Select(q => $"{q.Label} {Pct(q.SuccessRate!.Value)}" + Related(q) + WrongOption(q))) + "."));

        // 3) Başarılı ÖÇ'ler (eşik ve üstü) ve 4) eksik kazanımlar — eşik Notlandırma Kuralları'ndan (Görev 51-A)
        var target = ImprovementRules.OutcomeTarget(d);
        var outcomes = d.Outcomes.Where(o => o.SuccessRate is not null).ToList();
        var achieved = outcomes.Where(o => o.SuccessRate >= target).ToList();
        var missing = outcomes.Where(o => o.SuccessRate < target).OrderBy(o => o.SuccessRate).ToList();
        var unmeasured = d.Outcomes.Where(o => o.SuccessRate is null).Select(o => o.Code).ToList();
        sections.Add(new(EvaluationHeadings.Achieved, achieved.Count == 0
            ? $"Başarı eşiğine ({Pct(target)}) ulaşan öğrenme çıktısı yok."
            : string.Join("; ", achieved.Select(o => $"{o.Code} {Pct(o.SuccessRate!.Value)} ({o.Successful}/{o.Total} öğrenci)")) +
              $" — öğrenme çıktısı başarı eşiği {Pct(target)}."));
        var missingText = missing.Count == 0
            ? $"Başarı eşiğinin ({Pct(target)}) altında kalan öğrenme çıktısı yok."
            : string.Join("; ", missing.Select(o => $"{o.Code} {Pct(o.SuccessRate!.Value)} ({o.Successful}/{o.Total} öğrenci; sorular: " +
                string.Join(", ", o.QuestionNos.Select(q => $"S{q}")) + ")")) + $" — öğrenme çıktısı başarı eşiği {Pct(target)}.";
        if (unmeasured.Count > 0)
            missingText += $" Bu sınavda ölçülmeyen: {string.Join(", ", unmeasured)}.";
        sections.Add(new(EvaluationHeadings.Missing, missingText));

        // 5) İyileştirme önerileri: kabul edilenler; yoksa kurallardan
        var improvements = request.AcceptedImprovements.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => "- " + t.Trim()).ToList();
        if (improvements.Count == 0)
        {
            foreach (var o in missing)
                improvements.Add($"- {o.Code} ile ilişkili konular derste tekrar edilmeli, ek alıştırma verilmeli ({Pct(o.SuccessRate!.Value)}).");
            foreach (var q in difficult.Take(3))
                improvements.Add($"- {q.Label} soru kökü ve şıkları gözden geçirilmeli ({Pct(q.SuccessRate!.Value)}).");
            foreach (var q in measured.Where(q => q.Discrimination is decimal x && x < ImprovementRules.DiscriminationLow).Take(3))
                improvements.Add($"- {q.Label} ayırt ediciliği düşük (D = {ImprovementRules.Discrimination(q.Discrimination!.Value)}); soru yeniden yazılmalı.");
            if (improvements.Count == 0)
                improvements.Add("- Sayısal analizde iyileştirme gerektiren belirgin bir sorun görülmedi; mevcut öğretim yöntemi sürdürülebilir.");
        }
        sections.Add(new(EvaluationHeadings.Improvements, string.Join("\n", improvements)));

        // Soru bazlı kısa değerlendirme
        var notes = d.Questions.OrderBy(q => q.QuestionNo).Select(q => new AiEvaluationSection(q.Label, QuestionNote(q))).ToList();
        return new AiEvaluationResult(ModelName, ModelVersion, sections, notes);
    }

    private static string Related(AiImprovementQuestion q) =>
        q.OutcomeCodes.Count == 0 ? string.Empty : $" ({string.Join(", ", q.OutcomeCodes)})";

    private static string WrongOption(AiImprovementQuestion q)
    {
        var wrong = q.Options.Where(o => !o.IsCorrect).OrderByDescending(o => o.Percent).FirstOrDefault();
        return wrong is null || wrong.Percent < ImprovementRules.DistractorPercent ? string.Empty : $", en çok {wrong.Option} şıkkı seçildi ({Pct(wrong.Percent)})";
    }

    /// <summary>"%81,6 — Çok Kolay; ayırt edicilik 0,35 (İyi)" — etiketler Madde Güçlük ve Ayırt Edicilik tablosuyla aynı (<see cref="ItemQuality"/>).
    /// İptal: "İptal edildi (puanlanmadı)."</summary>
    public static string QuestionNote(AiImprovementQuestion q)
    {
        if (q.IsCancelled)
            return "İptal edildi (puanlanmadı).";
        if (q.SuccessRate is not decimal rate)
            return "Ölçülmedi.";
        var text = $"{Pct(rate)} — {ItemQuality.Difficulty(rate)}";
        if (q.Discrimination is decimal disc)
            text += $"; ayırt edicilik {ImprovementRules.Discrimination(disc)} ({ItemQuality.Discrimination(disc)})";
        return text + WrongOption(q) + ".";
    }
}
