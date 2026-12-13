using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <param name="IsReadOnly">Ders aktif olmayan (kapalı) bir dönemde: sınav verileri sadece görüntülenebilir.</param>
/// <param name="IsAssistant">Kullanıcı bu derste Yardımcı öğretim elemanı (sorumlu değil).</param>
public record CourseSummary(int Id, string Code, string Name, int ClassLevel, string TermName, bool IsOwnCourse,
    bool IsReadOnly = false, int TermId = 0, bool IsAssistant = false, IReadOnlyList<InstructorName>? Instructors = null)
{
    /// <summary>Görev 37 (Madde 16): kartta gösterilen öğretim elemanları (sorumlu), virgülle.</summary>
    public string InstructorText => Instructors is { Count: > 0 } list ? string.Join(", ", list.Select(i => i.FullName)) : "Atanmamış";
}

/// <summary>Görev 37 (Madde 16): dersin sorumlu öğretim elemanı (Bölüm Dersleri kartı ve filtresi).</summary>
public record InstructorName(int UserId, string FullName);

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

/// <summary>Bölüm başkanı başkasının dersinde: sadece görüntüleme (ekranda aynı metin).</summary>
public static class ViewOnlyText
{
    public const string Message = "Bu dersin eğitmeni değilsiniz; dersi sadece görüntüleyebilirsiniz (sınav girişi, düzenleme ve yardımcı ataması dersin öğretim elemanına aittir).";
}

public record CourseInstructorInfo(int UserId, string FullName, bool IsActive, InstructorRole Role = InstructorRole.Sorumlu)
{
    public bool IsAssistant => Role == InstructorRole.Yardimci;
}

public enum InstructorUpdateStatus
{
    Ok,
    Forbidden,
    NotFound,
    Invalid,
    /// <summary>Ders kapalı dönemde; eğitmen/yardımcı değiştirilemez.</summary>
    TermClosed
}

public record InstructorUpdateResult(InstructorUpdateStatus Status, string? Error = null)
{
    public bool Ok => Status == InstructorUpdateStatus.Ok;
}

/// <summary>Bir dönemin dersi (yönetim sayfasındaki ders listesi için).</summary>
public record TermCourseRow(int Id, string Code, string Name, int ClassLevel, EducationType EducationType,
    List<CourseInstructorInfo> Instructors, string DepartmentCode = "", int DepartmentId = 0);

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

/// <summary>Ders üst bilgisi (Görev 24): Bologna'dan gelen yarıyıl/kredi/AKTS (boş olabilir) ve ÖÇ kaynağı etiketi.</summary>
public record CourseCatalogInfo(int? Semester, int? Credit, int? Ects, string? OutcomeSourceLabel, CourseKind? Kind = null)
{
    public bool HasCatalog => Semester is not null || Credit is not null || Ects is not null || Kind is not null;
}

public record InstructorOption(int Id, string FullName);

public class CourseService(AppDbContext db, IAuditService? audit = null)
{
    // İşlem kaydı (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    // Dekan (Admin) ders ekleyemez; öğretim üyesi ve bölüm başkanı ekleyebilir
    public static bool CanAddCourse(UserRole role) => role is UserRole.OgretimUyesi or UserRole.BolumBaskani;

    public async Task<TermOption?> GetActiveTermAsync()
    {
        var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.IsActive);
        return term is null ? null : new TermOption(term.Id, TermLabels.Format(term.Year, term.Semester), true);
    }

    /// <summary>
    /// Yeni ders formunda bölüm başkanının seçebileceği hocalar: kendi bölümünün aktif öğretim elemanları.
    /// Diğer roller için boş liste (öğretim üyesi dersi kendine ekler).
    /// </summary>
    public async Task<List<InstructorOption>> GetInstructorsAsync(int userId, UserRole role)
    {
        var departmentId = await DepartmentScope.HeadedDepartmentAsync(db, userId, role);
        return departmentId is null ? [] : await ActiveInstructorsOfAsync(departmentId.Value);
    }

    /// <summary>
    /// Bölümün ders verebilen aktif kullanıcıları. Görev 31 (Not 15): "kendi bölümü" bu bölüm olan Dekanlık hesabı da dahildir
    /// (bölüm başkanı onu "Eğitmenleri Düzenle"de seçip derse atayabilir). Rektörlük hesabının bölümü yoktur.
    /// </summary>
    private Task<List<InstructorOption>> ActiveInstructorsOfAsync(int departmentId) =>
        db.Users.AsNoTracking()
            .Where(u => u.DepartmentId == departmentId && u.IsActive && u.Role != UserRole.Rektorluk)
            .OrderBy(u => u.FullName)
            .Select(u => new InstructorOption(u.Id, u.FullName))
            .ToListAsync();

    /// <summary>
    /// Faz 4 (Not 33): "Yeni Ders Ekle" bu kullanıcıya açık mı? Rol kuralı (<see cref="CanAddCourse"/>) + unvanı "Arş. Gör." olan
    /// kullanıcı (<see cref="IsResearchAssistant"/>; "Arş. Gör. Dr." dahil) ders ekleyemez. Diğer öğretim elemanları için değişiklik yok.
    /// </summary>
    public async Task<bool> CanAddCourseAsync(int userId, UserRole role)
    {
        if (!CanAddCourse(role))
            return false;
        var title = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.Title).FirstOrDefaultAsync();
        return !IsResearchAssistant(title);
    }

    public async Task<CourseAddResult> AddCourseAsync(NewCourseForm form, int userId, UserRole role)
    {
        if (!CanAddCourse(role))
            return new CourseAddResult { Status = CourseAddStatus.Forbidden };
        // Faz 4 (Not 33): araştırma görevlisi ders ekleyemez (düğme gizli olsa da sunucuda reddedilir)
        if (!await CanAddCourseAsync(userId, role))
            return new CourseAddResult { Status = CourseAddStatus.Forbidden };

        // Öğretim üyesi sadece kendine ekler; hoca seçimi sadece bölüm başkanında geçerli
        var instructorId = role == UserRole.BolumBaskani ? form.InstructorId ?? userId : userId;
        if (role == UserRole.OgretimUyesi && form.InstructorId is not null && form.InstructorId != userId)
            return new CourseAddResult { Status = CourseAddStatus.Forbidden };

        // Ders, ekleyenin bölümüne eklenir: başkan → başkanı olduğu bölüm, öğretim üyesi → kendi bölümü
        var departmentId = role == UserRole.BolumBaskani
            ? await DepartmentScope.HeadedDepartmentAsync(db, userId, role)
            : await DepartmentScope.UserDepartmentAsync(db, userId);
        if (departmentId is null)
            return new CourseAddResult { Status = CourseAddStatus.Invalid, Errors = ["Bölümünüz tanımlı olmadığı için ders eklenemez."] };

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

        // Seçilen hoca aynı bölümün aktif öğretim elemanı olmalıdır
        var instructor = await db.Users.FirstOrDefaultAsync(u =>
            u.Id == instructorId && u.IsActive && u.DepartmentId == departmentId &&
            (u.Role == UserRole.OgretimUyesi || u.Role == UserRole.BolumBaskani || u.Role == UserRole.Admin));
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
            ClassLevel = form.ClassLevel,
            DepartmentId = departmentId.Value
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
    /// bölüm başkanı kendi bölümünün derslerini (ve kendi derslerini) görür. Görev 31 (Not 15): Dekanlık sadece eğitmeni olduğu
    /// dersleri görür ("Derslerim" görünümü); Rektörlük ders görmez.
    /// ownOnly (Görev 35, Öğretim Elemanı görünümündeki bölüm başkanı): sadece sorumlu veya yardımcı olduğu dersler.
    /// Bu bir GÖRÜNÜM süzmesidir; ders sayfalarının yetkisi değişmez (GetCourseForUserAsync).
    /// </summary>
    public async Task<List<CourseSummary>> GetTermCoursesAsync(int? termId, int userId, UserRole role, bool ownOnly = false)
    {
        if (role == UserRole.Rektorluk)
            return [];

        var query = db.Courses.AsNoTracking();
        query = termId is null
            ? query.Where(c => c.AcademicTerm.IsActive)
            : query.Where(c => c.AcademicTermId == termId);
        var headDepartment = ownOnly ? null : await DepartmentScope.HeadedDepartmentAsync(db, userId, role);
        query = headDepartment is null
            ? query.Where(c => c.CourseInstructors.Any(ci => ci.UserId == userId))
            : query.Where(c => c.DepartmentId == headDepartment || c.CourseInstructors.Any(ci => ci.UserId == userId));

        var rows = await query
            .OrderBy(c => c.ClassLevel).ThenBy(c => c.Code)
            .Select(c => new
            {
                c.Id, c.Code, c.Name, c.ClassLevel,
                c.AcademicTermId, c.AcademicTerm.Year, c.AcademicTerm.Semester, c.AcademicTerm.IsActive,
                IsOwn = c.CourseInstructors.Any(ci => ci.UserId == userId),
                IsAssistant = c.CourseInstructors.Any(ci => ci.UserId == userId && ci.Role == InstructorRole.Yardimci),
                Responsible = c.CourseInstructors.Where(ci => ci.Role == InstructorRole.Sorumlu)
                    .Select(ci => new { ci.UserId, ci.User.FullName }).ToList()
            })
            .ToListAsync();

        return rows
            .Select(r => new CourseSummary(r.Id, r.Code, r.Name, r.ClassLevel,
                TermLabels.Format(r.Year, r.Semester), r.IsOwn, !r.IsActive, r.AcademicTermId, r.IsAssistant,
                r.Responsible.OrderBy(i => i.FullName, TurkishComparer).Select(i => new InstructorName(i.UserId, i.FullName)).ToList()))
            .ToList();
    }

    private static readonly StringComparer TurkishComparer = StringComparer.Create(new System.Globalization.CultureInfo("tr-TR"), false);

    /// <summary>Görev 37 (Madde 16): Bölüm Dersleri'ndeki "Öğretim elemanı" seçiminin seçenekleri (kartlardaki sorumlular, Türkçe sırayla).</summary>
    public static List<InstructorName> InstructorOptions(IEnumerable<CourseSummary> courses) =>
        courses.SelectMany(c => c.Instructors ?? []).DistinctBy(i => i.UserId)
            .OrderBy(i => i.FullName, TurkishComparer).ToList();

    /// <summary>Görev 37 (Madde 16): seçilen öğretim elemanının (sorumlu) dersleri; null = Tümü. Sadece görünüm süzmesi.</summary>
    public static List<CourseSummary> FilterByInstructor(IEnumerable<CourseSummary> courses, int? instructorUserId) =>
        instructorUserId is null
            ? courses.ToList()
            : courses.Where(c => c.Instructors?.Any(i => i.UserId == instructorUserId) == true).ToList();

    /// <summary>
    /// Görev 31 (Not 11): Bölüm Dersleri'nde başkanın SORUMLU olduğu dersler en üstte, sonra yardımcı olduğu dersler, sonra bölümün
    /// diğer dersleri. Grup içinde gelen sıra (sınıf, kod) korunur (OrderBy kararlıdır).
    /// </summary>
    public static List<CourseSummary> OwnCoursesFirst(IEnumerable<CourseSummary> courses) =>
        courses.OrderBy(c => !c.IsOwnCourse ? 2 : c.IsAssistant ? 1 : 0).ToList();

    /// <summary>Dönem seçici için tüm dönemler (en yeni önce).</summary>
    public async Task<List<TermOption>> GetTermOptionsAsync()
    {
        var terms = await db.AcademicTerms.AsNoTracking().ToListAsync();
        return terms
            .OrderByDescending(t => t.Year).ThenByDescending(t => t.Semester)
            .Select(t => new TermOption(t.Id, TermLabels.Format(t.Year, t.Semester), t.IsActive))
            .ToList();
    }

    /// <summary>
    /// Ders sayfası için sunucu tarafı yetki kontrolü (görüntüleme: kapalı dönem de açılır). Tüm sınav, puanlama,
    /// eşleştirme, analiz ve rapor yetkileri bu metottan geçer. Öğretim üyesi: dersin eğitmeni olmalı.
    /// Bölüm başkanı: ders kendi bölümünde olmalı (veya dersin eğitmeni). Görev 31 (Not 15): Dekanlık sadece eğitmeni olduğu
    /// derste (öğretim elemanı gibi); fakültesinin diğer derslerini ders sayfasından açamaz (yetkisi değişmedi).
    /// </summary>
    public async Task<CourseAccessResult> GetCourseForUserAsync(int courseId, int userId, UserRole role)
    {
        var row = await db.Courses.AsNoTracking()
            .Where(c => c.Id == courseId)
            .Select(c => new
            {
                c.Id, c.Code, c.Name, c.ClassLevel, c.DepartmentId,
                c.AcademicTermId, c.AcademicTerm.Year, c.AcademicTerm.Semester, c.AcademicTerm.IsActive,
                // Sorumlu VE yardımcı "kendi dersi" sayılır: yardımcı sınav işlemlerinde sorumlu ile aynı yetkiye sahiptir
                IsOwn = c.CourseInstructors.Any(ci => ci.UserId == userId),
                IsAssistant = c.CourseInstructors.Any(ci => ci.UserId == userId && ci.Role == InstructorRole.Yardimci)
            })
            .FirstOrDefaultAsync();

        if (row is null)
            return new CourseAccessResult(CourseAccessStatus.NotFound, null);

        var allowed = role switch
        {
            UserRole.OgretimUyesi or UserRole.Admin => row.IsOwn,
            UserRole.BolumBaskani => row.IsOwn || await DepartmentScope.HeadedDepartmentAsync(db, userId, role) == row.DepartmentId,
            _ => false
        };
        if (!allowed)
            return new CourseAccessResult(CourseAccessStatus.Forbidden, null);

        var course = new CourseSummary(row.Id, row.Code, row.Name, row.ClassLevel,
            TermLabels.Format(row.Year, row.Semester), row.IsOwn, !row.IsActive, row.AcademicTermId, row.IsAssistant);
        return new CourseAccessResult(CourseAccessStatus.Allowed, course);
    }

    /// <summary>
    /// Değişiklik (sınav oluşturma, puanlama, eşleştirme, öğrenme çıktısı...) için yetki: kullanıcı dersin
    /// SORUMLU veya YARDIMCI öğretim elemanı olmalı ve ders aktif dönemde olmalıdır (Yönerge Bölüm 2: bölüm başkanı
    /// başkasının dersini sadece İZLER). Dersin eğitmeni değilse <see cref="CourseAccessStatus.Forbidden"/>,
    /// kapalı dönemde <see cref="CourseAccessStatus.TermClosed"/> döner.
    /// </summary>
    /// <summary>
    /// Ders üst bilgisi: yarıyıl, kredi, AKTS ve güncel ÖÇ'lerin kaynağı ("Bologna", "Manuel", karışıksa "Bologna + Manuel";
    /// ÖÇ yoksa null). Görüntüleme yetkisi yoksa null.
    /// </summary>
    public async Task<CourseCatalogInfo?> GetCatalogInfoAsync(int courseId, int userId, UserRole role)
    {
        if ((await GetCourseForUserAsync(courseId, userId, role)).Status != CourseAccessStatus.Allowed)
            return null;
        var course = await db.Courses.AsNoTracking().Where(c => c.Id == courseId)
            .Select(c => new { c.CurriculumSemester, c.Credit, c.Ects, c.Kind }).FirstAsync();
        var sources = await OutcomeStore.Current(db.LearningOutcomes.AsNoTracking()).Where(o => o.CourseId == courseId)
            .Select(o => o.Source).Distinct().ToListAsync();
        return new CourseCatalogInfo(course.CurriculumSemester, course.Credit, course.Ects, OutcomeSourceLabel(sources), course.Kind);
    }

    public static string? OutcomeSourceLabel(IReadOnlyCollection<OutcomeSource> sources) =>
        sources.Count == 0 ? null
        : sources.All(s => s == OutcomeSource.Bologna) ? "Bologna"
        : sources.All(s => s == OutcomeSource.Manuel) ? "Manuel"
        : "Bologna + Manuel";

    public async Task<CourseAccessResult> GetCourseForEditAsync(int courseId, int userId, UserRole role)
    {
        var access = await GetCourseForUserAsync(courseId, userId, role);
        return EditAccess(access);
    }

    /// <summary>Görüntüleme yetkisinden düzenleme yetkisi: dersin eğitmeni değilse Forbidden, kapalı dönemde TermClosed.</summary>
    public static CourseAccessResult EditAccess(CourseAccessResult access) => access switch
    {
        { Status: CourseAccessStatus.Allowed, Course.IsOwnCourse: false } => new CourseAccessResult(CourseAccessStatus.Forbidden, null),
        { Status: CourseAccessStatus.Allowed, Course.IsReadOnly: true } => new CourseAccessResult(CourseAccessStatus.TermClosed, access.Course),
        _ => access
    };

    /// <summary>
    /// Ders sayfası ve sihirbaz için: kullanıcı bu derste değişiklik yapabilir mi (dersin eğitmeni + açık dönem).
    /// Bölüm başkanı başkasının dersinde false (sadece görüntüler).
    /// </summary>
    public static bool CanEdit(CourseSummary course) => course.IsOwnCourse && !course.IsReadOnly;

    // ---------- Dersin eğitmenleri ----------

    /// <summary>Eğitmen değiştirme ekranını görebilen roller (arayüz için). Sunucu ayrıca dersin bölümünü kontrol eder.</summary>
    public static bool CanManageInstructors(UserRole role) => role is UserRole.Admin or UserRole.BolumBaskani;

    /// <summary>Dersin bölümü; Admin her dersi, bölüm başkanı sadece kendi bölümünün dersini yönetir. Yetki yoksa null.</summary>
    private async Task<int?> ManagedCourseDepartmentAsync(int courseId, int userId, UserRole role)
    {
        if (!CanManageInstructors(role))
            return null;
        var course = await db.Courses.AsNoTracking()
            .Where(c => c.Id == courseId).Select(c => new { c.DepartmentId, c.Department.FacultyId }).FirstOrDefaultAsync();
        int? courseDepartment = course?.DepartmentId;
        if (course is null)
            return null;
        // Görev 36: Dekanlık sadece kendi fakültesinin dersini yönetir
        if (role == UserRole.Admin)
            return (await FacultyScope.DeanAsync(db, userId, role)).Includes(course.FacultyId) ? courseDepartment : null;
        return await DepartmentScope.HeadedDepartmentAsync(db, userId, role) == courseDepartment ? courseDepartment : null;
    }

    /// <summary>Dersin eğitmenleri. Dersi görebilen herkes ve dersi yönetebilen (Admin / bölümün başkanı) okuyabilir.</summary>
    public async Task<List<CourseInstructorInfo>> GetCourseInstructorsAsync(int courseId, int userId, UserRole role)
    {
        if (await ManagedCourseDepartmentAsync(courseId, userId, role) is null)
        {
            var access = await GetCourseForUserAsync(courseId, userId, role);
            if (access.Status != CourseAccessStatus.Allowed)
                return [];
        }

        var rows = await db.CourseInstructors.AsNoTracking()
            .Where(ci => ci.CourseId == courseId)
            .Select(ci => new CourseInstructorInfo(ci.UserId, ci.User.FullName, ci.User.IsActive, ci.Role))
            .ToListAsync();
        return rows.OrderBy(r => r.Role).ThenBy(r => r.FullName).ToList();
    }

    /// <summary>"Eğitmenleri Düzenle" listesi: dersin bölümündeki aktif öğretim elemanları. Yetki yoksa boş.</summary>
    public async Task<List<InstructorOption>> GetAssignableInstructorsAsync(int courseId, int userId, UserRole role)
    {
        var departmentId = await ManagedCourseDepartmentAsync(courseId, userId, role);
        return departmentId is null ? [] : await ActiveInstructorsOfAsync(departmentId.Value);
    }

    /// <summary>
    /// Yönetim sayfası: bir dönemin dersleri ve eğitmenleri. Admin tüm bölümleri, bölüm başkanı sadece kendi bölümünü görür.
    /// </summary>
    public async Task<List<TermCourseRow>> GetTermCourseRowsAsync(int termId, int userId, UserRole role)
    {
        if (!CanManageInstructors(role))
            return [];

        var query = db.Courses.AsNoTracking().Where(c => c.AcademicTermId == termId);
        if (role == UserRole.BolumBaskani)
        {
            var departmentId = await DepartmentScope.HeadedDepartmentAsync(db, userId, role);
            if (departmentId is null)
                return [];
            query = query.Where(c => c.DepartmentId == departmentId);
        }
        else
        {
            // Görev 36: Dekanlık sadece kendi fakültesinin dersleri
            var faculty = await FacultyScope.DeanAsync(db, userId, role);
            if (!faculty.Allowed)
                return [];
            if (!faculty.Unrestricted)
                query = query.Where(c => c.Department.FacultyId == faculty.FacultyId);
        }

        var courses = await query
            .OrderBy(c => c.ClassLevel).ThenBy(c => c.Code)
            .Select(c => new
            {
                c.Id, c.Code, c.Name, c.ClassLevel, c.EducationType, DepartmentCode = c.Department.Code, c.DepartmentId,
                Instructors = c.CourseInstructors
                    .Select(ci => new CourseInstructorInfo(ci.UserId, ci.User.FullName, ci.User.IsActive, ci.Role))
                    .ToList()
            })
            .ToListAsync();

        return courses
            .Select(c => new TermCourseRow(c.Id, c.Code, c.Name, c.ClassLevel, c.EducationType,
                c.Instructors.OrderBy(i => i.Role).ThenBy(i => i.FullName).ToList(), c.DepartmentCode, c.DepartmentId))
            .ToList();
    }

    /// <summary>
    /// Dersin SORUMLU eğitmenlerini verilen listeyle değiştirir (birden fazla olabilir, en az bir sorumlu kalmalı).
    /// Yardımcılar bu listeden etkilenmez; listede seçilen bir yardımcı sorumluya yükseltilir.
    /// Admin her dersi, bölüm başkanı sadece kendi bölümünün dersini değiştirir. Yeni eklenenler dersin bölümünün
    /// aktif öğretim elemanı olmalıdır. Yetki sunucuda kontrol edilir.
    /// </summary>
    public async Task<InstructorUpdateResult> SetCourseInstructorsAsync(int courseId, IReadOnlyCollection<int> userIds, int actorUserId, UserRole role)
    {
        if (!CanManageInstructors(role))
            return new InstructorUpdateResult(InstructorUpdateStatus.Forbidden);

        var course = await db.Courses.Include(c => c.CourseInstructors).FirstOrDefaultAsync(c => c.Id == courseId);
        if (course is null)
            return new InstructorUpdateResult(InstructorUpdateStatus.NotFound);
        if (await ManagedCourseDepartmentAsync(courseId, actorUserId, role) is null)
            return new InstructorUpdateResult(InstructorUpdateStatus.Forbidden);

        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0)
            return new InstructorUpdateResult(InstructorUpdateStatus.Invalid, "Derste en az bir eğitmen kalmalıdır.");

        // Zaten derste olan eğitmen pasif olsa da kalabilir; yeni eklenen aktif olmalı ve dersin bölümünde olmalıdır
        var current = course.CourseInstructors.Select(ci => ci.UserId).ToHashSet();
        var added = ids.Where(id => !current.Contains(id)).ToList();
        var validCount = await db.Users.CountAsync(u => added.Contains(u.Id) && u.IsActive &&
            u.DepartmentId == course.DepartmentId &&
            (u.Role == UserRole.OgretimUyesi || u.Role == UserRole.BolumBaskani || u.Role == UserRole.Admin));
        if (validCount != added.Count)
            return new InstructorUpdateResult(InstructorUpdateStatus.Invalid, "Seçilen eğitmenlerden biri dersin bölümünde aktif bir öğretim elemanı değil.");

        // İşlem kaydı için: çıkan sorumlular, yeni eklenenler ve sorumluya yükseltilen yardımcılar
        var removed = course.CourseInstructors.Where(ci => ci.Role == InstructorRole.Sorumlu && !ids.Contains(ci.UserId)).Select(ci => ci.UserId).ToList();
        var promoted = course.CourseInstructors.Where(ci => ci.Role == InstructorRole.Yardimci && ids.Contains(ci.UserId)).Select(ci => ci.UserId).ToList();

        // Listede olmayan sorumlular çıkar; yardımcılar kalır (listede seçildiyse sorumlu olur)
        course.CourseInstructors.RemoveAll(ci => ci.Role == InstructorRole.Sorumlu && !ids.Contains(ci.UserId));
        foreach (var assistant in course.CourseInstructors.Where(ci => ci.Role == InstructorRole.Yardimci && ids.Contains(ci.UserId)))
            assistant.Role = InstructorRole.Sorumlu;
        foreach (var id in added)
            course.CourseInstructors.Add(new CourseInstructor { CourseId = courseId, UserId = id, Role = InstructorRole.Sorumlu });
        await db.SaveChangesAsync();

        var changedIds = removed.Concat(added).Concat(promoted).ToList();
        if (changedIds.Count > 0)
        {
            var names = await db.Users.AsNoTracking().Where(u => changedIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName);
            var (label, department) = await _audit.DescribeCourseAsync(courseId);
            foreach (var id in added.Concat(promoted))
                await _audit.LogAsync(AuditAction.CourseInstructorAssigned, actorUserId,
                    $"Sorumlu öğretim elemanı atandı: {names.GetValueOrDefault(id)} → {label}" + (promoted.Contains(id) ? " (yardımcıyken sorumlu yapıldı)." : "."),
                    AuditTargets.Course, courseId, department);
            foreach (var id in removed)
                await _audit.LogAsync(AuditAction.CourseInstructorRemoved, actorUserId,
                    $"Sorumlu öğretim elemanı kaldırıldı: {names.GetValueOrDefault(id)} ← {label}.",
                    AuditTargets.Course, courseId, department);
        }
        return new InstructorUpdateResult(InstructorUpdateStatus.Ok);
    }

    // ---------- Dersi dönemden kaldırma (Görev 31, Not 12) ----------

    /// <summary>
    /// "Dönemden Kaldır" neden kapalı? Kural tek yerde (ekran ve sunucu aynı): dönem kapalıysa, derste o dönem HERHANGİ bir sınav
    /// varsa (taslak dahil) veya ders kaydına bağlı iyileştirme eylemi varsa kaldırılamaz. Kaldırılabiliyorsa null.
    /// </summary>
    public static string? TermRemovalBlockedReason(bool termActive, int examCount, int improvementActionCount) =>
        !termActive ? "Dönem kapalı; ders kaldırılamaz."
        : examCount > 0 ? $"Bu derste bu dönem {examCount} sınav kaydı var; sınavı olan ders dönemden kaldırılamaz."
        : improvementActionCount > 0 ? "Bu ders kaydına bağlı iyileştirme eylemi var; ders dönemden kaldırılamaz."
        : null;

    /// <summary>Dönemler sayfası satırları için: her dersin kaldırma engeli (null = kaldırılabilir).</summary>
    public async Task<Dictionary<int, string?>> TermRemovalReasonsAsync(IReadOnlyCollection<int> courseIds)
    {
        var rows = await db.Courses.AsNoTracking().Where(c => courseIds.Contains(c.Id))
            .Select(c => new
            {
                c.Id, c.AcademicTerm.IsActive,
                Exams = db.Exams.Count(e => e.CourseId == c.Id),
                Actions = db.ImprovementActions.Count(a => a.CourseId == c.Id)
            })
            .ToListAsync();
        return rows.ToDictionary(r => r.Id, r => TermRemovalBlockedReason(r.IsActive, r.Exams, r.Actions));
    }

    /// <summary>
    /// Dersi dönemden kaldırır (ders kaydı, eğitmen atamaları, ÖÇ'leri ve derse özel planı silinir). Sadece dersin bölümünün başkanı;
    /// sınavı olan ders kaldırılamaz (<see cref="TermRemovalBlockedReason"/>). İşlem kaydına yazılır. Yetki sunucuda.
    /// </summary>
    public async Task<InstructorUpdateResult> RemoveFromTermAsync(int courseId, int actorUserId, UserRole role)
    {
        if (role != UserRole.BolumBaskani)
            return new InstructorUpdateResult(InstructorUpdateStatus.Forbidden);
        var course = await db.Courses.Include(c => c.AcademicTerm).FirstOrDefaultAsync(c => c.Id == courseId);
        if (course is null)
            return new InstructorUpdateResult(InstructorUpdateStatus.NotFound);
        if (await DepartmentScope.HeadedDepartmentAsync(db, actorUserId, role) != course.DepartmentId)
            return new InstructorUpdateResult(InstructorUpdateStatus.Forbidden);

        var reason = TermRemovalBlockedReason(course.AcademicTerm.IsActive,
            await db.Exams.CountAsync(e => e.CourseId == courseId),
            await db.ImprovementActions.CountAsync(a => a.CourseId == courseId));
        if (reason is not null)
            return new InstructorUpdateResult(course.AcademicTerm.IsActive ? InstructorUpdateStatus.Invalid : InstructorUpdateStatus.TermClosed, reason);

        var (label, department) = await _audit.DescribeCourseAsync(courseId);
        db.Courses.Remove(course);   // eğitmenler, ÖÇ'ler ve derse özel plan ilişki üzerinden birlikte silinir (cascade)
        await db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.CourseRemovedFromTerm, actorUserId, $"Ders dönemden kaldırıldı: {label} (sınavı yoktu).",
            AuditTargets.Course, courseId, department);
        return new InstructorUpdateResult(InstructorUpdateStatus.Ok);
    }

    // ---------- Yardımcı öğretim elemanı (ders bazında) ----------

    /// <summary>
    /// Yardımcı ekleyip kaldırabilir mi? Sadece dersin SORUMLU öğretim elemanı (Yönerge Bölüm 2: öğretim elemanı
    /// "dersine yardımcı atar"). Bölüm başkanı başkasının dersinde atayamaz (sorumlu ise kendi dersinde atar);
    /// yardımcı başka yardımcı atayamaz. Görev 31 (Not 15): dersin sorumlusu olan Dekanlık hesabı da (öğretim elemanı gibi).
    /// Kapalı dönem ayrıca kontrol edilir.
    /// </summary>
    public async Task<bool> CanManageAssistantsAsync(int courseId, int userId, UserRole role)
    {
        if (role == UserRole.Rektorluk)
            return false;
        return await db.CourseInstructors.AnyAsync(ci =>
            ci.CourseId == courseId && ci.UserId == userId && ci.Role == InstructorRole.Sorumlu);
    }

    /// <summary>Yetki + ders var mı + dönem açık mı; sorun yoksa dersi (eğitmenleriyle) döner.</summary>
    private async Task<(Course? Course, InstructorUpdateResult? Error)> FindCourseForAssistantChangeAsync(int courseId, int actorUserId, UserRole role)
    {
        var course = await db.Courses.Include(c => c.CourseInstructors).Include(c => c.AcademicTerm)
            .FirstOrDefaultAsync(c => c.Id == courseId);
        if (course is null)
            return (null, new InstructorUpdateResult(InstructorUpdateStatus.NotFound));
        if (!await CanManageAssistantsAsync(courseId, actorUserId, role))
            return (null, new InstructorUpdateResult(InstructorUpdateStatus.Forbidden));
        if (!course.AcademicTerm.IsActive)
            return (null, new InstructorUpdateResult(InstructorUpdateStatus.TermClosed, TermClosedText.Message));
        return (course, null);
    }

    /// <summary>Yardımcı adayları: dersin bölümündeki aktif öğretim elemanları (derste zaten olanlar hariç). Yetki yoksa boş.</summary>
    public async Task<List<InstructorOption>> GetAssistantCandidatesAsync(int courseId, int userId, UserRole role)
    {
        if (!await CanManageAssistantsAsync(courseId, userId, role))
            return [];
        var course = await db.Courses.AsNoTracking()
            .Where(c => c.Id == courseId)
            .Select(c => new { c.DepartmentId, Members = c.CourseInstructors.Select(ci => ci.UserId).ToList() })
            .FirstAsync();
        // Görev 31-B (Not 23): Dekanlık (Admin) hesapları yardımcı olamaz (ders verdiği bölümü olsa da);
        // sıralama: önce "Arş. Gör." unvanlılar, sonra diğerleri, her grup içinde ada göre alfabetik. Unvana göre başka kısıtlama yok.
        var candidates = await db.Users.AsNoTracking()
            .Where(u => u.DepartmentId == course.DepartmentId && u.IsActive
                && u.Role != UserRole.Rektorluk && u.Role != UserRole.Admin
                && !course.Members.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Title, u.FirstName, u.LastName })
            .ToListAsync();
        // Alfabetik: unvandan bağımsız Ad + Soyad (eski kayıtta ad alanları boşsa tam ad), Türkçe sıralama
        var turkish = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true);
        return candidates
            .OrderBy(u => IsResearchAssistant(u.Title) ? 0 : 1)
            .ThenBy(u => string.IsNullOrWhiteSpace(u.FirstName) ? u.FullName : $"{u.FirstName} {u.LastName}", turkish)
            .Select(u => new InstructorOption(u.Id, u.FullName))
            .ToList();
    }

    /// <summary>Unvan "Arş. Gör." mü (boşluk/nokta/büyük-küçük harf farkı önemsiz: "Arş.Gör.", "ARŞ. GÖR.").</summary>
    public static bool IsResearchAssistant(string? title)
    {
        var compact = new string((title ?? string.Empty).Where(char.IsLetter).ToArray()).ToLower(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
        return compact.StartsWith("arşgör", StringComparison.Ordinal);
    }

    /// <summary>
    /// Derse yardımcı öğretim elemanı ekler. Kim: sadece dersin sorumlusu. Yardımcı: aynı bölümde,
    /// aktif, Admin olmayan ve derste henüz bulunmayan bir kullanıcı. Kapalı dönemde reddedilir.
    /// </summary>
    public async Task<InstructorUpdateResult> AddAssistantAsync(int courseId, int assistantUserId, int actorUserId, UserRole role)
    {
        var (course, error) = await FindCourseForAssistantChangeAsync(courseId, actorUserId, role);
        if (course is null)
            return error!;

        if (course.CourseInstructors.Any(ci => ci.UserId == assistantUserId))
            return new InstructorUpdateResult(InstructorUpdateStatus.Invalid, "Bu kişi zaten dersin eğitmenleri arasında.");
        var valid = await db.Users.AnyAsync(u => u.Id == assistantUserId && u.IsActive &&
            u.DepartmentId == course.DepartmentId && u.Role != UserRole.Rektorluk);
        if (!valid)
            return new InstructorUpdateResult(InstructorUpdateStatus.Invalid, "Yardımcı, dersin bölümünde aktif bir öğretim elemanı olmalıdır.");
        // Görev 31-B (Not 23): Dekanlık hesabı yardımcı olarak atanamaz (sorumlu olarak atanabilir; Görev 31 Not 15)
        if (await db.Users.AnyAsync(u => u.Id == assistantUserId && u.Role == UserRole.Admin))
            return new InstructorUpdateResult(InstructorUpdateStatus.Invalid, "Dekanlık hesabı derse yardımcı olarak atanamaz.");

        course.CourseInstructors.Add(new CourseInstructor { CourseId = courseId, UserId = assistantUserId, Role = InstructorRole.Yardimci });
        await db.SaveChangesAsync();
        await LogAssistantAsync(AuditAction.AssistantAssigned, courseId, assistantUserId, actorUserId);
        return new InstructorUpdateResult(InstructorUpdateStatus.Ok);
    }

    /// <summary>Yardımcının bu dersteki yetkisini kaldırır (sadece Yardımcı rolündeki kayıt silinir; sorumlu kaldırılamaz).</summary>
    public async Task<InstructorUpdateResult> RemoveAssistantAsync(int courseId, int assistantUserId, int actorUserId, UserRole role)
    {
        var (course, error) = await FindCourseForAssistantChangeAsync(courseId, actorUserId, role);
        if (course is null)
            return error!;

        var link = course.CourseInstructors.FirstOrDefault(ci => ci.UserId == assistantUserId && ci.Role == InstructorRole.Yardimci);
        if (link is null)
            return new InstructorUpdateResult(InstructorUpdateStatus.NotFound, "Bu kişi dersin yardımcısı değil.");

        course.CourseInstructors.Remove(link);
        await db.SaveChangesAsync();
        await LogAssistantAsync(AuditAction.AssistantRemoved, courseId, assistantUserId, actorUserId);
        return new InstructorUpdateResult(InstructorUpdateStatus.Ok);
    }

    // Yönerge Bölüm 6: yardımcı atamaları denetim kaydına yazılır
    private async Task LogAssistantAsync(AuditAction action, int courseId, int assistantUserId, int actorUserId)
    {
        var name = await db.Users.AsNoTracking().Where(u => u.Id == assistantUserId).Select(u => u.FullName).FirstOrDefaultAsync();
        var (label, department) = await _audit.DescribeCourseAsync(courseId);
        var text = action == AuditAction.AssistantAssigned
            ? $"Yardımcı öğretim elemanı atandı: {name} → {label}."
            : $"Yardımcı öğretim elemanının yetkisi kaldırıldı: {name} ← {label}.";
        await _audit.LogAsync(action, actorUserId, text, AuditTargets.Course, courseId, department);
    }
}
