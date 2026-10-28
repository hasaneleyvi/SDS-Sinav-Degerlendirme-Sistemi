using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class ExamService(AppDbContext db, CourseService courseService) : IExamService
{
    // Dersin sınavları; ders yetkisi yoksa boş liste döner
    public async Task<List<ExamInfo>> GetExamsAsync(int courseId, int userId, UserRole role)
    {
        var access = await courseService.GetCourseForUserAsync(courseId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return [];

        return await db.Exams.AsNoTracking()
            .Where(e => e.CourseId == courseId)
            .OrderBy(e => e.ExamType)
            .Select(e => new ExamInfo(e.Id, e.CourseId, e.ExamType, e.Format, e.Status, e.CurrentStep))
            .ToListAsync();
    }

    public async Task<CreateExamResult> CreateExamAsync(int courseId, ExamType examType, ExamFormat format, int userId, UserRole role)
    {
        // Yetki kontrolü sunucuda: sadece dersin eğitmeni (veya bölüm başkanı) sınav oluşturabilir
        var access = await courseService.GetCourseForUserAsync(courseId, userId, role);
        if (access.Status == CourseAccessStatus.NotFound)
            return new CreateExamResult(CreateExamStatus.CourseNotFound, null);
        if (access.Status == CourseAccessStatus.Forbidden)
            return new CreateExamResult(CreateExamStatus.Forbidden, null);

        if (await db.Exams.AnyAsync(e => e.CourseId == courseId && e.ExamType == examType))
            return new CreateExamResult(CreateExamStatus.AlreadyExists, null);

        var exam = new Exam { CourseId = courseId, ExamType = examType, Format = format };
        db.Exams.Add(exam);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Eşzamanlı iki istekte benzersiz indeks son savunma hattıdır
            return new CreateExamResult(CreateExamStatus.AlreadyExists, null);
        }

        return new CreateExamResult(CreateExamStatus.Created, ToInfo(exam));
    }

    public async Task<ExamAccessResult> GetExamForUserAsync(int examId, int userId, UserRole role)
    {
        var exam = await db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == examId);
        if (exam is null)
            return new ExamAccessResult(CourseAccessStatus.NotFound, null, null);

        var access = await courseService.GetCourseForUserAsync(exam.CourseId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new ExamAccessResult(access.Status, null, null);

        return new ExamAccessResult(CourseAccessStatus.Allowed, ToInfo(exam), access.Course);
    }

    public async Task<bool> SaveCurrentStepAsync(int examId, int step, int userId, UserRole role)
    {
        var access = await GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return false;

        var exam = await db.Exams.FirstAsync(e => e.Id == examId);
        exam.CurrentStep = Math.Clamp(step, 1, 5);
        await db.SaveChangesAsync();
        return true;
    }

    private static ExamInfo ToInfo(Exam e) => new(e.Id, e.CourseId, e.ExamType, e.Format, e.Status, e.CurrentStep);
}
