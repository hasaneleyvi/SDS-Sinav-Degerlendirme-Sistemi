using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 31 — arayüz sadeleştirme + düzeltmeler (Dekanlık, Bölüm Başkanı, Rektörlük, raporlar). Yetki kısıtları SUNUCU tarafında
/// test edilir (menüyü gizlemek yetki sayılmaz). Kurulum: Teknoloji Fakültesi (Dekanlık hkaplan) → BM (başkan myildirim, öğretim
/// elemanı saydogan, yardımcı myalin) ve EEM (başkan akurt, öğretim elemanı coz); Mimarlık ve Tasarım Fakültesi (Dekanlık ftekin).
/// </summary>
public sealed partial class Gorev31Tests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly Faculty _tech;
    private readonly Faculty _arch;
    private readonly Department _bm;
    private readonly Department _eem;
    private readonly User _hkaplan;
    private readonly User _ftekin;
    private readonly User _rector;
    private readonly User _bmHead;
    private readonly User _bmInstructor;
    private readonly User _bmAssistant;
    private readonly User _eemHead;
    private readonly User _eemInstructor;
    private readonly AcademicTerm _term;
    private readonly AcademicTerm _pastTerm;
    private readonly Course _bmCourse;
    private readonly Course _headCourse;
    private readonly Course _eemCourse;

    static Gorev31Tests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public Gorev31Tests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        _tech = new Faculty { Name = "Teknoloji Fakültesi" };
        _arch = new Faculty { Name = "Mimarlık ve Tasarım Fakültesi" };
        _bm = new Department { Name = "Bilgisayar Mühendisliği", Code = "BM", Faculty = _tech };
        _eem = new Department { Name = "Elektrik-Elektronik Mühendisliği", Code = "EEM", Faculty = _tech };
        _db.Departments.Add(new Department { Name = "Mimarlık", Code = "MIM", Faculty = _arch });
        _hkaplan = NewUser("hkaplan", "10001", UserRole.Admin, null);
        _ftekin = NewUser("ftekin", "10012", UserRole.Admin, null);
        _rector = NewUser("rektorluk", "10011", UserRole.Rektorluk, null);
        _bmHead = NewUser("myildirim", "10002", UserRole.BolumBaskani, _bm);
        _bmInstructor = NewUser("saydogan", "10003", UserRole.OgretimUyesi, _bm);
        _bmAssistant = NewUser("myalin", "10009", UserRole.OgretimUyesi, _bm);
        _eemHead = NewUser("akurt", "10007", UserRole.BolumBaskani, _eem);
        _eemInstructor = NewUser("coz", "10008", UserRole.OgretimUyesi, _eem);
        _term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        _pastTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar, IsActive = false };
        _bmCourse = NewCourse("3301767", "Bulut Bilişim", _bm, _bmInstructor, _term);
        _headCourse = NewCourse("3301778", "Büyük Veri Analitiği", _bm, _bmHead, _term);
        _eemCourse = NewCourse("3302101", "Devre Analizi", _eem, _eemInstructor, _term);
        _db.AddRange(_hkaplan, _ftekin, _rector, _bmHead, _bmInstructor, _bmAssistant, _eemHead, _eemInstructor,
            _bmCourse, _headCourse, _eemCourse, _pastTerm);
        foreach (var t in new[] { _term, _pastTerm })
        {
            var rule = GradingRuleService.CreateRule(t, GradeRules.Default);
            rule.Faculty = _tech;
            _db.GradingRules.Add(rule);
        }
        _db.SaveChanges();
        _bm.HeadUserId = _bmHead.Id;
        _eem.HeadUserId = _eemHead.Id;
        _tech.DeanUserId = _hkaplan.Id;
        _arch.DeanUserId = _ftekin.Id;
        _db.SaveChanges();
        OptikTemplateStore.EnsureAllFacultiesAsync(_db).GetAwaiter().GetResult();
        _db.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static User NewUser(string name, string number, UserRole role, Department? department) => new()
    {
        Email = $"{name}@selcuk.edu.tr", FirstName = name, LastName = "Test", FullName = name, EmployeeNumber = number,
        Role = role, Department = department, PasswordHash = "x", MustChangePassword = false
    };

    private static Course NewCourse(string code, string name, Department department, User instructor, AcademicTerm term)
    {
        var course = new Course { Code = code, Name = name, AcademicTerm = term, Department = department, EducationType = EducationType.Normal, ClassLevel = 4 };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = instructor, Role = InstructorRole.Sorumlu });
        return course;
    }

    private CourseService Courses => new(_db);
    private UserManagementService Users => new(_db);

    // ---------- A1 (Not 5): ad/isim yazıldığı gibi kaydedilir (sadece baş/son boşluk kırpılır) ----------

    [Fact]
    public async Task Names_are_saved_as_typed_in_every_form()
    {
        // Rektörlük → Yeni Dekanlık Hesabı
        var dean = await Users.CreateAsync(new UserForm
        {
            Title = "Prof. Dr.", FirstName = "  Deneme ", LastName = "Dekan ", Email = "ddekan@selcuk.edu.tr", EmployeeNumber = "30001", Role = UserRole.Admin
        }, _rector.Id, UserRole.Rektorluk);
        Assert.True(dean.Ok, dean.Message);
        var saved = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == dean.UserId);
        Assert.Equal(("Deneme", "Dekan", "Prof. Dr. Deneme Dekan"), (saved.FirstName, saved.LastName, saved.FullName));

        // Dekanlık → Yeni Kullanıcı (Türkçe büyük harfler dahil) ve Düzenle
        var user = await Users.CreateAsync(new UserForm
        {
            FirstName = "İsmail Çağrı", LastName = "ÖZTÜRK", Email = "iozturk@selcuk.edu.tr", EmployeeNumber = "30002", DepartmentId = _bm.Id
        }, _hkaplan.Id, UserRole.Admin);
        Assert.True(user.Ok, user.Message);
        Assert.Equal("İsmail Çağrı ÖZTÜRK", (await _db.Users.AsNoTracking().SingleAsync(u => u.Id == user.UserId)).FullName);
        var update = await Users.UpdateAsync(user.UserId, new UserForm
        {
            FirstName = "Deneme", LastName = "Kullanıcı", Email = "iozturk@selcuk.edu.tr", EmployeeNumber = "30002", DepartmentId = _bm.Id
        }, _hkaplan.Id, UserRole.Admin);
        Assert.True(update.Ok, update.Message);
        Assert.Equal("Deneme Kullanıcı", (await _db.Users.AsNoTracking().SingleAsync(u => u.Id == user.UserId)).FullName);

        // Rektörlük → Yeni Fakülte / Adını Düzenle
        var faculties = new FacultyService(_db);
        var faculty = await faculties.AddAsync(" Deneme Fakültesi ", UserRole.Rektorluk, _rector.Id);
        Assert.True(faculty.Ok, faculty.Message);
        Assert.Equal("Deneme Fakültesi", (await _db.Faculties.AsNoTracking().SingleAsync(f => f.Id == faculty.FacultyId)).Name);
        Assert.True((await faculties.RenameAsync(faculty.FacultyId, "Deneme Fakültesi İki", UserRole.Rektorluk, _rector.Id)).Ok);
        Assert.Equal("Deneme Fakültesi İki", (await _db.Faculties.AsNoTracking().SingleAsync(f => f.Id == faculty.FacultyId)).Name);

        // Dekanlık → Yeni Bölüm (kod büyük harfe çevrilir — kod kuralı; ad yazıldığı gibi)
        var department = await new DepartmentService(_db).AddAsync(new DepartmentForm { Name = "Deneme Bölümü", Code = "dnm" }, UserRole.Admin, _hkaplan.Id);
        Assert.True(department.Ok, department.Message);
        var savedDepartment = await _db.Departments.AsNoTracking().SingleAsync(d => d.Id == department.DepartmentId);
        Assert.Equal(("Deneme Bölümü", "DNM"), (savedDepartment.Name, savedDepartment.Code));

        // Bölüm başkanı → Yeni Ders
        var course = await Courses.AddCourseAsync(new NewCourseForm { Code = "3301799", Name = "Deneme Dersi", ClassLevel = 2 }, _bmHead.Id, UserRole.BolumBaskani);
        Assert.Equal(CourseAddStatus.Ok, course.Status);
        Assert.Equal("Deneme Dersi", (await _db.Courses.AsNoTracking().SingleAsync(c => c.Id == course.CourseId)).Name);
    }
}
