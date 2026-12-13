using Microsoft.EntityFrameworkCore;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Web.Data;

/// <summary>
/// Görev 45-B (T6): temiz kurulum — veritabanı boşken (Production varsayılanı) SADECE temel yapı oluşturulur:
/// Selçuk Üniversitesi (kurum adı sabit: <see cref="Services.Reports.ReportHeader.UniversityName"/>), Teknoloji Fakültesi,
/// Bilgisayar Mühendisliği bölümü, aktif dönem 2026-2027 Güz, fakültenin varsayılan optik şablonu (Fakülte Formu (2026)) ve
/// dönemin varsayılan notlandırma kuralı (Ara Sınav %40 + Final %60, harf aralıkları <see cref="GradeRules.Default"/>).
/// Öğrenci, ders, sınav, not YOK. Her parça "varsa dokunma, yoksa oluştur": yarıda kalan kurulum tekrar çalışınca kopya oluşmaz.
/// </summary>
public static class InitialSetupSeeder
{
    public const string TermYear = "2026-2027";
    public const Semester TermSemester = Semester.Guz;
    public const string DepartmentName = "Bilgisayar Mühendisliği";
    public const string DepartmentCode = "BM";
    private const string Note = "(başlangıç verisi)";

    public static async Task SeedAsync(IServiceProvider provider, AppDbContext db)
    {
        var createdTerm = false;
        var term = await db.AcademicTerms.FirstOrDefaultAsync(t => t.Year == TermYear && t.Semester == TermSemester);
        if (term is null)
        {
            term = new AcademicTerm { Year = TermYear, Semester = TermSemester, IsActive = !await db.AcademicTerms.AnyAsync(t => t.IsActive) };
            db.AcademicTerms.Add(term);
            createdTerm = true;
        }

        var createdFaculty = false;
        var faculty = await db.Faculties.FirstOrDefaultAsync(f => f.Name == DepartmentService.DefaultFacultyName);
        if (faculty is null)
        {
            faculty = new Faculty { Name = DepartmentService.DefaultFacultyName };
            db.Faculties.Add(faculty);
            createdFaculty = true;
        }

        var createdDepartment = false;
        var department = await db.Departments.FirstOrDefaultAsync(d => d.Code == DepartmentCode);
        if (department is null)
        {
            department = new Department { Name = DepartmentName, Code = DepartmentCode, Faculty = faculty };
            db.Departments.Add(department);
            createdDepartment = true;
        }
        await db.SaveChangesAsync();

        // Dönemin fakülte notlandırma kuralı (varsayılan değerlendirme planı: Ara Sınav %40 + Final %60)
        if (!await db.GradingRules.AnyAsync(r => r.AcademicTermId == term.Id && r.FacultyId == faculty.Id))
        {
            var rule = GradingRuleService.CreateRule(term, GradeRules.Default);
            rule.FacultyId = faculty.Id;
            db.GradingRules.Add(rule);
            await db.SaveChangesAsync();
        }

        // Fakültenin tek hazır optik şablonu "Fakülte Formu (2026)" (varsayılan; şablonu olan fakülteye dokunulmaz)
        await OptikTemplateStore.EnsureAllFacultiesAsync(db);

        var audit = provider.GetRequiredService<IAuditService>();
        if (createdTerm)
        {
            await audit.LogAsync(AuditAction.TermCreated, null, $"Dönem eklendi: {TermLabels.Format(term.Year, term.Semester)} {Note}.", AuditTargets.Term, term.Id);
            if (term.IsActive)
                await audit.LogAsync(AuditAction.TermActivated, null, $"Aktif dönem: {TermLabels.Format(term.Year, term.Semester)} {Note}.", AuditTargets.Term, term.Id);
        }
        if (createdFaculty)
            await audit.LogAsync(AuditAction.FacultyCreated, null, $"Fakülte eklendi: {faculty.Name} {Note}.", AuditTargets.Faculty, faculty.Id);
        if (createdDepartment)
            await audit.LogAsync(AuditAction.DepartmentCreated, null, $"Bölüm eklendi: {department.Name} ({department.Code}) {Note}.",
                AuditTargets.Department, department.Id, department.Id);

        await SeedAccountsAsync(provider, db, faculty, department);
    }

    /// <summary>
    /// Görev 45-C (T7): <see cref="InitialAccounts.All"/> — her rol için bir hesap. Hesap (e-posta veya sicil no) zaten varsa tekrar
    /// oluşturulmaz (Rektörlük: herhangi bir Rektörlük hesabı varsa). Dekanlık fakülteye, Bölüm Başkanı bölüme SADECE o görev boşsa atanır.
    /// Rastgele şifre yalnızca oluşturulan hesap için, bir kez konsola yazılır; ortak şifre (ayar) asla yazılmaz.
    /// </summary>
    public static async Task SeedAccountsAsync(IServiceProvider provider, AppDbContext db, Faculty faculty, Department department)
    {
        var configured = InitialAccounts.ConfiguredPassword(provider.GetRequiredService<IConfiguration>(),
            provider.GetRequiredService<IHostEnvironment>(), out var problem);
        if (problem is not null)
            Console.WriteLine($"UYARI: {problem}");

        var created = new List<(InitialAccount Account, User User, string? Generated)>();
        foreach (var account in InitialAccounts.All)
        {
            var exists = await db.Users.AnyAsync(u => u.Email == account.Email || u.EmployeeNumber == account.EmployeeNumber
                || (account.Role == UserRole.Rektorluk && u.Role == UserRole.Rektorluk));
            if (exists)
                continue;
            var generated = configured is null ? TemporaryPasswordGenerator.Generate() : null;
            var user = InitialAccounts.CreateUser(account, department, configured ?? generated!);
            db.Users.Add(user);
            created.Add((account, user, generated));
        }
        await db.SaveChangesAsync();

        // Görevler: sadece boşsa (sonradan değiştirilmiş atamaya dokunulmaz)
        var dean = await db.Users.FirstOrDefaultAsync(u => u.Email == InitialAccounts.Dean.Email && u.Role == UserRole.Admin);
        var head = await db.Users.FirstOrDefaultAsync(u => u.Email == InitialAccounts.Head.Email && u.Role == UserRole.BolumBaskani);
        var rectorateId = await db.Users.Where(u => u.Role == UserRole.Rektorluk).Select(u => (int?)u.Id).FirstOrDefaultAsync();
        var deanAssigned = false;
        var headAssigned = false;
        if (faculty.DeanUserId is null && dean is not null && created.Any(c => c.User == dean))
        {
            faculty.DeanUserId = dean.Id;
            deanAssigned = true;
        }
        if (department.HeadUserId is null && head is not null && created.Any(c => c.User == head)
            && !await db.Departments.AnyAsync(d => d.HeadUserId == head.Id))
        {
            department.HeadUserId = head.Id;
            headAssigned = true;
        }
        await db.SaveChangesAsync();

        var audit = provider.GetRequiredService<IAuditService>();
        foreach (var (account, user, _) in created)
            await audit.LogAsync(AuditAction.UserCreated, rectorateId, $"Başlangıç hesabı oluşturuldu: {user.FullName} ({user.Email}), {account.RoleLabel} {Note}.",
                AuditTargets.User, user.Id, user.DepartmentId);
        if (deanAssigned)
            await audit.LogAsync(AuditAction.FacultyDeanAssigned, rectorateId, $"{faculty.Name} Dekanlık hesabı: {dean!.FullName} ({dean.Email}) {Note}.",
                AuditTargets.Faculty, faculty.Id);
        if (headAssigned)
            await audit.LogAsync(AuditAction.DepartmentHeadAssigned, dean?.Id ?? rectorateId, $"{department.Name} bölüm başkanı: {head!.FullName} {Note}.",
                AuditTargets.Department, department.Id, department.Id);

        foreach (var (account, _, generated) in created)
            Console.WriteLine(InitialAccounts.ConsoleLine(account, generated));
    }
}
