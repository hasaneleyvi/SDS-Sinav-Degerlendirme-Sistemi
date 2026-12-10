using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Ders sayfasında gösterilen gönderim durumu.</summary>
public record ReportSubmissionView(
    int CourseId, ReportSubmissionStatus Status, string? SubmittedBy, DateTime? SubmittedAt, int SubmissionCount,
    string? RevisionNote, string? RevisionBy, DateTime? RevisionAt,
    bool CanSubmit, bool CanRequestRevision, string? SubmitBlockedReason)
{
    public string StatusName => ReportSubmissionService.StatusName(Status);
}

public record ReportSubmissionResult(bool Ok, string? Error = null)
{
    public static ReportSubmissionResult Fail(string error) => new(false, error);
    public static readonly ReportSubmissionResult Success = new(true);
}

/// <summary>
/// Rapor gönderimi kararı: rapor kimin adına üretilecek (Dekanlık için dersin sorumlusu adına salt okunur) veya neden yasak.
/// </summary>
public record ReportGate(bool Allowed, int UserId, UserRole Role, string? Message = null);

/// <summary>
/// Görev 41-D (BMU Son Kontroller madde 11) — raporların Bölüm Başkanlığına gönderimi, TEK yer.
/// Kurallar (SUNUCUDA):
/// <list type="bullet">
/// <item>Durum ders kaydı (ders + dönem) bazında: Taslak (kayıt yok) → Gönderildi → (Bölüm Başkanı) Revizyon İstendi → yeniden Gönderildi.</item>
/// <item>Gönderen: dersin sorumlu veya yardımcı öğretim elemanı; Dönem Değerlendirme açık olmalı (plandaki tüm bileşenler tamamlanmış).</item>
/// <item>Revizyon isteyen: dersin bölümünün başkanı (veritabanından), sadece Gönderildi durumunda, not zorunlu (en az 5 karakter).</item>
/// <item>Bölüm Başkanı ve Dekanlık ders raporlarını (ekran + PDF/Excel/Word) SADECE Gönderildi ise görür (<see cref="GateAsync"/>);
/// dersin kendi eğitmeni her zaman görür. Bölüm ve Fakülte Raporu sadece gönderilmiş dersleri sayar.</item>
/// <item>Gönderme / revizyon isteme / yeniden gönderme işlem kaydına yazılır.</item>
/// </list>
/// </summary>
public class ReportSubmissionService(AppDbContext db, CourseService courses, TermEvaluationService evaluation, IAuditService audit)
{
    public const int MinRevisionNoteLength = 5;

    public static string StatusName(ReportSubmissionStatus status) => status switch
    {
        ReportSubmissionStatus.Gonderildi => "Gönderildi",
        ReportSubmissionStatus.RevizyonIstendi => "Revizyon İstendi",
        _ => "Taslak"
    };

    public const string NotSubmittedMessage = "Henüz gönderilmedi: bu dersin raporları Bölüm Başkanlığına gönderilmeden görüntülenemez.";

    /// <summary>Dersin gönderim durumu (kayıt yoksa Taslak).</summary>
    public static async Task<ReportSubmissionStatus> StatusAsync(AppDbContext db, int courseId) =>
        await db.ReportSubmissions.AsNoTracking().Where(s => s.CourseId == courseId).Select(s => (ReportSubmissionStatus?)s.Status).FirstOrDefaultAsync()
            ?? ReportSubmissionStatus.Taslak;

    /// <summary>Gönderilmiş ders kayıtları (Bölüm / Fakülte Raporu süzmesi).</summary>
    public static async Task<HashSet<int>> SubmittedCoursesAsync(AppDbContext db, IEnumerable<int> courseIds)
    {
        var ids = courseIds.ToList();
        return (await db.ReportSubmissions.AsNoTracking()
            .Where(s => ids.Contains(s.CourseId) && s.Status == ReportSubmissionStatus.Gonderildi)
            .Select(s => s.CourseId).ToListAsync()).ToHashSet();
    }

    private static Task<bool> IsInstructorAsync(AppDbContext db, int courseId, int userId) =>
        db.CourseInstructors.AnyAsync(ci => ci.CourseId == courseId && ci.UserId == userId);

    /// <summary>Dersin bölümünün başkanı mı (veritabanından; cookie'deki rol değil).</summary>
    private static async Task<bool> IsHeadOfCourseAsync(AppDbContext db, int courseId, int userId, UserRole role)
    {
        var headed = await DepartmentScope.HeadedDepartmentAsync(db, userId, role);
        return headed is int d && await db.Courses.AnyAsync(c => c.Id == courseId && c.DepartmentId == d);
    }

    /// <summary>
    /// Ders raporlarına erişim kapısı (ekran + indirme): eğitmen → kendisi; Bölüm Başkanı (eğitmen değilse) → sadece Gönderildi;
    /// Dekanlık (eğitmen değilse) → sadece kendi fakültesinin Gönderildi dersleri, rapor dersin sorumlusu adına salt okunur üretilir
    /// (Dekanlık ders sayfalarını kullanmaz; raporları Bölüm Raporu'ndan indirir). Diğer durumlar: yetki alttaki servislerde (değişmez).
    /// </summary>
    public Task<ReportGate> GateAsync(int courseId, int userId, UserRole role) => GateAsync(db, courseId, userId, role);

    public static async Task<ReportGate> GateAsync(AppDbContext db, int courseId, int userId, UserRole role)
    {
        if (await IsInstructorAsync(db, courseId, userId))
            return new ReportGate(true, userId, role);
        var submitted = await StatusAsync(db, courseId) == ReportSubmissionStatus.Gonderildi;
        if (role == UserRole.BolumBaskani && await IsHeadOfCourseAsync(db, courseId, userId, role))
            return submitted ? new ReportGate(true, userId, role) : new ReportGate(false, userId, role, NotSubmittedMessage);
        if (role == UserRole.Admin)
        {
            var scope = await FacultyScope.DeanAsync(db, userId, role);
            var facultyId = await db.Courses.Where(c => c.Id == courseId).Select(c => (int?)c.Department.FacultyId).FirstOrDefaultAsync();
            if (!scope.Allowed || facultyId is null || !scope.Includes(facultyId))
                return new ReportGate(false, userId, role);
            if (!submitted)
                return new ReportGate(false, userId, role, NotSubmittedMessage);
            var owner = await db.CourseInstructors.Where(ci => ci.CourseId == courseId)
                .OrderBy(ci => ci.Role).Select(ci => (int?)ci.UserId).FirstOrDefaultAsync();
            return owner is int o ? new ReportGate(true, o, UserRole.OgretimUyesi) : new ReportGate(false, userId, role);
        }
        return new ReportGate(true, userId, role);
    }

    /// <summary>Ders sayfası için durum + kullanıcının yapabilecekleri. Görüntüleme yetkisi yoksa null.</summary>
    public async Task<ReportSubmissionView?> GetAsync(int courseId, int userId, UserRole role)
    {
        var access = await courses.GetCourseForUserAsync(courseId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return null;
        var s = await db.ReportSubmissions.AsNoTracking()
            .Where(x => x.CourseId == courseId)
            .Select(x => new
            {
                x.Status, SubmittedBy = x.SubmittedByUser != null ? x.SubmittedByUser.FullName : null, x.SubmittedAt, x.SubmissionCount,
                x.RevisionNote, RevisionBy = x.RevisionRequestedByUser != null ? x.RevisionRequestedByUser.FullName : null, x.RevisionRequestedAt
            })
            .FirstOrDefaultAsync();
        var status = s?.Status ?? ReportSubmissionStatus.Taslak;
        var instructor = await IsInstructorAsync(db, courseId, userId);
        var blocked = instructor && status != ReportSubmissionStatus.Gonderildi ? await SubmitBlockedReasonAsync(courseId) : null;
        return new ReportSubmissionView(courseId, status, s?.SubmittedBy, s?.SubmittedAt, s?.SubmissionCount ?? 0,
            s?.RevisionNote, s?.RevisionBy, s?.RevisionRequestedAt,
            CanSubmit: instructor && status != ReportSubmissionStatus.Gonderildi && blocked is null,
            CanRequestRevision: status == ReportSubmissionStatus.Gonderildi && role == UserRole.BolumBaskani && await IsHeadOfCourseAsync(db, courseId, userId, role),
            SubmitBlockedReason: blocked);
    }

    /// <summary>Gönderim için Dönem Değerlendirme açık olmalı; değilse eksik bileşenler.</summary>
    private async Task<string?> SubmitBlockedReasonAsync(int courseId)
    {
        var eval = await evaluation.EvaluateAsync(courseId, null);
        return eval.Ok ? null : $"Dönem Değerlendirme henüz açılmadı (eksik: {string.Join(", ", eval.Missing)}).";
    }

    /// <summary>Bölüm Başkanlığına gönder / yeniden gönder (dersin sorumlu veya yardımcı öğretim elemanı).</summary>
    public async Task<ReportSubmissionResult> SubmitAsync(int courseId, int userId, UserRole role)
    {
        var access = await courses.GetCourseForUserAsync(courseId, userId, role);
        if (access.Status == CourseAccessStatus.NotFound)
            return ReportSubmissionResult.Fail("Ders bulunamadı.");
        if (access.Status != CourseAccessStatus.Allowed || !await IsInstructorAsync(db, courseId, userId))
            return ReportSubmissionResult.Fail("Raporları sadece dersin öğretim elemanı veya yardımcısı gönderebilir.");
        if (await SubmitBlockedReasonAsync(courseId) is { } blocked)
            return ReportSubmissionResult.Fail(blocked);

        var row = await db.ReportSubmissions.FirstOrDefaultAsync(x => x.CourseId == courseId);
        if (row?.Status == ReportSubmissionStatus.Gonderildi)
            return ReportSubmissionResult.Fail("Raporlar zaten gönderildi.");
        var resubmit = row?.Status == ReportSubmissionStatus.RevizyonIstendi;
        if (row is null)
        {
            row = new ReportSubmission { CourseId = courseId };
            db.ReportSubmissions.Add(row);
        }
        row.Status = ReportSubmissionStatus.Gonderildi;
        row.SubmittedByUserId = userId;
        row.SubmittedAt = DateTime.UtcNow;
        row.SubmissionCount++;
        await db.SaveChangesAsync();

        var (label, department) = await audit.DescribeCourseAsync(courseId);
        await audit.LogAsync(resubmit ? AuditAction.ReportResubmitted : AuditAction.ReportSubmitted, userId,
            resubmit ? $"Raporlar revizyondan sonra Bölüm Başkanlığına yeniden gönderildi: {label} ({row.SubmissionCount}. gönderim)."
                     : $"Raporlar Bölüm Başkanlığına gönderildi: {label}.",
            AuditTargets.Course, courseId, department);
        return ReportSubmissionResult.Success;
    }

    /// <summary>Revizyon iste (dersin bölüm başkanı; sadece Gönderildi; not zorunlu).</summary>
    public async Task<ReportSubmissionResult> RequestRevisionAsync(int courseId, string? note, int userId, UserRole role)
    {
        if (role != UserRole.BolumBaskani || !await IsHeadOfCourseAsync(db, courseId, userId, role))
            return ReportSubmissionResult.Fail("Revizyonu sadece dersin bölüm başkanı isteyebilir.");
        note = note?.Trim();
        if (string.IsNullOrEmpty(note) || note.Length < MinRevisionNoteLength)
            return ReportSubmissionResult.Fail($"Revizyon notu zorunludur (en az {MinRevisionNoteLength} karakter).");
        var row = await db.ReportSubmissions.FirstOrDefaultAsync(x => x.CourseId == courseId);
        if (row?.Status != ReportSubmissionStatus.Gonderildi)
            return ReportSubmissionResult.Fail("Sadece gönderilmiş raporlar için revizyon istenebilir.");
        row.Status = ReportSubmissionStatus.RevizyonIstendi;
        row.RevisionNote = note.Length > 2000 ? note[..2000] : note;
        row.RevisionRequestedByUserId = userId;
        row.RevisionRequestedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var (label, department) = await audit.DescribeCourseAsync(courseId);
        await audit.LogAsync(AuditAction.ReportRevisionRequested, userId, $"Raporlar için revizyon istendi: {label}. Not: {row.RevisionNote}",
            AuditTargets.Course, courseId, department);
        return ReportSubmissionResult.Success;
    }
}
