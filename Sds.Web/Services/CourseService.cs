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

public class CourseService(AppDbContext db)
{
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
