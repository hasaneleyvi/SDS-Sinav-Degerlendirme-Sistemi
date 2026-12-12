using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services.Reports;

/// <summary>
/// Bölüm raporunda bir ders (dönem özeti). Sayılar Dönem Değerlendirme ile AYNI hesaptan (<see cref="TermEvaluationService"/>);
/// değerlendirme tamamlanmadıysa (plandaki bileşenler eksik) sayılar boş, Missing dolu. ÖÇ özeti Dönem Analiz Raporu'nun ÖÇ hesabından.
/// </summary>
public record DepartmentCourseSummary(
    int CourseId, string Code, string Name, string Instructors, bool Completed, IReadOnlyList<string> Missing,
    int? StudentCount, decimal? Mean, decimal? PassRate, string OutcomeSummary)
{
    /// <summary>Ölçülen ÖÇ satırı / tüm ÖÇ satırları (Dönem Analiz Raporu satırları).</summary>
    public int OutcomeMeasured { get; init; }
    public int OutcomeTotal { get; init; }
    /// <summary>Görev 41-D: raporlar Bölüm Başkanlığına gönderildi mi. Gönderilmemiş ders sayılara girmez ("Henüz gönderilmedi").</summary>
    public bool Submitted { get; init; } = true;
    public string CompletedText => !Submitted ? NotSubmittedText : Completed ? "Evet" : $"Hayır (eksik: {string.Join(", ", Missing)})";
    public const string NotSubmittedText = "Henüz gönderilmedi";
}

/// <summary>Fakülte raporunda bir bölüm: bölümün derslerinin birleşik özeti (sadece değerlendirmesi tamamlanmış dersler sayılara girer).</summary>
public record DepartmentSummaryRow(
    int DepartmentId, string Code, string Name, string? Head, int CourseCount, int CompletedCount,
    int StudentCount, decimal? Mean, decimal? PassRate, string OutcomeSummary);

public class DepartmentReport
{
    public ReportStatus Status { get; init; }
    public bool Ok => Status == ReportStatus.Ok;
    public int DepartmentId { get; init; }
    public string DepartmentName { get; init; } = string.Empty;
    public string DepartmentCode { get; init; } = string.Empty;
    public string FacultyName { get; init; } = string.Empty;
    public int TermId { get; init; }
    public string Year { get; init; } = string.Empty;
    public Semester Semester { get; init; }
    public string TermName => TermLabels.Format(Year, Semester);
    public List<DepartmentCourseSummary> Courses { get; init; } = [];
    public int CompletedCount => Courses.Count(c => c.Completed);
}

/// <summary>Görev 36: Fakülte Raporu sayfasındaki fakülte seçeneği.</summary>
public record FacultyOption(int Id, string Name);

public class FacultyReport
{
    public ReportStatus Status { get; init; }
    public bool Ok => Status == ReportStatus.Ok;
    /// <summary>Görev 36: raporun fakültesi (tek fakülte uyumluluğunda null = tüm bölümler).</summary>
    public int? FacultyId { get; init; }
    public string FacultyName { get; init; } = string.Empty;
    public int TermId { get; init; }
    public string Year { get; init; } = string.Empty;
    public Semester Semester { get; init; }
    public string TermName => TermLabels.Format(Year, Semester);
    public List<DepartmentSummaryRow> Departments { get; init; } = [];
}


/// <summary>
/// Bölüm ve fakülte raporları (Görev 29, Yönerge §2 ve §5): bölümdeki derslerin dönem özeti; fakültede bölüm bazında aynı özet.
/// Yeni hesap yazmaz: ders sayıları <see cref="TermEvaluationService.EvaluateAsync"/> (Dönem Değerlendirme), ÖÇ özeti
/// <see cref="TermAnalysisService.TermOutcomeRowsAsync"/> (Dönem Analiz Raporu). Bölüm birleşik ortalaması ve geçme oranı
/// tamamlanmış derslerin tüm öğrenci satırlarıyla AYNI fonksiyonlardan (<see cref="TermEvaluationService.ClassAverage"/>, <see cref="TermEvaluationService.SuccessRate"/>).
/// Yetki SUNUCUDA: bölüm raporu = Bölüm Başkanı (sadece kendi bölümü, veritabanından) veya Dekanlık (tüm bölümler); fakülte raporu = sadece Dekanlık.
/// </summary>
public class DepartmentReportService(AppDbContext db, TermEvaluationService evaluation)
{
    public const string AggregateNote =
        "Sadece raporları Bölüm Başkanlığına gönderilmiş dersler sayılır (Görev 41-D). " +
        "Bölüm ortalaması ve geçme oranı: değerlendirmesi tamamlanmış derslerin tüm öğrenci kayıtları birlikte (Dönem Değerlendirme ile aynı fonksiyon; " +
        "aynı öğrenci iki derste ise iki kayıt sayılır). Değerlendirmesi tamamlanmamış dersler sayılara girmez.";

    public static bool CanViewDepartmentReport(UserRole role) => role is UserRole.Admin or UserRole.BolumBaskani;
    /// <summary>
    /// Görev 36: Dekanlık kendi fakültesinin raporunu görür. Görev 42-A (hoca 10-12): Rektörlük Fakülte Raporu'nu artık GÖRMEZ
    /// (menü, sayfa ve indirme adresi; sunucuda).
    /// </summary>
    public static bool CanViewFacultyReport(UserRole role) => role is UserRole.Admin;

    /// <summary>
    /// Raporu açılacak bölüm: başkan için başkanı olduğu bölüm (başka bölüm istenirse Forbidden); Dekanlık için istenen bölüm
    /// (verilmezse ilk bölüm). Diğer roller Forbidden.
    /// </summary>
    public Task<(ReportStatus Status, int? DepartmentId)> ResolveDepartmentAsync(int? departmentId, int userId, UserRole role) =>
        ResolveDepartmentAsync(db, departmentId, userId, role);

    /// <summary>Aynı kural, servis örneği olmadan (Görev 35: Değerlendirme Durumu da bu kuralı kullanır).</summary>
    public static async Task<(ReportStatus Status, int? DepartmentId)> ResolveDepartmentAsync(AppDbContext db, int? departmentId, int userId, UserRole role)
    {
        if (role == UserRole.BolumBaskani)
        {
            var headed = await DepartmentScope.HeadedDepartmentAsync(db, userId, role);
            if (headed is null || departmentId is int requested && requested != headed)
                return (ReportStatus.Forbidden, null);
            return (ReportStatus.Ok, headed);
        }
        if (role != UserRole.Admin)
            return (ReportStatus.Forbidden, null);
        // Görev 36: Dekanlık sadece kendi fakültesinin bölümleri (her istekte veritabanından)
        var faculty = await FacultyScope.DeanAsync(db, userId, role);
        if (!faculty.Allowed)
            return (ReportStatus.Forbidden, null);
        var departments = db.Departments.AsNoTracking();
        var id = departmentId ?? await departments.Where(d => faculty.Unrestricted || d.FacultyId == faculty.FacultyId)
            .OrderBy(d => d.Name).Select(d => (int?)d.Id).FirstOrDefaultAsync();
        var facultyId = id is int i ? await FacultyScope.OfDepartmentAsync(db, i) : null;
        if (facultyId is null)
            return (ReportStatus.NotFound, null);
        if (!faculty.Includes(facultyId))
            return (ReportStatus.Forbidden, null);
        return (ReportStatus.Ok, id);
    }

    /// <summary>Sayfadaki bölüm seçenekleri: Dekanlık kendi fakültesinin bölümleri (Görev 36), başkan sadece kendi bölümü.</summary>
    public Task<List<DepartmentOption>> GetDepartmentOptionsAsync(int userId, UserRole role) =>
        GetDepartmentOptionsAsync(db, userId, role);

    public static async Task<List<DepartmentOption>> GetDepartmentOptionsAsync(AppDbContext db, int userId, UserRole role)
    {
        if (role == UserRole.Admin)
        {
            var faculty = await FacultyScope.DeanAsync(db, userId, role);
            if (!faculty.Allowed)
                return [];
            return await db.Departments.AsNoTracking().Where(d => faculty.Unrestricted || d.FacultyId == faculty.FacultyId)
                .OrderBy(d => d.Name).Select(d => new DepartmentOption(d.Id, d.Name, d.Code)).ToListAsync();
        }
        var headed = await DepartmentScope.HeadedDepartmentAsync(db, userId, role);
        return headed is null ? [] : await db.Departments.AsNoTracking().Where(d => d.Id == headed).Select(d => new DepartmentOption(d.Id, d.Name, d.Code)).ToListAsync();
    }

    /// <summary>Dönem seçenekleri (yeniden eskiye; aktif dönem işaretli).</summary>
    public async Task<List<TermOption>> GetTermOptionsAsync() =>
        (await db.AcademicTerms.AsNoTracking().ToListAsync())
            .OrderByDescending(t => t.Year, StringComparer.Ordinal).ThenByDescending(t => t.Semester)
            .Select(t => new TermOption(t.Id, TermLabels.Format(t.Year, t.Semester), t.IsActive))
            .ToList();

    public async Task<DepartmentReport> GetDepartmentReportAsync(int? departmentId, int? termId, int userId, UserRole role)
    {
        var (status, id) = await ResolveDepartmentAsync(departmentId, userId, role);
        if (status != ReportStatus.Ok)
            return new DepartmentReport { Status = status };
        var term = await TermAsync(termId);
        if (term is null)
            return new DepartmentReport { Status = ReportStatus.NotFound };

        var department = await db.Departments.AsNoTracking().Include(d => d.Faculty).FirstAsync(d => d.Id == id);
        var (courses, _) = await CourseSummariesAsync(department.Id, term.Id);
        return new DepartmentReport
        {
            Status = ReportStatus.Ok,
            DepartmentId = department.Id,
            DepartmentName = department.Name,
            DepartmentCode = department.Code,
            FacultyName = department.Faculty.Name,
            TermId = term.Id,
            Year = term.Year,
            Semester = term.Semester,
            Courses = courses
        };
    }

    /// <summary>
    /// Raporu açılacak fakülte (Görev 36): Dekanlık → Dekanlığı olduğu fakülte (başka fakülte istenirse Forbidden; tek fakülte
    /// uyumluluğunda tüm bölümler, facultyId null); Rektörlük → istenen fakülte (verilmezse ilk fakülte). Diğer roller Forbidden.
    /// </summary>
    public async Task<(ReportStatus Status, int? FacultyId)> ResolveFacultyAsync(int? facultyId, int userId, UserRole role)
    {
        if (!CanViewFacultyReport(role))
            return (ReportStatus.Forbidden, null);
        var scope = await FacultyScope.ViewerAsync(db, userId, role);
        if (!scope.Allowed)
            return (ReportStatus.Forbidden, null);
        if (role == UserRole.Admin)
        {
            if (!scope.Unrestricted)
                return facultyId is int requested && requested != scope.FacultyId ? (ReportStatus.Forbidden, null) : (ReportStatus.Ok, scope.FacultyId);
            // Tek fakülte uyumluluğu: eski davranış (tüm bölümler)
            return facultyId is int f && f != scope.FacultyId ? (ReportStatus.Forbidden, null) : (ReportStatus.Ok, null);
        }
        var id = facultyId ?? await FacultyScope.FirstFacultyIdAsync(db);
        if (id is null || !await db.Faculties.AnyAsync(f => f.Id == id))
            return (ReportStatus.NotFound, null);
        return (ReportStatus.Ok, id);
    }

    /// <summary>Fakülte Raporu sayfasındaki fakülte seçenekleri: Rektörlük tümü, Dekanlık sadece kendi fakültesi.</summary>
    public async Task<List<FacultyOption>> GetFacultyOptionsAsync(int userId, UserRole role)
    {
        var scope = await FacultyScope.ViewerAsync(db, userId, role);
        if (!scope.Allowed)
            return [];
        return await db.Faculties.AsNoTracking().Where(f => scope.Unrestricted || f.Id == scope.FacultyId)
            .OrderBy(f => f.Name).Select(f => new FacultyOption(f.Id, f.Name)).ToListAsync();
    }

    public async Task<FacultyReport> GetFacultyReportAsync(int? termId, int userId, UserRole role, int? facultyId = null)
    {
        var (status, resolved) = await ResolveFacultyAsync(facultyId, userId, role);
        if (status != ReportStatus.Ok)
            return new FacultyReport { Status = status };
        var term = await TermAsync(termId);
        if (term is null)
            return new FacultyReport { Status = ReportStatus.NotFound };

        var departments = await db.Departments.AsNoTracking().Include(d => d.Faculty).Include(d => d.HeadUser)
            .Where(d => resolved == null || d.FacultyId == resolved)
            .OrderBy(d => d.Name).ToListAsync();
        var facultyName = resolved is int fid ? await db.Faculties.AsNoTracking().Where(f => f.Id == fid).Select(f => f.Name).FirstAsync() : null;
        var rows = new List<DepartmentSummaryRow>();
        foreach (var department in departments)
        {
            var (courses, gradeRows) = await CourseSummariesAsync(department.Id, term.Id);
            rows.Add(new DepartmentSummaryRow(department.Id, department.Code, department.Name, department.HeadUser?.FullName,
                courses.Count, courses.Count(c => c.Completed), gradeRows.Count,
                TermEvaluationService.ClassAverage(gradeRows), TermEvaluationService.SuccessRate(gradeRows),
                DepartmentOutcomeSummary(courses)));
        }
        return new FacultyReport
        {
            Status = ReportStatus.Ok,
            FacultyId = resolved,
            FacultyName = facultyName ?? string.Join(", ", departments.Select(d => d.Faculty.Name).Distinct()),
            TermId = term.Id,
            Year = term.Year,
            Semester = term.Semester,
            Departments = rows
        };
    }

    // Seçilen dönem; verilmezse aktif dönem, o da yoksa en yeni dönem
    private async Task<AcademicTerm?> TermAsync(int? termId)
    {
        if (termId is int id)
            return await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        return await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.IsActive)
               ?? (await db.AcademicTerms.AsNoTracking().ToListAsync())
                   .OrderByDescending(t => t.Year, StringComparer.Ordinal).ThenByDescending(t => t.Semester).FirstOrDefault();
    }

    // Bölümün o dönemdeki dersleri (sınıf, kod sırası) + tamamlanmış derslerin tüm öğrenci satırları (birleşik özet için)
    private async Task<(List<DepartmentCourseSummary> Courses, List<TermGradeRow> GradeRows)> CourseSummariesAsync(int departmentId, int termId)
    {
        var courses = await db.Courses.AsNoTracking()
            .Where(c => c.DepartmentId == departmentId && c.AcademicTermId == termId)
            .OrderBy(c => c.ClassLevel).ThenBy(c => c.Code).ThenBy(c => c.Id)
            .Select(c => new { c.Id, c.Code, c.Name })
            .ToListAsync();
        var ids = courses.Select(c => c.Id).ToList();
        var instructors = (await db.CourseInstructors.AsNoTracking()
                .Where(ci => ids.Contains(ci.CourseId))
                .Select(ci => new { ci.CourseId, ci.User.FullName, ci.Role })
                .ToListAsync())
            .GroupBy(i => i.CourseId)
            .ToDictionary(g => g.Key, g => ReportHeader.InstructorText(
                g.Where(i => i.Role == InstructorRole.Sorumlu).Select(i => i.FullName).Order().ToList(),
                g.Where(i => i.Role == InstructorRole.Yardimci).Select(i => i.FullName).Order().ToList()));

        // Görev 41-D: sadece Bölüm Başkanlığına GÖNDERİLMİŞ dersler sayılara girer; diğerleri "Henüz gönderilmedi"
        var submitted = await ReportSubmissionService.SubmittedCoursesAsync(db, ids);
        var result = new List<DepartmentCourseSummary>();
        var gradeRows = new List<TermGradeRow>();
        foreach (var course in courses)
        {
            var isSubmitted = submitted.Contains(course.Id);
            var eval = await evaluation.EvaluateAsync(course.Id, null);
            var outcomes = isSubmitted ? await TermAnalysisService.TermOutcomeRowsAsync(db, course.Id) : [];
            var counted = eval.Ok && isSubmitted;
            if (counted)
                gradeRows.AddRange(eval.Rows);
            result.Add(new DepartmentCourseSummary(course.Id, course.Code, course.Name,
                instructors.GetValueOrDefault(course.Id) ?? "—", counted, eval.Missing,
                counted ? eval.StudentCount : null, counted ? eval.ClassAverage : null, counted ? eval.SuccessRate : null,
                isSubmitted ? OutcomeSummary(outcomes) : DepartmentCourseSummary.NotSubmittedText)
            {
                OutcomeMeasured = outcomes.Count(o => o.Measured),
                OutcomeTotal = outcomes.Count,
                Submitted = isSubmitted
            });
        }
        return (result, gradeRows);
    }


    /// <summary>
    /// Ders ÖÇ başarı özeti: "Ölçülen ÖÇ 3/3 · en düşük ÖÇ3 %86,8". Sayılar Dönem Analiz Raporu'nun ÖÇ satırlarından (hesap yok, sadece seçim).
    /// </summary>
    public static string OutcomeSummary(IReadOnlyCollection<TermOutcomeRow> rows)
    {
        if (rows.Count == 0)
            return "ÖÇ tanımlı değil";
        var measured = rows.Where(r => r.Measured).ToList();
        if (measured.Count == 0)
            return $"Ölçülen ÖÇ 0/{rows.Count}";
        var lowest = measured.OrderBy(r => r.Rate).ThenBy(r => OutcomeCodes.NumberOf(r.Code) ?? int.MaxValue).First();
        return $"Ölçülen ÖÇ {measured.Count}/{rows.Count} · en düşük {lowest.Label} %{ExamLabels.Points(lowest.Rate!.Value)}";
    }

    /// <summary>Bölüm ÖÇ özeti: derslerin ölçülen / toplam ÖÇ sayıları toplanır ("Ölçülen ÖÇ 3/9 · 1 derste ölçüm var").</summary>
    public static string DepartmentOutcomeSummary(IReadOnlyCollection<DepartmentCourseSummary> courses)
    {
        if (courses.Count == 0)
            return "Ders yok";
        var total = courses.Sum(c => c.OutcomeTotal);
        if (total == 0)
            return "ÖÇ tanımlı değil";
        return $"Ölçülen ÖÇ {courses.Sum(c => c.OutcomeMeasured)}/{total} · {courses.Count(c => c.OutcomeMeasured > 0)} derste ölçüm var";
    }
}
