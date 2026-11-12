using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Bölümler (Görev 21-A): sadece Dekanlık yönetir, başkan atama rolleri günceller, bölümler arası erişim reddedilir.</summary>
public sealed class DepartmentTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly DepartmentService _departments;
    private readonly CourseService _courses;
    private readonly ExamService _exams;
    private readonly Department _bm;
    private readonly Department _eem;
    private readonly User _bmHead;
    private readonly User _bmInstructor;
    private readonly User _eemHead;
    private readonly User _eemInstructor;
    private readonly int _eemExamId;
    private readonly int _bmExamId;

    public DepartmentTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _departments = new DepartmentService(_db);
        _courses = new CourseService(_db);
        _exams = new ExamService(_db, _courses);

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        _bm = TestDepartments.New();
        _eem = TestDepartments.New("Elektrik-Elektronik Mühendisliği", "EEM", _bm.Faculty);
        _bmHead = NewUser("myildirim", "10002", UserRole.BolumBaskani, _bm);
        _bmInstructor = NewUser("saydogan", "10003", UserRole.OgretimUyesi, _bm);
        _eemHead = NewUser("akurt", "10007", UserRole.BolumBaskani, _eem);
        _eemInstructor = NewUser("coz", "10008", UserRole.OgretimUyesi, _eem);
        var dean = NewUser("hkaplan", "10001", UserRole.Admin, null);

        var bmCourse = NewCourse(term, _bm, "3301767", "Bulut Bilişim", _bmInstructor);
        var eemCourse = NewCourse(term, _eem, "3302101", "Devre Analizi", _eemInstructor);
        var bmExam = new Exam { Course = bmCourse, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        var eemExam = new Exam { Course = eemCourse, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(term, dean, _bmHead, _bmInstructor, _eemHead, _eemInstructor, bmExam, eemExam);
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, _bm, _bmHead);
        TestDepartments.MakeHead(_db, _eem, _eemHead);
        (_bmExamId, _eemExamId) = (bmExam.Id, eemExam.Id);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static User NewUser(string name, string number, UserRole role, Department? department) => new()
    {
        Email = $"{name}@selcuk.edu.tr", FullName = name, EmployeeNumber = number, Role = role, PasswordHash = "x", Department = department
    };

    private static Course NewCourse(AcademicTerm term, Department department, string code, string name, User instructor)
    {
        var course = new Course { Code = code, Name = name, AcademicTerm = term, Department = department, EducationType = EducationType.Normal, ClassLevel = 2 };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = instructor });
        return course;
    }

    private async Task<User> ReloadAsync(int id) => await _db.Users.AsNoTracking().SingleAsync(u => u.Id == id);

    // ---------- Başkan atama ----------

    [Fact]
    public async Task Changing_head_updates_roles_and_keeps_single_head()
    {
        var result = await _departments.SetHeadAsync(_bm.Id, _bmInstructor.Id, UserRole.Admin);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(UserRole.BolumBaskani, (await ReloadAsync(_bmInstructor.Id)).Role);
        Assert.Equal(UserRole.OgretimUyesi, (await ReloadAsync(_bmHead.Id)).Role);
        Assert.Equal(_bmInstructor.Id, (await _db.Departments.AsNoTracking().SingleAsync(d => d.Id == _bm.Id)).HeadUserId);
        Assert.Equal(1, await _db.Departments.CountAsync(d => d.HeadUserId == _bmInstructor.Id));
    }

    [Fact]
    public async Task Former_head_loses_access_to_department_courses()
    {
        await _departments.SetHeadAsync(_bm.Id, _bmInstructor.Id, UserRole.Admin);

        // Eski başkanın cookie'si hâlâ "BolumBaskani" diyor; yetki veritabanından okunduğu için erişim yok
        Assert.Equal(CourseAccessStatus.Forbidden, (await _exams.GetExamForUserAsync(_bmExamId, _bmHead.Id, UserRole.BolumBaskani)).Status);
        Assert.Equal(CourseAccessStatus.Allowed, (await _exams.GetExamForUserAsync(_bmExamId, _bmInstructor.Id, UserRole.BolumBaskani)).Status);
    }

    [Fact]
    public async Task Head_must_be_active_member_of_department()
    {
        Assert.Equal(DepartmentActionStatus.Invalid, (await _departments.SetHeadAsync(_bm.Id, _eemInstructor.Id, UserRole.Admin)).Status);
        Assert.Equal(DepartmentActionStatus.Invalid, (await _departments.SetHeadAsync(_bm.Id, _eemHead.Id, UserRole.Admin)).Status);
        Assert.Equal(_bmHead.Id, (await _db.Departments.AsNoTracking().SingleAsync(d => d.Id == _bm.Id)).HeadUserId);
    }

    [Fact]
    public async Task Only_dean_manages_departments()
    {
        Assert.Equal(DepartmentActionStatus.Forbidden, (await _departments.SetHeadAsync(_bm.Id, _bmInstructor.Id, UserRole.BolumBaskani)).Status);
        Assert.Equal(DepartmentActionStatus.Forbidden, (await _departments.AddAsync(new DepartmentForm { Name = "Makine Mühendisliği", Code = "MM" }, UserRole.BolumBaskani)).Status);
        Assert.Null(await _departments.GetDepartmentsAsync(UserRole.OgretimUyesi));
        Assert.Equal(UserRole.BolumBaskani, (await ReloadAsync(_bmHead.Id)).Role);
    }

    [Fact]
    public async Task Dean_adds_and_edits_department_with_unique_code()
    {
        var added = await _departments.AddAsync(new DepartmentForm { Name = " Makine Mühendisliği ", Code = "mm" }, UserRole.Admin);
        Assert.True(added.Ok, added.Message);
        var dept = await _db.Departments.AsNoTracking().SingleAsync(d => d.Id == added.DepartmentId);
        Assert.Equal(("Makine Mühendisliği", "MM", _bm.FacultyId), (dept.Name, dept.Code, dept.FacultyId));

        var duplicate = await _departments.AddAsync(new DepartmentForm { Name = "Başka", Code = "BM" }, UserRole.Admin);
        Assert.Equal(DepartmentActionStatus.Invalid, duplicate.Status);

        var edited = await _departments.UpdateAsync(added.DepartmentId, new DepartmentForm { Name = "Makine Müh.", Code = "MAK" }, UserRole.Admin);
        Assert.True(edited.Ok, edited.Message);
        Assert.Equal(3, (await _departments.GetDepartmentsAsync(UserRole.Admin))!.Count);
    }

    // ---------- Bölümler arası erişim (kabul kriteri 1) ----------

    [Fact]
    public async Task Head_cannot_access_other_department_exam_but_own_department_is_allowed()
    {
        Assert.Equal(CourseAccessStatus.Forbidden, (await _exams.GetExamForUserAsync(_eemExamId, _bmHead.Id, UserRole.BolumBaskani)).Status);
        Assert.Equal(CourseAccessStatus.Forbidden, (await _exams.GetExamForEditAsync(_eemExamId, _bmHead.Id, UserRole.BolumBaskani)).Status);
        Assert.Empty(await _exams.GetExamsAsync((await _db.Exams.SingleAsync(e => e.Id == _eemExamId)).CourseId, _bmHead.Id, UserRole.BolumBaskani));
        Assert.Equal(CourseAccessStatus.Allowed, (await _exams.GetExamForUserAsync(_bmExamId, _bmHead.Id, UserRole.BolumBaskani)).Status);
    }

    [Fact]
    public async Task Instructor_cannot_access_someone_elses_course()
    {
        Assert.Equal(CourseAccessStatus.Forbidden, (await _exams.GetExamForUserAsync(_eemExamId, _bmInstructor.Id, UserRole.OgretimUyesi)).Status);
        Assert.Equal(CourseAccessStatus.Forbidden, (await _exams.GetExamForUserAsync(_bmExamId, _eemInstructor.Id, UserRole.OgretimUyesi)).Status);
    }
}
