using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services.Reports;

namespace Sds.Web.Services;

/// <summary>Bir değerlendirme bileşeninin aktif dönemdeki durumu.</summary>
public enum ComponentState { Tamamlandi, Taslak, Girilmedi }

/// <summary>Dersin bir bileşeni (plan satırı; varsa Bütünleme ayrıca): ad, ağırlık (Bütünleme için null), durum.</summary>
public record ComponentStatus(string Name, int? WeightPercent, ComponentState State)
{
    public string StateText => State switch
    {
        ComponentState.Tamamlandi => "Tamamlandı",
        ComponentState.Taslak => "Taslak",
        _ => "Girilmedi"
    };
}

/// <summary>
/// Bir dersin değerlendirme durumu. Missing: Dönem Değerlendirmesi için eksik plan satırları (Dönem Değerlendirme
/// kartıyla AYNI kural: <see cref="AssessmentPlans.MissingComponents"/>). Boşsa dönem değerlendirmesi hazır.
/// </summary>
public record CourseEvaluationStatus(
    int CourseId, string Code, string Name, string Instructors,
    IReadOnlyList<ComponentStatus> Components, IReadOnlyList<string> Missing)
{
    public bool Ready => Missing.Count == 0;
    public int CompletedCount => Components.Count(c => c.State == ComponentState.Tamamlandi);
    public int DraftCount => Components.Count(c => c.State == ComponentState.Taslak);
    public int NotEnteredCount => Components.Count(c => c.State == ComponentState.Girilmedi);
}

public class EvaluationStatusReport
{
    public ReportStatus Status { get; init; }
    public bool Ok => Status == ReportStatus.Ok;
    public int DepartmentId { get; init; }
    public string DepartmentName { get; init; } = string.Empty;
    public string TermName { get; init; } = string.Empty;
    public List<CourseEvaluationStatus> Courses { get; init; } = [];

    public int ReadyCount => Courses.Count(c => c.Ready);
    public int CompletedCount => Courses.Sum(c => c.CompletedCount);
    public int DraftCount => Courses.Sum(c => c.DraftCount);
    public int NotEnteredCount => Courses.Sum(c => c.NotEnteredCount);
}

/// <summary>
/// Görev 35 — "Değerlendirme Durumu" (Yönerge §2: Bölüm Başkanlığı "değerlendirmelerin tamamlanmasını izler"). SADECE GÖRÜNTÜLEME.
/// Aktif dönemde bölümün her dersi için plandaki bileşenler Tamamlandı / Taslak / Girilmedi ve dönem değerlendirmesi hazır mı.
/// Yeni kural yazmaz: plan <see cref="AssessmentPlanService.GetEffectivePlanAsync"/>, sınavlar <see cref="ExamService.ListExamsAsync"/>,
/// hazır olma <see cref="AssessmentPlans.MissingComponents"/> (Dönem Değerlendirme kartıyla aynı).
/// Yetki SUNUCUDA (Bölüm Raporu ile aynı kural): bölüm başkanı sadece kendi bölümü (başka bölüm istenirse Forbidden),
/// Dekanlık tüm bölümler, diğer roller Forbidden.
/// </summary>
public class EvaluationStatusService(AppDbContext db)
{
    // Görev 37 (Madde 11): Dekanlık'tan kaldırıldı; sadece bölüm başkanı (kendi bölümü).
    public static bool CanView(UserRole role) => role == UserRole.BolumBaskani;

    public Task<List<DepartmentOption>> GetDepartmentOptionsAsync(int userId, UserRole role) =>
        DepartmentReportService.GetDepartmentOptionsAsync(db, userId, role);

    public async Task<EvaluationStatusReport> GetAsync(int? departmentId, int userId, UserRole role)
    {
        if (!CanView(role))
            return new EvaluationStatusReport { Status = ReportStatus.Forbidden };
        var (status, id) = await DepartmentReportService.ResolveDepartmentAsync(db, departmentId, userId, role);
        if (status != ReportStatus.Ok)
            return new EvaluationStatusReport { Status = status };
        var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.IsActive);
        if (term is null)
            return new EvaluationStatusReport { Status = ReportStatus.NotFound };

        var department = await db.Departments.AsNoTracking().FirstAsync(d => d.Id == id);
        var courses = await db.Courses.AsNoTracking()
            .Where(c => c.DepartmentId == department.Id && c.AcademicTermId == term.Id)
            .OrderBy(c => c.ClassLevel).ThenBy(c => c.Code)
            .Select(c => new
            {
                c.Id, c.Code, c.Name,
                Instructors = c.CourseInstructors.Where(ci => ci.Role == InstructorRole.Sorumlu).Select(ci => ci.User.FullName).ToList()
            })
            .ToListAsync();

        var rows = new List<CourseEvaluationStatus>();
        foreach (var course in courses)
        {
            var plan = await AssessmentPlanService.GetEffectivePlanAsync(db, course.Id);
            var exams = await ExamService.ListExamsAsync(db, course.Id);
            rows.Add(new CourseEvaluationStatus(course.Id, course.Code, course.Name,
                string.Join(", ", course.Instructors.Order(StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), false))),
                Components(plan.Items, exams), AssessmentPlans.MissingComponents(plan.Items, exams)));
        }

        return new EvaluationStatusReport
        {
            Status = ReportStatus.Ok,
            DepartmentId = department.Id,
            DepartmentName = department.Name,
            TermName = TermLabels.Format(term.Year, term.Semester),
            Courses = rows
        };
    }

    /// <summary>
    /// Saf: plan satırları sırasıyla (ağırlıklı) + girilmişse Bütünleme (ağırlıksız, Final'in yerine geçer).
    /// Bileşenin sınavı Tamamlandı → Tamamlandı; sadece Taslak → Taslak; sınav yok → Girilmedi.
    /// </summary>
    public static List<ComponentStatus> Components(IEnumerable<PlanComponent> plan, IEnumerable<ExamInfo> exams)
    {
        var list = exams.ToList();
        ComponentState StateOf(ExamSlot slot)
        {
            var slotExams = list.Where(e => e.Slot == slot).ToList();
            if (slotExams.Any(e => e.Status == ExamStatus.Tamamlandi)) return ComponentState.Tamamlandi;
            return slotExams.Count > 0 ? ComponentState.Taslak : ComponentState.Girilmedi;
        }

        var result = AssessmentPlans.Ordered(plan)
            .Select(p => new ComponentStatus(p.Label, p.WeightPercent, StateOf(p.Slot)))
            .ToList();
        var items = plan.ToList();
        if (AssessmentPlans.HasFinal(items) && list.Any(e => e.Slot == AssessmentPlans.MakeupSlot))
            result.Add(new ComponentStatus(AssessmentPlans.MakeupSlot.Label, null, StateOf(AssessmentPlans.MakeupSlot)));
        return result;
    }
}
