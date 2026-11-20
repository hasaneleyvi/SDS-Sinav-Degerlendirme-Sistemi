using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public record TermRow(int Id, string Year, Semester Semester, string Name, bool IsActive, int CourseCount);

public enum TermActionStatus
{
    Ok,
    Forbidden,
    NotFound,
    /// <summary>Form hatası; Errors listesine bakın.</summary>
    Invalid
}

public class TermActionResult
{
    public TermActionStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public int TermId { get; init; }
    public bool Ok => Status == TermActionStatus.Ok;

    public string Message => Status switch
    {
        TermActionStatus.Ok => string.Empty,
        TermActionStatus.Invalid => string.Join(" ", Errors),
        TermActionStatus.NotFound => "Dönem bulunamadı.",
        _ => "Bu işlem için yetkiniz yok."
    };
}

/// <summary>"Dersleri Aktar" sonucu: kopyalanan ve (hedefte zaten olduğu için) atlanan dersler.</summary>
public class CourseTransferResult : TermActionResult
{
    public List<string> Copied { get; init; } = [];
    public List<string> Skipped { get; init; } = [];
}

/// <summary>
/// Akademik dönemler. Dönem listesini ve "Dersleri Aktar"ı Admin ve bölüm başkanı kullanır (başkan sadece kendi
/// bölümünün derslerini aktarır); dönem ekleme ve "Aktif Yap" sadece Dekanlığındır (Admin).
/// Dönem silinmez (geçmiş veriler korunur). Aynı anda tek aktif dönem vardır; aktif olmayan dönemler salt okunurdur.
/// </summary>
public partial class TermService(AppDbContext db, IAuditService? audit = null)
{
    // İşlem kaydı (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    /// <summary>Dönem listesi ve ders aktarımı.</summary>
    public static bool CanManageTerms(UserRole role) => role is UserRole.Admin or UserRole.BolumBaskani;

    /// <summary>Dönem ekleme ve aktif dönemi değiştirme: sadece Dekanlık.</summary>
    public static bool CanEditTerms(UserRole role) => role == UserRole.Admin;

    public const int FirstOptionYear = 2025;
    public const int LastOptionYear = 2039;
    public const string SameTermError = "Kaynak ve hedef dönem aynı olamaz.";

    /// <summary>"Yeni Dönem" açılır listesi: 2025-2026 … 2039-2040.</summary>
    public static IReadOnlyList<string> YearOptions { get; } =
        Enumerable.Range(FirstOptionYear, LastOptionYear - FirstOptionYear + 1)
            .Select(y => $"{y}-{y + 1}")
            .ToList();

    /// <summary>
    /// Dönem listesi. "Ders Sayısı": Dekanlık için tüm bölümler, bölüm başkanı için sadece kendi bölümünün dersleri
    /// (başkan Dersler listesinde de sadece kendi bölümünü görür). Yetki yoksa null.
    /// </summary>
    public async Task<List<TermRow>?> GetTermsAsync(int actorUserId, UserRole role)
    {
        if (!CanManageTerms(role))
            return null;
        var headDepartment = await DepartmentScope.HeadedDepartmentAsync(db, actorUserId, role);
        if (role == UserRole.BolumBaskani && headDepartment is null)
            return null;
        // Görev 36: dönemler üniversite geneli; Dekanlığın gördüğü ders sayısı sadece kendi fakültesi
        var faculty = await FacultyScope.DeanAsync(db, actorUserId, role);
        if (role == UserRole.Admin && !faculty.Allowed)
            return null;
        int? facultyId = role == UserRole.Admin && !faculty.Unrestricted ? faculty.FacultyId : null;

        var rows = await db.AcademicTerms.AsNoTracking()
            .Select(t => new
            {
                t.Id, t.Year, t.Semester, t.IsActive,
                CourseCount = t.Courses.Count(c => (headDepartment == null || c.DepartmentId == headDepartment)
                    && (facultyId == null || c.Department.FacultyId == facultyId))
            })
            .ToListAsync();
        return rows
            .OrderByDescending(t => t.Year).ThenByDescending(t => t.Semester)
            .Select(t => new TermRow(t.Id, t.Year, t.Semester, TermLabels.Format(t.Year, t.Semester), t.IsActive, t.CourseCount))
            .ToList();
    }

    /// <summary>Yeni dönem (aktif değil); aktif dönemin notlandırma kuralları kopyalanır. Öğretim yılı "2026-2027" biçiminde, ardışık iki yıl olmalı.</summary>
    public async Task<TermActionResult> AddTermAsync(string year, Semester semester, UserRole role, int? actorUserId = null)
    {
        if (!CanEditTerms(role))
            return new TermActionResult { Status = TermActionStatus.Forbidden };

        year = (year ?? string.Empty).Trim();
        if (ValidateYear(year) is { } error)
            return Invalid(error);
        if (!Enum.IsDefined(semester))
            return Invalid("Dönem geçersiz.");
        if (await db.AcademicTerms.AnyAsync(t => t.Year == year && t.Semester == semester))
            return Invalid($"{TermLabels.Format(year, semester)} dönemi zaten kayıtlı.");

        var term = new AcademicTerm { Year = year, Semester = semester, IsActive = false };
        db.AcademicTerms.Add(term);
        // Notlandırma kuralları aktif dönemden kopyalanır (dönemle aynı SaveChanges'te kaydedilir)
        db.GradingRules.AddRange(await GradingRuleService.CreateFromActiveTermAsync(db, term));
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Invalid($"{TermLabels.Format(year, semester)} dönemi zaten kayıtlı.");
        }
        await _audit.LogAsync(AuditAction.TermCreated, actorUserId, $"Dönem eklendi: {TermLabels.Format(year, semester)}.",
            AuditTargets.Term, term.Id);
        return new TermActionResult { Status = TermActionStatus.Ok, TermId = term.Id };
    }

    /// <summary>Dönemi aktif yapar; diğer tüm dönemler aynı işlemde pasif olur (tek aktif dönem).</summary>
    public async Task<TermActionResult> SetActiveAsync(int termId, UserRole role, int? actorUserId = null)
    {
        if (!CanEditTerms(role))
            return new TermActionResult { Status = TermActionStatus.Forbidden };

        var terms = await db.AcademicTerms.ToListAsync();
        if (terms.All(t => t.Id != termId))
            return new TermActionResult { Status = TermActionStatus.NotFound };

        foreach (var term in terms)
            term.IsActive = term.Id == termId;
        await db.SaveChangesAsync();
        var active = terms.First(t => t.Id == termId);
        await _audit.LogAsync(AuditAction.TermActivated, actorUserId,
            $"Aktif dönem: {TermLabels.Format(active.Year, active.Semester)}.", AuditTargets.Term, termId);
        return new TermActionResult { Status = TermActionStatus.Ok, TermId = termId };
    }

    /// <summary>
    /// Kaynak dönemin derslerini hedef döneme kopyalar: kod, ad, öğretim türü, sınıf, eğitmenler ve öğrenme çıktıları.
    /// Sınavlar KOPYALANMAZ. Hedefte aynı kod + öğretim türüyle ders varsa atlanır ve raporlanır.
    /// Dekanlık tüm bölümlerin, bölüm başkanı sadece kendi bölümünün derslerini aktarır.
    /// </summary>
    public async Task<CourseTransferResult> CopyCoursesAsync(int sourceTermId, int targetTermId, int actorUserId, UserRole role)
    {
        if (!CanManageTerms(role))
            return new CourseTransferResult { Status = TermActionStatus.Forbidden };
        var headDepartment = await DepartmentScope.HeadedDepartmentAsync(db, actorUserId, role);
        if (role == UserRole.BolumBaskani && headDepartment is null)
            return new CourseTransferResult { Status = TermActionStatus.Forbidden };
        // Görev 36: Dekanlık sadece kendi fakültesinin derslerini aktarır
        var faculty = await FacultyScope.DeanAsync(db, actorUserId, role);
        if (role == UserRole.Admin && !faculty.Allowed)
            return new CourseTransferResult { Status = TermActionStatus.Forbidden };
        int? facultyId = role == UserRole.Admin && !faculty.Unrestricted ? faculty.FacultyId : null;
        if (sourceTermId == targetTermId)
            return new CourseTransferResult { Status = TermActionStatus.Invalid, Errors = [SameTermError] };

        var termIds = new[] { sourceTermId, targetTermId };
        if (await db.AcademicTerms.CountAsync(t => termIds.Contains(t.Id)) != 2)
            return new CourseTransferResult { Status = TermActionStatus.NotFound };

        var sources = await db.Courses.AsNoTracking()
            .Where(c => c.AcademicTermId == sourceTermId)
            .Where(c => headDepartment == null || c.DepartmentId == headDepartment)
            .Where(c => facultyId == null || c.Department.FacultyId == facultyId)
            .Include(c => c.CourseInstructors)
            .OrderBy(c => c.ClassLevel).ThenBy(c => c.Code)
            .ToListAsync();
        var sourceIds = sources.Select(c => c.Id).ToList();
        var outcomes = (await OutcomeStore.Current(db.LearningOutcomes.AsNoTracking())
                .Where(o => sourceIds.Contains(o.CourseId))
                .ToListAsync())
            .GroupBy(o => o.CourseId)
            .ToDictionary(g => g.Key, g => g.OrderBy(o => o.OrderNo).ToList());
        var existing = (await db.Courses.AsNoTracking()
                .Where(c => c.AcademicTermId == targetTermId)
                .Select(c => new { c.Code, c.EducationType })
                .ToListAsync())
            .Select(c => (c.Code, c.EducationType))
            .ToHashSet();

        var copied = new List<string>();
        var skipped = new List<string>();
        var newOutcomes = new List<(Course Course, List<LearningOutcome> Items)>();
        foreach (var source in sources)
        {
            var label = $"{source.Code} {source.Name}";
            if (!existing.Add((source.Code, source.EducationType)))
            {
                skipped.Add(label);
                continue;
            }

            var course = new Course
            {
                Code = source.Code,
                Name = source.Name,
                AcademicTermId = targetTermId,
                EducationType = source.EducationType,
                ClassLevel = source.ClassLevel,
                DepartmentId = source.DepartmentId,
                CurriculumSemester = source.CurriculumSemester,
                Credit = source.Credit,
                Ects = source.Ects
            };
            // Sadece sorumlu eğitmenler aktarılır; yardımcılık o ders ve dönem için geçerlidir
            foreach (var instructor in source.CourseInstructors.Where(ci => ci.Role == InstructorRole.Sorumlu))
                course.CourseInstructors.Add(new CourseInstructor { Course = course, UserId = instructor.UserId, Role = InstructorRole.Sorumlu });
            db.Courses.Add(course);
            newOutcomes.Add((course, outcomes.GetValueOrDefault(source.Id) ?? []));
            copied.Add(label);
        }

        // Öğrenme çıktıları ders seviyesindedir: aynı sıra ve metinle yeni derse kopyalanır
        foreach (var (course, items) in newOutcomes)
        {
            foreach (var outcome in items)
                db.LearningOutcomes.Add(new LearningOutcome
                {
                    Course = course, OrderNo = outcome.OrderNo, Code = outcome.Code, Text = outcome.Text, Source = outcome.Source,
                    Version = outcome.Version   // sadece güncel sürüm kopyalanır; kod ve sürüm no aynı kalır (dönemler arası karşılaştırma)
                });
        }

        // Tek SaveChanges: dersler, eğitmenler ve çıktılar ya hep birlikte kaydedilir ya hiç
        await db.SaveChangesAsync();

        var termNames = (await db.AcademicTerms.AsNoTracking().Where(t => termIds.Contains(t.Id)).ToListAsync())
            .ToDictionary(t => t.Id, t => TermLabels.Format(t.Year, t.Semester));
        await _audit.LogAsync(AuditAction.CoursesTransferred, actorUserId,
            $"Dersler aktarıldı: {termNames[sourceTermId]} → {termNames[targetTermId]}; {copied.Count} ders kopyalandı, {skipped.Count} ders atlandı.",
            AuditTargets.Term, targetTermId, headDepartment);
        return new CourseTransferResult { Status = TermActionStatus.Ok, TermId = targetTermId, Copied = copied, Skipped = skipped };
    }

    /// <summary>"2026-2027" biçimi ve ardışık yıllar; hata yoksa null.</summary>
    public static string? ValidateYear(string year)
    {
        var match = YearRegex().Match(year);
        if (!match.Success)
            return "Öğretim yılı YYYY-YYYY biçiminde olmalıdır (örn. 2026-2027).";
        var first = int.Parse(match.Groups[1].Value);
        var second = int.Parse(match.Groups[2].Value);
        if (second != first + 1)
            return "Öğretim yılındaki ikinci yıl, birinciden bir fazla olmalıdır (örn. 2026-2027).";
        if (first is < 2000 or > 2100)
            return "Öğretim yılı geçersiz.";
        return null;
    }

    private static TermActionResult Invalid(string error) =>
        new() { Status = TermActionStatus.Invalid, Errors = [error] };

    [GeneratedRegex(@"^(\d{4})-(\d{4})$")]
    private static partial Regex YearRegex();
}
