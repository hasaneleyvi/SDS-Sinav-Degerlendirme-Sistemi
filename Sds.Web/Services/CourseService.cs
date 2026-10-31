using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public record CourseSummary(int Id, string Code, string Name, int ClassLevel, string TermName, bool IsOwnCourse);

public enum CourseAccessStatus
{
    Allowed,
    NotFound,
    Forbidden
}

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
        return term is null ? null : new TermOption(term.Id, FormatTerm(term.Year, term.Semester), true);
    }

    // Bölüm başkanının seçebileceği hocalar (aktif öğretim üyesi ve bölüm başkanı)
    public async Task<List<InstructorOption>> GetInstructorsAsync(UserRole role)
    {
        if (role != UserRole.BolumBaskani)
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

    // Aktif dönemin dersleri: öğretim üyesi sadece kendi derslerini, bölüm başkanı hepsini görür
    public async Task<List<CourseSummary>> GetActiveTermCoursesAsync(int userId, UserRole role)
    {
        if (role == UserRole.Admin)
            return [];

        var query = db.Courses.AsNoTracking().Where(c => c.AcademicTerm.IsActive);
        if (role == UserRole.OgretimUyesi)
            query = query.Where(c => c.CourseInstructors.Any(ci => ci.UserId == userId));

        var rows = await query
            .OrderBy(c => c.ClassLevel).ThenBy(c => c.Code)
            .Select(c => new
            {
                c.Id, c.Code, c.Name, c.ClassLevel,
                c.AcademicTerm.Year, c.AcademicTerm.Semester,
                IsOwn = c.CourseInstructors.Any(ci => ci.UserId == userId)
            })
            .ToListAsync();

        return rows
            .Select(r => new CourseSummary(r.Id, r.Code, r.Name, r.ClassLevel, FormatTerm(r.Year, r.Semester), r.IsOwn))
            .ToList();
    }

    // Ders sayfası için sunucu tarafı yetki kontrolü
    public async Task<CourseAccessResult> GetCourseForUserAsync(int courseId, int userId, UserRole role)
    {
        var row = await db.Courses.AsNoTracking()
            .Where(c => c.Id == courseId)
            .Select(c => new
            {
                c.Id, c.Code, c.Name, c.ClassLevel,
                c.AcademicTerm.Year, c.AcademicTerm.Semester,
                IsOwn = c.CourseInstructors.Any(ci => ci.UserId == userId)
            })
            .FirstOrDefaultAsync();

        if (row is null)
            return new CourseAccessResult(CourseAccessStatus.NotFound, null);

        var allowed = role == UserRole.BolumBaskani || (role == UserRole.OgretimUyesi && row.IsOwn);
        if (!allowed)
            return new CourseAccessResult(CourseAccessStatus.Forbidden, null);

        var course = new CourseSummary(row.Id, row.Code, row.Name, row.ClassLevel, FormatTerm(row.Year, row.Semester), row.IsOwn);
        return new CourseAccessResult(CourseAccessStatus.Allowed, course);
    }

    private static string FormatTerm(string year, Semester semester) =>
        $"{year} {(semester == Semester.Guz ? "Güz" : "Bahar")}";
}
