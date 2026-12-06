using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Dersin kullandığı plan: derse özel (IsCustom) veya dönemin varsayılan planı.</summary>
public record EffectivePlan(IReadOnlyList<PlanComponent> Items, bool IsCustom);

public enum CoursePlanStatus
{
    Ok,
    NotFound,
    Forbidden,
    /// <summary>Ders kapalı dönemde; plan sadece görüntülenir.</summary>
    TermClosed,
    /// <summary>Doğrulama hatası veya sınavı olan satır silinmek istendi; Errors listesine bakın.</summary>
    Invalid
}

/// <summary>Ders sayfasındaki "Değerlendirme Planı" bölümü.</summary>
public class CoursePlanView
{
    public CoursePlanStatus Status { get; init; }
    public IReadOnlyList<PlanComponent> Plan { get; init; } = [];
    /// <summary>true: derse özel plan; false: dönemin varsayılan planı ("Varsayılan plan" etiketi).</summary>
    public bool IsCustom { get; init; }
    /// <summary>Dönemin varsayılan planı ("Derse özel plan oluştur" bunu kopyalar).</summary>
    public IReadOnlyList<PlanComponent> DefaultPlan { get; init; } = [];
    /// <summary>Planı değiştirebilir mi: dersin SORUMLU öğretim elemanı ve dönem açık.</summary>
    public bool CanEdit { get; init; }
    /// <summary>Kullanıcı dersin sorumlusu (dönem kapalı olsa da).</summary>
    public bool IsResponsible { get; init; }
    public bool Ok => Status == CoursePlanStatus.Ok;
}

public class CoursePlanSaveResult
{
    public CoursePlanStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public bool Ok => Status == CoursePlanStatus.Ok;

    public string Message => Status switch
    {
        CoursePlanStatus.Ok => string.Empty,
        CoursePlanStatus.Invalid => string.Join(" ", Errors),
        CoursePlanStatus.NotFound => "Ders bulunamadı.",
        CoursePlanStatus.TermClosed => TermClosedText.Message,
        _ => "Değerlendirme planını sadece dersin sorumlu öğretim elemanı değiştirebilir."
    };
}

/// <summary>
/// Ders değerlendirme planı (Yönerge Bölüm 3: "Sınav ağırlıkları dersin değerlendirme esaslarına göre ayarlanabilir").
/// Derse özel plan yoksa dönemin varsayılan planı (Notlandırma Kuralları, Dekanlık) kullanılır.
/// Planı sadece dersin SORUMLU öğretim elemanı değiştirir (yardımcı ve bölüm başkanı görür); kapalı dönemde salt okunur.
/// Plan kuralları <see cref="AssessmentPlans"/> içindedir; her değişiklik işlem kaydına yazılır.
/// </summary>
public class AssessmentPlanService(AppDbContext db, CourseService courses, IAuditService? audit = null)
{
    // İşlem kaydı (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    /// <summary>Dönemin varsayılan planı; kural/satır yoksa (eski veri) <see cref="AssessmentPlans.Default"/>.</summary>
    public static async Task<IReadOnlyList<PlanComponent>> GetDefaultPlanAsync(AppDbContext db, int termId)
    {
        var items = await db.DefaultPlanItems.AsNoTracking()
            .Where(i => i.GradingRule.AcademicTermId == termId)
            .ToListAsync();
        return items.Count == 0 ? AssessmentPlans.Default : GradingRuleService.ToPlan(items);
    }

    /// <summary>
    /// Görev 36: dersin varsayılan planı = dersin döneminin VE fakültesinin kuralındaki plan (fakülte bazlı notlandırma kuralları);
    /// kural/satır yoksa <see cref="AssessmentPlans.Default"/>.
    /// </summary>
    public static async Task<IReadOnlyList<PlanComponent>> GetCourseDefaultPlanAsync(AppDbContext db, int courseId)
    {
        var rule = await (await GradingRuleService.CourseRuleQueryAsync(db, courseId)).AsNoTracking()
            .Include(r => r.PlanItems).FirstOrDefaultAsync();
        return rule is null || rule.PlanItems.Count == 0 ? AssessmentPlans.Default : GradingRuleService.ToPlan(rule.PlanItems);
    }

    /// <summary>
    /// Dersin kullandığı plan (yetki kontrolü YOK: çağıran servis kendi yetkisini kontrol eder).
    /// Derse özel satır varsa onlar, yoksa dersin döneminin varsayılan planı.
    /// </summary>
    public static async Task<EffectivePlan> GetEffectivePlanAsync(AppDbContext db, int courseId)
    {
        var items = await db.CoursePlanItems.AsNoTracking().Where(i => i.CourseId == courseId).ToListAsync();
        if (items.Count > 0)
            return new EffectivePlan(ToPlan(items), true);
        return new EffectivePlan(await GetCourseDefaultPlanAsync(db, courseId), false);
    }

    private static List<PlanComponent> ToPlan(IEnumerable<CoursePlanItem> items) =>
        AssessmentPlans.Ordered(items.Select(i => new PlanComponent(i.Component, i.Sequence, i.WeightPercent)));

    /// <summary>Dersin sorumlu öğretim elemanı mı (yardımcı değil).</summary>
    private Task<bool> IsResponsibleAsync(int courseId, int userId) =>
        db.CourseInstructors.AnyAsync(ci => ci.CourseId == courseId && ci.UserId == userId && ci.Role == InstructorRole.Sorumlu);

    /// <summary>Ders sayfası için plan. Görüntüleme: dersi görebilen herkes (yardımcı, bölüm başkanı dahil).</summary>
    public async Task<CoursePlanView> GetCoursePlanAsync(int courseId, int userId, UserRole role)
    {
        var access = await courses.GetCourseForUserAsync(courseId, userId, role);
        if (access.Status == CourseAccessStatus.NotFound)
            return new CoursePlanView { Status = CoursePlanStatus.NotFound };
        if (access.Status != CourseAccessStatus.Allowed)
            return new CoursePlanView { Status = CoursePlanStatus.Forbidden };

        var course = access.Course!;
        var plan = await GetEffectivePlanAsync(db, courseId);
        var responsible = await IsResponsibleAsync(courseId, userId);
        return new CoursePlanView
        {
            Status = CoursePlanStatus.Ok,
            Plan = plan.Items,
            IsCustom = plan.IsCustom,
            DefaultPlan = await GetCourseDefaultPlanAsync(db, courseId),
            IsResponsible = responsible,
            CanEdit = responsible && !course.IsReadOnly
        };
    }

    /// <summary>Derse özel planı kaydeder ("Derse özel plan oluştur" ve "Planı Düzenle").</summary>
    public Task<CoursePlanSaveResult> SaveCoursePlanAsync(int courseId, IReadOnlyList<PlanComponent> plan, int userId, UserRole role) =>
        ChangeAsync(courseId, plan, userId, role);

    /// <summary>"Varsayılana dön": derse özel plan silinir, dönemin varsayılan planı kullanılır.</summary>
    public Task<CoursePlanSaveResult> ResetToDefaultAsync(int courseId, int userId, UserRole role) =>
        ChangeAsync(courseId, null, userId, role);

    /// <summary>
    /// Sırayla: ders var mı / görebiliyor mu → dönem açık mı → sorumlu mu → doğrulama → sınavı olan satır silinmiyor mu.
    /// newPlan null = varsayılana dön.
    /// </summary>
    private async Task<CoursePlanSaveResult> ChangeAsync(int courseId, IReadOnlyList<PlanComponent>? newPlan, int userId, UserRole role)
    {
        var access = await courses.GetCourseForEditAsync(courseId, userId, role);
        switch (access.Status)
        {
            case CourseAccessStatus.NotFound:
                return new CoursePlanSaveResult { Status = CoursePlanStatus.NotFound };
            case CourseAccessStatus.Forbidden:
                return new CoursePlanSaveResult { Status = CoursePlanStatus.Forbidden };
            case CourseAccessStatus.TermClosed:
                return new CoursePlanSaveResult { Status = CoursePlanStatus.TermClosed };
        }
        if (!await IsResponsibleAsync(courseId, userId))
            return new CoursePlanSaveResult { Status = CoursePlanStatus.Forbidden };

        if (newPlan is not null)
        {
            var errors = AssessmentPlans.ValidateCourse(newPlan);
            if (errors.Count > 0)
                return new CoursePlanSaveResult { Status = CoursePlanStatus.Invalid, Errors = errors };
        }

        var before = await GetEffectivePlanAsync(db, courseId);
        var target = newPlan ?? await GetCourseDefaultPlanAsync(db, courseId);

        // Sınavı olan bir bileşen plandan çıkarılamaz (Final silinirse Bütünleme de plansız kalır)
        var examSlots = await db.Exams.AsNoTracking().Where(e => e.CourseId == courseId)
            .Select(e => new { e.ExamType, e.Sequence }).ToListAsync();
        var blocked = AssessmentPlans.BlockedRemovals(target, examSlots.Select(s => new ExamSlot(s.ExamType, s.Sequence)));
        if (blocked.Count > 0)
            return new CoursePlanSaveResult { Status = CoursePlanStatus.Invalid, Errors = [AssessmentPlans.BlockedMessage(blocked)] };

        // Eski satırlar silinir, yenileri eklenir (tek işlemde)
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.CoursePlanItems.Where(i => i.CourseId == courseId).ExecuteDeleteAsync();
        if (newPlan is not null)
        {
            db.CoursePlanItems.AddRange(newPlan.Select(p => new CoursePlanItem
            {
                CourseId = courseId, Component = p.Component, Sequence = p.Sequence, WeightPercent = p.WeightPercent
            }));
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();

        var oldText = $"{AssessmentPlans.Describe(before.Items)} ({(before.IsCustom ? "derse özel" : "varsayılan")})";
        var newText = $"{AssessmentPlans.Describe(AssessmentPlans.Ordered(target))} ({(newPlan is null ? "varsayılan" : "derse özel")})";
        if (oldText != newText)
        {
            var (label, department) = await _audit.DescribeCourseAsync(courseId);
            await _audit.LogAsync(AuditAction.AssessmentPlanChanged, userId,
                $"Değerlendirme planı değişti: {label}: {oldText} → {newText}.", AuditTargets.Course, courseId, department);
        }
        return new CoursePlanSaveResult { Status = CoursePlanStatus.Ok };
    }
}
