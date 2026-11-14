using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Bir soru ↔ çıktı ilişkisi (Görev 27): rol, ağırlık (%), gerekçe, kaynak. Soru no = A kitapçığı (karmada açık uçlu N+1..).
/// </summary>
public record OutcomeLink(
    int OutcomeId, int QuestionNo, OutcomeLinkRole Role = OutcomeLinkRole.Birincil, int WeightPercent = 100,
    string? Rationale = null, OutcomeLinkSource Source = OutcomeLinkSource.OgretimElemani);

/// <summary>
/// Soru–çıktı ağırlık kuralları — TEK yer (Yönerge §4: "birden fazla çıktıda puan dağılımı açıkça tanımlanır, genel başarıda
/// çift sayım yapılmaz"). Saf fonksiyonlar (veritabanı yok); arayüz (Adım 5) ve sunucu (LearningOutcomeService) aynısını kullanır.
/// <list type="bullet">
/// <item>Bir sorunun çıktı ağırlıkları toplamı 100; her ağırlık 1–100 tam sayı. Tek çıktılı soru: Birincil %100.</item>
/// <item>Her soruda en fazla bir Birincil çıktı.</item>
/// <item>Varsayılan dağılım: Birincil %70, İkincil(ler) kalan %30'u eşit paylaşır. Birincil yoksa eşit dağıtılır.</item>
/// </list>
/// </summary>
public static class OutcomeWeights
{
    public const int Total = 100;
    public const int DefaultPrimary = 70;
    public const int DefaultSecondaryTotal = Total - DefaultPrimary;
    public const int MaxRationaleLength = 500;

    public static string RoleName(OutcomeLinkRole role) => role == OutcomeLinkRole.Birincil ? "Birincil" : "İkincil";

    /// <summary>"B" / "İ" (matris hücresindeki kısa etiket).</summary>
    public static string RoleShort(OutcomeLinkRole role) => role == OutcomeLinkRole.Birincil ? "B" : "İ";

    public static string SourceName(OutcomeLinkSource source) => source == OutcomeLinkSource.YapayZeka ? "Yapay zekâ" : "Öğretim elemanı";

    /// <summary>100'ü n parçaya eşit böler; artan ilk parçalara eklenir (3 → 34, 33, 33).</summary>
    public static List<int> EqualSplit(int count, int total = Total)
    {
        if (count <= 0)
            return [];
        var share = total / count;
        var rest = total - share * count;
        return Enumerable.Range(0, count).Select(i => share + (i < rest ? 1 : 0)).ToList();
    }

    /// <summary>
    /// Bir sorunun çıktılarına varsayılan rol ve ağırlık verir (sıra korunur). Tek çıktı → Birincil %100. Birincil varsa (ilki)
    /// %70, diğerleri İkincil ve %30'u eşit paylaşır (pay 1'den küçük kalırsa hepsi eşit). Birincil yoksa hepsi İkincil, eşit.
    /// </summary>
    public static List<OutcomeLink> Rebalance(IReadOnlyList<OutcomeLink> questionLinks)
    {
        if (questionLinks.Count == 0)
            return [];
        if (questionLinks.Count == 1)
            return [questionLinks[0] with { Role = OutcomeLinkRole.Birincil, WeightPercent = Total }];

        var primary = questionLinks.FirstOrDefault(l => l.Role == OutcomeLinkRole.Birincil);
        var secondaries = questionLinks.Where(l => !ReferenceEquals(l, primary)).ToList();
        if (primary is null || DefaultSecondaryTotal / secondaries.Count < 1)
        {
            var equal = EqualSplit(questionLinks.Count);
            return questionLinks.Select((l, i) => l with
            {
                Role = ReferenceEquals(l, primary) ? OutcomeLinkRole.Birincil : OutcomeLinkRole.Ikincil, WeightPercent = equal[i]
            }).ToList();
        }
        var shares = EqualSplit(secondaries.Count, DefaultSecondaryTotal);
        var index = 0;
        return questionLinks.Select(l => ReferenceEquals(l, primary)
            ? l with { WeightPercent = DefaultPrimary }
            : l with { Role = OutcomeLinkRole.Ikincil, WeightPercent = shares[index++] }).ToList();
    }

    /// <summary>
    /// Sunucuda kayıttan önce: tek çıktılı soru her zaman Birincil %100; gerekçe kırpılır (boş → null), en fazla 500 karakter.
    /// </summary>
    public static List<OutcomeLink> Normalize(IEnumerable<OutcomeLink> links) =>
        links.GroupBy(l => l.QuestionNo)
            .SelectMany(g =>
            {
                var list = g.GroupBy(l => l.OutcomeId).Select(x => x.First()).ToList();
                if (list.Count == 1)
                    list[0] = list[0] with { Role = OutcomeLinkRole.Birincil, WeightPercent = Total };
                return list.Select(l => l with { Rationale = CleanRationale(l.Rationale) });
            })
            .ToList();

    public static string? CleanRationale(string? rationale)
    {
        var text = (rationale ?? string.Empty).Trim();
        return text.Length == 0 ? null : text.Length > MaxRationaleLength ? text[..MaxRationaleLength] : text;
    }

    /// <summary>Soru bazında hatalar (toplam 100 değil, ağırlık 1–100 dışında, birden fazla birincil). label: "S26" gibi etiket.</summary>
    public static List<string> Validate(IEnumerable<OutcomeLink> links, Func<int, string>? label = null)
    {
        label ??= q => q.ToString();
        var errors = new List<string>();
        foreach (var group in links.GroupBy(l => l.QuestionNo).OrderBy(g => g.Key))
        {
            var name = $"Soru {label(group.Key)}";
            if (group.Any(l => l.WeightPercent is < 1 or > Total))
                errors.Add($"{name}: ağırlıklar 1 ile 100 arasında olmalı.");
            var sum = group.Sum(l => l.WeightPercent);
            if (sum != Total)
                errors.Add($"{name}: çıktı ağırlıklarının toplamı %100 olmalı (şu an %{sum}).");
            if (group.Count(l => l.Role == OutcomeLinkRole.Birincil) > 1)
                errors.Add($"{name}: en fazla bir birincil çıktı seçilebilir.");
        }
        return errors;
    }

    /// <summary>Bir sorunun ilişkileri tek satırda: "ÖÇ2 Birincil %70 + ÖÇ3 İkincil %30"; ilişki yoksa "(yok)".</summary>
    public static string Describe(IEnumerable<OutcomeLink> questionLinks, Func<int, string> outcomeLabel)
    {
        var parts = questionLinks.OrderBy(l => l.Role).ThenByDescending(l => l.WeightPercent)
            .Select(l => $"{outcomeLabel(l.OutcomeId)} {RoleName(l.Role)} %{l.WeightPercent}").ToList();
        return parts.Count == 0 ? "(yok)" : string.Join(" + ", parts);
    }

    /// <summary>İki ilişki kümesi (aynı soru) rol ve ağırlık bakımından aynı mı (gerekçe ve kaynak hariç).</summary>
    public static bool SameAssignment(IEnumerable<OutcomeLink> a, IEnumerable<OutcomeLink> b)
    {
        static string Key(IEnumerable<OutcomeLink> links) =>
            string.Join(";", links.OrderBy(l => l.OutcomeId).Select(l => $"{l.OutcomeId}:{l.Role}:{l.WeightPercent}"));
        return Key(a) == Key(b);
    }
}
