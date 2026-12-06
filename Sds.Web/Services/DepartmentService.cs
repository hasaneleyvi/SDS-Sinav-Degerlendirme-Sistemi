using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public record DepartmentRow(
    int Id, string Name, string Code, string FacultyName,
    int? HeadUserId, string? HeadName, int UserCount, int CourseCount);

/// <summary>Açılır listeler için bölüm (ad + kod).</summary>
public record DepartmentOption(int Id, string Name, string Code);

public class DepartmentForm
{
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
}

public enum DepartmentActionStatus
{
    Ok,
    Forbidden,
    NotFound,
    /// <summary>Form hatası; Errors listesine bakın.</summary>
    Invalid
}

public class DepartmentActionResult
{
    public DepartmentActionStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public int DepartmentId { get; init; }
    public bool Ok => Status == DepartmentActionStatus.Ok;

    public string Message => Status switch
    {
        DepartmentActionStatus.Ok => string.Empty,
        DepartmentActionStatus.Invalid => string.Join(" ", Errors),
        DepartmentActionStatus.NotFound => "Bölüm bulunamadı.",
        _ => "Bu işlem için yetkiniz yok."
    };
}

/// <summary>
/// Bölümler (sadece Dekanlık = Admin). Bölümler silinmez. Başkan atanınca kullanıcının rolü Bölüm Başkanı olur,
/// eski başkan Öğretim Elemanı'na döner; bir bölümün tek başkanı vardır.
/// Görev 36: Dekanlık SADECE kendi fakültesinin bölümlerini görür/ekler/düzenler (kapsam her istekte veritabanından,
/// <see cref="FacultyScope.DeanAsync"/>); başka fakültenin bölümü → Forbidden.
/// </summary>
public partial class DepartmentService(AppDbContext db, IAuditService? audit = null)
{
    // İşlem kaydı (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    /// <summary>İlk fakülte (demo ve eski kurulum). Yeni fakülteleri Rektörlük ekler (Görev 36).</summary>
    public const string DefaultFacultyName = "Teknoloji Fakültesi";

    public static bool CanManage(UserRole role) => role == UserRole.Admin;

    public async Task<List<DepartmentRow>?> GetDepartmentsAsync(UserRole role, int? actorUserId = null)
    {
        var scope = await FacultyScope.DeanAsync(db, actorUserId, role);
        if (!scope.Allowed)
            return null;

        var query = db.Departments.AsNoTracking();
        if (!scope.Unrestricted)
            query = query.Where(d => d.FacultyId == scope.FacultyId);
        var rows = await query
            .Select(d => new DepartmentRow(
                d.Id, d.Name, d.Code, d.Faculty.Name,
                d.HeadUserId, d.HeadUser != null ? d.HeadUser.FullName : null,
                db.Users.Count(u => u.DepartmentId == d.Id),
                db.Courses.Count(c => c.DepartmentId == d.Id && c.AcademicTerm.IsActive)))
            .ToListAsync();
        return rows.OrderBy(r => r.Name).ToList();
    }

    /// <summary>
    /// Bölüm adları (filtre ve formlar için). Gizli bilgi içermez. facultyId verilirse sadece o fakültenin bölümleri
    /// (Görev 36: Dekanlığın formları ve filtreleri kendi fakültesiyle sınırlı).
    /// </summary>
    public async Task<List<DepartmentOption>> GetOptionsAsync(int? facultyId = null)
    {
        var query = db.Departments.AsNoTracking();
        if (facultyId is int f)
            query = query.Where(d => d.FacultyId == f);
        var rows = await query
            .Select(d => new DepartmentOption(d.Id, d.Name, d.Code))
            .ToListAsync();
        return rows.OrderBy(r => r.Name).ToList();
    }

    /// <summary>
    /// Görev 31 (Not 15): Rektörlük'ün Dekanlık hesabı formundaki "Ders verdiği bölüm" seçenekleri — tüm bölümler, adı
    /// "Fakülte · Bölüm" biçiminde (fakülte, sonra bölüm adına göre).
    /// </summary>
    public async Task<List<DepartmentOption>> GetOptionsWithFacultyAsync()
    {
        var rows = await db.Departments.AsNoTracking()
            .Select(d => new { d.Id, d.Name, d.Code, Faculty = d.Faculty.Name })
            .ToListAsync();
        return rows.OrderBy(r => r.Faculty).ThenBy(r => r.Name)
            .Select(r => new DepartmentOption(r.Id, $"{r.Faculty} · {r.Name}", r.Code)).ToList();
    }

    /// <summary>
    /// İşlemi yapanın görebileceği bölümler (Görev 36): Dekanlık → kendi fakültesi; bölüm başkanı → kendi bölümü;
    /// Rektörlük ve tek fakülte uyumluluğu → tümü.
    /// </summary>
    public async Task<List<DepartmentOption>> GetOptionsForAsync(int actorUserId, UserRole role)
    {
        if (role == UserRole.Rektorluk)
            return await GetOptionsAsync();
        if (role == UserRole.BolumBaskani)
        {
            var headed = await DepartmentScope.HeadedDepartmentAsync(db, actorUserId, role);
            return (await GetOptionsAsync()).Where(d => d.Id == headed).ToList();
        }
        var scope = await FacultyScope.DeanAsync(db, actorUserId, role);
        if (!scope.Allowed)
            return [];
        return await GetOptionsAsync(scope.Unrestricted ? null : scope.FacultyId);
    }

    /// <summary>Başkan adayları: bölümün aktif öğretim elemanları (Dekanlık/Rektörlük hesapları hariç). Sadece kendi fakültesinin bölümü.</summary>
    public async Task<List<InstructorOption>> GetHeadCandidatesAsync(int departmentId, UserRole role, int? actorUserId = null)
    {
        if (await ManagedDepartmentAsync(departmentId, role, actorUserId) is not null)
            return [];
        return await db.Users.AsNoTracking()
            .Where(u => u.DepartmentId == departmentId && u.IsActive && u.Role != UserRole.Admin && u.Role != UserRole.Rektorluk)
            .OrderBy(u => u.FullName)
            .Select(u => new InstructorOption(u.Id, u.FullName))
            .ToListAsync();
    }

    public async Task<DepartmentActionResult> AddAsync(DepartmentForm form, UserRole role, int? actorUserId = null)
    {
        var scope = await FacultyScope.DeanAsync(db, actorUserId, role);
        if (!scope.Allowed)
            return Result(DepartmentActionStatus.Forbidden);

        var (name, code) = Normalize(form);
        // Yeni bölüm Dekanlığın fakültesine eklenir (tek fakülte uyumluluğunda: tek/ilk fakülte; hiç yoksa varsayılan fakülte oluşturulur)
        var faculty = scope.FacultyId is int facultyId
            ? await db.Faculties.FirstOrDefaultAsync(f => f.Id == facultyId)
            : await db.Faculties.OrderBy(f => f.Id).FirstOrDefaultAsync();
        if (faculty is null)
        {
            faculty = new Faculty { Name = DefaultFacultyName };
            db.Faculties.Add(faculty);
        }

        var errors = Validate(name, code);
        errors.AddRange(await DuplicateErrorsAsync(faculty.Id, name, code, exceptId: null));
        if (errors.Count > 0)
            return Invalid(errors);

        var department = new Department { Name = name, Code = code, Faculty = faculty };
        db.Departments.Add(department);
        await db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.DepartmentCreated, actorUserId, $"Bölüm eklendi: {department.Name} ({department.Code}).",
            AuditTargets.Department, department.Id, department.Id);
        return new DepartmentActionResult { Status = DepartmentActionStatus.Ok, DepartmentId = department.Id };
    }

    public async Task<DepartmentActionResult> UpdateAsync(int departmentId, DepartmentForm form, UserRole role, int? actorUserId = null)
    {
        var error = await ManagedDepartmentAsync(departmentId, role, actorUserId);
        if (error is not null)
            return Result(error.Value);

        var department = await db.Departments.FirstAsync(d => d.Id == departmentId);
        var (name, code) = Normalize(form);
        var errors = Validate(name, code);
        errors.AddRange(await DuplicateErrorsAsync(department.FacultyId, name, code, exceptId: department.Id));
        if (errors.Count > 0)
            return Invalid(errors);

        var oldLabel = $"{department.Name} ({department.Code})";
        department.Name = name;
        department.Code = code;
        await db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.DepartmentUpdated, actorUserId,
            $"Bölüm düzenlendi: {oldLabel} → {department.Name} ({department.Code}).",
            AuditTargets.Department, department.Id, department.Id);
        return new DepartmentActionResult { Status = DepartmentActionStatus.Ok, DepartmentId = department.Id };
    }

    /// <summary>
    /// Başkan atar/değiştirir (tek SaveChanges: ya hepsi ya hiçbiri). Yeni başkan bölümün aktif bir öğretim elemanı
    /// olmalıdır; rolü Bölüm Başkanı olur. Eski başkanın rolü Öğretim Elemanı'na döner.
    /// </summary>
    public async Task<DepartmentActionResult> SetHeadAsync(int departmentId, int userId, UserRole role, int? actorUserId = null)
    {
        var error = await ManagedDepartmentAsync(departmentId, role, actorUserId);
        if (error is not null)
            return Result(error.Value);

        var department = await db.Departments.Include(d => d.HeadUser).FirstAsync(d => d.Id == departmentId);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null || !user.IsActive || user.Role is UserRole.Admin or UserRole.Rektorluk || user.DepartmentId != departmentId)
            return Invalid(["Başkan, bu bölümün aktif bir öğretim elemanı olmalıdır."]);
        if (department.HeadUserId == userId)
            return new DepartmentActionResult { Status = DepartmentActionStatus.Ok, DepartmentId = department.Id };
        if (await db.Departments.AnyAsync(d => d.HeadUserId == userId && d.Id != departmentId))
            return Invalid(["Bu kullanıcı başka bir bölümün başkanı."]);

        var oldHeadName = department.HeadUser?.FullName;
        if (department.HeadUser is { } oldHead)
            oldHead.Role = UserRole.OgretimUyesi;
        department.HeadUserId = user.Id;
        user.Role = UserRole.BolumBaskani;
        await db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.DepartmentHeadAssigned, actorUserId,
            $"{department.Name} bölüm başkanı: {user.FullName}" + (oldHeadName is null ? "." : $" (önceki: {oldHeadName}, rolü Öğretim Elemanı oldu)."),
            AuditTargets.Department, department.Id, department.Id);
        return new DepartmentActionResult { Status = DepartmentActionStatus.Ok, DepartmentId = department.Id };
    }

    /// <summary>
    /// Dekanlık bu bölümü yönetebilir mi? Yetki yoksa veya bölüm başka fakültedeyse Forbidden, bölüm yoksa NotFound; yönetebiliyorsa null.
    /// Sıra: önce rol/kapsam (bölümün varlığı yetkisiz kullanıcıya söylenmez).
    /// </summary>
    private async Task<DepartmentActionStatus?> ManagedDepartmentAsync(int departmentId, UserRole role, int? actorUserId)
    {
        var scope = await FacultyScope.DeanAsync(db, actorUserId, role);
        if (!scope.Allowed)
            return DepartmentActionStatus.Forbidden;
        var facultyId = await FacultyScope.OfDepartmentAsync(db, departmentId);
        if (facultyId is null)
            return DepartmentActionStatus.NotFound;
        return scope.Includes(facultyId) ? null : DepartmentActionStatus.Forbidden;
    }

    private static (string Name, string Code) Normalize(DepartmentForm form) =>
        ((form.Name ?? string.Empty).Trim(), (form.Code ?? string.Empty).Trim().ToUpperInvariant());

    private static List<string> Validate(string name, string code)
    {
        var errors = new List<string>();
        if (name.Length == 0)
            errors.Add("Bölüm adı zorunludur.");
        else if (name.Length > 150)
            errors.Add("Bölüm adı en fazla 150 karakter olabilir.");
        if (code.Length == 0)
            errors.Add("Bölüm kodu zorunludur.");
        else if (!CodeRegex().IsMatch(code))
            errors.Add("Bölüm kodu 2-10 karakter olmalı ve sadece harf (A-Z) ile rakam içermelidir (örn. BM).");
        return errors;
    }

    private async Task<List<string>> DuplicateErrorsAsync(int facultyId, string name, string code, int? exceptId)
    {
        var errors = new List<string>();
        var others = await db.Departments.AsNoTracking()
            .Where(d => d.FacultyId == facultyId && d.Id != exceptId)
            .Select(d => new { d.Name, d.Code })
            .ToListAsync();
        // Ad karşılaştırması Türkçe büyük/küçük harf duyarsız
        if (name.Length > 0 && others.Any(o => string.Equals(o.Name, name, StringComparison.CurrentCultureIgnoreCase)))
            errors.Add("Bu adla bir bölüm zaten kayıtlı.");
        if (code.Length > 0 && others.Any(o => o.Code == code))
            errors.Add("Bu kodla bir bölüm zaten kayıtlı.");
        return errors;
    }

    private static DepartmentActionResult Result(DepartmentActionStatus status) => new() { Status = status };

    private static DepartmentActionResult Invalid(List<string> errors) =>
        new() { Status = DepartmentActionStatus.Invalid, Errors = errors };

    [GeneratedRegex("^[A-Z0-9]{2,10}$")]
    private static partial Regex CodeRegex();
}
