using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Ders ekleme: yetki, hoca atama ve tekrar eden ders kontrolü.</summary>
public sealed class CourseAddTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly CourseService _service;
    private readonly User _head;
    private readonly User _instructor;
    private readonly User _otherInstructor;
    private readonly User _dean;
    private readonly AcademicTerm _term;

    public CourseAddTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _service = new CourseService(_db);

        _term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        _head = NewUser("baskan", UserRole.BolumBaskani);
        _instructor = NewUser("hoca1", UserRole.OgretimUyesi);
        _otherInstructor = NewUser("hoca2", UserRole.OgretimUyesi);
        _dean = NewUser("dekan", UserRole.Admin);
        _department = TestDepartments.New();
        _otherDepartment = TestDepartments.New("Elektrik-Elektronik Mühendisliği", "EEM", _department.Faculty);
        _head.Department = _department;
        _instructor.Department = _department;
        _otherInstructor.Department = _department;
        _foreignInstructor = NewUser("yabanci", UserRole.OgretimUyesi);
        _foreignInstructor.Department = _otherDepartment;
        _db.AddRange(_term, _head, _instructor, _otherInstructor, _dean, _foreignInstructor);
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, _department, _head);
    }

    private readonly Department _department;
    private readonly Department _otherDepartment;
    private readonly User _foreignInstructor;

    private static User NewUser(string name, UserRole role) => new()
    {
        Email = $"{name}@test", FullName = name, EmployeeNumber = name, Role = role, PasswordHash = "x"
    };

    private static NewCourseForm Form(string code = "3301001", int? instructorId = null,
        EducationType type = EducationType.Normal) => new()
    {
        Code = code, Name = "Deneme Dersi", EducationType = type, ClassLevel = 2, InstructorId = instructorId
    };

    [Fact]
    public async Task Instructor_adds_course_to_self_in_active_term()
    {
        var result = await _service.AddCourseAsync(Form(), _instructor.Id, UserRole.OgretimUyesi);

        Assert.Equal(CourseAddStatus.Ok, result.Status);
        var course = await _db.Courses.Include(c => c.CourseInstructors).SingleAsync();
        Assert.Equal(_term.Id, course.AcademicTermId);
        Assert.Equal(_instructor.Id, Assert.Single(course.CourseInstructors).UserId);
    }

    [Fact]
    public void New_course_form_defaults_to_first_class()
    {
        Assert.Equal(1, new NewCourseForm().ClassLevel);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task Selected_class_level_is_saved(int level)
    {
        var form = Form();
        form.ClassLevel = level;

        var result = await _service.AddCourseAsync(form, _instructor.Id, UserRole.OgretimUyesi);

        Assert.Equal(CourseAddStatus.Ok, result.Status);
        Assert.Equal(level, (await _db.Courses.SingleAsync()).ClassLevel);
    }

    [Fact]
    public async Task Head_adds_course_to_another_instructor()
    {
        var result = await _service.AddCourseAsync(Form(instructorId: _otherInstructor.Id), _head.Id, UserRole.BolumBaskani);

        Assert.Equal(CourseAddStatus.Ok, result.Status);
        var link = await _db.CourseInstructors.SingleAsync();
        Assert.Equal(_otherInstructor.Id, link.UserId);
    }

    [Fact]
    public async Task Head_without_selection_gets_own_course()
    {
        var result = await _service.AddCourseAsync(Form(), _head.Id, UserRole.BolumBaskani);

        Assert.Equal(CourseAddStatus.Ok, result.Status);
        Assert.Equal(_head.Id, (await _db.CourseInstructors.SingleAsync()).UserId);
    }

    [Fact]
    public async Task Instructor_cannot_add_course_to_another_instructor()
    {
        var result = await _service.AddCourseAsync(Form(instructorId: _otherInstructor.Id), _instructor.Id, UserRole.OgretimUyesi);

        Assert.Equal(CourseAddStatus.Forbidden, result.Status);
        Assert.Empty(_db.Courses);
    }

    [Fact]
    public async Task Duplicate_code_and_type_in_same_term_is_rejected()
    {
        await _service.AddCourseAsync(Form(), _instructor.Id, UserRole.OgretimUyesi);

        var result = await _service.AddCourseAsync(Form(), _otherInstructor.Id, UserRole.OgretimUyesi);

        Assert.Equal(CourseAddStatus.Invalid, result.Status);
        Assert.Contains("zaten kayıtlı", Assert.Single(result.Errors));
        Assert.Equal(1, await _db.Courses.CountAsync());
    }

    [Fact]
    public async Task Same_code_with_other_education_type_is_allowed()
    {
        await _service.AddCourseAsync(Form(), _instructor.Id, UserRole.OgretimUyesi);

        var result = await _service.AddCourseAsync(Form(type: EducationType.IkinciOgretim), _instructor.Id, UserRole.OgretimUyesi);

        Assert.Equal(CourseAddStatus.Ok, result.Status);
    }

    [Fact]
    public async Task Course_cannot_be_added_to_inactive_term()
    {
        var oldTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar, IsActive = false };
        _db.AcademicTerms.Add(oldTerm);
        await _db.SaveChangesAsync();
        var form = Form();
        form.TermId = oldTerm.Id;

        var result = await _service.AddCourseAsync(form, _instructor.Id, UserRole.OgretimUyesi);

        Assert.Equal(CourseAddStatus.Invalid, result.Status);
        Assert.Contains("Ders sadece aktif döneme eklenebilir.", result.Errors);
        Assert.Empty(_db.Courses);
    }

    [Fact]
    public async Task Dean_cannot_add_course()
    {
        var result = await _service.AddCourseAsync(Form(instructorId: _instructor.Id), _dean.Id, UserRole.Admin);

        Assert.Equal(CourseAddStatus.Forbidden, result.Status);
        Assert.Empty(_db.Courses);
    }

    [Fact]
    public async Task Course_gets_department_of_adder()
    {
        await _service.AddCourseAsync(Form(), _instructor.Id, UserRole.OgretimUyesi);
        await _service.AddCourseAsync(Form("3309999", instructorId: _otherInstructor.Id), _head.Id, UserRole.BolumBaskani);

        Assert.All(await _db.Courses.ToListAsync(), c => Assert.Equal(_department.Id, c.DepartmentId));
    }

    [Fact]
    public async Task Head_cannot_add_course_to_instructor_of_other_department()
    {
        var result = await _service.AddCourseAsync(Form(instructorId: _foreignInstructor.Id), _head.Id, UserRole.BolumBaskani);

        Assert.Equal(CourseAddStatus.Invalid, result.Status);
        Assert.Empty(_db.Courses);
        // Seçim listesinde de sadece kendi bölümü
        var options = await _service.GetInstructorsAsync(_head.Id, UserRole.BolumBaskani);
        Assert.DoesNotContain(options, o => o.Id == _foreignInstructor.Id);
        Assert.Contains(options, o => o.Id == _otherInstructor.Id);
    }

    [Theory]
    [InlineData("", "Ders kodu zorunludur.")]
    [InlineData("33A01", "Ders kodu sadece rakamlardan oluşmalıdır.")]
    public async Task Invalid_code_is_rejected_with_turkish_message(string code, string message)
    {
        var result = await _service.AddCourseAsync(Form(code), _instructor.Id, UserRole.OgretimUyesi);

        Assert.Equal(CourseAddStatus.Invalid, result.Status);
        Assert.Contains(message, result.Errors);
    }

    // ---------- Faz 4 (Not 33): unvanı "Arş. Gör." olan kullanıcı ders ekleyemez ----------

    [Theory]
    [InlineData("Arş. Gör.")]
    [InlineData("ARŞ.GÖR.")]
    [InlineData("Arş. Gör. Dr.")]
    public async Task Research_assistant_cannot_add_course(string title)
    {
        _instructor.Title = title;
        _db.SaveChanges();

        Assert.False(await _service.CanAddCourseAsync(_instructor.Id, UserRole.OgretimUyesi));
        var result = await _service.AddCourseAsync(Form(), _instructor.Id, UserRole.OgretimUyesi);

        Assert.Equal(CourseAddStatus.Forbidden, result.Status);
        Assert.Empty(_db.Courses);
    }

    [Theory]
    [InlineData("Dr. Öğr. Üyesi")]
    [InlineData("Öğr. Gör.")]
    [InlineData("")]
    public async Task Other_instructors_can_still_add_course(string title)
    {
        _instructor.Title = title;
        _db.SaveChanges();

        Assert.True(await _service.CanAddCourseAsync(_instructor.Id, UserRole.OgretimUyesi));
        var result = await _service.AddCourseAsync(Form(), _instructor.Id, UserRole.OgretimUyesi);

        Assert.Equal(CourseAddStatus.Ok, result.Status);
    }

    [Fact]
    public async Task Dean_still_cannot_add_course()
    {
        Assert.False(await _service.CanAddCourseAsync(_dean.Id, UserRole.Admin));
        Assert.True(await _service.CanAddCourseAsync(_head.Id, UserRole.BolumBaskani));
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
