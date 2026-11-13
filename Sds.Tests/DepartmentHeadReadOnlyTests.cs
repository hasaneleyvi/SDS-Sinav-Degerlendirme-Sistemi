using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 23-D (Yönerge Bölüm 2, kabul kriteri 1): bölüm başkanı ve Dekanlık, eğitmeni (sorumlu/yardımcı) OLMADIKLARI
/// derste sadece görüntüler; sınav oluşturma, düzenleme, puanlama, yardımcı atama ve plan değiştirme sunucuda reddedilir.
/// Başkan kendi dersinde (sorumlu) her şeyi yapar.
/// </summary>
public sealed class DepartmentHeadReadOnlyTests : IDisposable
{
    private const UserRole Instructor = UserRole.OgretimUyesi;
    private const UserRole Head = UserRole.BolumBaskani;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly CourseService _courses;
    private readonly ExamService _exams;
    private readonly AssessmentPlanService _plans;
    private readonly User _head;
    private readonly User _owner;
    private readonly User _assistant;
    private readonly User _candidate;
    private readonly User _dean;
    private readonly Course _othersCourse;   // Veri Bilimi: sorumlu ekaratas, yardımcı myalin
    private readonly Course _headsCourse;    // Büyük Veri Analitiği: sorumlu başkan
    private readonly int _draftId;
    private readonly int _completedId;

    public DepartmentHeadReadOnlyTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _courses = new CourseService(_db);
        _exams = new ExamService(_db, _courses);
        _plans = new AssessmentPlanService(_db, _courses);

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var bm = TestDepartments.New();
        _head = NewUser("myildirim", "10002", Head, bm);
        _owner = NewUser("ekaratas", "10004", Instructor, bm);
        _assistant = NewUser("myalin", "10009", Instructor, bm);
        _candidate = NewUser("saydogan", "10003", Instructor, bm);
        _dean = NewUser("hkaplan", "10001", UserRole.Admin, null);

        _othersCourse = NewCourse(term, bm, "3301753", "Veri Bilimi", _owner);
        _othersCourse.CourseInstructors.Add(new CourseInstructor { Course = _othersCourse, User = _assistant, Role = InstructorRole.Yardimci });
        _headsCourse = NewCourse(term, bm, "3301778", "Büyük Veri Analitiği", _head);
        var draft = new Exam { Course = _othersCourse, ExamType = ExamType.Vize, Format = ExamFormat.AcikUcLu };
        var completed = new Exam { Course = _othersCourse, ExamType = ExamType.Final, Format = ExamFormat.AcikUcLu, Status = ExamStatus.Tamamlandi };
        _db.AddRange(_head, _owner, _assistant, _candidate, _dean, _othersCourse, _headsCourse, draft, completed);
        _db.GradingRules.Add(GradingRuleService.CreateRule(term, GradeRules.Default));
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, bm, _head);
        (_draftId, _completedId) = (draft.Id, completed.Id);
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

    private static Course NewCourse(AcademicTerm term, Department department, string code, string name, User responsible)
    {
        var course = new Course { Code = code, Name = name, AcademicTerm = term, Department = department, EducationType = EducationType.Normal, ClassLevel = 4 };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = responsible, Role = InstructorRole.Sorumlu });
        return course;
    }

    // ---------- Başkasının dersi: sadece görüntüleme ----------

    [Fact]
    public async Task Head_can_view_others_course_exams_and_history()
    {
        var course = await _courses.GetCourseForUserAsync(_othersCourse.Id, _head.Id, Head);
        Assert.Equal(CourseAccessStatus.Allowed, course.Status);
        Assert.False(course.Course!.IsOwnCourse);
        Assert.False(CourseService.CanEdit(course.Course));

        Assert.Equal(2, (await _exams.GetExamsAsync(_othersCourse.Id, _head.Id, Head)).Count);
        Assert.Equal(CourseAccessStatus.Allowed, (await _exams.GetExamForUserAsync(_completedId, _head.Id, Head)).Status);
        Assert.True((await new ScoringService(_db, _exams).GetScoresAsync(_completedId, _head.Id, Head)).Ok);

        // Not Değişiklik Geçmişi: görür ama Geri Al yok
        var history = await new GradeHistoryService(_db, _exams).GetHistoryAsync(_completedId, null, _head.Id, Head);
        Assert.True(history.Ok);
        Assert.False(history.CanEdit);

        // Plan: görür, değiştiremez
        var plan = await _plans.GetCoursePlanAsync(_othersCourse.Id, _head.Id, Head);
        Assert.True(plan.Ok);
        Assert.False(plan.CanEdit);
    }

    [Fact]
    public async Task Head_cannot_create_or_edit_exams_in_others_course()
    {
        Assert.Equal(CourseAccessStatus.Forbidden, (await _courses.GetCourseForEditAsync(_othersCourse.Id, _head.Id, Head)).Status);
        Assert.Equal(CourseAccessStatus.Forbidden, (await _exams.GetExamForEditAsync(_draftId, _head.Id, Head)).Status);
        Assert.Equal(CreateExamStatus.Forbidden,
            (await _exams.CreateExamAsync(_othersCourse.Id, ExamType.Butunleme, ExamFormat.AcikUcLu, _head.Id, Head)).Status);
        Assert.False(await _exams.SaveCurrentStepAsync(_draftId, 3, _head.Id, Head));
        Assert.Equal(DeleteExamStatus.Forbidden, await _exams.DeleteExamAsync(_draftId, "x", _head.Id, Head));

        // Sihirbaz adımları da ForEdit üzerinden reddedilir (örnek: açık uçlu soru ayarları, puanlama)
        var openEnded = new OpenEndedExamService(_db, _exams, new ClassListReader());
        Assert.False((await openEnded.SaveQuestionsAsync(_draftId, 100, [50, 50], _head.Id, Head)).Ok);
        Assert.False((await new ScoringService(_db, _exams).ScoreExamAsync(_draftId, _head.Id, Head)).Ok);

        _db.ChangeTracker.Clear();
        Assert.Equal(2, await _db.Exams.CountAsync());
        Assert.False(await _db.ExamQuestions.AnyAsync());
        Assert.Equal(1, (await _db.Exams.SingleAsync(e => e.Id == _draftId)).CurrentStep);
    }

    [Fact]
    public async Task Head_cannot_assign_or_remove_assistant_or_change_plan_in_others_course()
    {
        Assert.False(await _courses.CanManageAssistantsAsync(_othersCourse.Id, _head.Id, Head));
        Assert.Empty(await _courses.GetAssistantCandidatesAsync(_othersCourse.Id, _head.Id, Head));
        Assert.Equal(InstructorUpdateStatus.Forbidden, (await _courses.AddAssistantAsync(_othersCourse.Id, _candidate.Id, _head.Id, Head)).Status);
        Assert.Equal(InstructorUpdateStatus.Forbidden, (await _courses.RemoveAssistantAsync(_othersCourse.Id, _assistant.Id, _head.Id, Head)).Status);
        Assert.Equal(CoursePlanStatus.Forbidden,
            (await _plans.SaveCoursePlanAsync(_othersCourse.Id, [new(ExamType.Final, 1, 100)], _head.Id, Head)).Status);

        _db.ChangeTracker.Clear();
        Assert.Equal(2, await _db.CourseInstructors.CountAsync(ci => ci.CourseId == _othersCourse.Id));
        Assert.False(await _db.CoursePlanItems.AnyAsync());
    }

    [Fact]
    public async Task Head_still_assigns_responsible_instructors_in_department()
    {
        // Yönerge: bölüm başkanı derslere öğretim elemanı atar ("Eğitmenleri Düzenle" kalır)
        var result = await _courses.SetCourseInstructorsAsync(_othersCourse.Id, [_owner.Id, _candidate.Id], _head.Id, Head);
        Assert.True(result.Ok, result.Error);
    }

    // ---------- Başkanın kendi dersi: her şey ----------

    [Fact]
    public async Task Head_can_do_everything_in_own_course()
    {
        Assert.Equal(CourseAccessStatus.Allowed, (await _courses.GetCourseForEditAsync(_headsCourse.Id, _head.Id, Head)).Status);
        var created = await _exams.CreateExamAsync(_headsCourse.Id, ExamType.Vize, ExamFormat.AcikUcLu, _head.Id, Head);
        Assert.Equal(CreateExamStatus.Created, created.Status);
        Assert.Equal(CourseAccessStatus.Allowed, (await _exams.GetExamForEditAsync(created.Exam!.Id, _head.Id, Head)).Status);
        Assert.True(await _courses.CanManageAssistantsAsync(_headsCourse.Id, _head.Id, Head));
        Assert.True((await _courses.AddAssistantAsync(_headsCourse.Id, _candidate.Id, _head.Id, Head)).Ok);
        Assert.True((await _plans.SaveCoursePlanAsync(_headsCourse.Id, [new(ExamType.Vize, 1, 50), new(ExamType.Final, 1, 50)], _head.Id, Head)).Ok);
    }

    // ---------- Dersin eğitmenleri etkilenmez ----------

    [Fact]
    public async Task Responsible_and_assistant_keep_edit_rights()
    {
        Assert.Equal(CourseAccessStatus.Allowed, (await _exams.GetExamForEditAsync(_draftId, _owner.Id, Instructor)).Status);
        Assert.Equal(CourseAccessStatus.Allowed, (await _exams.GetExamForEditAsync(_draftId, _assistant.Id, Instructor)).Status);
        Assert.True(await _courses.CanManageAssistantsAsync(_othersCourse.Id, _owner.Id, Instructor));
        Assert.False(await _courses.CanManageAssistantsAsync(_othersCourse.Id, _assistant.Id, Instructor));   // yardımcı atayamaz
        var history = await new GradeHistoryService(_db, _exams).GetHistoryAsync(_completedId, null, _assistant.Id, Instructor);
        Assert.True(history.CanEdit);
    }

    // ---------- Dekanlık: sadece görüntüleme ----------

    [Fact]
    public async Task Dean_is_read_only()
    {
        Assert.NotEqual(CourseAccessStatus.Allowed, (await _courses.GetCourseForEditAsync(_othersCourse.Id, _dean.Id, UserRole.Admin)).Status);
        Assert.NotEqual(CourseAccessStatus.Allowed, (await _exams.GetExamForEditAsync(_draftId, _dean.Id, UserRole.Admin)).Status);
        Assert.Equal(CreateExamStatus.Forbidden,
            (await _exams.CreateExamAsync(_othersCourse.Id, ExamType.Butunleme, ExamFormat.AcikUcLu, _dean.Id, UserRole.Admin)).Status);
        Assert.False(await _courses.CanManageAssistantsAsync(_othersCourse.Id, _dean.Id, UserRole.Admin));
        Assert.Equal(InstructorUpdateStatus.Forbidden, (await _courses.AddAssistantAsync(_othersCourse.Id, _candidate.Id, _dean.Id, UserRole.Admin)).Status);
        Assert.Equal(CoursePlanStatus.Forbidden,
            (await _plans.SaveCoursePlanAsync(_othersCourse.Id, [new(ExamType.Final, 1, 100)], _dean.Id, UserRole.Admin)).Status);

        // Not geçmişini (İşlem Kayıtları'ndan) görür, Geri Al yok
        var history = await new GradeHistoryService(_db, _exams).GetHistoryAsync(_completedId, null, _dean.Id, UserRole.Admin);
        Assert.True(history.Ok);
        Assert.False(history.CanEdit);
    }
}
