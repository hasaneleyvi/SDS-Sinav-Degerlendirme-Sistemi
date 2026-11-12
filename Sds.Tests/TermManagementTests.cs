using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Dönem yönetimi (tek aktif dönem, tekrar reddi, Dersleri Aktar) ve dersin eğitmenleri.</summary>
public sealed class TermManagementTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly TermService _terms;
    private readonly CourseService _courses;
    private readonly AcademicTerm _oldTerm;
    private readonly AcademicTerm _newTerm;
    private readonly User _instructor;
    private readonly User _instructor2;
    private readonly User _head;
    private readonly Course _oldCourse;

    public TermManagementTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _terms = new TermService(_db);
        _courses = new CourseService(_db);

        _oldTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar, IsActive = false };
        _newTerm = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        _instructor = NewUser("hoca1", "1", UserRole.OgretimUyesi);
        _instructor2 = NewUser("hoca2", "2", UserRole.OgretimUyesi);
        _head = NewUser("baskan", "3", UserRole.BolumBaskani);
        _department = TestDepartments.New();
        _otherDepartment = TestDepartments.New("Elektrik-Elektronik Mühendisliği", "EEM", _department.Faculty);
        _instructor.Department = _department;
        _instructor2.Department = _department;
        _head.Department = _department;
        _oldCourse = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = _oldTerm, EducationType = EducationType.Normal, ClassLevel = 4, Department = _department };
        _oldCourse.CourseInstructors.Add(new CourseInstructor { Course = _oldCourse, User = _instructor });
        _oldCourse.CourseInstructors.Add(new CourseInstructor { Course = _oldCourse, User = _instructor2 });
        var other = new Course { Code = "3301753", Name = "Veri Bilimi", AcademicTerm = _oldTerm, EducationType = EducationType.Normal, ClassLevel = 4, Department = _department };
        other.CourseInstructors.Add(new CourseInstructor { Course = other, User = _instructor });
        _db.AddRange(_oldTerm, _newTerm, _head, _oldCourse, other);
        _db.LearningOutcomes.AddRange(
            new LearningOutcome { Course = _oldCourse, OrderNo = 1, Text = "Birinci çıktı" },
            new LearningOutcome { Course = _oldCourse, OrderNo = 2, Text = "İkinci çıktı" });
        _db.Exams.Add(new Exam { Course = _oldCourse, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli, Status = ExamStatus.Tamamlandi });
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, _department, _head);
    }

    private readonly Department _department;
    private readonly Department _otherDepartment;

    // Admin işlemlerinde kullanıcı Id'si yetkiyi etkilemez; başkan ve hoca için gerçek Id gerekir
    private int ActorOf(UserRole role) => role switch
    {
        UserRole.BolumBaskani => _head.Id,
        UserRole.OgretimUyesi => _instructor.Id,
        _ => 0
    };

    /// <summary>Başka bölümde (EEM) bir başkan, bir hoca ve aktif dönemde bir ders oluşturur.</summary>
    private async Task<(User Head, User Instructor, Course Course)> AddOtherDepartmentAsync()
    {
        var head = NewUser("eembaskan", "31", UserRole.BolumBaskani);
        var instructor = NewUser("eemhoca", "32", UserRole.OgretimUyesi);
        head.Department = _otherDepartment;
        instructor.Department = _otherDepartment;
        var course = new Course { Code = "3302101", Name = "Devre Analizi", AcademicTerm = _oldTerm, EducationType = EducationType.Normal, ClassLevel = 2, Department = _otherDepartment };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = instructor });
        _db.AddRange(head, instructor, course);
        await _db.SaveChangesAsync();
        TestDepartments.MakeHead(_db, _otherDepartment, head);
        return (head, instructor, course);
    }

    private static User NewUser(string name, string number, UserRole role) => new()
    {
        Email = $"{name}@test", FullName = name, EmployeeNumber = number, Role = role, PasswordHash = "x"
    };

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    // ---------- Dönemler ----------

    [Fact]
    public async Task Only_one_term_is_active_after_set_active()
    {
        var added = await _terms.AddTermAsync("2026-2027", Semester.Bahar, UserRole.Admin);
        Assert.True(added.Ok, added.Message);
        Assert.False((await _db.AcademicTerms.AsNoTracking().SingleAsync(t => t.Id == added.TermId)).IsActive);

        Assert.True((await _terms.SetActiveAsync(added.TermId, UserRole.Admin)).Ok);

        var active = await _db.AcademicTerms.AsNoTracking().Where(t => t.IsActive).ToListAsync();
        Assert.Equal(added.TermId, Assert.Single(active).Id);
    }

    [Fact]
    public async Task Same_year_and_semester_is_rejected()
    {
        var result = await _terms.AddTermAsync(" 2026-2027 ", Semester.Guz, UserRole.Admin);

        Assert.Equal(TermActionStatus.Invalid, result.Status);
        Assert.Equal(1, await _db.AcademicTerms.CountAsync(t => t.Year == "2026-2027" && t.Semester == Semester.Guz));
    }

    [Fact]
    public async Task Summer_term_can_be_added()
    {
        var result = await _terms.AddTermAsync("2026-2027", Semester.Yaz, UserRole.Admin);

        Assert.True(result.Ok, result.Message);
        var rows = await _terms.GetTermsAsync(0, UserRole.Admin);
        Assert.Contains(rows!, r => r.Name == "2026-2027 Yaz");
    }

    [Theory]
    [InlineData("2026")]
    [InlineData("2026-2028")]
    [InlineData("26-27")]
    [InlineData("")]
    public async Task Invalid_year_format_is_rejected(string year)
    {
        Assert.Equal(TermActionStatus.Invalid, (await _terms.AddTermAsync(year, Semester.Guz, UserRole.Admin)).Status);
    }

    [Theory]
    [InlineData("20262027")]
    [InlineData("2026/2027")]
    [InlineData("2026 - 2027")]
    public async Task Year_without_dash_format_gives_turkish_message(string year)
    {
        var result = await _terms.AddTermAsync(year, Semester.Guz, UserRole.Admin);

        Assert.Equal(TermActionStatus.Invalid, result.Status);
        Assert.Contains("YYYY-YYYY", result.Message);
        Assert.Equal(2, await _db.AcademicTerms.CountAsync());
    }

    [Theory]
    [InlineData("2027-2026")]
    [InlineData("2026-2026")]
    public async Task Year_second_must_be_first_plus_one(string year)
    {
        var result = await _terms.AddTermAsync(year, Semester.Guz, UserRole.Admin);

        Assert.Equal(TermActionStatus.Invalid, result.Status);
        Assert.Contains("bir fazla", result.Message);
    }

    [Fact]
    public void Year_options_run_from_2025_2026_to_2039_2040_and_are_all_valid()
    {
        var options = TermService.YearOptions;

        Assert.Equal(15, options.Count);
        Assert.Equal("2025-2026", options[0]);
        Assert.Equal("2039-2040", options[^1]);
        Assert.All(options, o => Assert.Null(TermService.ValidateYear(o)));
        Assert.Equal(options.Count, options.Distinct().Count());
    }

    [Fact]
    public async Task Existing_year_and_semester_still_rejected_with_same_message()
    {
        var result = await _terms.AddTermAsync("2026-2027", Semester.Guz, UserRole.Admin);

        Assert.Equal(TermActionStatus.Invalid, result.Status);
        Assert.Equal("2026-2027 Güz dönemi zaten kayıtlı.", result.Message);
    }

    [Fact]
    public async Task Instructor_cannot_manage_terms()
    {
        Assert.Equal(TermActionStatus.Forbidden, (await _terms.AddTermAsync("2027-2028", Semester.Guz, UserRole.OgretimUyesi)).Status);
        Assert.Equal(TermActionStatus.Forbidden, (await _terms.SetActiveAsync(_oldTerm.Id, UserRole.OgretimUyesi)).Status);
        Assert.Equal(TermActionStatus.Forbidden, (await _terms.CopyCoursesAsync(_oldTerm.Id, _newTerm.Id, ActorOf(UserRole.OgretimUyesi), UserRole.OgretimUyesi)).Status);
        Assert.Null(await _terms.GetTermsAsync(_instructor.Id, UserRole.OgretimUyesi));
    }

    [Fact]
    public async Task Term_list_shows_course_count()
    {
        var rows = (await _terms.GetTermsAsync(0, UserRole.Admin))!;

        Assert.Equal("2026-2027 Güz", rows[0].Name);
        Assert.Equal(2, rows.Single(r => r.Id == _oldTerm.Id).CourseCount);
    }

    // ---------- Dersleri Aktar ----------

    [Fact]
    public async Task Copy_courses_copies_outcomes_and_instructors_but_not_exams()
    {
        var result = await _terms.CopyCoursesAsync(_oldTerm.Id, _newTerm.Id, ActorOf(UserRole.BolumBaskani), UserRole.BolumBaskani);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(2, result.Copied.Count);
        Assert.Empty(result.Skipped);

        var copy = await _db.Courses.AsNoTracking().Include(c => c.CourseInstructors)
            .SingleAsync(c => c.AcademicTermId == _newTerm.Id && c.Code == "3301767");
        Assert.Equal(("Bulut Bilişim", 4, EducationType.Normal), (copy.Name, copy.ClassLevel, copy.EducationType));
        Assert.Equal(new[] { _instructor.Id, _instructor2.Id }.Order(), copy.CourseInstructors.Select(ci => ci.UserId).Order());

        var outcomes = await _db.LearningOutcomes.AsNoTracking().Where(o => o.CourseId == copy.Id).OrderBy(o => o.OrderNo).ToListAsync();
        Assert.Equal(["Birinci çıktı", "İkinci çıktı"], outcomes.Select(o => o.Text));
        // Eski dersin çıktıları yerinde kalır (kopya, taşıma değil)
        Assert.Equal(2, await _db.LearningOutcomes.CountAsync(o => o.CourseId == _oldCourse.Id));

        // Sınavlar kopyalanmaz
        Assert.False(await _db.Exams.AnyAsync(e => e.Course.AcademicTermId == _newTerm.Id));
        Assert.Equal(1, await _db.Exams.CountAsync());
    }

    [Fact]
    public async Task Copy_courses_skips_existing_and_reports()
    {
        await _terms.CopyCoursesAsync(_oldTerm.Id, _newTerm.Id, ActorOf(UserRole.Admin), UserRole.Admin);

        var again = await _terms.CopyCoursesAsync(_oldTerm.Id, _newTerm.Id, ActorOf(UserRole.Admin), UserRole.Admin);

        Assert.True(again.Ok);
        Assert.Empty(again.Copied);
        Assert.Equal(2, again.Skipped.Count);
        Assert.Contains("3301767 Bulut Bilişim", again.Skipped);
        Assert.Equal(2, await _db.Courses.CountAsync(c => c.AcademicTermId == _newTerm.Id));
    }

    [Fact]
    public async Task Copy_to_same_term_is_rejected()
    {
        Assert.Equal(TermActionStatus.Invalid, (await _terms.CopyCoursesAsync(_oldTerm.Id, _oldTerm.Id, ActorOf(UserRole.Admin), UserRole.Admin)).Status);
    }

    [Fact]
    public async Task Copy_to_same_term_gives_message_and_changes_nothing()
    {
        var before = await _db.Courses.CountAsync();

        var result = await _terms.CopyCoursesAsync(_newTerm.Id, _newTerm.Id, ActorOf(UserRole.BolumBaskani), UserRole.BolumBaskani);

        Assert.False(result.Ok);
        Assert.Equal("Kaynak ve hedef dönem aynı olamaz.", result.Message);
        Assert.Empty(result.Copied);
        Assert.Equal(before, await _db.Courses.CountAsync());
    }

    // ---------- Dersin eğitmenleri ----------

    [Fact]
    public async Task Head_replaces_instructors()
    {
        var result = await _courses.SetCourseInstructorsAsync(_oldCourse.Id, [_instructor2.Id, _head.Id], ActorOf(UserRole.BolumBaskani), UserRole.BolumBaskani);

        Assert.True(result.Ok);
        var ids = await _db.CourseInstructors.Where(ci => ci.CourseId == _oldCourse.Id).Select(ci => ci.UserId).ToListAsync();
        Assert.Equal(new[] { _instructor2.Id, _head.Id }.Order(), ids.Order());
    }

    [Fact]
    public async Task At_least_one_instructor_must_remain()
    {
        var result = await _courses.SetCourseInstructorsAsync(_oldCourse.Id, [], ActorOf(UserRole.Admin), UserRole.Admin);

        Assert.Equal(InstructorUpdateStatus.Invalid, result.Status);
        Assert.Equal(2, await _db.CourseInstructors.CountAsync(ci => ci.CourseId == _oldCourse.Id));
    }

    [Fact]
    public async Task Instructor_cannot_change_instructors_but_can_see_them()
    {
        var result = await _courses.SetCourseInstructorsAsync(_oldCourse.Id, [_instructor.Id], ActorOf(UserRole.OgretimUyesi), UserRole.OgretimUyesi);
        var seen = await _courses.GetCourseInstructorsAsync(_oldCourse.Id, _instructor.Id, UserRole.OgretimUyesi);

        Assert.Equal(InstructorUpdateStatus.Forbidden, result.Status);
        Assert.Equal(2, seen.Count);
    }

    [Fact]
    public async Task Inactive_or_admin_user_cannot_be_added_as_instructor()
    {
        var passive = NewUser("pasif", "9", UserRole.OgretimUyesi);
        passive.IsActive = false;
        var dean = NewUser("dekan", "8", UserRole.Admin);
        _db.Users.AddRange(passive, dean);
        await _db.SaveChangesAsync();

        Assert.Equal(InstructorUpdateStatus.Invalid,
            (await _courses.SetCourseInstructorsAsync(_oldCourse.Id, [_instructor.Id, passive.Id], ActorOf(UserRole.Admin), UserRole.Admin)).Status);
        Assert.Equal(InstructorUpdateStatus.Invalid,
            (await _courses.SetCourseInstructorsAsync(_oldCourse.Id, [dean.Id], ActorOf(UserRole.Admin), UserRole.Admin)).Status);
    }

    // ---------- Derslerim: dönem seçici ----------

    [Fact]
    public async Task Term_courses_list_selected_term_and_marks_closed_as_read_only()
    {
        var active = await _courses.GetTermCoursesAsync(null, _instructor.Id, UserRole.OgretimUyesi);
        var past = await _courses.GetTermCoursesAsync(_oldTerm.Id, _instructor.Id, UserRole.OgretimUyesi);

        Assert.Empty(active);
        Assert.Equal(2, past.Count);
        Assert.All(past, c => Assert.True(c.IsReadOnly));
        Assert.All(past, c => Assert.Equal("2025-2026 Bahar", c.TermName));
    }

    // ---------- Bölüm yetkileri (Görev 21) ----------

    [Fact]
    public async Task Head_cannot_add_term_or_set_active_but_dean_can()
    {
        Assert.Equal(TermActionStatus.Forbidden, (await _terms.AddTermAsync("2027-2028", Semester.Guz, UserRole.BolumBaskani)).Status);
        Assert.Equal(TermActionStatus.Forbidden, (await _terms.SetActiveAsync(_oldTerm.Id, UserRole.BolumBaskani)).Status);
        Assert.True((await _db.AcademicTerms.AsNoTracking().SingleAsync(t => t.Id == _newTerm.Id)).IsActive);

        Assert.True((await _terms.AddTermAsync("2027-2028", Semester.Guz, UserRole.Admin)).Ok);
        Assert.True((await _terms.SetActiveAsync(_oldTerm.Id, UserRole.Admin)).Ok);
        // Başkan dönem listesini görmeye devam eder
        Assert.NotNull(await _terms.GetTermsAsync(_head.Id, UserRole.BolumBaskani));
    }

    [Fact]
    public async Task Course_count_is_department_scoped_for_head_and_total_for_dean()
    {
        // Eski dönemde BM: 2 ders, EEM: 1 ders
        await AddOtherDepartmentAsync();

        var byHead = (await _terms.GetTermsAsync(_head.Id, UserRole.BolumBaskani))!;
        var byDean = (await _terms.GetTermsAsync(0, UserRole.Admin))!;

        Assert.Equal(2, byHead.Single(t => t.Id == _oldTerm.Id).CourseCount);
        Assert.Equal(3, byDean.Single(t => t.Id == _oldTerm.Id).CourseCount);
        // Sayı, başkanın Dersler listesiyle aynıdır
        Assert.Equal(byHead.Single(t => t.Id == _oldTerm.Id).CourseCount,
            (await _courses.GetTermCourseRowsAsync(_oldTerm.Id, _head.Id, UserRole.BolumBaskani)).Count);
    }

    [Fact]
    public async Task Head_copies_only_own_department_courses_dean_copies_all()
    {
        await AddOtherDepartmentAsync();

        var byHead = await _terms.CopyCoursesAsync(_oldTerm.Id, _newTerm.Id, _head.Id, UserRole.BolumBaskani);
        Assert.True(byHead.Ok, byHead.Message);
        Assert.Equal(2, byHead.Copied.Count);
        Assert.DoesNotContain(byHead.Copied, c => c.Contains("Devre Analizi"));
        Assert.All(await _db.Courses.Where(c => c.AcademicTermId == _newTerm.Id).ToListAsync(),
            c => Assert.Equal(_department.Id, c.DepartmentId));

        var byDean = await _terms.CopyCoursesAsync(_oldTerm.Id, _newTerm.Id, 0, UserRole.Admin);
        Assert.Equal(["3302101 Devre Analizi"], byDean.Copied);
        Assert.Equal(_otherDepartment.Id, (await _db.Courses.SingleAsync(c => c.AcademicTermId == _newTerm.Id && c.Code == "3302101")).DepartmentId);
    }

    [Fact]
    public async Task Head_cannot_manage_instructors_of_other_department_course()
    {
        var (_, foreignInstructor, foreignCourse) = await AddOtherDepartmentAsync();

        Assert.Equal(InstructorUpdateStatus.Forbidden,
            (await _courses.SetCourseInstructorsAsync(foreignCourse.Id, [_instructor.Id], _head.Id, UserRole.BolumBaskani)).Status);
        Assert.Empty(await _courses.GetAssignableInstructorsAsync(foreignCourse.Id, _head.Id, UserRole.BolumBaskani));
        Assert.DoesNotContain(await _courses.GetTermCourseRowsAsync(_oldTerm.Id, _head.Id, UserRole.BolumBaskani),
            r => r.Id == foreignCourse.Id);
        // Başkan kendi dersine başka bölümden hoca atayamaz
        Assert.Equal(InstructorUpdateStatus.Invalid,
            (await _courses.SetCourseInstructorsAsync(_oldCourse.Id, [_instructor.Id, foreignInstructor.Id], _head.Id, UserRole.BolumBaskani)).Status);
        // Dekanlık tüm bölümlerin derslerini görür
        Assert.Equal(3, (await _courses.GetTermCourseRowsAsync(_oldTerm.Id, 0, UserRole.Admin)).Count);
    }

    [Fact]
    public async Task Head_sees_only_own_department_courses_and_cannot_open_other()
    {
        var (_, _, foreignCourse) = await AddOtherDepartmentAsync();

        var visible = await _courses.GetTermCoursesAsync(_oldTerm.Id, _head.Id, UserRole.BolumBaskani);
        Assert.Equal(2, visible.Count);
        Assert.DoesNotContain(visible, c => c.Id == foreignCourse.Id);
        Assert.Equal(CourseAccessStatus.Forbidden, (await _courses.GetCourseForUserAsync(foreignCourse.Id, _head.Id, UserRole.BolumBaskani)).Status);
        Assert.Equal(CourseAccessStatus.Allowed, (await _courses.GetCourseForUserAsync(_oldCourse.Id, _head.Id, UserRole.BolumBaskani)).Status);
    }

    [Fact]
    public async Task Former_head_loses_department_access_immediately()
    {
        // Rol cookie'de hâlâ "BolumBaskani" olsa da başkanlık veritabanından okunur
        _department.HeadUserId = _instructor2.Id;
        await _db.SaveChangesAsync();

        Assert.Equal(CourseAccessStatus.Forbidden, (await _courses.GetCourseForUserAsync(_oldCourse.Id, _head.Id, UserRole.BolumBaskani)).Status);
        Assert.Empty(await _courses.GetTermCoursesAsync(_oldTerm.Id, _head.Id, UserRole.BolumBaskani));
    }
}
