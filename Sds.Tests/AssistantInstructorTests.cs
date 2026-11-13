using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Yardımcı öğretim elemanı (Görev 21-B): ders bazında atanır, sınav işlemlerini yapar, kaldırılınca erişemez.</summary>
public sealed class AssistantInstructorTests : IDisposable
{
    private const UserRole Instructor = UserRole.OgretimUyesi;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly CourseService _courses;
    private readonly ExamService _exams;
    private readonly TermService _terms;
    private readonly AcademicTerm _activeTerm;
    private readonly AcademicTerm _closedTerm;
    private readonly Department _bm;
    private readonly User _head;
    private readonly User _owner;
    private readonly User _assistant;
    private readonly User _colleague;
    private readonly User _foreign;
    private readonly User _foreignHead;
    private readonly Course _course;
    private readonly Course _closedCourse;
    private readonly int _examId;

    public AssistantInstructorTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _courses = new CourseService(_db);
        _exams = new ExamService(_db, _courses);
        _terms = new TermService(_db);

        _activeTerm = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        _closedTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar, IsActive = false };
        _bm = TestDepartments.New();
        var eem = TestDepartments.New("Elektrik-Elektronik Mühendisliği", "EEM", _bm.Faculty);
        _head = NewUser("myildirim", "10002", UserRole.BolumBaskani, _bm);
        _owner = NewUser("saydogan", "10003", Instructor, _bm);
        _assistant = NewUser("myalin", "10009", Instructor, _bm);
        _colleague = NewUser("ekaratas", "10004", Instructor, _bm);
        _foreign = NewUser("coz", "10008", Instructor, eem);
        _foreignHead = NewUser("akurt", "10007", UserRole.BolumBaskani, eem);

        _course = NewCourse(_activeTerm, "3301767", "Bulut Bilişim");
        _closedCourse = NewCourse(_closedTerm, "3301767", "Bulut Bilişim");
        var exam = new Exam { Course = _course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(_head, _owner, _assistant, _colleague, _foreign, _foreignHead, exam, _closedCourse);
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, _bm, _head);
        TestDepartments.MakeHead(_db, eem, _foreignHead);
        _examId = exam.Id;
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static User NewUser(string name, string number, UserRole role, Department department) => new()
    {
        Email = $"{name}@selcuk.edu.tr", FullName = name, EmployeeNumber = number, Role = role, PasswordHash = "x", Department = department
    };

    private Course NewCourse(AcademicTerm term, string code, string name)
    {
        var course = new Course { Code = code, Name = name, AcademicTerm = term, Department = _bm, EducationType = EducationType.Normal, ClassLevel = 4 };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = _owner, Role = InstructorRole.Sorumlu });
        return course;
    }

    // ---------- Kabul kriteri 2 ----------

    [Fact]
    public async Task Added_assistant_can_do_exam_work_and_loses_access_when_removed()
    {
        // Atanmadan önce erişim yok
        Assert.Equal(CourseAccessStatus.Forbidden, (await _exams.GetExamForEditAsync(_examId, _assistant.Id, Instructor)).Status);

        var added = await _courses.AddAssistantAsync(_course.Id, _assistant.Id, _owner.Id, Instructor);
        Assert.True(added.Ok, added.Error);

        // Sorumlu ile aynı sınav işlemleri: sınavı düzenleme, sihirbaz adımı, yeni sınav oluşturma
        Assert.Equal(CourseAccessStatus.Allowed, (await _exams.GetExamForEditAsync(_examId, _assistant.Id, Instructor)).Status);
        Assert.True(await _exams.SaveCurrentStepAsync(_examId, 2, _assistant.Id, Instructor));
        Assert.Equal(CreateExamStatus.Created, (await _exams.CreateExamAsync(_course.Id, ExamType.Final, ExamFormat.CoktanSecmeli, _assistant.Id, Instructor)).Status);
        var summary = (await _courses.GetCourseForUserAsync(_course.Id, _assistant.Id, Instructor)).Course!;
        Assert.True(summary.IsAssistant);
        Assert.True(Assert.Single(await _courses.GetTermCoursesAsync(null, _assistant.Id, Instructor)).IsAssistant);
        Assert.False((await _courses.GetCourseForUserAsync(_course.Id, _owner.Id, Instructor)).Course!.IsAssistant);

        var removed = await _courses.RemoveAssistantAsync(_course.Id, _assistant.Id, _owner.Id, Instructor);
        Assert.True(removed.Ok, removed.Error);

        Assert.Equal(CourseAccessStatus.Forbidden, (await _exams.GetExamForEditAsync(_examId, _assistant.Id, Instructor)).Status);
        Assert.False(await _exams.SaveCurrentStepAsync(_examId, 3, _assistant.Id, Instructor));
        Assert.Empty(await _courses.GetTermCoursesAsync(null, _assistant.Id, Instructor));
    }

    [Fact]
    public async Task Assistant_cannot_add_or_remove_assistants()
    {
        await _courses.AddAssistantAsync(_course.Id, _assistant.Id, _owner.Id, Instructor);

        Assert.False(await _courses.CanManageAssistantsAsync(_course.Id, _assistant.Id, Instructor));
        Assert.Equal(InstructorUpdateStatus.Forbidden, (await _courses.AddAssistantAsync(_course.Id, _colleague.Id, _assistant.Id, Instructor)).Status);
        Assert.Equal(InstructorUpdateStatus.Forbidden, (await _courses.RemoveAssistantAsync(_course.Id, _assistant.Id, _assistant.Id, Instructor)).Status);
        Assert.Empty(await _courses.GetAssistantCandidatesAsync(_course.Id, _assistant.Id, Instructor));
        Assert.False(await _db.CourseInstructors.AnyAsync(ci => ci.UserId == _colleague.Id));
    }

    [Fact]
    public async Task Assistant_cannot_change_department_settings()
    {
        await _courses.AddAssistantAsync(_course.Id, _assistant.Id, _owner.Id, Instructor);

        // Yardımcılık global rol değildir: rolü Öğretim Üyesi kalır, eğitmen/dönem/notlandırma yönetemez
        Assert.Equal(UserRole.OgretimUyesi, (await _db.Users.AsNoTracking().SingleAsync(u => u.Id == _assistant.Id)).Role);
        Assert.Equal(InstructorUpdateStatus.Forbidden, (await _courses.SetCourseInstructorsAsync(_course.Id, [_assistant.Id], _assistant.Id, Instructor)).Status);
        Assert.Equal(GradingRuleStatus.Forbidden, (await new GradingRuleService(_db).SaveRuleAsync(_activeTerm.Id, GradeRules.Default, Instructor)).Status);
    }

    [Fact]
    public async Task Closed_term_assignment_is_refused()
    {
        var link = new CourseInstructor { CourseId = _closedCourse.Id, UserId = _colleague.Id, Role = InstructorRole.Yardimci };
        _db.CourseInstructors.Add(link);
        await _db.SaveChangesAsync();

        var add = await _courses.AddAssistantAsync(_closedCourse.Id, _assistant.Id, _owner.Id, Instructor);
        var remove = await _courses.RemoveAssistantAsync(_closedCourse.Id, _colleague.Id, _owner.Id, Instructor);

        Assert.Equal(InstructorUpdateStatus.TermClosed, add.Status);
        Assert.Equal(InstructorUpdateStatus.TermClosed, remove.Status);
        Assert.Equal(1, await _db.CourseInstructors.CountAsync(ci => ci.CourseId == _closedCourse.Id && ci.Role == InstructorRole.Yardimci));
    }

    // ---------- Kim atayabilir, kim atanabilir ----------

    [Fact]
    public async Task Only_responsible_can_assign_department_heads_cannot()
    {
        // Görev 23-D (Yönerge Bölüm 2): yardımcıyı dersin öğretim elemanı atar; bölüm başkanı (kendi bölümü dahil) ve Dekanlık atayamaz
        Assert.Equal(InstructorUpdateStatus.Forbidden, (await _courses.AddAssistantAsync(_course.Id, _assistant.Id, _foreignHead.Id, UserRole.BolumBaskani)).Status);
        Assert.Equal(InstructorUpdateStatus.Forbidden, (await _courses.AddAssistantAsync(_course.Id, _assistant.Id, _head.Id, UserRole.BolumBaskani)).Status);
        Assert.Equal(InstructorUpdateStatus.Forbidden, (await _courses.AddAssistantAsync(_course.Id, _assistant.Id, 0, UserRole.Admin)).Status);

        var result = await _courses.AddAssistantAsync(_course.Id, _assistant.Id, _owner.Id, Instructor);
        Assert.True(result.Ok, result.Error);
        Assert.Equal(InstructorRole.Yardimci, (await _db.CourseInstructors.SingleAsync(ci => ci.UserId == _assistant.Id)).Role);
    }

    [Fact]
    public async Task Assistant_must_be_active_member_of_course_department()
    {
        Assert.Equal(InstructorUpdateStatus.Invalid, (await _courses.AddAssistantAsync(_course.Id, _foreign.Id, _owner.Id, Instructor)).Status);
        Assert.Equal(InstructorUpdateStatus.Invalid, (await _courses.AddAssistantAsync(_course.Id, _owner.Id, _owner.Id, Instructor)).Status);

        _assistant.IsActive = false;
        await _db.SaveChangesAsync();
        Assert.Equal(InstructorUpdateStatus.Invalid, (await _courses.AddAssistantAsync(_course.Id, _assistant.Id, _owner.Id, Instructor)).Status);

        var candidates = await _courses.GetAssistantCandidatesAsync(_course.Id, _owner.Id, Instructor);
        Assert.Equal(new[] { _colleague.Id, _head.Id }.Order(), candidates.Select(c => c.Id).Order());
    }

    [Fact]
    public async Task Responsible_cannot_be_removed_as_assistant()
    {
        var result = await _courses.RemoveAssistantAsync(_course.Id, _owner.Id, _owner.Id, Instructor);

        Assert.Equal(InstructorUpdateStatus.NotFound, result.Status);
        Assert.True(await _db.CourseInstructors.AnyAsync(ci => ci.UserId == _owner.Id && ci.CourseId == _course.Id));
    }

    // ---------- Sorumlu listesi ve ders aktarımı ----------

    [Fact]
    public async Task Editing_responsible_instructors_keeps_assistants()
    {
        await _courses.AddAssistantAsync(_course.Id, _assistant.Id, _owner.Id, Instructor);

        var result = await _courses.SetCourseInstructorsAsync(_course.Id, [_owner.Id, _colleague.Id], _head.Id, UserRole.BolumBaskani);

        Assert.True(result.Ok, result.Error);
        var links = await _db.CourseInstructors.AsNoTracking().Where(ci => ci.CourseId == _course.Id).ToListAsync();
        Assert.Equal(InstructorRole.Yardimci, links.Single(l => l.UserId == _assistant.Id).Role);
        Assert.Equal(2, links.Count(l => l.Role == InstructorRole.Sorumlu));
        var info = await _courses.GetCourseInstructorsAsync(_course.Id, _owner.Id, Instructor);
        Assert.True(info.Single(i => i.UserId == _assistant.Id).IsAssistant);
    }

    [Fact]
    public async Task Course_transfer_does_not_copy_assistants()
    {
        var link = new CourseInstructor { CourseId = _closedCourse.Id, UserId = _assistant.Id, Role = InstructorRole.Yardimci };
        _db.CourseInstructors.Add(link);
        await _db.SaveChangesAsync();
        var newTerm = new AcademicTerm { Year = "2027-2028", Semester = Semester.Guz };
        _db.AcademicTerms.Add(newTerm);
        await _db.SaveChangesAsync();

        var result = await _terms.CopyCoursesAsync(_closedTerm.Id, newTerm.Id, 0, UserRole.Admin);

        Assert.True(result.Ok, result.Message);
        var copied = await _db.CourseInstructors.AsNoTracking().Where(ci => ci.Course.AcademicTermId == newTerm.Id).ToListAsync();
        Assert.Equal(_owner.Id, Assert.Single(copied).UserId);
        Assert.Equal(InstructorRole.Sorumlu, copied[0].Role);
    }
}
