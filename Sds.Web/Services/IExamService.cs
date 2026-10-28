using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public record ExamInfo(int Id, int CourseId, ExamType ExamType, ExamFormat Format, ExamStatus Status, int CurrentStep);

public enum CreateExamStatus
{
    Created,
    CourseNotFound,
    Forbidden,
    AlreadyExists
}

public record CreateExamResult(CreateExamStatus Status, ExamInfo? Exam);

public record ExamAccessResult(CourseAccessStatus Status, ExamInfo? Exam, CourseSummary? Course);

public interface IExamService
{
    Task<List<ExamInfo>> GetExamsAsync(int courseId, int userId, UserRole role);
    Task<CreateExamResult> CreateExamAsync(int courseId, ExamType examType, ExamFormat format, int userId, UserRole role);
    Task<ExamAccessResult> GetExamForUserAsync(int examId, int userId, UserRole role);
}
