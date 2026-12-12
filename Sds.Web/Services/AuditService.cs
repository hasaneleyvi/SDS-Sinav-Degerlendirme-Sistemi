using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// İsteği yapan istemcinin IP adresi (her kullanıcı oturumu için ayrı; scoped).
/// Normal HTTP isteğinde (giriş, çıkış, Excel) HttpContext'ten, Blazor ekranlarında Routes bileşeninden doldurulur.
/// </summary>
public class ClientInfo
{
    public string? IpAddress { get; set; }
}

/// <summary>İşlem kaydındaki hedef türleri (AuditLog.TargetType).</summary>
public static class AuditTargets
{
    public const string User = "Kullanici";
    public const string Department = "Bolum";
    public const string Course = "Ders";
    public const string Exam = "Sinav";
    public const string Term = "Donem";
    public const string PasswordRequest = "SifreTalebi";
    public const string OptikSettings = "OptikAyar";
    /// <summary>Görev 25: hedef kimliği şablon Id'si.</summary>
    public const string OptikTemplate = "OptikSablon";
    public const string GradingRule = "NotlandirmaKurali";
    /// <summary>Görev 36: hedef kimliği fakülte Id'si.</summary>
    public const string Faculty = "Fakulte";
}

/// <summary>İşlem türlerinin ekranda görünen Türkçe adları.</summary>
public static class AuditLabels
{
    public static string ActionName(AuditAction action) => action switch
    {
        AuditAction.LoginSucceeded => "Giriş",
        AuditAction.LoginFailed => "Başarısız giriş",
        AuditAction.Logout => "Çıkış",
        AuditAction.PasswordChanged => "Şifre değiştirme",
        AuditAction.PasswordReset => "Şifre sıfırlama",
        AuditAction.PasswordRequestApproved => "Şifre talebi onayı",
        AuditAction.PasswordRequestRejected => "Şifre talebi reddi",
        AuditAction.UserCreated => "Kullanıcı ekleme",
        AuditAction.UserUpdated => "Kullanıcı düzenleme",
        AuditAction.UserDeactivated => "Kullanıcı pasifleştirme",
        AuditAction.UserActivated => "Kullanıcı aktifleştirme",
        AuditAction.UserRoleChanged => "Rol değişikliği",
        AuditAction.DepartmentCreated => "Bölüm ekleme",
        AuditAction.DepartmentUpdated => "Bölüm düzenleme",
        AuditAction.DepartmentHeadAssigned => "Bölüm başkanı atama",
        AuditAction.CourseInstructorAssigned => "Derse eğitmen atama",
        AuditAction.CourseInstructorRemoved => "Dersten eğitmen kaldırma",
        AuditAction.AssistantAssigned => "Yardımcı atama",
        AuditAction.AssistantRemoved => "Yardımcı kaldırma",
        AuditAction.TermCreated => "Dönem ekleme",
        AuditAction.TermActivated => "Dönemi aktif yapma",
        AuditAction.CoursesTransferred => "Dersleri aktarma",
        AuditAction.GradingRuleChanged => "Notlandırma kuralı değişikliği",
        AuditAction.OptikSettingsChanged => "Optik şablon düzenleme",
        AuditAction.OptikTemplateCreated => "Optik şablon oluşturma",
        AuditAction.OptikTemplateVersionCreated => "Optik şablon yeni sürüm",
        AuditAction.OptikTemplateDeactivated => "Optik şablon pasif yapma",
        AuditAction.OptikTemplateActivated => "Optik şablon aktif yapma",
        AuditAction.OptikTemplateDefaultChanged => "Varsayılan optik şablon değişikliği",
        AuditAction.ExamCreated => "Sınav oluşturma",
        AuditAction.ExamCompleted => "Sınav tamamlama",
        AuditAction.ExamEdited => "Sınav düzenleme",
        AuditAction.ExamDeleted => "Sınav silme",
        AuditAction.ObisExcelDownloaded => "OBİS Excel indirme",
        AuditAction.GradeChanged => "Not değişikliği",
        AuditAction.GradeChangeReverted => "Not değişikliğini geri alma",
        AuditAction.AssessmentPlanChanged => "Değerlendirme planı değişikliği",
        AuditAction.TermAnalysisExcelDownloaded => "Dönem Analiz Excel indirme",
        AuditAction.BolognaImported => "Bologna aktarımı",
        AuditAction.QuestionFileUploaded => "Soru dosyası yükleme",
        AuditAction.QuestionFileReplaced => "Soru dosyası değiştirme",
        AuditAction.QuestionFileDeleted => "Soru dosyası silme",
        AuditAction.AiRequestSent => "Yapay zekâ isteği",
        AuditAction.AnswerKeyApprovedFromAi => "Cevap anahtarı onayı (yapay zekâ)",
        AuditAction.OutcomeSuggestionsApplied => "Soru–çıktı önerisi kararı (yapay zekâ)",
        AuditAction.ImprovementSuggested => "İyileştirme önerisi üretme (yapay zekâ)",
        AuditAction.ImprovementDecided => "İyileştirme önerisi kararı",
        AuditAction.ExamEvaluationSaved => "Sınavın değerlendirmesi kaydı",
        AuditAction.ImprovementActionCreated => "İyileştirme eylemi ekleme",
        AuditAction.ImprovementActionUpdated => "İyileştirme eylemi güncelleme",
        AuditAction.ReportDownloaded => "Rapor indirme",
        AuditAction.QuestionBankLinked => "Soru bankası bağlama",
        AuditAction.QuestionBankUnlinked => "Soru bankası bağ kaldırma",
        AuditAction.BackupCreated => "Yedek alma",
        AuditAction.BackupDownloaded => "Yedek indirme",
        AuditAction.BackupRestored => "Yedekten geri yükleme",
        AuditAction.BackupRestoreFailed => "Geri yükleme reddi",
        AuditAction.RoleViewSwitched => "Rol değiştirme",
        AuditAction.FacultyCreated => "Fakülte ekleme",
        AuditAction.FacultyUpdated => "Fakülte düzenleme",
        AuditAction.FacultyDeanAssigned => "Dekanlık hesabı atama",
        AuditAction.CourseRemovedFromTerm => "Dersi dönemden kaldırma",
        AuditAction.OptikFileUploaded => "Optik ve öğrenci listesi yükleme",
        AuditAction.ClassListUploaded => "Öğrenci listesi yükleme",
        AuditAction.GradeFileImported => "Not Excel'i yükleme",
        AuditAction.AnswerKeySaved => "Cevap anahtarı kaydetme",
        AuditAction.AnswerKeyReset => "Cevap anahtarını sıfırlama",
        AuditAction.AnswerKeySettingsChanged => "Cevap anahtarı ayarı",
        AuditAction.CancelledQuestionsChanged => "İptal soru",
        AuditAction.BonusChanged => "Bonus",
        AuditAction.ManualScoreChanged => "Tekil not değişikliği",
        AuditAction.OutcomeMappingSaved => "ÖÇ / soru eşleştirme kaydı",
        AuditAction.AuditLogExported => "İşlem kayıtları Excel indirme",
        AuditAction.ReportSubmitted => "Raporları Bölüm Başkanlığına gönderme",
        AuditAction.ReportRevisionRequested => "Rapor revizyonu isteme",
        AuditAction.ReportResubmitted => "Raporları yeniden gönderme",
        AuditAction.AiSettingsChanged => "Yapay zekâ ayarı değişikliği",
        AuditAction.AiConnectionTested => "Yapay zekâ bağlantı testi",
        _ => action.ToString()
    };

    /// <summary>Filtre listesi için tüm işlem türleri (Türkçe ada göre sıralı).</summary>
    public static IReadOnlyList<AuditAction> AllActions { get; } =
        Enum.GetValues<AuditAction>().OrderBy(ActionName, StringComparer.Create(new System.Globalization.CultureInfo("tr-TR"), false)).ToList();
}

/// <summary>İşlem Kayıtları filtresi. Tarihler yerel gün olarak verilir (bitiş günü dahil).</summary>
public record AuditLogFilter(
    DateTime? From = null, DateTime? To = null, int? UserId = null, AuditAction? Action = null, int? DepartmentId = null,
    int Page = 0, int PageSize = 25, int? FacultyId = null, int? CourseId = null);

public record AuditLogRow(
    int Id, DateTime CreatedAt, int? UserId, string UserName, AuditAction Action, string Description,
    int? DepartmentId, string? DepartmentName, string? IpAddress, string? TargetType = null, int? TargetId = null);

public class AuditLogPage
{
    public List<AuditLogRow> Rows { get; init; } = [];
    public int TotalCount { get; init; }
}

public record AuditUserOption(int Id, string FullName);

/// <summary>Görev 41-B: İşlem Kayıtları ders filtresi seçeneği ("3301767 Bulut Bilişim (2026-2027 Güz)").</summary>
public record AuditCourseOption(int Id, string Label);

/// <summary>
/// İşlem (denetim) kaydı — TEK yer (Yönerge Bölüm 2 ve 6: Dekanlık işlem kayıtlarını izler; kritik işlemler,
/// not değişiklikleri ve yardımcı atamaları kayda yazılır). Kayıtlar sadece eklenir; silinmez, değiştirilmez.
/// ŞİFRE, geçici şifre veya hash ASLA açıklamaya yazılmaz.
/// </summary>
public interface IAuditService
{
    /// <summary>
    /// Kayıt ekler. userName verilmezse kullanıcının o anki adı veritabanından kopyalanır.
    /// Kayıt yazılamazsa asıl işlem bozulmasın diye hata yutulur (log'a uyarı yazılır).
    /// </summary>
    Task LogAsync(AuditAction action, int? userId, string description,
        string? targetType = null, int? targetId = null, int? departmentId = null, string? userName = null);

    /// <summary>"3301767 Bulut Bilişim (2026-2027 Güz)" ve dersin bölümü. Ders yoksa ("#5", null).</summary>
    Task<(string Label, int? DepartmentId)> DescribeCourseAsync(int courseId);

    /// <summary>"3301767 Bulut Bilişim (2026-2027 Güz) · Vize" ve dersin bölümü.</summary>
    Task<(string Label, int? DepartmentId)> DescribeExamAsync(int examId);

    /// <summary>
    /// Kayıtları filtreler (yeni kayıt en üstte). Dekanlık sadece kendi fakültesinin kayıtlarını, Rektörlük tümünü (isterse
    /// fakülteye göre süzer) görür (Görev 36); diğer rollere null.
    /// </summary>
    Task<AuditLogPage?> SearchAsync(AuditLogFilter filter, UserRole role, int? actorUserId = null);

    /// <summary>Filtredeki kullanıcı listesi (Dekanlık: kendi fakültesi). Diğer rollere null.</summary>
    Task<List<AuditUserOption>?> GetUserOptionsAsync(UserRole role, int? actorUserId = null);

    /// <summary>Görev 41-B: filtrelenmiş kayıtların tamamı (Excel indirme; kapsam SearchAsync ile aynı). Yetkisizse null.</summary>
    Task<List<AuditLogRow>?> ExportRowsAsync(AuditLogFilter filter, UserRole role, int? actorUserId = null);

    /// <summary>Görev 41-B: Ders filtresinin seçenekleri (kullanıcının kapsamındaki dersler). Yetkisizse null.</summary>
    Task<List<AuditCourseOption>?> GetCourseOptionsAsync(UserRole role, int? actorUserId = null);
}

public class AuditService(AppDbContext db, ClientInfo? client = null, IHttpContextAccessor? http = null,
    ILogger<AuditService>? logger = null) : IAuditService
{
    public const int MaxDescriptionLength = 2000;

    /// <summary>
    /// İşlem ve hata kayıtlarını Dekanlık (sadece kendi fakültesi) ve Rektörlük (tüm fakülteler, fakülte filtresiyle) görür (Görev 36).
    /// Kapsam: <see cref="FacultyScope.ViewerAsync"/>.
    /// </summary>
    public static bool CanView(UserRole role) => role is UserRole.Admin or UserRole.Rektorluk;

    /// <summary>
    /// Görev 31 (Not 19): İşlem Kayıtları sayfası — Dekanlık, Rektörlük ve bölüm başkanı. Başkan SADECE kendi bölümündeki kullanıcıların
    /// (öğretim elemanları, yardımcılar, kendisi) kayıtlarını görür; Dekanlık, Rektörlük ve diğer bölümler görünmez (sunucuda,
    /// <see cref="HeadScopeAsync"/>). Hata kayıtları başkana kapalı kalır (<see cref="CanView"/>).
    /// </summary>
    public static bool CanViewAuditLogs(UserRole role) => CanView(role) || role is UserRole.BolumBaskani or UserRole.OgretimUyesi;

    /// <summary>Başkanı olduğu bölüm (veritabanından; cookie'den değil). Başkan değilse null.</summary>
    private async Task<int?> HeadDepartmentAsync(int? actorUserId, UserRole role) =>
        role == UserRole.BolumBaskani && actorUserId is int id ? await DepartmentScope.HeadedDepartmentAsync(db, id, role) : null;

    /// <summary>Bölümün Dekanlık/Rektörlük olmayan kullanıcıları (başkan, öğretim elemanları, Arş. Gör.).</summary>
    private IQueryable<int> DepartmentUsers(int department) =>
        db.Users.Where(u => u.DepartmentId == department && u.Role != UserRole.Admin && u.Role != UserRole.Rektorluk).Select(u => u.Id);

    /// <summary>
    /// Görev 42-B — Bölüm Başkanı kapsamı (hiyerarşi: üst, altındakilerin hepsini görür; üstündekileri görmez):
    /// (1) bölümündeki kullanıcıların (kendisi, öğretim elemanları, yardımcılar) TÜM işlemleri;
    /// (2) bölüm DERSLERİNDE, o dersin eğitmeninin (sorumlu/yardımcı — başka bölümden yardımcı veya ders veren Dekanlık hesabı dahil)
    /// o derse/sınavlarına ait işlemleri. Dekanlık'ın yönetim işlemleri (başkan atama…) ve Rektörlük görünmez.
    /// </summary>
    private IQueryable<AuditLog> HeadScope(IQueryable<AuditLog> query, int department)
    {
        var users = DepartmentUsers(department);
        var teaching = db.CourseInstructors.Where(ci => ci.Course.DepartmentId == department);
        return query.Where(a => a.UserId != null && (users.Contains(a.UserId.Value)
            || teaching.Any(ci => ci.UserId == a.UserId
                && ((a.TargetType == AuditTargets.Course && a.TargetId == ci.CourseId)
                    || (a.TargetType == AuditTargets.Exam && db.Exams.Any(e => e.Id == a.TargetId && e.CourseId == ci.CourseId))))));
    }

    /// <summary>
    /// Görev 42-B — Dekanlık kapsamı: kayıt anında kopyalanan fakülte (<see cref="AuditLog.FacultyId"/>) kendi fakültesi; Rektörlük'ün
    /// işlemleri (üst) görünmez. Kendisi, fakültenin diğer Dekanlık hesapları (dekan yardımcıları), bölüm başkanları, öğretim elemanları
    /// ve yardımcıların (başka fakülteden de olsa bu fakültenin dersindeki) işlemleri görünür.
    /// </summary>
    private IQueryable<AuditLog> DeanScope(IQueryable<AuditLog> query, int? facultyId)
    {
        var rectorate = db.Users.Where(u => u.Role == UserRole.Rektorluk).Select(u => u.Id);
        return query.Where(a => a.FacultyId == facultyId && (a.UserId == null || !rectorate.Contains(a.UserId.Value)));
    }

    public async Task LogAsync(AuditAction action, int? userId, string description,
        string? targetType = null, int? targetId = null, int? departmentId = null, string? userName = null)
    {
        var entry = new AuditLog
        {
            CreatedAt = DateTime.UtcNow,
            UserId = userId,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            DepartmentId = departmentId,
            Description = Truncate(description, MaxDescriptionLength) ?? string.Empty,
            IpAddress = Truncate(client?.IpAddress ?? http?.HttpContext?.Connection.RemoteIpAddress?.ToString(), 64)
        };
        try
        {
            entry.UserName = Truncate(userName ?? (userId is int id
                ? await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.FullName).FirstOrDefaultAsync()
                : null) ?? string.Empty, 200)!;
            // Görev 36: fakülte kayıt anında kopyalanır (Dekanlık sadece kendi fakültesinin kayıtlarını görür)
            entry.FacultyId = await FacultyScope.ForAuditAsync(db, userId, departmentId);
            db.AuditLogs.Add(entry);
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            // Asıl işlem zaten kaydedildi; kayıt yazılamadı diye kullanıcıya hata gösterilmez
            db.Entry(entry).State = EntityState.Detached;
            logger?.LogWarning(ex, "İşlem kaydı yazılamadı: {Action}", action);
        }
    }

    public async Task<(string Label, int? DepartmentId)> DescribeCourseAsync(int courseId)
    {
        var course = await db.Courses.AsNoTracking()
            .Where(c => c.Id == courseId)
            .Select(c => new { c.Code, c.Name, c.DepartmentId, c.AcademicTerm.Year, c.AcademicTerm.Semester })
            .FirstOrDefaultAsync();
        return course is null
            ? ($"#{courseId}", null)
            : ($"{course.Code} {course.Name} ({TermLabels.Format(course.Year, course.Semester)})", course.DepartmentId);
    }

    public async Task<(string Label, int? DepartmentId)> DescribeExamAsync(int examId)
    {
        var exam = await db.Exams.AsNoTracking()
            .Where(e => e.Id == examId)
            .Select(e => new { e.CourseId, e.ExamType, e.Sequence })
            .FirstOrDefaultAsync();
        if (exam is null)
            return ($"Sınav #{examId}", null);
        var (course, department) = await DescribeCourseAsync(exam.CourseId);
        return ($"{course} · {ExamLabels.ExamName(exam.ExamType, exam.Sequence)}", department);
    }

    public async Task<AuditLogPage?> SearchAsync(AuditLogFilter filter, UserRole role, int? actorUserId = null)
    {
        var query = await ScopedQueryAsync(filter, role, actorUserId);
        if (query is null)
            return null;

        var total = await query.CountAsync();
        var pageSize = Math.Clamp(filter.PageSize, 1, 200);
        var logs = await query
            .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
            .Skip(Math.Max(filter.Page, 0) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        return new AuditLogPage { TotalCount = total, Rows = await ToRowsAsync(logs) };
    }

    /// <summary>
    /// Görev 41-B: filtrelenmiş kayıtların TAMAMI (en çok <see cref="MaxExportRows"/>, yeni kayıt üstte) — Excel indirme. Kapsam
    /// <see cref="SearchAsync"/> ile AYNI (ekranda görünmeyen kayıt Excel'e de girmez). Yetkisizse null.
    /// </summary>
    public async Task<List<AuditLogRow>?> ExportRowsAsync(AuditLogFilter filter, UserRole role, int? actorUserId = null)
    {
        var query = await ScopedQueryAsync(filter, role, actorUserId);
        if (query is null)
            return null;
        var logs = await query.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).Take(MaxExportRows).ToListAsync();
        return await ToRowsAsync(logs);
    }

    public const int MaxExportRows = 10000;

    private async Task<List<AuditLogRow>> ToRowsAsync(List<AuditLog> logs)
    {
        var departments = await db.Departments.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name);
        return logs.Select(a => new AuditLogRow(a.Id, a.CreatedAt, a.UserId, a.UserName, a.Action, a.Description,
            a.DepartmentId, a.DepartmentId is int d ? departments.GetValueOrDefault(d) : null, a.IpAddress, a.TargetType, a.TargetId)).ToList();
    }

    /// <summary>
    /// Görünürlük + filtre — TEK yer (ekran ve Excel). Dekanlık: kendi fakültesi; Rektörlük: tümü (fakülte filtresi); Bölüm Başkanı:
    /// kendi bölümündeki kullanıcılar; Öğretim Elemanı (Görev 41-B): kendi işlemleri + SORUMLUSU olduğu derslerde o dersin
    /// Yardımcı'sının o derse/sınavlarına ait işlemleri (<see cref="InstructorScope"/>). Yetkisizse null.
    /// </summary>
    private async Task<IQueryable<AuditLog>?> ScopedQueryAsync(AuditLogFilter filter, UserRole role, int? actorUserId)
    {
        if (!CanViewAuditLogs(role))
            return null;
        var query = db.AuditLogs.AsNoTracking();
        if (role == UserRole.OgretimUyesi)
        {
            if (actorUserId is not int me)
                return null;
            query = InstructorScope(query, me);
            filter = filter with { DepartmentId = null, FacultyId = null };
        }
        else if (role == UserRole.BolumBaskani)
        {
            // Görev 31 / 42-B: başkan kendi bölümünün kullanıcıları + bölüm derslerindeki eğitmen işlemleri (bölüm filtresi yok)
            if (await HeadDepartmentAsync(actorUserId, role) is not int department)
                return null;
            query = HeadScope(query, department);
            filter = filter with { DepartmentId = null, FacultyId = null };
        }
        else
        {
            var scope = await FacultyScope.ViewerAsync(db, actorUserId, role);
            if (!scope.Allowed)
                return null;
            // Dekanlık: sadece kendi fakültesi (sunucuda); Rektörlük: isterse fakülte filtresi
            if (!scope.Unrestricted)
            {
                query = DeanScope(query, scope.FacultyId);
                filter = filter with { FacultyId = null };
            }
            else if (filter.FacultyId is int facultyId)
                query = query.Where(a => a.FacultyId == facultyId);
        }
        if (filter.From is DateTime from)
            query = query.Where(a => a.CreatedAt >= LocalDayStartUtc(from));
        if (filter.To is DateTime to)
        {
            var end = LocalDayStartUtc(to.AddDays(1));
            query = query.Where(a => a.CreatedAt < end);
        }
        if (filter.UserId is int userId)
            query = query.Where(a => a.UserId == userId);
        if (filter.Action is AuditAction action)
            query = query.Where(a => a.Action == action);
        if (filter.DepartmentId is int departmentId)
            query = query.Where(a => a.DepartmentId == departmentId);
        if (filter.CourseId is int courseId)
        {
            // Ders filtresi (Görev 41-B): hedefi ders olan veya dersin bir sınavı olan kayıtlar
            var exams = db.Exams.Where(e => e.CourseId == courseId).Select(e => (int?)e.Id);
            query = query.Where(a => (a.TargetType == AuditTargets.Course && a.TargetId == courseId)
                || (a.TargetType == AuditTargets.Exam && exams.Contains(a.TargetId)));
        }
        return query;
    }

    /// <summary>
    /// Görev 41-B: Öğretim Elemanı kapsamı — kendi işlemleri VE sorumlusu olduğu bir derste, o dersin Yardımcı'sının o DERSE veya dersin
    /// SINAVLARINA ait işlemleri (yardımcının başka dersteki/kişisel işlemleri görünmez). Yardımcının işlemi kendi kimliğiyle yazılır.
    /// </summary>
    private IQueryable<AuditLog> InstructorScope(IQueryable<AuditLog> query, int me)
    {
        var assistants = db.CourseInstructors.Where(y => y.Role == InstructorRole.Yardimci
            && db.CourseInstructors.Any(s => s.CourseId == y.CourseId && s.UserId == me && s.Role == InstructorRole.Sorumlu));
        return query.Where(a => a.UserId == me || assistants.Any(y => y.UserId == a.UserId
            && ((a.TargetType == AuditTargets.Course && a.TargetId == y.CourseId)
                || (a.TargetType == AuditTargets.Exam && db.Exams.Any(e => e.Id == a.TargetId && e.CourseId == y.CourseId)))));
    }

    public async Task<List<AuditUserOption>?> GetUserOptionsAsync(UserRole role, int? actorUserId = null)
    {
        if (role == UserRole.OgretimUyesi)
        {
            if (actorUserId is not int me)
                return null;
            // Kendisi + sorumlusu olduğu derslerin yardımcıları
            var ids = db.CourseInstructors.Where(y => y.Role == InstructorRole.Yardimci
                    && db.CourseInstructors.Any(s => s.CourseId == y.CourseId && s.UserId == me && s.Role == InstructorRole.Sorumlu))
                .Select(y => y.UserId);
            return await db.Users.AsNoTracking().Where(u => u.Id == me || ids.Contains(u.Id))
                .OrderBy(u => u.FullName).Select(u => new AuditUserOption(u.Id, u.FullName)).ToListAsync();
        }
        if (role == UserRole.BolumBaskani)
        {
            // Görev 42-B: bölüm kullanıcıları + bölüm derslerinin eğitmenleri (başka bölümden yardımcı dahil)
            if (await HeadDepartmentAsync(actorUserId, role) is not int department)
                return null;
            var ids = DepartmentUsers(department);
            var teachers = db.CourseInstructors.Where(ci => ci.Course.DepartmentId == department).Select(ci => ci.UserId);
            return await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id) || teachers.Contains(u.Id))
                .OrderBy(u => u.FullName).Select(u => new AuditUserOption(u.Id, u.FullName)).ToListAsync();
        }
        if (!CanView(role))
            return null;
        var scope = await FacultyScope.ViewerAsync(db, actorUserId, role);
        if (!scope.Allowed)
            return null;
        var users = db.Users.AsNoTracking();
        if (!scope.Unrestricted)
        {
            // Görev 42-B: kayıtlarda adı geçen (bu fakültenin) kullanıcılar + fakültenin bölümlerindeki kullanıcılar; Rektörlük yok
            var logged = DeanScope(db.AuditLogs, scope.FacultyId).Where(a => a.UserId != null).Select(a => a.UserId!.Value);
            users = users.Where(u => u.Role != UserRole.Rektorluk
                && ((u.Department != null && u.Department.FacultyId == scope.FacultyId) || u.Id == actorUserId || logged.Contains(u.Id)));
        }
        return await users
            .OrderBy(u => u.FullName)
            .Select(u => new AuditUserOption(u.Id, u.FullName))
            .ToListAsync();
    }

    public async Task<List<AuditCourseOption>?> GetCourseOptionsAsync(UserRole role, int? actorUserId = null)
    {
        if (!CanViewAuditLogs(role) || actorUserId is not int me)
            return null;
        var courses = db.Courses.AsNoTracking();
        if (role == UserRole.OgretimUyesi)
            courses = courses.Where(c => c.CourseInstructors.Any(i => i.UserId == me));
        else if (role == UserRole.BolumBaskani)
        {
            var department = await DepartmentScope.HeadedDepartmentAsync(db, me, role);
            if (department is null)
                return null;
            courses = courses.Where(c => c.DepartmentId == department);
        }
        else
        {
            var scope = await FacultyScope.ViewerAsync(db, me, role);
            if (!scope.Allowed)
                return null;
            if (!scope.Unrestricted)
                courses = courses.Where(c => c.Department.FacultyId == scope.FacultyId);
        }
        var list = await courses
            .Select(c => new { c.Id, c.Code, c.Name, c.AcademicTerm.Year, c.AcademicTerm.Semester })
            .ToListAsync();
        return list
            .OrderByDescending(c => c.Year).ThenByDescending(c => c.Semester).ThenBy(c => c.Code, StringComparer.Ordinal)
            .Select(c => new AuditCourseOption(c.Id, $"{c.Code} {c.Name} ({TermLabels.Format(c.Year, c.Semester)})"))
            .ToList();
    }

    // Filtredeki gün yerel saattir (Türkiye); kayıtlar UTC saklanır
    private static DateTime LocalDayStartUtc(DateTime day) =>
        DateTime.SpecifyKind(day.Date, DateTimeKind.Local).ToUniversalTime();

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}

/// <summary>
/// Görev 31 (Not 19): sınav işlemlerini tek satırla işlem kaydına yazar — açıklama "{ders} · {sınav}: {ne yapıldı}", hedef = sınav,
/// bölüm = dersin bölümü. ŞİFRE veya öğrenci notu dışında kişisel veri yazılmaz.
/// </summary>
public static class ExamAudit
{
    public static async Task LogExamAsync(this IAuditService audit, AuditAction action, int userId, int examId, string what)
    {
        var (label, department) = await audit.DescribeExamAsync(examId);
        await audit.LogAsync(action, userId, $"{label}: {what}", AuditTargets.Exam, examId, department);
    }

    /// <summary>Gerekçe varsa açıklamanın sonuna eklenir ("Gerekçe: Kopya").</summary>
    public static string WithReason(string text, string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? text : $"{text} Gerekçe: {reason.Trim()}";
}
