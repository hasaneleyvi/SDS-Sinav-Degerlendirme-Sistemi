using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Fakülteler sayfasının bir satırı.</summary>
public record FacultyRow(int Id, string Name, int? DeanUserId, string? DeanName, string? DeanEmail, int DepartmentCount, int UserCount, int CourseCount)
{
    /// <summary>Görev 42-E: dekan yardımcıları (ek Dekanlık hesapları; aynı yetkiler).</summary>
    public IReadOnlyList<DeputyRow> Deputies { get; init; } = [];
}

/// <summary>Görev 42-E: dekan yardımcısı satırı (Fakülteler sayfası).</summary>
public record DeputyRow(int UserId, string FullName, string Email, bool IsActive);

/// <summary>Açılır listeler için fakülte.</summary>
public record FacultyChoice(int Id, string Name);

/// <summary>Dekanlık hesabı seçeneği (Fakülteler → Dekanlık Hesabı Ata).</summary>
public record DeanCandidate(int Id, string FullName, string Email, string? CurrentFaculty);

public class FacultyActionResult
{
    public DepartmentActionStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public int FacultyId { get; init; }
    public bool Ok => Status == DepartmentActionStatus.Ok;

    public string Message => Status switch
    {
        DepartmentActionStatus.Ok => string.Empty,
        DepartmentActionStatus.Invalid => string.Join(" ", Errors),
        DepartmentActionStatus.NotFound => "Fakülte bulunamadı.",
        _ => "Bu işlem için yetkiniz yok."
    };
}

/// <summary>
/// Görev 36 — Fakülteler (sadece Üniversite Yönetimi = Rektörlük; Yönerge §6 "çok fakülteli kullanım" + danışman 18-11 önerisi).
/// Fakülte ekleme, adını düzenleme ve her fakülteye bir Dekanlık hesabı atama/değiştirme. Fakülteler silinmez.
/// Dekanlık hesabı fonksiyoneldir (dekan değişince ya şifresi sıfırlanır ya da başka bir Dekanlık hesabı atanır); bir hesap en fazla
/// bir fakültenin Dekanlığıdır. Dekanlığın yetki kapsamı bu atamadan, her istekte veritabanından okunur (<see cref="FacultyScope"/>).
/// Dekanlık hesabı oluşturma ve şifre sıfırlama: Kullanıcılar sayfası (<see cref="UserManagementService"/>, rol = Dekanlık).
/// </summary>
public class FacultyService(AppDbContext db, IAuditService? audit = null)
{
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    public const int MaxNameLength = 150;

    public static bool CanManage(UserRole role) => role == UserRole.Rektorluk;

    public async Task<List<FacultyRow>?> GetFacultiesAsync(UserRole role)
    {
        if (!CanManage(role))
            return null;
        var rows = await db.Faculties.AsNoTracking()
            .Select(f => new FacultyRow(f.Id, f.Name, f.DeanUserId,
                f.DeanUser != null ? f.DeanUser.FullName : null, f.DeanUser != null ? f.DeanUser.Email : null,
                f.Departments.Count,
                db.Users.Count(u => u.Department != null && u.Department.FacultyId == f.Id),
                db.Courses.Count(c => c.Department.FacultyId == f.Id && c.AcademicTerm.IsActive)))
            .ToListAsync();
        // Görev 42-E: dekan yardımcıları (pasif olanlar da listelenir; aktif yapılabilir)
        var deputies = (await db.Users.AsNoTracking().Where(u => u.DeputyFacultyId != null)
                .Select(u => new { FacultyId = u.DeputyFacultyId!.Value, Row = new DeputyRow(u.Id, u.FullName, u.Email, u.IsActive) }).ToListAsync())
            .ToLookup(d => d.FacultyId, d => d.Row);
        return rows.Select(r => r with { Deputies = deputies[r.Id].OrderBy(d => d.FullName).ToList() }).OrderBy(r => r.Name).ToList();
    }

    /// <summary>Fakülte adları (filtreler için; gizli bilgi içermez).</summary>
    public async Task<List<FacultyChoice>> GetChoicesAsync() =>
        (await db.Faculties.AsNoTracking().Select(f => new FacultyChoice(f.Id, f.Name)).ToListAsync())
            .OrderBy(f => f.Name).ToList();

    /// <summary>Atanabilecek Dekanlık hesapları: aktif Dekanlık (Admin) hesapları; başka fakülteye atanmış olanın fakültesi yazılır.</summary>
    public async Task<List<DeanCandidate>> GetDeanCandidatesAsync(UserRole role)
    {
        if (!CanManage(role))
            return [];
        var rows = await db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.Admin && u.IsActive)
            .Select(u => new DeanCandidate(u.Id, u.FullName, u.Email,
                db.Faculties.Where(f => f.DeanUserId == u.Id).Select(f => f.Name).FirstOrDefault()
                ?? (u.DeputyFaculty != null ? u.DeputyFaculty.Name + " (dekan yardımcısı)" : null)))
            .ToListAsync();
        return rows.OrderBy(r => r.FullName).ToList();
    }

    /// <summary>Görev 42-E: dekan yardımcısı olabilecek hesaplar — aktif, hiçbir fakültede görevi olmayan Dekanlık (Admin) hesapları.</summary>
    public async Task<List<DeanCandidate>> GetDeputyCandidatesAsync(UserRole role)
    {
        if (!CanManage(role))
            return [];
        var rows = await db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.Admin && u.IsActive && u.DeputyFacultyId == null && !db.Faculties.Any(f => f.DeanUserId == u.Id))
            .Select(u => new DeanCandidate(u.Id, u.FullName, u.Email, null))
            .ToListAsync();
        return rows.OrderBy(r => r.FullName).ToList();
    }

    /// <summary>
    /// Görev 42-E (hoca 10-12): fakülteye dekan yardımcısı (ek Dekanlık hesabı, AYNI yetkiler) ekler. Hesap aktif bir Dekanlık hesabı
    /// olmalı ve başka bir fakültede (ana Dekanlık veya yardımcı) görevi olmamalı. Sadece Rektörlük (sunucuda).
    /// </summary>
    public async Task<FacultyActionResult> AddDeputyAsync(int facultyId, int userId, UserRole role, int? actorUserId = null)
    {
        if (!CanManage(role))
            return Result(DepartmentActionStatus.Forbidden);
        var faculty = await db.Faculties.FirstOrDefaultAsync(f => f.Id == facultyId);
        if (faculty is null)
            return Result(DepartmentActionStatus.NotFound);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null || !user.IsActive || user.Role != UserRole.Admin)
            return Invalid(["Dekan yardımcısı, aktif bir Dekanlık hesabı olmalıdır (önce Dekanlık Hesapları sayfasından oluşturun)."]);
        if (user.DeputyFacultyId == facultyId)
            return new FacultyActionResult { Status = DepartmentActionStatus.Ok, FacultyId = facultyId };
        if (user.DeputyFacultyId is not null || await db.Faculties.AnyAsync(f => f.DeanUserId == userId))
            return Invalid(["Bu hesabın başka bir Dekanlık görevi var (bir hesap tek fakültede görev alır)."]);
        if (user.DepartmentId is int departmentId && await FacultyScope.OfDepartmentAsync(db, departmentId) != facultyId)
            return Invalid(["Bu hesabın ders verdiği bölüm başka bir fakültede; önce Dekanlık Hesapları sayfasından bölümünü değiştirin."]);

        user.DeputyFacultyId = facultyId;
        await db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.FacultyDeanAssigned, actorUserId,
            $"{faculty.Name} dekan yardımcısı eklendi: {user.FullName} ({user.Email}) — Dekanlık ile aynı yetkiler.", AuditTargets.Faculty, facultyId);
        return new FacultyActionResult { Status = DepartmentActionStatus.Ok, FacultyId = facultyId };
    }

    /// <summary>Görev 42-E: dekan yardımcısını fakülteden kaldırır (hesap silinmez; fakülte yetkisi hemen biter).</summary>
    public async Task<FacultyActionResult> RemoveDeputyAsync(int facultyId, int userId, UserRole role, int? actorUserId = null)
    {
        if (!CanManage(role))
            return Result(DepartmentActionStatus.Forbidden);
        var user = await db.Users.Include(u => u.DeputyFaculty).FirstOrDefaultAsync(u => u.Id == userId && u.DeputyFacultyId == facultyId);
        if (user is null)
            return Result(DepartmentActionStatus.NotFound);
        var facultyName = user.DeputyFaculty!.Name;
        user.DeputyFacultyId = null;
        await db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.FacultyDeanAssigned, actorUserId,
            $"{facultyName} dekan yardımcısı kaldırıldı: {user.FullName} ({user.Email}); fakülte yetkisi kaldırıldı.", AuditTargets.Faculty, facultyId);
        return new FacultyActionResult { Status = DepartmentActionStatus.Ok, FacultyId = facultyId };
    }

    /// <summary>
    /// Görev 42-E: dekan yardımcısını aktif / pasif yapar. Pasif hesap giriş yapamaz ve fakülte yetkisi yoktur (<see cref="FacultyScope.DeanFacultyOfAsync"/>
    /// aktif hesaba bakar); görevi silinmez, tekrar aktif yapılabilir.
    /// </summary>
    public async Task<FacultyActionResult> SetDeputyActiveAsync(int facultyId, int userId, bool isActive, UserRole role, int? actorUserId = null)
    {
        if (!CanManage(role))
            return Result(DepartmentActionStatus.Forbidden);
        var user = await db.Users.Include(u => u.DeputyFaculty).FirstOrDefaultAsync(u => u.Id == userId && u.DeputyFacultyId == facultyId);
        if (user is null)
            return Result(DepartmentActionStatus.NotFound);
        if (user.IsActive == isActive)
            return new FacultyActionResult { Status = DepartmentActionStatus.Ok, FacultyId = facultyId };
        user.IsActive = isActive;
        await db.SaveChangesAsync();
        await _audit.LogAsync(isActive ? AuditAction.UserActivated : AuditAction.UserDeactivated, actorUserId,
            $"Dekan yardımcısı {(isActive ? "aktifleştirildi" : "pasifleştirildi")}: {user.FullName} ({user.Email}) · {user.DeputyFaculty!.Name}.",
            AuditTargets.User, user.Id);
        return new FacultyActionResult { Status = DepartmentActionStatus.Ok, FacultyId = facultyId };
    }

    public async Task<FacultyActionResult> AddAsync(string name, UserRole role, int? actorUserId = null)
    {
        if (!CanManage(role))
            return Result(DepartmentActionStatus.Forbidden);
        name = (name ?? string.Empty).Trim();
        var errors = await ValidateAsync(name, exceptId: null);
        if (errors.Count > 0)
            return Invalid(errors);

        var faculty = new Faculty { Name = name };
        db.Faculties.Add(faculty);
        await db.SaveChangesAsync();
        // Yeni fakülte hazır optik şablonla başlar (Faz 4: tek şablon Fakülte Formu, varsayılan; Dekanlığı yeni şablon tanımlayabilir). Notlandırma kuralı
        // kaydedilene kadar varsayılan kural kullanılır (GradeRules.Default).
        await OptikTemplateStore.EnsureSeedAsync(db, faculty.Id);
        await OptikTemplateStore.EnsureFacultyFormAsync(db, faculty.Id);
        await _audit.LogAsync(AuditAction.FacultyCreated, actorUserId, $"Fakülte eklendi: {faculty.Name}.", AuditTargets.Faculty, faculty.Id);
        return new FacultyActionResult { Status = DepartmentActionStatus.Ok, FacultyId = faculty.Id };
    }

    public async Task<FacultyActionResult> RenameAsync(int facultyId, string name, UserRole role, int? actorUserId = null)
    {
        if (!CanManage(role))
            return Result(DepartmentActionStatus.Forbidden);
        var faculty = await db.Faculties.FirstOrDefaultAsync(f => f.Id == facultyId);
        if (faculty is null)
            return Result(DepartmentActionStatus.NotFound);
        name = (name ?? string.Empty).Trim();
        var errors = await ValidateAsync(name, facultyId);
        if (errors.Count > 0)
            return Invalid(errors);
        if (faculty.Name == name)
            return new FacultyActionResult { Status = DepartmentActionStatus.Ok, FacultyId = facultyId };

        var old = faculty.Name;
        faculty.Name = name;
        await db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.FacultyUpdated, actorUserId, $"Fakülte adı değişti: {old} → {name}.", AuditTargets.Faculty, facultyId);
        return new FacultyActionResult { Status = DepartmentActionStatus.Ok, FacultyId = facultyId };
    }

    /// <summary>
    /// Fakülteye Dekanlık hesabı atar/değiştirir. Hesap aktif bir Dekanlık (Admin) hesabı olmalı ve başka fakülteye atanmamış olmalıdır.
    /// Eski hesap fakültenin yetkilerini hemen kaybeder (bir sonraki istekte; kapsam veritabanından okunur).
    /// </summary>
    public async Task<FacultyActionResult> SetDeanAsync(int facultyId, int userId, UserRole role, int? actorUserId = null)
    {
        if (!CanManage(role))
            return Result(DepartmentActionStatus.Forbidden);
        var faculty = await db.Faculties.Include(f => f.DeanUser).FirstOrDefaultAsync(f => f.Id == facultyId);
        if (faculty is null)
            return Result(DepartmentActionStatus.NotFound);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null || !user.IsActive || user.Role != UserRole.Admin)
            return Invalid(["Dekanlık hesabı, aktif bir Dekanlık hesabı olmalıdır (önce Kullanıcılar sayfasından oluşturun)."]);
        if (faculty.DeanUserId == userId)
            return new FacultyActionResult { Status = DepartmentActionStatus.Ok, FacultyId = facultyId };
        if (await db.Faculties.AnyAsync(f => f.DeanUserId == userId && f.Id != facultyId))
            return Invalid(["Bu hesap başka bir fakültenin Dekanlığına atanmış."]);
        // Görev 42-E: başka fakültenin dekan yardımcısı atanamaz; aynı fakültenin yardımcısı ana Dekanlık hesabı olur
        if (user.DeputyFacultyId is int deputyOf && deputyOf != facultyId)
            return Invalid(["Bu hesap başka bir fakültenin dekan yardımcısı."]);
        user.DeputyFacultyId = null;
        // Görev 31 (Not 15): ders veren Dekanlık hesabının "kendi bölümü" bu fakültede olmalı
        if (user.DepartmentId is int departmentId && await FacultyScope.OfDepartmentAsync(db, departmentId) != facultyId)
            return Invalid(["Bu hesabın ders verdiği bölüm başka bir fakültede; önce Dekanlık Hesapları sayfasından bölümünü değiştirin."]);

        var oldName = faculty.DeanUser?.FullName;
        faculty.DeanUserId = userId;
        await db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.FacultyDeanAssigned, actorUserId,
            $"{faculty.Name} Dekanlık hesabı: {user.FullName} ({user.Email})" + (oldName is null ? "." : $" (önceki: {oldName}; fakülte yetkisi kaldırıldı)."),
            AuditTargets.Faculty, facultyId);
        return new FacultyActionResult { Status = DepartmentActionStatus.Ok, FacultyId = facultyId };
    }

    private async Task<List<string>> ValidateAsync(string name, int? exceptId)
    {
        if (name.Length == 0)
            return ["Fakülte adı zorunludur."];
        if (name.Length > MaxNameLength)
            return [$"Fakülte adı en fazla {MaxNameLength} karakter olabilir."];
        var names = await db.Faculties.AsNoTracking().Where(f => f.Id != exceptId).Select(f => f.Name).ToListAsync();
        return names.Any(n => string.Equals(n, name, StringComparison.CurrentCultureIgnoreCase)) ? ["Bu adla bir fakülte zaten kayıtlı."] : [];
    }

    private static FacultyActionResult Result(DepartmentActionStatus status) => new() { Status = status };
    private static FacultyActionResult Invalid(List<string> errors) => new() { Status = DepartmentActionStatus.Invalid, Errors = errors };
}
