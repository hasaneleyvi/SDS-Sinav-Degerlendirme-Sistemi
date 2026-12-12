using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Bir sınavın plandaki yeri: bileşen + sıra no (örn. Kısa Sınav 2).</summary>
public readonly record struct ExamSlot(ExamType Component, int Sequence)
{
    public string Label => ExamLabels.ExamName(Component, Sequence);
}

/// <summary>Değerlendirme planının bir satırı: bileşen, sıra no ve ağırlık (%).</summary>
public record PlanComponent(ExamType Component, int Sequence, int WeightPercent)
{
    public ExamSlot Slot => new(Component, Sequence);
    public string Label => ExamLabels.ExamName(Component, Sequence);
}

/// <summary>Görev 41-C: değerlendirme planındaki grup (Ara Sınav grubu / Final grubu).</summary>
public enum PlanGroup { AraSinav, Final }

/// <summary>Bir satırın grup içi katkısı (%).</summary>
public record PlanGroupShare(PlanComponent Item, decimal InGroupPercent);

/// <summary>Grup: ağırlık (dönem notuna katkı, %) + satırların grup içi katkıları (toplam %100).</summary>
public record PlanGroupSummary(PlanGroup Group, int WeightPercent, IReadOnlyList<PlanGroupShare> Shares);

/// <summary>
/// Değerlendirme planı kurallarının TEK yeri (veritabanı yok, saf fonksiyonlar): varsayılan plan, doğrulama,
/// planın izin verdiği sınavlar, Dönem Değerlendirme için eksik bileşenler. Arayüz ve sunucu aynı metotları çağırır.
/// Kurallar: Bütünleme plana eklenmez; plan Final içeriyorsa Bütünleme Final'in yerine geçer (Final yoksa Bütünleme yok).
/// </summary>
public static class AssessmentPlans
{
    /// <summary>Bütünleme sınavının yeri (her derste en fazla bir tane).</summary>
    public static readonly ExamSlot MakeupSlot = new(ExamType.Butunleme, 1);

    /// <summary>Varsayılan plan: Ara Sınav %40 + Final %60 (eski Vize/Final kuralı ile aynı).</summary>
    public static IReadOnlyList<PlanComponent> Default { get; } =
    [
        new(ExamType.Vize, 1, 40),
        new(ExamType.Final, 1, 60)
    ];

    /// <summary>Plana eklenebilen bileşenler (Bütünleme hariç), açılır listedeki sırayla.</summary>
    public static IReadOnlyList<ExamType> PlannableComponents { get; } =
    [
        ExamType.Vize, ExamType.KisaSinav, ExamType.Odev, ExamType.Uygulama, ExamType.Proje, ExamType.Final
    ];

    /// <summary>
    /// Görev 42-D (hoca 10-12): Dekanlık'ın VARSAYILAN planında (Notlandırma Kuralları) sadece Ara Sınav ve Final olur; Bütünleme kuralı
    /// otomatiktir (Final'in yerine geçer). Kısa Sınav, Ödev, Uygulama, Proje öğretim elemanının DERSE ÖZEL planında eklenir.
    /// </summary>
    public static IReadOnlyList<ExamType> DefaultPlanComponents { get; } = [ExamType.Vize, ExamType.Final];

    /// <summary>Plan düzenleyicisinin açılır listesi: varsayılan planda Ara Sınav + Final, derse özel planda tüm bileşenler.</summary>
    public static IReadOnlyList<ExamType> ComponentsFor(bool defaultPlan) => defaultPlan ? DefaultPlanComponents : PlannableComponents;

    public static int Total(IEnumerable<PlanComponent> plan) => plan.Sum(p => p.WeightPercent);

    // ---------- Görev 41-C (BMU Son Kontroller madde 7): grup ağırlığı ----------
    // Bileşenler iki grupta: Final → "Final grubu", diğer tüm bileşenler (Ara Sınav, Kısa Sınav, Ödev, Uygulama, Proje) → "Ara Sınav grubu".
    // Saklanan değer AYNI: her satırın dönem notuna katkısı (WeightPercent). Grup ağırlığı = gruptaki satırların toplamı; grup içi katkı =
    // satır / grup ağırlığı × 100. Örn. Ara Sınav 28 + Proje 8 + Kısa Sınav 4 = Ara Sınav grubu %40 (grup içi %70 / %20 / %10), Final %60.
    // Dönem notu = Σ grup ağırlığı × (Σ grup içi katkı × puan) = Σ katkı × puan → mevcut planlar AYNI sonucu verir (dönüşüm gerekmez).
    // BELİRSİZ (bizim yorumumuz): grup bileşenden belirlenir (Proje Final grubuna konamaz).

    public static PlanGroup GroupOf(ExamType component) => component is ExamType.Final or ExamType.Butunleme ? PlanGroup.Final : PlanGroup.AraSinav;

    public static string GroupName(PlanGroup group) => group == PlanGroup.Final ? "Final grubu" : "Ara Sınav grubu";

    /// <summary>
    /// Grup özetleri (sadece satırı olan gruplar, Ara Sınav grubu önce): grup ağırlığı ve her satırın grup içi katkısı (%; 2 ondalık,
    /// yuvarlama farkı grubun son satırına eklenir → grup içi toplam her zaman tam %100).
    /// </summary>
    public static List<PlanGroupSummary> Groups(IEnumerable<PlanComponent> plan)
    {
        var result = new List<PlanGroupSummary>();
        foreach (var group in new[] { PlanGroup.AraSinav, PlanGroup.Final })
        {
            var items = Ordered(plan).Where(p => GroupOf(p.Component) == group).ToList();
            if (items.Count == 0)
                continue;
            var weight = Total(items);
            var shares = new List<PlanGroupShare>();
            foreach (var item in items)
                shares.Add(new PlanGroupShare(item, weight == 0 ? 0 : Math.Round(item.WeightPercent * 100m / weight, 2, MidpointRounding.AwayFromZero)));
            if (weight > 0)
                shares[^1] = shares[^1] with { InGroupPercent = 100m - shares.Take(shares.Count - 1).Sum(s => s.InGroupPercent) };
            result.Add(new PlanGroupSummary(group, weight, shares));
        }
        return result;
    }

    /// <summary>"Ara Sınav grubu %40 (Ara Sınav %70 · Proje %20 · Kısa Sınav %10) · Final grubu %60 (Final %100)".</summary>
    public static string DescribeGroups(IEnumerable<PlanComponent> plan) =>
        string.Join(" · ", Groups(plan).Select(g =>
            $"{GroupName(g.Group)} %{g.WeightPercent} ({string.Join(" · ", g.Shares.Select(s => $"{s.Item.Label} %{ExamLabels.Points(s.InGroupPercent)}"))})"));

    /// <summary>
    /// Görev 41-C: grup içi hesapla dönem notu (Σ grup ağırlığı × Σ grup içi katkı × puan / 10000). Tam sayı katkılarla
    /// <c>Σ ağırlık × puan / 100</c> ile aynıdır (test); ekranda formülü göstermek ve doğrulamak için.
    /// </summary>
    public static decimal GroupedScore(IEnumerable<PlanComponent> plan, IReadOnlyDictionary<ExamSlot, decimal> scores) =>
        Groups(plan).Sum(g => g.WeightPercent * g.Shares.Sum(s => s.InGroupPercent * scores.GetValueOrDefault(s.Item.Slot)) / 10000m);

    public static bool HasFinal(IEnumerable<PlanComponent> plan) => plan.Any(p => p.Component == ExamType.Final);

    /// <summary>Aynı bileşenden yeni satır eklenirken sıra no: o bileşenin en büyük sıra no'su + 1.</summary>
    public static int NextSequence(IEnumerable<PlanComponent> plan, ExamType component) =>
        plan.Where(p => p.Component == component).Select(p => p.Sequence).DefaultIfEmpty(0).Max() + 1;

    /// <summary>"Ara Sınav %40, Final %60" (işlem kaydı ve ekran).</summary>
    public static string Describe(IEnumerable<PlanComponent> plan) =>
        string.Join(", ", plan.Select(p => $"{p.Label} %{p.WeightPercent}"));

    /// <summary>Plan satırları dosyada/ekranda hep aynı sırada: bileşen listesi sırası, sonra sıra no.</summary>
    public static List<PlanComponent> Ordered(IEnumerable<PlanComponent> plan) =>
        plan.OrderBy(p => OrderOf(p.Component)).ThenBy(p => p.Sequence).ToList();

    private static int OrderOf(ExamType component)
    {
        for (var i = 0; i < PlannableComponents.Count; i++)
            if (PlannableComponents[i] == component)
                return i;
        return PlannableComponents.Count;
    }

    /// <summary>
    /// Plan doğrulaması (arayüz Kaydet'i pasif yapar, sunucu reddeder). Hata yoksa boş liste.
    /// En az bir satır; Bütünleme yok; ağırlıklar 1-100; aynı bileşen + sıra no bir kez; en fazla bir Final; toplam %100.
    /// </summary>
    public static List<string> Validate(IReadOnlyCollection<PlanComponent> plan)
    {
        var errors = new List<string>();
        if (plan.Count == 0)
        {
            errors.Add("Planda en az bir bileşen olmalıdır.");
            return errors;
        }
        if (plan.Any(p => p.Component == ExamType.Butunleme))
            errors.Add("Bütünleme plana eklenemez; plan Final içeriyorsa Bütünleme otomatik olarak Final'in yerine geçer.");
        if (plan.Any(p => !Enum.IsDefined(p.Component)))
            errors.Add("Planda geçersiz bileşen var.");
        if (plan.Any(p => p.Sequence < 1))
            errors.Add("Sıra no 1 veya daha büyük olmalıdır.");
        foreach (var item in plan.Where(p => p.WeightPercent is < 1 or > 100))
            errors.Add($"{item.Label} ağırlığı 1 ile 100 arasında olmalıdır.");
        foreach (var duplicate in plan.GroupBy(p => p.Slot).Where(g => g.Count() > 1))
            errors.Add($"{duplicate.Key.Label} planda birden fazla kez var.");
        if (plan.Count(p => p.Component == ExamType.Final) > 1)
            errors.Add("Planda en fazla bir Final olabilir.");
        var total = Total(plan);
        if (total != 100)
            errors.Add($"Ağırlıkların toplamı 100 olmalıdır (şu an {total}).");
        // Görev 41-C: gruplar toplamı %100 (Ara Sınav grubu + Final grubu) ve her grubun içi %100
        var groups = Groups(plan);
        if (total == 100 && groups.Sum(g => g.WeightPercent) != 100)
            errors.Add($"Grup ağırlıklarının toplamı 100 olmalıdır (şu an {groups.Sum(g => g.WeightPercent)}).");
        foreach (var g in groups.Where(g => g.WeightPercent > 0 && g.Shares.Sum(s => s.InGroupPercent) != 100))
            errors.Add($"{GroupName(g.Group)} içindeki katkıların toplamı %100 olmalıdır.");
        return errors;
    }

    /// <summary>
    /// Görev 37 (Madde 10): silinemeyen (zorunlu) satır mı? Final her planda zorunlu; Dekanlık'ın VARSAYILAN planında ayrıca
    /// Ara Sınav (sıra 1). Arayüzde bu satırların sil butonu ve bileşen seçimi yoktur; sunucu <see cref="ValidateDefault"/> /
    /// <see cref="ValidateCourse"/> ile reddeder.
    /// </summary>
    public static bool IsRequiredRow(PlanComponent item, bool defaultPlan) =>
        item.Component == ExamType.Final || (defaultPlan && item.Component == ExamType.Vize && item.Sequence == 1);

    /// <summary>Dekanlık varsayılan planı (Notlandırma Kuralları): genel kurallar + Ara Sınav ve Final silinemez.</summary>
    public static List<string> ValidateDefault(IReadOnlyCollection<PlanComponent> plan)
    {
        var errors = Validate(plan);
        if (plan.Count > 0 && !plan.Any(p => p.Component == ExamType.Vize && p.Sequence == 1))
            errors.Add("Varsayılan planda Ara Sınav satırı silinemez.");
        if (plan.Count > 0 && !HasFinal(plan))
            errors.Add("Varsayılan planda Final satırı silinemez.");
        // Görev 42-D: varsayılan planda sadece Ara Sınav ve Final (diğerleri dersin planında)
        foreach (var other in plan.Where(p => p.Component != ExamType.Butunleme && !DefaultPlanComponents.Contains(p.Component))
                     .Select(p => ExamLabels.ExamTypeName(p.Component)).Distinct())
            errors.Add($"Notlandırma Kuralları'nda sadece Ara Sınav ve Final olur; {other} dersin değerlendirme planında öğretim elemanı tarafından eklenir.");
        return errors;
    }

    /// <summary>Derse özel plan: genel kurallar + Final silinemez (Ara Sınav silinebilir).</summary>
    public static List<string> ValidateCourse(IReadOnlyCollection<PlanComponent> plan)
    {
        var errors = Validate(plan);
        if (plan.Count > 0 && !HasFinal(plan))
            errors.Add("Derse özel planda Final satırı silinemez.");
        return errors;
    }

    /// <summary>Bu yere sınav girilebilir mi: plan satırı veya (plan Final içeriyorsa) Bütünleme.</summary>
    public static bool AllowsSlot(IEnumerable<PlanComponent> plan, ExamSlot slot)
    {
        var items = plan as IReadOnlyCollection<PlanComponent> ?? plan.ToList();
        return slot == MakeupSlot ? HasFinal(items) : items.Any(p => p.Slot == slot);
    }

    /// <summary>
    /// Yeni plan kaydedilirse sınavı "plansız" kalacak yerler (örn. sınavı olan Proje satırı silindi veya Final
    /// silindi ama Bütünleme sınavı var). Boş değilse plan değişikliği reddedilir.
    /// </summary>
    public static List<ExamSlot> BlockedRemovals(IEnumerable<PlanComponent> newPlan, IEnumerable<ExamSlot> examSlots)
    {
        var items = newPlan.ToList();
        return examSlots.Distinct().Where(s => !AllowsSlot(items, s)).ToList();
    }

    /// <summary>Plan değişikliği reddedildiğinde gösterilen mesaj.</summary>
    public static string BlockedMessage(IEnumerable<ExamSlot> blocked) =>
        $"Bu bileşenin sınavı var; önce sınavı silin. ({string.Join(", ", blocked.Select(s => s.Label))})";

    /// <summary>
    /// Dönem Değerlendirme için tamamlanmamış plan satırları (adlarıyla). Final satırı için Final VEYA Bütünleme
    /// tamamlanmış olması yeterlidir. Boş liste = kart açılır.
    /// </summary>
    public static List<string> MissingComponents(IEnumerable<PlanComponent> plan, IEnumerable<ExamInfo> exams)
    {
        var completed = exams.Where(e => e.Status == ExamStatus.Tamamlandi).Select(e => e.Slot).ToHashSet();
        return Ordered(plan)
            .Where(p => !completed.Contains(p.Slot) && !(p.Component == ExamType.Final && completed.Contains(MakeupSlot)))
            .Select(p => p.Label)
            .ToList();
    }
}
