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

    public static int Total(IEnumerable<PlanComponent> plan) => plan.Sum(p => p.WeightPercent);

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
