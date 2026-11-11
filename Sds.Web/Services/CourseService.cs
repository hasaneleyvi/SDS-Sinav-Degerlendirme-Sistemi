using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <param name="IsReadOnly">Ders aktif olmayan (kapalı) bir dönemde: sınav verileri sadece görüntülenebilir.</param>
public record CourseSummary(int Id, string Code, string Name, int ClassLevel, string TermName, bool IsOwnCourse, bool IsReadOnly = false, int TermId = 0);

public enum CourseAccessStatus
{
    Allowed,
    NotFound,
    Forbidden,
    /// <summary>Ders kapalı dönemde; görüntüleme serbest, değişiklik reddedilir (sadece *ForEdit* kontrolleri döner).</summary>
    TermClosed
}

/// <summary>Kapalı dönem bilgisi (ekranda ve sunucu hatalarında aynı metin).</summary>
public static class TermClosedText
{
    public const string Message = "Bu dönem kapalı; veriler sadece görüntülenebilir.";
}

public record CourseInstructorInfo(int UserId, string FullName, bool IsActive);

public enum InstructorUpdateStatus
{
    Ok,
    Forbidden,
    NotFound,
    Invalid
}

public record InstructorUpdateResult(InstructorUpdateStatus Status, string? Error = null)
{
    public bool Ok => Status == InstructorUpdateStatus.Ok;
}

/// <summary>Bir dönemin dersi (yönetim sayfasındaki ders listesi için).</summary>
public record TermCourseRow(int Id, string Code, string Name, int ClassLevel, EducationType EducationType, List<CourseInstructorInfo> Instructors);

public record CourseAccessResult(CourseAccessStatus Status, CourseSummary? Course);

public class NewCourseForm
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public EducationType EducationType { get; set; } = EducationType.Normal;
    public int ClassLevel { get; set; } = 1;
    public int? TermId { get; set; }
    public int? InstructorId { get; set; }
}

public enum CourseAddStatus
{
    Ok,
    Invalid,
    Forbidden
}

public class CourseAddResult
{
    public CourseAddStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public int CourseId { get; init; }
}

public record TermOption(int Id, string Name, bool IsActive);

public record InstructorOption(int Id, string FullName);

public class CourseService(AppDbContext db)
{
    // Dekan (Admin) ders ekleyemez; öğretim üyesi ve bölüm başkanı ekleyebilir
    public static bool CanAddCourse(UserRole role) => role is UserRole.OgretimUyesi or UserRole.BolumBaskani;

    public async Task<TermOption?> GetActiveTermAsync()
    {
        var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.IsActive);
        return term is null ? null : new TermOption(term.Id, TermLabels.Format(term.Year, term.Semester), true);
    }

    // Bölüm başkanının seçebileceği hocalar (aktif öğretim üyesi ve bölüm başkanı)
    public async Task<List<InstructorOption>> GetInstructorsAsync(UserRole role)
    {
        if (!CanManageInstructors(role))
            return [];

        return await db.Users.AsNoTracking()
            .Where(u => u.IsActive && (u.Role == UserRole.OgretimUyesi || u.Role == UserRole.BolumBaskani))
            .OrderBy(u => u.FullName)
            .Select(u => new InstructorOption(u.Id, u.FullName))
            .ToListAsync();
    }

    public async Task<CourseAddResult> AddCourseAsync(NewCourseForm form, int userId, UserRole role)
    {
        if (!CanAddCourse(role))
            return new CourseAddResult { Status = CourseAddStatus.Forbidden };

        // Öğretim üyesi sadece kendine ekler; hoca seçimi sadece bölüm başkanında geçerli
        var instructorId = role == UserRole.BolumBaskani ? form.InstructorId ?? userId : userId;
        if (role == UserRole.OgretimUyesi && form.InstructorId is not null && form.InstructorId != userId)
            return new CourseAddResult { Status = CourseAddStatus.Forbidden };

        var code = form.Code?.Trim() ?? string.Empty;
        var name = form.Name?.Trim() ?? string.Empty;

        var errors = new List<string>();
        if (code.Length == 0)
            errors.Add("Ders kodu zorunludur.");
        else if (!code.All(char.IsAsciiDigit))
            errors.Add("Ders kodu sadece rakamlardan oluşmalıdır.");
        if (name.Length == 0)
            errors.Add("Ders adı zorunludur.");
        if (!Enum.IsDefined(form.EducationType))
            errors.Add("Öğretim türü geçersiz.");
        if (form.ClassLevel is < 1 or > 6)
            errors.Add("Sınıf 1 ile 6 arasında olmalıdır.");

        // Ders sadece aktif döneme eklenebilir; TermId verilmişse aktif dönemle aynı olmalıdır
        var term = await db.AcademicTerms.FirstOrDefaultAsync(t => t.IsActive);
        if (term is null)
            errors.Add("Aktif dönem bulunamadı.");
        else if (form.TermId is not null && form.TermId != term.Id)
            errors.Add("Ders sadece aktif döneme eklenebilir.");

        var instructor = await db.Users.FirstOrDefaultAsync(u =>
            u.Id == instructorId && u.IsActive && (u.Role == UserRole.OgretimUyesi || u.Role == UserRole.BolumBaskani));
        if (instructor is null)
            errors.Add("Seçilen öğretim üyesi bulunamadı.");

        if (errors.Count > 0)
            return new CourseAddResult { Status = CourseAddStatus.Invalid, Errors = errors };

        var duplicate = await db.Courses.AnyAsync(c =>
            c.AcademicTermId == term!.Id && c.Code == code && c.EducationType == form.EducationType);
        if (duplicate)
        {
            return new CourseAddResult
            {
                Status = CourseAddStatus.Invalid,
                Errors = ["Bu dönemde aynı ders kodu ve öğretim türüyle bir ders zaten kayıtlı."]
            };
        }

        var course = new Course
        {
            Code = code,
            Name = name,
            AcademicTermId = term!.Id,
            EducationType = form.EducationType,
            ClassLevel = form.ClassLevel
        };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, UserId = instructor!.Id });
        db.Courses.Add(course);
        await db.SaveChangesAsync();
        return new CourseAddResult { Status = CourseAddStatus.Ok, CourseId = course.Id };
    }

    // Aktif dönemin dersleri (eski çağrılar için)
    public Task<List<CourseSummary>> GetActiveTermCoursesAsync(int userId, UserRole role) =>
        GetTermCoursesAsync(null, userId, role);

    /// <summary>
    /// Seçilen dönemin dersleri (termId null = aktif dönem): öğretim üyesi sadece kendi derslerini,
    /// bölüm başkanı hepsini görür. Admin (dekan) ders sayfalarını kullanmaz.
    /// </summary>
    public async Task<List<CourseSummary>> GetTermCoursesAsync(int? termId, int userId, UserRole role)
    {
        if (role == UserRole.Admin)
            return [];

        var query = db.Courses.AsNoTracking();
        query = termId is null
            ? query.Where(c => c.AcademicTerm.IsActive)
            : query.Where(c => c.AcademicTermId == termId);
        if (role == UserRole.OgretimUyesi)
            query = query.Where(c => c.CourseInstructors.Any(ci => ci.UserId == userId));

        var rows = await query
            .OrderBy(c => c.ClassLevel).ThenBy(c => c.Code)
            .Select(c => new
            {
                c.Id, c.Code, c.Name, c.ClassLevel,
                c.AcademicTermId, c.AcademicTerm.Year, c.AcademicTerm.Semester, c.AcademicTerm.IsActive,
                IsOwn = c.CourseInstructors.Any(ci => ci.UserId == userId)
            })
            .ToListAsync();

        return rows
            .Select(r => new CourseSummary(r.Id, r.Code, r.Name, r.ClassLevel,
                TermLabels.Format(r.Year, r.Semester), r.IsOwn, !r.IsActive, r.AcademicTermId))
            .ToList();
    }

    /// <summary>Dönem seçici için tüm dönemler (en yeni önce).</summary>
    public async Task<List<TermOption>> GetTermOptionsAsync()
    {
        var terms = await db.AcademicTerms.AsNoTracking().ToListAsync();
        return terms
            .OrderByDescending(t => t.Year).ThenByDescending(t => t.Semester)
            .Select(t => new TermOption(t.Id, TermLabels.Format(t.Year, t.Semester), t.IsActive))
            .ToList();
    }

    // Ders sayfası için sunucu tarafı yetki kontrolü (görüntüleme: kapalı dönem de açılır)
    public async Task<CourseAccessResult> GetCourseForUserAsync(int courseId, int userId, UserRole role)
    {
        var row = await db.Courses.AsNoTracking()
            .Where(c => c.Id == courseId)
            .Select(c => new
            {
                c.Id, c.Code, c.Name, c.ClassLevel,
                c.AcademicTermId, c.AcademicTerm.Year, c.AcademicTerm.Semester, c.AcademicTerm.IsActive,
                IsOwn = c.CourseInstructors.Any(ci => ci.UserId == userId)
            })
            .FirstOrDefaultAsync();

        if (row is null)
            return new CourseAccessResult(CourseAccessStatus.NotFound, null);

        var allowed = role == UserRole.BolumBaskani || (role == UserRole.OgretimUyesi && row.IsOwn);
        if (!allowed)
            return new CourseAccessResult(CourseAccessStatus.Forbidden, null);

        var course = new CourseSummary(row.Id, row.Code, row.Name, row.ClassLevel,
            TermLabels.Format(row.Year, row.Semester), row.IsOwn, !row.IsActive, row.AcademicTermId);
        return new CourseAccessResult(CourseAccessStatus.Allowed, course);
    }

    /// <summary>
    /// Değişiklik (sınav oluşturma, öğrenme çıktısı ekleme...) için yetki: görüntüleme yetkisine ek olarak
    /// ders aktif dönemde olmalıdır. Kapalı dönemde <see cref="CourseAccessStatus.TermClosed"/> döner.
    /// </summary>
    public async Task<CourseAccessResult> GetCourseForEditAsync(int courseId, int userId, UserRole role)
    {
        var access = await GetCourseForUserAsync(courseId, userId, role);
        if (access is { Status: CourseAccessStatus.Allowed, Course.IsReadOnly: true })
            return new CourseAccessResult(CourseAccessStatus.TermClosed, access.Course);
        return access;
    }

    // ---------- Dersin eğitmenleri ----------

    /// <summary>Eğitmen değiştirme sadece Admin ve bölüm başkanınındır; öğretim üyesi sadece görür.</summary>
    public static bool CanManageInstructors(UserRole role) => role is UserRole.Admin or UserRole.BolumBaskani;

    /// <summary>Dersin eğitmenleri. Dersi görebilen herkes (ve yöneticiler) okuyabilir.</summary>
    public async Task<List<CourseInstructorInfo>> GetCourseInstructorsAsync(int courseId, int userId, UserRole role)
    {
        if (!CanManageInstructors(role))
        {
            var access = await GetCourseForUserAsync(courseId, userId, role);
            if (access.Status != CourseAccessStatus.Allowed)
                return [];
        }

        var rows = await db.CourseInstructors.AsNoTracking()
            .Where(ci => ci.CourseId == courseId)
            .Select(ci => new CourseInstructorInfo(ci.UserId, ci.User.FullName, ci.User.IsActive))
            .ToListAsync();
        return rows.OrderBy(r => r.FullName).ToList();
    }

    /// <summary>Yönetim sayfası: bir dönemin tüm dersleri ve eğitmenleri.</summary>
    public async Task<List<TermCourseRow>> GetTermCourseRowsAsync(int termId, UserRole role)
    {
        if (!CanManageInstructors(role))
            return [];

        var courses = await db.Courses.AsNoTracking()
            .Where(c => c.AcademicTermId == termId)
            .OrderBy(c => c.ClassLevel).ThenBy(c => c.Code)
            .Select(c => new
            {
                c.Id, c.Code, c.Name, c.ClassLevel, c.EducationType,
                Instructors = c.CourseInstructors
                    .Select(ci => new CourseInstructorInfo(ci.UserId, ci.User.FullName, ci.User.IsActive))
                    .ToList()
            })
            .ToListAsync();

        return courses
            .Select(c => new TermCourseRow(c.Id, c.Code, c.Name, c.ClassLevel, c.EducationType,
                c.Instructors.OrderBy(i => i.FullName).ToList()))
            .ToList();
    }

    /// <summary>
    /// Dersin eğitmenlerini verilen listeyle değiştirir (birden fazla olabilir, en az bir eğitmen kalmalı).
    /// Seçilenler aktif öğretim üyesi veya bölüm başkanı olmalıdır. Yetki sunucuda kontrol edilir.
    /// </summary>
    public async Task<InstructorUpdateResult> SetCourseInstructorsAsync(int courseId, IReadOnlyCollection<int> userIds, UserRole role)
    {
        if (!CanManageInstructors(role))
            return new InstructorUpdateResult(InstructorUpdateStatus.Forbidden);

        var course = await db.Courses.Include(c => c.CourseInstructors).FirstOrDefaultAsync(c => c.Id == courseId);
        if (course is null)
            return new InstructorUpdateResult(InstructorUpdateStatus.NotFound);

        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0)
            return new InstructorUpdateResult(InstructorUpdateStatus.Invalid, "Derste en az bir eğitmen kalmalıdır.");

        // Zaten derste olan eğitmen pasif olsa da kalabilir; yeni eklenen aktif olmalıdır
        var current = course.CourseInstructors.Select(ci => ci.UserId).ToHashSet();
        var added = ids.Where(id => !current.Contains(id)).ToList();
        var validCount = await db.Users.CountAsync(u => added.Contains(u.Id) && u.IsActive &&
            (u.Role == UserRole.OgretimUyesi || u.Role == UserRole.BolumBaskani));
        if (validCount != added.Count)
            return new InstructorUpdateResult(InstructorUpdateStatus.Invalid, "Seçilen eğitmenlerden biri aktif bir öğretim üyesi değil.");

        course.CourseInstructors.RemoveAll(ci => !ids.Contains(ci.UserId));
        foreach (var id in added)
            course.CourseInstructors.Add(new CourseInstructor { CourseId = courseId, UserId = id });
        await db.SaveChangesAsync();
        return new InstructorUpdateResult(InstructorUpdateStatus.Ok);
    }
}
