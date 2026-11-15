using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class ExamService(AppDbContext db, CourseService courseService, IAuditService? audit = null) : IExamService
{
    // İşlem kaydı (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    // Dersin sınavları; ders yetkisi yoksa boş liste döner
    public async Task<List<ExamInfo>> GetExamsAsync(int courseId, int userId, UserRole role)
    {
        var access = await courseService.GetCourseForUserAsync(courseId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return [];
        return await ListExamsAsync(db, courseId);
    }

    /// <summary>Dersin sınavları — YETKİ KONTROLÜ YOK (çağıran kontrol eder; Görev 29 bölüm/fakülte raporu).</summary>
    internal static async Task<List<ExamInfo>> ListExamsAsync(AppDbContext db, int courseId)
    {
        return await db.Exams.AsNoTracking()
            .Where(e => e.CourseId == courseId)
            .OrderBy(e => e.ExamType).ThenBy(e => e.Sequence)
            .Select(e => new ExamInfo(e.Id, e.CourseId, e.ExamType, e.Format, e.Status, e.CurrentStep) { Sequence = e.Sequence })
            .ToListAsync();
    }

    public async Task<CreateExamResult> CreateExamAsync(int courseId, ExamType examType, ExamFormat format, int userId, UserRole role, int sequence = 1)
    {
        // Yetki kontrolü sunucuda: sadece dersin eğitmeni (veya bölüm başkanı) sınav oluşturabilir
        // Kapalı dönemde yeni sınav girilemez
        var access = await courseService.GetCourseForEditAsync(courseId, userId, role);
        if (access.Status == CourseAccessStatus.NotFound)
            return new CreateExamResult(CreateExamStatus.CourseNotFound, null);
        if (access.Status == CourseAccessStatus.Forbidden)
            return new CreateExamResult(CreateExamStatus.Forbidden, null);
        if (access.Status == CourseAccessStatus.TermClosed)
            return new CreateExamResult(CreateExamStatus.TermClosed, null);

        // Sınav sadece dersin değerlendirme planındaki bir bileşene girilir (Bütünleme: planda Final olmalı)
        var plan = await AssessmentPlanService.GetEffectivePlanAsync(db, courseId);
        if (!AssessmentPlans.AllowsSlot(plan.Items, new ExamSlot(examType, sequence)))
            return new CreateExamResult(CreateExamStatus.NotInPlan, null);

        if (await db.Exams.AnyAsync(e => e.CourseId == courseId && e.ExamType == examType && e.Sequence == sequence))
            return new CreateExamResult(CreateExamStatus.AlreadyExists, null);

        var exam = new Exam
        {
            CourseId = courseId, ExamType = examType, Sequence = sequence, Format = format,
            // Karma: varsayılan ÇS bölümü 60 (açık uçlu bölüm 100 − 60 = 40); Adım 2'de değiştirilebilir
            MultipleChoiceMaxScore = MixedExam.IsMixed(format) ? MixedExam.DefaultMultipleChoiceMax : null
        };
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

        var (label, department) = await _audit.DescribeExamAsync(exam.Id);
        await _audit.LogAsync(AuditAction.ExamCreated, userId, $"Sınav oluşturuldu: {label} ({ExamLabels.FormatName(format)}).",
            AuditTargets.Exam, exam.Id, department);
        return new CreateExamResult(CreateExamStatus.Created, ToInfo(exam));
    }

    public async Task<ExamAccessResult> GetExamForUserAsync(int examId, int userId, UserRole role)
    {
        var exam = await db.Exams.AsNoTracking()
            .Include(e => e.OptikFormSetting).ThenInclude(s => s!.OptikTemplate)
            .FirstOrDefaultAsync(e => e.Id == examId);
        if (exam is null)
            return new ExamAccessResult(CourseAccessStatus.NotFound, null, null);

        var access = await courseService.GetCourseForUserAsync(exam.CourseId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new ExamAccessResult(access.Status, null, null);

        return new ExamAccessResult(CourseAccessStatus.Allowed, ToInfo(exam), access.Course);
    }

    public async Task<ExamAccessResult> GetExamForEditAsync(int examId, int userId, UserRole role)
    {
        var access = await GetExamForUserAsync(examId, userId, role);
        // Bölüm başkanı başkasının dersinde sadece görüntüler (Yönerge Bölüm 2); kural CourseService.EditAccess'te
        if (access is { Status: CourseAccessStatus.Allowed, Course.IsOwnCourse: false })
            return new ExamAccessResult(CourseAccessStatus.Forbidden, null, null);
        if (access is { Status: CourseAccessStatus.Allowed, Course.IsReadOnly: true })
            return new ExamAccessResult(CourseAccessStatus.TermClosed, null, access.Course);
        return access;
    }

    public async Task<bool> SaveCurrentStepAsync(int examId, int step, int userId, UserRole role)
    {
        var access = await GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return false;

        var exam = await db.Exams.FirstAsync(e => e.Id == examId);
        exam.CurrentStep = Math.Clamp(step, 1, MixedExam.StepCount(exam.Format));
        await db.SaveChangesAsync();
        return true;
    }

    public async Task<DeleteExamStatus> DeleteExamAsync(int examId, string password, int userId, UserRole role)
    {
        // 1) Yetki: sadece dersin eğitmeni veya bölüm başkanı (şifreye bakmadan önce)
        var access = await GetExamForEditAsync(examId, userId, role);
        if (access.Status == CourseAccessStatus.NotFound)
            return DeleteExamStatus.NotFound;
        if (access.Status == CourseAccessStatus.TermClosed)
            return DeleteExamStatus.TermClosed;
        if (access.Status != CourseAccessStatus.Allowed)
            return DeleteExamStatus.Forbidden;

        // 2) Şifre: giriş yapmış kullanıcının (cookie'deki NameIdentifier = userId; dersin eğitmeni değil)
        //    kayıtlı şifresiyle, giriş ekranıyla AYNI metotla karşılaştırılır
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null || !AuthService.IsPasswordCorrect(user, password))
            return DeleteExamStatus.WrongPassword;

        // Açıklama silmeden önce alınır (sonra sınav yok); işlem kaydı silinmez
        var (label, department) = await _audit.DescribeExamAsync(examId);

        // 3) Bağlı kayıtlar tek işlemde silinir (hepsi ya da hiçbiri). LearningOutcome ders seviyesinde
        //    olduğu için kalır; sadece bu sınavın OutcomeQuestion ilişkileri silinir.
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.OutcomeQuestions.Where(x => x.ExamId == examId).ExecuteDeleteAsync();
        // Not geçmişi sınavla birlikte silinir; silme işleminin kendisi işlem kaydında (AuditLog) kalır
        await db.GradeChangeLogs.Where(x => x.ExamId == examId).ExecuteDeleteAsync();
        await db.BookletQuestionMaps.Where(x => x.ExamId == examId).ExecuteDeleteAsync();
        await db.ScoreAdjustments.Where(x => x.ExamId == examId).ExecuteDeleteAsync();
        await db.ExamScores.Where(x => x.ExamId == examId).ExecuteDeleteAsync();
        await db.QuestionScores.Where(x => x.ExamId == examId).ExecuteDeleteAsync();
        await db.ExamQuestions.Where(x => x.ExamId == examId).ExecuteDeleteAsync();
        await db.StudentMatches.Where(x => x.ExamId == examId).ExecuteDeleteAsync();
        // Soru dosyaları ve kitapçık soruları (Görev 26); yapay zekâ istek kaydı (AiRequestLog) silinmez
        await db.BookletQuestions.Where(x => x.ExamId == examId).ExecuteDeleteAsync();
        await db.ExamQuestionFiles.Where(x => x.ExamId == examId).ExecuteDeleteAsync();
        await db.AnswerKeyItems.Where(x => x.ExamId == examId).ExecuteDeleteAsync();
        await db.OptikRecords.Where(x => x.ExamId == examId).ExecuteDeleteAsync();
        await db.ClassListEntries.Where(x => x.ExamId == examId).ExecuteDeleteAsync();
        await db.Exams.Where(x => x.Id == examId).ExecuteDeleteAsync();
        await tx.CommitAsync();
        await _audit.LogAsync(AuditAction.ExamDeleted, userId, $"Sınav silindi (şifre doğrulandı): {label}.",
            AuditTargets.Exam, examId, department);
        return DeleteExamStatus.Deleted;
    }

    /// <summary>Tamamlanmış sınav düzenleme modundadır: dosyalar ve soru yapısı kilitlidir.</summary>
    public const string LockedMessage = "Sınav tamamlandı; dosyalar ve soru yapısı değiştirilemez. Dosyaları değiştirmek için sınavı silip yeniden girin.";

    private static ExamInfo ToInfo(Exam e) => new(e.Id, e.CourseId, e.ExamType, e.Format, e.Status, e.CurrentStep)
    {
        Sequence = e.Sequence,
        OptikTemplateLabel = e.OptikFormSetting is { } s ? OptikTemplateStore.Label(s.OptikTemplate?.Name, s.Version) : null
    };
}
