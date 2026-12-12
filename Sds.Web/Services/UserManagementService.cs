using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public partial class UserManagementService(AppDbContext db, IAuditService? audit = null) : IUserManagementService
{
    // İşlem kaydı (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    public const string EmailDomain = "@selcuk.edu.tr";

    /// <summary>Formdaki unvan seçenekleri (boş = unvansız).</summary>
    public static readonly string[] Titles =
        ["Prof. Dr.", "Doç. Dr.", "Dr. Öğr. Üyesi", "Öğr. Gör. Dr.", "Öğr. Gör.", "Arş. Gör. Dr.", "Arş. Gör.", ""];

    public const string HeadRoleMessage = "Bölüm başkanı Bölümler sayfasından atanır veya değiştirilir.";

    private static readonly PasswordHasher<User> _hasher = new();

    public static bool CanManageUsers(UserRole role) => role is UserRole.Admin or UserRole.BolumBaskani or UserRole.Rektorluk;

    /// <summary>
    /// Kullanıcı formunda verilebilecek roller. Görev 36: Rektörlük → sadece Dekanlık (Admin) hesabı; Dekanlık ve bölüm başkanı →
    /// sadece Öğretim Elemanı (Dekanlık artık Dekanlık hesabı oluşturamaz: Dekanlık hesapları fakülteye bağlıdır ve Rektörlük'ündür).
    /// "Bölüm Başkanı" rolü formdan verilmez; Bölümler sayfasında başkan atanınca verilir.
    /// </summary>
    public static IReadOnlyList<UserRole> AssignableRoles(UserRole actorRole) => actorRole switch
    {
        UserRole.Rektorluk => [UserRole.Admin],
        UserRole.Admin => [UserRole.OgretimUyesi],
        UserRole.BolumBaskani => [UserRole.OgretimUyesi],
        _ => []
    };

    /// <summary>
    /// Hedef kullanıcıyı düzenleyebilir mi? Kendini herkes düzenler. Rektörlük → Dekanlık hesapları; Dekanlık → kendi fakültesinin
    /// öğretim elemanları ve bölüm başkanları (tek fakülte uyumluluğunda Rektörlük hariç herkes, Görev 36 öncesi gibi); bölüm başkanı →
    /// kendi bölümündeki öğretim üyeleri (Dekanlık kullanıcılarını, başka bölümleri ve diğer başkanları düzenleyemez).
    /// </summary>
    public static bool CanEditTarget(UserRole actorRole, int actorUserId, int? actorDepartmentId,
        int targetId, UserRole targetRole, int? targetDepartmentId, FacultyAccess faculty = default, int? targetFacultyId = null) =>
        targetId == actorUserId || actorRole switch
        {
            UserRole.Rektorluk => targetRole == UserRole.Admin,
            UserRole.Admin => faculty.Unrestricted
                ? targetRole != UserRole.Rektorluk
                : targetRole is UserRole.OgretimUyesi or UserRole.BolumBaskani && faculty.Includes(targetFacultyId),
            UserRole.BolumBaskani => targetRole == UserRole.OgretimUyesi && actorDepartmentId is not null && targetDepartmentId == actorDepartmentId,
            _ => false
        };

    /// <summary>
    /// İşlemi yapanın kapsamı: Rektörlük → izin; Dekanlık → fakülte kapsamı (<see cref="FacultyScope.DeanAsync"/>, her istekte
    /// veritabanından); başkan → (izin, bölüm); başkanlığı/dekanlığı yoksa veya yetkisizse izin yok.
    /// </summary>
    private async Task<(bool Allowed, int? DepartmentId, FacultyAccess Faculty)> ActorScopeAsync(int actorUserId, UserRole actorRole)
    {
        switch (actorRole)
        {
            case UserRole.Rektorluk:
                return (true, null, new FacultyAccess(true, null, true));
            case UserRole.Admin:
                var faculty = await FacultyScope.DeanAsync(db, actorUserId, actorRole);
                return (faculty.Allowed, null, faculty);
            case UserRole.BolumBaskani:
                var departmentId = await DepartmentScope.HeadedDepartmentAsync(db, actorUserId, actorRole);
                return (departmentId is not null, departmentId, FacultyAccess.Denied);
            default:
                return (false, null, FacultyAccess.Denied);
        }
    }

    public async Task<List<UserRow>?> GetUsersAsync(string? search, int actorUserId, UserRole actorRole, int? departmentId = null)
    {
        var (allowed, actorDepartment, faculty) = await ActorScopeAsync(actorUserId, actorRole);
        if (!allowed)
            return null;

        var query = db.Users.AsNoTracking();
        // Bölüm başkanı sadece kendi bölümünü, Dekanlık sadece kendi fakültesini (+ kendini), Rektörlük sadece Dekanlık hesaplarını
        // (+ kendini) görür; Dekanlık isterse bölüme göre süzer
        // Görev 31: bölümü bu bölüm olan (ders veren) Dekanlık hesabı başkanın listesinde görünmez
        if (actorRole == UserRole.BolumBaskani)
            query = query.Where(u => u.DepartmentId == actorDepartment && u.Role != UserRole.Admin);
        else if (actorRole == UserRole.Rektorluk)
            query = query.Where(u => u.Role == UserRole.Admin || u.Id == actorUserId);
        else
        {
            if (!faculty.Unrestricted)
                query = query.Where(u => (u.Department != null && u.Department.FacultyId == faculty.FacultyId) || u.Id == actorUserId);
            if (departmentId is not null)
                query = query.Where(u => u.DepartmentId == departmentId);
        }

        var users = await query
            .Select(u => new
            {
                u.Id, u.Title, u.FirstName, u.LastName, u.FullName, u.Email, u.EmployeeNumber, u.Role, u.IsActive,
                u.DepartmentId, DepartmentName = u.Department != null ? u.Department.Name : null,
                FacultyId = u.Department != null ? (int?)u.Department.FacultyId : null,
                // Görev 36: Dekanlık hesabının fakültesi (atanmamışsa null)
                DeanOf = db.Faculties.Where(f => f.DeanUserId == u.Id).Select(f => f.Name).FirstOrDefault()
                    ?? (u.DeputyFaculty != null ? u.DeputyFaculty.Name + " (dekan yardımcısı)" : null),   // Görev 42-E
                // "Verdiği dersler": aktif dönemin dersleri
                Courses = u.CourseInstructors
                    .Where(ci => ci.Course.AcademicTerm.IsActive)
                    .Select(ci => ci.Course.Name)
                    .ToList()
            })
            .ToListAsync();

        return users
            .Where(u => TextSearch.Matches(search, u.FullName, u.Email, u.EmployeeNumber))
            .OrderBy(u => u.Role).ThenBy(u => u.LastName).ThenBy(u => u.FullName)
            .Select(u => new UserRow(u.Id, u.Title, u.FirstName, u.LastName, u.FullName, u.Email, u.EmployeeNumber,
                u.Role, u.IsActive, u.Courses.Order().ToList(),
                CanEditTarget(actorRole, actorUserId, actorDepartment, u.Id, u.Role, u.DepartmentId, faculty, u.FacultyId), u.Id == actorUserId,
                u.DepartmentId, u.DepartmentName, u.DeanOf))
            .ToList();
    }

    public async Task<UserActionResult> CreateAsync(UserForm form, int actorUserId, UserRole actorRole)
    {
        var (allowed, actorDepartment, faculty) = await ActorScopeAsync(actorUserId, actorRole);
        if (!allowed || !AssignableRoles(actorRole).Contains(form.Role))
            return Result(UserActionStatus.Forbidden);

        // Görev 40-B: formdaki sicil no kullanılmaz; sunucu kaydederken verir (NextEmployeeNumberAsync)
        var (title, first, last, email) = Normalize(form);
        var errors = Validate(title, first, last, email);
        // Başkanın eklediği kullanıcı otomatik olarak başkanın bölümüne girer; Dekanlık bölümü formdan seçer (sadece kendi fakültesi)
        var department = actorRole == UserRole.BolumBaskani ? actorDepartment : form.DepartmentId;
        errors.AddRange(await DepartmentErrorsAsync(form.Role, department, faculty));
        // Görev 31 (Not 15): Dekanlık hesabının isteğe bağlı "kendi bölümü" (ders verebilmesi için); sadece Rektörlük verir
        int? deanDepartment = form.Role == UserRole.Admin && actorRole == UserRole.Rektorluk ? form.DepartmentId : null;
        if (form.Role == UserRole.Admin)
            errors.AddRange(await DeanDepartmentErrorsAsync(null, deanDepartment));
        errors.AddRange(await DuplicateErrorsAsync(email, exceptUserId: null));
        if (errors.Count > 0)
            return new UserActionResult { Status = UserActionStatus.Invalid, Errors = errors };

        var user = new User
        {
            Title = title, FirstName = first, LastName = last,
            FullName = User.BuildFullName(title, first, last),
            Email = email, EmployeeNumber = await NextEmployeeNumberAsync(), Role = form.Role,
            DepartmentId = form.Role == UserRole.Admin ? deanDepartment : department,
            IsActive = true, MustChangePassword = true
        };
        // Rastgele geçici şifre: sadece bir kez (sonuçta) döner, veritabanında sadece hash saklanır
        var temporaryPassword = TemporaryPasswordGenerator.Generate();
        user.PasswordHash = _hasher.HashPassword(user, temporaryPassword);
        db.Users.Add(user);
        // Eşzamanlı iki istekte benzersiz indeks (e-posta, sicil no) son savunma hattıdır: aynı sicil alındıysa
        // bir sonraki numarayla tekrar denenir; e-posta çakışmasında denemeler biter ve hata döner.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.SaveChangesAsync();
                break;
            }
            catch (DbUpdateException) when (attempt < 3)
            {
                user.EmployeeNumber = await NextEmployeeNumberAsync();
            }
            catch (DbUpdateException)
            {
                db.Entry(user).State = EntityState.Detached;
                return new UserActionResult { Status = UserActionStatus.Invalid, Errors = ["Bu e-posta veya sicil no zaten kayıtlı."] };
            }
        }
        // Geçici şifre kayda YAZILMAZ
        await _audit.LogAsync(AuditAction.UserCreated, actorUserId,
            $"Kullanıcı eklendi: {user.FullName} ({user.Email}), rol: {user.Role.ToDisplayName()}.",
            AuditTargets.User, user.Id, user.DepartmentId);
        return new UserActionResult { Status = UserActionStatus.Ok, UserId = user.Id, TemporaryPassword = temporaryPassword, Email = user.Email };
    }

    public async Task<UserActionResult> UpdateAsync(int userId, UserForm form, int actorUserId, UserRole actorRole)
    {
        var (user, error, faculty) = await FindEditableAsync(userId, actorUserId, actorRole);
        if (user is null)
            return error!;

        if (form.Role != user.Role)
        {
            // Son aktif Admin'in rolü düşürülemez (kendi hesabı olsa da önce bu kural söylenir)
            if (user.Role == UserRole.Admin && user.IsActive && await IsLastActiveAdminAsync(user.Id))
                return Result(UserActionStatus.LastAdmin);
            if (user.Id == actorUserId)
                return SelfAction("Kendi rolünüzü değiştiremezsiniz.");
            if (user.Role == UserRole.BolumBaskani)
                return Invalid(HeadRoleMessage);
            if (!AssignableRoles(actorRole).Contains(form.Role))
                return Result(UserActionStatus.Forbidden);
        }

        // Bölüm: başkan kullanıcıyı başka bölüme taşıyamaz; bölüm başkanının bölümü değiştirilemez
        int? department = actorRole == UserRole.BolumBaskani ? user.DepartmentId : form.DepartmentId;
        // Görev 31 (Not 15): Dekanlık hesabının "kendi bölümü" isteğe bağlıdır ve sadece Rektörlük değiştirir (Dekanlık kendini
        // düzenlerken aynı kalır); Rektörlük hesabının bölümü yoktur
        if (form.Role == UserRole.Admin)
            department = actorRole == UserRole.Rektorluk ? form.DepartmentId : user.Role == UserRole.Admin ? user.DepartmentId : null;
        else if (form.Role == UserRole.Rektorluk)
            department = null;
        if (user.Role == UserRole.BolumBaskani && department != user.DepartmentId)
            return Invalid("Bölüm başkanının bölümü değiştirilemez. " + HeadRoleMessage);

        // Görev 40-B: sicil no düzenlemede değişmez (formdaki değer kullanılmaz)
        var (title, first, last, email) = Normalize(form);
        var errors = Validate(title, first, last, email);
        if (actorRole is UserRole.Admin or UserRole.Rektorluk)
            errors.AddRange(await DepartmentErrorsAsync(form.Role, department, faculty));
        if (form.Role == UserRole.Admin && department != user.DepartmentId)
            errors.AddRange(await DeanDepartmentErrorsAsync(user.Id, department));
        errors.AddRange(await DuplicateErrorsAsync(email, exceptUserId: user.Id));
        if (errors.Count > 0)
            return new UserActionResult { Status = UserActionStatus.Invalid, Errors = errors };

        var oldRole = user.Role;
        user.Title = title;
        user.FirstName = first;
        user.LastName = last;
        user.FullName = User.BuildFullName(title, first, last);
        user.Email = email;
        user.Role = form.Role;
        user.DepartmentId = department;
        await db.SaveChangesAsync();

        await _audit.LogAsync(AuditAction.UserUpdated, actorUserId, $"Kullanıcı düzenlendi: {user.FullName} ({user.Email}).",
            AuditTargets.User, user.Id, user.DepartmentId);
        if (oldRole != user.Role)
            await _audit.LogAsync(AuditAction.UserRoleChanged, actorUserId,
                $"Rol değişti: {user.FullName}: {oldRole.ToDisplayName()} → {user.Role.ToDisplayName()}.",
                AuditTargets.User, user.Id, user.DepartmentId);
        return new UserActionResult { Status = UserActionStatus.Ok, UserId = user.Id };
    }

    public async Task<UserActionResult> SetActiveAsync(int userId, bool isActive, int actorUserId, UserRole actorRole)
    {
        var (user, error, _) = await FindEditableAsync(userId, actorUserId, actorRole);
        if (user is null)
            return error!;
        if (user.IsActive == isActive)
            return new UserActionResult { Status = UserActionStatus.Ok, UserId = user.Id };

        if (!isActive)
        {
            if (user.Role == UserRole.Admin && await IsLastActiveAdminAsync(user.Id))
                return Result(UserActionStatus.LastAdmin);
            if (user.Id == actorUserId)
                return SelfAction("Kendi hesabınızı pasifleştiremezsiniz.");
            if (await db.Departments.AnyAsync(d => d.HeadUserId == user.Id))
                return Invalid("Bölüm başkanı pasifleştirilemez; önce Bölümler sayfasından yeni başkan atayın.");
        }

        // Görev 31 (Not 4): fakülteye atanmış Dekanlık hesabı pasifleştirilirse (onay penceresi uyarır) fakülte Dekanlık hesabı olmadan
        // kalır — atama kaldırılır (önce Görev 36'da pasifleştirme engelleniyordu). Yeni hesap Fakülteler sayfasından atanır.
        var deanOf = isActive ? null : await db.Faculties.FirstOrDefaultAsync(f => f.DeanUserId == user.Id);
        if (deanOf is not null)
            deanOf.DeanUserId = null;
        user.IsActive = isActive;
        await db.SaveChangesAsync();
        if (deanOf is not null)
            await _audit.LogAsync(AuditAction.FacultyDeanAssigned, actorUserId,
                $"{deanOf.Name} Dekanlık hesabı kaldırıldı ({user.FullName}, {user.Email} pasifleştirildi); fakülte Dekanlık hesabı olmadan kaldı.",
                AuditTargets.Faculty, deanOf.Id);
        await _audit.LogAsync(isActive ? AuditAction.UserActivated : AuditAction.UserDeactivated, actorUserId,
            $"Kullanıcı {(isActive ? "aktifleştirildi" : "pasifleştirildi")}: {user.FullName} ({user.Email}).",
            AuditTargets.User, user.Id, user.DepartmentId);
        return new UserActionResult { Status = UserActionStatus.Ok, UserId = user.Id };
    }

    public async Task<UserActionResult> ResetPasswordAsync(int userId, int actorUserId, UserRole actorRole)
    {
        var (user, error, _) = await FindEditableAsync(userId, actorUserId, actorRole);
        if (user is null)
            return error!;
        if (user.Id == actorUserId)
            return SelfAction("Kendi şifrenizi \"Şifre Değiştir\" sayfasından değiştirin.");

        var temporaryPassword = TemporaryPasswordGenerator.Generate();
        user.PasswordHash = _hasher.HashPassword(user, temporaryPassword);
        user.MustChangePassword = true;
        await db.SaveChangesAsync();
        // Geçici şifre kayda YAZILMAZ
        await _audit.LogAsync(AuditAction.PasswordReset, actorUserId,
            $"Şifre sıfırlandı (rastgele geçici şifre verildi): {user.FullName} ({user.Email}).",
            AuditTargets.User, user.Id, user.DepartmentId);
        return new UserActionResult { Status = UserActionStatus.Ok, UserId = user.Id, TemporaryPassword = temporaryPassword, Email = user.Email };
    }

    // ---------- Yardımcılar ----------

    private async Task<(User? User, UserActionResult? Error, FacultyAccess Faculty)> FindEditableAsync(int userId, int actorUserId, UserRole actorRole)
    {
        var (allowed, actorDepartment, faculty) = await ActorScopeAsync(actorUserId, actorRole);
        if (!allowed)
            return (null, Result(UserActionStatus.Forbidden), faculty);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return (null, Result(UserActionStatus.NotFound), faculty);
        var targetFaculty = user.DepartmentId is int d ? await FacultyScope.OfDepartmentAsync(db, d) : null;
        if (!CanEditTarget(actorRole, actorUserId, actorDepartment, user.Id, user.Role, user.DepartmentId, faculty, targetFaculty))
            return (null, Result(UserActionStatus.Forbidden), faculty);
        return (user, null, faculty);
    }

    /// <summary>
    /// Dekanlık/Rektörlük dışındaki her kullanıcı kayıtlı bir bölümde olmalıdır. Görev 36: Dekanlık sadece kendi fakültesinin
    /// bölümünü seçebilir (başka fakültenin bölümü "bulunamadı" sayılır).
    /// </summary>
    private async Task<List<string>> DepartmentErrorsAsync(UserRole role, int? departmentId, FacultyAccess faculty = default)
    {
        if (role is UserRole.Admin or UserRole.Rektorluk)
            return [];
        if (departmentId is null)
            return ["Bölüm seçilmelidir."];
        var departmentFaculty = await FacultyScope.OfDepartmentAsync(db, departmentId.Value);
        if (departmentFaculty is null || (faculty.Allowed && !faculty.Includes(departmentFaculty)))
            return ["Seçilen bölüm bulunamadı."];
        return [];
    }

    /// <summary>
    /// Görev 31 (Not 15): Dekanlık hesabının isteğe bağlı "kendi bölümü" (boş olabilir). Verilmişse bölüm kayıtlı olmalı; hesap bir
    /// fakültenin Dekanlığıysa bölüm o fakültede olmalıdır.
    /// </summary>
    private async Task<List<string>> DeanDepartmentErrorsAsync(int? deanUserId, int? departmentId)
    {
        if (departmentId is null)
            return [];
        var departmentFaculty = await FacultyScope.OfDepartmentAsync(db, departmentId.Value);
        if (departmentFaculty is null)
            return ["Seçilen bölüm bulunamadı."];
        if (deanUserId is int id
            && await FacultyScope.DeanFacultyOfAsync(db, id) is int deanFaculty   // Görev 42-E: dekan yardımcısı dahil
            && deanFaculty != departmentFaculty)
            return ["Dekanlık hesabının bölümü, Dekanlığı olduğu fakültenin bir bölümü olmalıdır."];
        return [];
    }

    private async Task<bool> IsLastActiveAdminAsync(int adminId) =>
        !await db.Users.AnyAsync(u => u.Id != adminId && u.Role == UserRole.Admin && u.IsActive);

    /// <summary>Görev 40-B: ilk sicil no (hiç sayısal sicil yoksa).</summary>
    public const long FirstEmployeeNumber = 10001;

    /// <summary>
    /// Görev 40-B: yeni kullanıcının sicil nosu = mevcut en büyük SAYISAL sicil + 1 (en az <see cref="FirstEmployeeNumber"/>,
    /// demo verisinde 10018). Rakam olmayan eski siciller yok sayılır. Benzersizlik veritabanındaki tekil indeksle de korunur.
    /// </summary>
    public async Task<string> NextEmployeeNumberAsync()
    {
        var numbers = await db.Users.AsNoTracking().Select(u => u.EmployeeNumber).ToListAsync();
        var max = numbers
            .Select(n => n.Length is > 0 and <= 18 && n.All(char.IsAsciiDigit) ? long.Parse(n, System.Globalization.CultureInfo.InvariantCulture) : 0)
            .DefaultIfEmpty(0)
            .Max();
        return Math.Max(max + 1, FirstEmployeeNumber).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static (string Title, string First, string Last, string Email) Normalize(UserForm form) =>
        ((form.Title ?? string.Empty).Trim(),
         (form.FirstName ?? string.Empty).Trim(),
         (form.LastName ?? string.Empty).Trim(),
         (form.Email ?? string.Empty).Trim().ToLowerInvariant());

    private static List<string> Validate(string title, string first, string last, string email)
    {
        var errors = new List<string>();
        if (!Titles.Contains(title))
            errors.Add("Unvan geçersiz.");
        if (first.Length == 0)
            errors.Add("Ad zorunludur.");
        else if (first.Length > 100)
            errors.Add("Ad en fazla 100 karakter olabilir.");
        if (last.Length == 0)
            errors.Add("Soyad zorunludur.");
        else if (last.Length > 100)
            errors.Add("Soyad en fazla 100 karakter olabilir.");
        if (email.Length == 0)
            errors.Add("E-posta zorunludur.");
        else if (!EmailRegex().IsMatch(email))
            errors.Add($"E-posta {EmailDomain} uzantılı olmalıdır (örn. akaya{EmailDomain}).");
        return errors;
    }

    private async Task<List<string>> DuplicateErrorsAsync(string email, int? exceptUserId)
    {
        var errors = new List<string>();
        if (email.Length > 0 && await db.Users.AnyAsync(u => u.Email == email && u.Id != exceptUserId))
            errors.Add("Bu e-posta adresi başka bir kullanıcıda kayıtlı.");
        return errors;
    }

    private static UserActionResult Result(UserActionStatus status) => new() { Status = status };

    private static UserActionResult Invalid(string message) =>
        new() { Status = UserActionStatus.Invalid, Errors = [message] };

    private static UserActionResult SelfAction(string message) =>
        new() { Status = UserActionStatus.SelfAction, Errors = [message] };

    // Küçük harf, rakam, nokta, tire, alt çizgi + @selcuk.edu.tr (Normalize küçük harfe çevirir)
    [GeneratedRegex(@"^[a-z0-9._-]+@selcuk\.edu\.tr$")]
    private static partial Regex EmailRegex();
}
