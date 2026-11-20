using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Bir sınavın puanları (öğrenci no → puan). Listede olup sınava girmeyen öğrencinin puanı null ("G").
/// Listede hiç olmayan öğrenci sözlükte yoktur ("—").
/// </summary>
public record TermExamScores(IReadOnlyDictionary<string, decimal?> Scores);

/// <summary>Tablodaki bir sınav hücresi. Listed = öğrenci bu sınavın listesinde; Score null ise Girmedi.</summary>
public record TermExamCell(bool Listed, decimal? Score)
{
    public static readonly TermExamCell NotListed = new(false, null);
    public bool Absent => Listed && Score is null;
    /// <summary>Hesapta kullanılan değer: Girmedi ve listede olmayan = 0.</summary>
    public decimal Value => Score ?? 0;
}

public record TermStudent(string StudentNumber, string FullName);

/// <param name="Cells">Plan satırlarıyla aynı sırada hücreler (Final sütununda Final'in kendi puanı).</param>
/// <param name="Makeup">Bütünleme hücresi (planda Final yoksa NotListed).</param>
/// <param name="UsedMakeup">Bütünleme puanı var: Final yerine Bütünleme hesaba katıldı.</param>
public record TermGradeRow(
    int RowNo, string StudentNumber, string FullName,
    IReadOnlyList<TermExamCell> Cells, TermExamCell Makeup, bool UsedMakeup,
    decimal Average, string Letter)
{
    public bool Passed => GradeRules.IsPassing(Letter);
}

public enum TermEvaluationStatus
{
    Ok,
    NotFound,
    Forbidden,
    /// <summary>Planın tüm bileşenleri henüz tamamlanmadı (bkz. Missing).</summary>
    NotAvailable
}

public class TermEvaluationResult
{
    public TermEvaluationStatus Status { get; init; }
    public CourseSummary? Course { get; init; }
    public GradingRuleData Rule { get; init; } = GradeRules.Default;
    /// <summary>Hesapta kullanılan plan (sütunlar bu sırada).</summary>
    public IReadOnlyList<PlanComponent> Plan { get; init; } = [];
    /// <summary>Derse özel plan mı (değilse dönemin varsayılan planı).</summary>
    public bool IsCustomPlan { get; init; }
    /// <summary>Planda Final var: Bütünleme sütunu gösterilir.</summary>
    public bool HasMakeup => AssessmentPlans.HasFinal(Plan);
    /// <summary>NotAvailable ise tamamlanmamış bileşenler (örn. "Proje", "Final").</summary>
    public List<string> Missing { get; init; } = [];
    public List<TermGradeRow> Rows { get; init; } = [];
    public int StudentCount => Rows.Count;
    /// <summary>Tüm öğrencilerin ağırlıklı ortalamalarının ortalaması (2 ondalık); öğrenci yoksa null.</summary>
    public decimal? ClassAverage { get; init; }
    /// <summary>FF olmayan / toplam öğrenci (%, 1 ondalık); öğrenci yoksa null.</summary>
    public decimal? SuccessRate { get; init; }
    public bool Ok => Status == TermEvaluationStatus.Ok;
}

/// <summary>
/// Dönem Değerlendirmesi: dersin değerlendirme planına göre ağırlıklı ortalama ve harf notu.
/// Her plan satırı bir sütundur; Bütünleme puanı varsa Final'in yerine geçer (düşük olsa bile).
/// Puanlar Adım 4'teki son puandır (ScoreRow.DisplayScore: bonus, manuel düzeltme ve proje dahil).
/// Hesaplama <see cref="Calculate"/> içinde (saf, veritabanı yok); kurallar <see cref="GradeRules"/> ve <see cref="AssessmentPlans"/> içinde.
/// </summary>
public class TermEvaluationService(AppDbContext db, CourseService courses, GradingRuleService rules)
{
    /// <summary>Kart/sayfa açılma koşulu: plandaki her satırın sınavı tamamlandı (Final için Final veya Bütünleme).</summary>
    public static bool IsAvailable(IEnumerable<PlanComponent> plan, IEnumerable<ExamInfo> courseExams) =>
        AssessmentPlans.MissingComponents(plan, courseExams).Count == 0;

    public async Task<TermEvaluationResult> GetEvaluationAsync(int courseId, int userId, UserRole role)
    {
        // Yetki sunucuda: dersin eğitmeni veya bölüm başkanı (kapalı dönemde de görüntülenir)
        var access = await courses.GetCourseForUserAsync(courseId, userId, role);
        if (access.Status == CourseAccessStatus.NotFound)
            return new TermEvaluationResult { Status = TermEvaluationStatus.NotFound };
        if (access.Status != CourseAccessStatus.Allowed)
            return new TermEvaluationResult { Status = TermEvaluationStatus.Forbidden };
        return await EvaluateAsync(courseId, access.Course!);
    }

    /// <summary>
    /// Dönem Değerlendirme hesabı — YETKİ KONTROLÜ YOK (çağıran kontrol eder). <see cref="GetEvaluationAsync"/> ve Görev 29 bölüm/fakülte
    /// raporu (bölüm başkanı kendi bölümü, Dekanlık tüm bölümler) AYNI hesabı kullanır. course: sayfa için ders özeti (rapor için null olabilir).
    /// </summary>
    internal async Task<TermEvaluationResult> EvaluateAsync(int courseId, CourseSummary? course)
    {
        var termId = course?.TermId ?? await db.Courses.AsNoTracking().Where(c => c.Id == courseId).Select(c => c.AcademicTermId).FirstAsync();
        var plan = await AssessmentPlanService.GetEffectivePlanAsync(db, courseId);
        var courseExams = await ExamService.ListExamsAsync(db, courseId);
        var missing = AssessmentPlans.MissingComponents(plan.Items, courseExams);
        if (missing.Count > 0)
        {
            return new TermEvaluationResult
            {
                Status = TermEvaluationStatus.NotAvailable, Course = course, Plan = plan.Items, IsCustomPlan = plan.IsCustom, Missing = missing
            };
        }

        // Sadece planın izin verdiği ve tamamlanmış sınavlar hesaba katılır (taslak sınavın puanları kesin değildir)
        var names = new Dictionary<string, string>();
        var bySlot = new Dictionary<ExamSlot, TermExamScores>();
        foreach (var exam in courseExams.Where(e => e.Status == ExamStatus.Tamamlandi && AssessmentPlans.AllowsSlot(plan.Items, e.Slot)))
        {
            var examRows = await ScoringService.LoadRowsAsync(db, exam.Id);
            foreach (var row in examRows)
                names.TryAdd(row.StudentNumber, row.FullName);
            bySlot[exam.Slot] = new TermExamScores(examRows.ToDictionary(r => r.StudentNumber, r => r.DisplayScore));
        }

        // Görev 36: dersin fakültesinin kuralı (dönem + fakülte)
        var rule = await rules.GetCourseRuleAsync(courseId);
        var students = names.Select(n => new TermStudent(n.Key, n.Value)).ToList();
        var rows = Calculate(students, plan.Items, bySlot, rule.Letters);

        return new TermEvaluationResult
        {
            Status = TermEvaluationStatus.Ok,
            Course = course,
            Rule = rule,
            Plan = plan.Items,
            IsCustomPlan = plan.IsCustom,
            Rows = rows,
            ClassAverage = ClassAverage(rows),
            SuccessRate = SuccessRate(rows)
        };
    }

    /// <summary>
    /// Saf hesaplama. Öğrenci listesi öğrenci numarasına göre sıralanır.
    /// Ortalama = Σ (puan × ağırlık / 100); Final satırında Bütünleme puanı varsa (düşük olsa bile) Bütünleme kullanılır.
    /// Girmedi ve listede olmayan = 0. Ortalama ve harf <see cref="GradeRules"/> ile hesaplanır.
    /// </summary>
    public static List<TermGradeRow> Calculate(
        IReadOnlyCollection<TermStudent> students,
        IReadOnlyList<PlanComponent> plan,
        IReadOnlyDictionary<ExamSlot, TermExamScores> scores,
        IReadOnlyList<LetterBound> letters)
    {
        var hasFinal = AssessmentPlans.HasFinal(plan);
        return students
            .GroupBy(s => s.StudentNumber)
            .Select(g => g.First())
            .OrderBy(s => s.StudentNumber, StringComparer.Ordinal)
            .Select((student, index) =>
            {
                var cells = plan.Select(p => Cell(scores.GetValueOrDefault(p.Slot), student.StudentNumber)).ToList();
                var makeup = hasFinal ? Cell(scores.GetValueOrDefault(AssessmentPlans.MakeupSlot), student.StudentNumber) : TermExamCell.NotListed;
                var useMakeup = makeup.Score is not null;

                var parts = plan.Select((p, i) =>
                    (p.Component == ExamType.Final && useMakeup ? makeup.Value : cells[i].Value, p.WeightPercent));
                var average = GradeRules.WeightedAverage(parts);
                var letter = GradeRules.LetterFor(average, letters);

                return new TermGradeRow(index + 1, student.StudentNumber, student.FullName,
                    cells, makeup, useMakeup, average, letter);
            })
            .ToList();
    }

    /// <summary>Dönemin ağırlıklı ortalaması: tüm öğrencilerin ortalamalarının ortalaması (2 ondalık).</summary>
    public static decimal? ClassAverage(IReadOnlyCollection<TermGradeRow> rows) =>
        rows.Count == 0 ? null : Math.Round(rows.Average(r => r.Average), 2, MidpointRounding.AwayFromZero);

    /// <summary>Başarı oranı: FF olmayan / toplam öğrenci (%, 1 ondalık).</summary>
    public static decimal? SuccessRate(IReadOnlyCollection<TermGradeRow> rows) =>
        rows.Count == 0 ? null : Math.Round(rows.Count(r => r.Passed) * 100m / rows.Count, 1, MidpointRounding.AwayFromZero);

    private static TermExamCell Cell(TermExamScores? exam, string studentNumber) =>
        exam is not null && exam.Scores.TryGetValue(studentNumber, out var score)
            ? new TermExamCell(true, score)
            : TermExamCell.NotListed;
}
