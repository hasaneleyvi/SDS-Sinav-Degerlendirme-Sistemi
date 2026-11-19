using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public enum GradingRuleStatus
{
    Ok,
    Forbidden,
    NotFound,
    /// <summary>Dönem kapalı (aktif değil); kural sadece görüntülenir.</summary>
    TermClosed,
    /// <summary>Form hatası; Errors listesine bakın.</summary>
    Invalid
}

/// <summary>Notlandırma Kuralları sayfası için seçilen dönemin kuralı.</summary>
public class GradingRulePage
{
    public GradingRuleStatus Status { get; init; }
    public int TermId { get; init; }
    public string TermName { get; init; } = string.Empty;
    /// <summary>Dönem aktif değil: kural değiştirilemez.</summary>
    public bool IsReadOnly { get; init; }
    /// <summary>Kullanıcı kuralı değiştirebilir mi (sadece Dekanlık). Bölüm başkanı sadece görüntüler.</summary>
    public bool CanEdit { get; init; }
    public GradingRuleData Rule { get; init; } = GradeRules.Default;
    public List<TermOption> Terms { get; init; } = [];
    public bool Ok => Status == GradingRuleStatus.Ok;
}

public class GradingRuleSaveResult
{
    public GradingRuleStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public bool Ok => Status == GradingRuleStatus.Ok;

    public string Message => Status switch
    {
        GradingRuleStatus.Ok => string.Empty,
        GradingRuleStatus.Invalid => string.Join(" ", Errors),
        GradingRuleStatus.NotFound => "Dönem bulunamadı.",
        GradingRuleStatus.TermClosed => "Bu dönem kapalı; notlandırma kuralları değiştirilemez.",
        _ => "Bu işlem için yetkiniz yok."
    };
}

/// <summary>
/// Dönem bazında notlandırma kuralları: sadece Dekanlık (Admin) değiştirir, bölüm başkanı görüntüler.
/// Kapalı dönemin kuralı değiştirilemez; böylece geçmiş dönemlerin harf notları sonradan değişmez.
/// Hesaplama kuralları <see cref="GradeRules"/> içindedir.
/// </summary>
public class GradingRuleService(AppDbContext db, IAuditService? audit = null)
{
    // İşlem kaydı (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    /// <summary>Sayfayı görüntüleme: Dekanlık ve bölüm başkanı.</summary>
    public static bool CanViewRules(UserRole role) => role is UserRole.Admin or UserRole.BolumBaskani;

    /// <summary>Kuralı değiştirme: sadece Dekanlık.</summary>
    public static bool CanManageRules(UserRole role) => role == UserRole.Admin;

    /// <summary>
    /// Dönemin kuralı. Kayıt yoksa (eski veri) varsayılan kural döner; bu metot veritabanına yazmaz.
    /// Yetki kontrolü yapmaz: çağıran servis (örn. dönem değerlendirmesi) kendi yetkisini kontrol eder.
    /// </summary>
    public async Task<GradingRuleData> GetRuleAsync(int termId)
    {
        var rule = await db.GradingRules.AsNoTracking()
            .Include(r => r.Letters)
            .Include(r => r.PlanItems)
            .FirstOrDefaultAsync(r => r.AcademicTermId == termId);
        return rule is null ? GradeRules.Default : ToData(rule);
    }

    /// <summary>Sayfa verisi: termId null ise aktif dönem. Dekanlık ve bölüm başkanı (başkan için CanEdit = false).</summary>
    public async Task<GradingRulePage> GetRulePageAsync(int? termId, UserRole role)
    {
        if (!CanViewRules(role))
            return new GradingRulePage { Status = GradingRuleStatus.Forbidden };

        var terms = await db.AcademicTerms.AsNoTracking().ToListAsync();
        var term = termId is null ? terms.FirstOrDefault(t => t.IsActive) : terms.FirstOrDefault(t => t.Id == termId);
        if (term is null)
            return new GradingRulePage { Status = GradingRuleStatus.NotFound };

        return new GradingRulePage
        {
            Status = GradingRuleStatus.Ok,
            TermId = term.Id,
            TermName = TermLabels.Format(term.Year, term.Semester),
            IsReadOnly = !term.IsActive,
            CanEdit = CanManageRules(role),
            Rule = await GetRuleAsync(term.Id),
            Terms = terms
                .OrderByDescending(t => t.Year).ThenByDescending(t => t.Semester)
                .Select(t => new TermOption(t.Id, TermLabels.Format(t.Year, t.Semester), t.IsActive))
                .ToList()
        };
    }

    /// <summary>
    /// Kuralı kaydeder. Sırayla: yetki (Dekanlık) → dönem var mı → dönem aktif mi → doğrulama.
    /// </summary>
    public async Task<GradingRuleSaveResult> SaveRuleAsync(int termId, GradingRuleData data, UserRole role, int? actorUserId = null)
    {
        if (!CanManageRules(role))
            return new GradingRuleSaveResult { Status = GradingRuleStatus.Forbidden };

        var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == termId);
        if (term is null)
            return new GradingRuleSaveResult { Status = GradingRuleStatus.NotFound };
        if (!term.IsActive)
            return new GradingRuleSaveResult { Status = GradingRuleStatus.TermClosed };

        var errors = GradeRules.Validate(data);
        if (errors.Count > 0)
            return new GradingRuleSaveResult { Status = GradingRuleStatus.Invalid, Errors = errors };

        // Varsayılan planı kullanan derslerde sınavı olan bir bileşen plandan çıkarılamaz (sınav plansız kalırdı)
        var blocked = await BlockedByDefaultPlanChangeAsync(termId, data.Plan);
        if (blocked.Count > 0)
            return new GradingRuleSaveResult { Status = GradingRuleStatus.Invalid, Errors = [AssessmentPlans.BlockedMessage(blocked)] };

        var rule = await db.GradingRules.Include(r => r.Letters).Include(r => r.PlanItems)
            .FirstOrDefaultAsync(r => r.AcademicTermId == termId);
        if (rule is null)
        {
            rule = new GradingRule { AcademicTermId = termId };
            db.GradingRules.Add(rule);
        }
        var oldPlan = rule.PlanItems.Count == 0 ? null : AssessmentPlans.Describe(ToPlan(rule.PlanItems));
        var oldThreshold = rule.Id == 0 ? (int?)null : rule.OutcomeThresholdPercent;
        var oldDrop = rule.Id == 0 ? (int?)null : rule.RepeatDropThresholdPoints;
        Apply(rule, data);
        await db.SaveChangesAsync();
        var newPlan = AssessmentPlans.Describe(AssessmentPlans.Ordered(data.Plan));
        var threshold = oldThreshold is int old && old != data.OutcomeThresholdPercent
            ? $"%{old} → %{data.OutcomeThresholdPercent}"
            : $"%{data.OutcomeThresholdPercent}";
        var drop = oldDrop is int od && od != data.RepeatDropThresholdPoints
            ? $"{od} → {data.RepeatDropThresholdPoints} puan"
            : $"{data.RepeatDropThresholdPoints} puan";
        await _audit.LogAsync(AuditAction.GradingRuleChanged, actorUserId,
            $"Notlandırma kuralı kaydedildi ({TermLabels.Format(term.Year, term.Semester)}): varsayılan değerlendirme planı " +
            (oldPlan is null || oldPlan == newPlan ? newPlan : $"{oldPlan} → {newPlan}") + $"; öğrenme çıktısı başarı eşiği {threshold}" +
            $"; tekrarlanan soru düşüş eşiği {drop}.",
            AuditTargets.GradingRule, rule.Id);
        return new GradingRuleSaveResult { Status = GradingRuleStatus.Ok };
    }

    /// <summary>
    /// Dönemin derse özel planı OLMAYAN derslerinde, yeni varsayılan plana göre sınavı plansız kalacak yerler.
    /// </summary>
    private async Task<List<ExamSlot>> BlockedByDefaultPlanChangeAsync(int termId, IReadOnlyList<PlanComponent> newPlan)
    {
        var slots = await db.Exams.AsNoTracking()
            .Where(e => e.Course.AcademicTermId == termId && !e.Course.PlanItems.Any())
            .Select(e => new { e.ExamType, e.Sequence })
            .ToListAsync();
        return AssessmentPlans.BlockedRemovals(newPlan, slots.Select(s => new ExamSlot(s.ExamType, s.Sequence)));
    }

    /// <summary>Yeni bir dönem için kural oluşturur (kaydetmeden; dönemle aynı SaveChanges'te kaydedilir).</summary>
    public static GradingRule CreateRule(AcademicTerm term, GradingRuleData data)
    {
        var rule = new GradingRule { AcademicTerm = term };
        Apply(rule, data);
        return rule;
    }

    /// <summary>Yeni dönem eklenirken: aktif dönemin kuralı kopyalanır (aktif dönemde kural yoksa varsayılan).</summary>
    public static async Task<GradingRule> CreateFromActiveTermAsync(AppDbContext db, AcademicTerm newTerm)
    {
        var active = await db.GradingRules.AsNoTracking()
            .Include(r => r.Letters)
            .Include(r => r.PlanItems)
            .FirstOrDefaultAsync(r => r.AcademicTerm.IsActive);
        return CreateRule(newTerm, active is null ? GradeRules.Default : ToData(active));
    }

    /// <summary>Veritabanı satırlarından plan (sıralı).</summary>
    public static List<PlanComponent> ToPlan(IEnumerable<DefaultPlanItem> items) =>
        AssessmentPlans.Ordered(items.Select(i => new PlanComponent(i.Component, i.Sequence, i.WeightPercent)));

    private static void Apply(GradingRule rule, GradingRuleData data)
    {
        rule.OutcomeThresholdPercent = data.OutcomeThresholdPercent;
        rule.RepeatDropThresholdPoints = data.RepeatDropThresholdPoints;
        // Plan satırları baştan yazılır (satırların kendi kimliği önemli değil; sınavlar bileşen + sıra no ile bağlanır)
        rule.PlanItems.Clear();
        foreach (var item in data.Plan)
            rule.PlanItems.Add(new DefaultPlanItem { Component = item.Component, Sequence = item.Sequence, WeightPercent = item.WeightPercent });

        var existing = rule.Letters.ToDictionary(l => l.Letter);
        foreach (var bound in data.Letters)
        {
            if (existing.TryGetValue(bound.Letter, out var letter))
                letter.MinScore = bound.MinScore;
            else
                rule.Letters.Add(new LetterGradeThreshold { Letter = bound.Letter, MinScore = bound.MinScore });
        }
    }

    private static GradingRuleData ToData(GradingRule rule)
    {
        // Plan satırı yoksa (eski veri) varsayılan plan. Harf sırası GradeRules.LetterOrder'a göre (AA → FF);
        // eksik harf varsa varsayılan harfler kullanılır.
        IReadOnlyList<PlanComponent> plan = rule.PlanItems.Count == 0 ? AssessmentPlans.Default : ToPlan(rule.PlanItems);
        var byLetter = rule.Letters.ToDictionary(l => l.Letter, l => l.MinScore);
        if (!GradeRules.LetterOrder.All(byLetter.ContainsKey))
            return GradeRules.Default with { Plan = plan, OutcomeThresholdPercent = rule.OutcomeThresholdPercent, RepeatDropThresholdPoints = rule.RepeatDropThresholdPoints };
        return new GradingRuleData(plan, GradeRules.LetterOrder.Select(l => new LetterBound(l, byLetter[l])).ToList(), rule.OutcomeThresholdPercent,
            rule.RepeatDropThresholdPoints);
    }
}
