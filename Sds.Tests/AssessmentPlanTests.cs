using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Değerlendirme planı kuralları (saf): doğrulama, Bütünleme kuralı, eksik bileşenler, plandan silinemeyen satırlar.</summary>
public class AssessmentPlanRulesTests
{
    private static PlanComponent P(ExamType type, int weight, int sequence = 1) => new(type, sequence, weight);

    public static TheoryData<PlanComponent[]> ValidPlans => new()
    {
        { [P(ExamType.Vize, 40), P(ExamType.Final, 60)] },
        { [P(ExamType.Final, 100)] },                                           // tek final
        { [P(ExamType.Proje, 100)] },                                           // proje ağırlıklı
        { [P(ExamType.Proje, 60), P(ExamType.Final, 40)] },
        { [P(ExamType.Vize, 30), P(ExamType.KisaSinav, 10), P(ExamType.Proje, 20), P(ExamType.Final, 40)] },
        { [P(ExamType.KisaSinav, 10), P(ExamType.KisaSinav, 10, 2), P(ExamType.Odev, 20), P(ExamType.Uygulama, 20), P(ExamType.Final, 40)] }
    };

    [Theory]
    [MemberData(nameof(ValidPlans))]
    public void Valid_plans_have_no_errors(PlanComponent[] plan) => Assert.Empty(AssessmentPlans.Validate(plan));

    [Fact]
    public void Total_must_be_100()
    {
        Assert.Contains("Ağırlıkların toplamı 100 olmalıdır (şu an 90).", AssessmentPlans.Validate([P(ExamType.Vize, 40), P(ExamType.Final, 50)]));
        Assert.NotEmpty(AssessmentPlans.Validate([P(ExamType.Vize, 50), P(ExamType.Final, 60)]));
    }

    [Fact]
    public void Makeup_cannot_be_added_to_plan() =>
        Assert.Contains(AssessmentPlans.Validate([P(ExamType.Final, 60), P(ExamType.Butunleme, 40)]), e => e.Contains("Bütünleme plana eklenemez"));

    [Fact]
    public void Invalid_rows_are_rejected()
    {
        Assert.NotEmpty(AssessmentPlans.Validate([]));                                                           // boş plan
        Assert.NotEmpty(AssessmentPlans.Validate([P(ExamType.Vize, 0), P(ExamType.Final, 100)]));                 // ağırlık 0
        Assert.NotEmpty(AssessmentPlans.Validate([P(ExamType.KisaSinav, 50), P(ExamType.KisaSinav, 50)]));        // aynı sıra no
        Assert.NotEmpty(AssessmentPlans.Validate([P(ExamType.Final, 50), P(ExamType.Final, 50, 2)]));             // iki Final
    }

    [Fact]
    public void Makeup_slot_exists_only_when_plan_has_final()
    {
        Assert.True(AssessmentPlans.AllowsSlot([P(ExamType.Final, 100)], AssessmentPlans.MakeupSlot));
        Assert.False(AssessmentPlans.AllowsSlot([P(ExamType.Proje, 100)], AssessmentPlans.MakeupSlot));
    }

    [Fact]
    public void Removing_a_row_with_an_exam_is_blocked()
    {
        ExamSlot[] exams = [new(ExamType.Proje, 1), AssessmentPlans.MakeupSlot];

        // Proje silindi ve Final silindi (Büt sınavı plansız kalır)
        var blocked = AssessmentPlans.BlockedRemovals([P(ExamType.Vize, 100)], exams);
        Assert.Equal(["Proje", "Bütünleme"], blocked.Select(s => s.Label));
        Assert.Empty(AssessmentPlans.BlockedRemovals([P(ExamType.Proje, 50), P(ExamType.Final, 50)], exams));
        Assert.StartsWith("Bu bileşenin sınavı var; önce sınavı silin.", AssessmentPlans.BlockedMessage(blocked));
    }

    [Fact]
    public void Labels_show_sequence_for_numbered_components()
    {
        Assert.Equal("Ara Sınav", ExamLabels.ExamName(ExamType.Vize, 1));
        Assert.Equal("Ara Sınav 2", ExamLabels.ExamName(ExamType.Vize, 2));
        Assert.Equal("Kısa Sınav 1", ExamLabels.ExamName(ExamType.KisaSinav, 1));
        Assert.Equal("Proje", ExamLabels.ExamName(ExamType.Proje, 1));
        Assert.Equal("AraSinav", ExamLabels.FileKey(ExamType.Vize, 1));        // Görev 35: bileşenin gerçek adı (önceden "Vize")
        Assert.Equal("KisaSinav2", ExamLabels.FileKey(ExamType.KisaSinav, 2));
        Assert.Equal(2, AssessmentPlans.NextSequence([P(ExamType.KisaSinav, 10)], ExamType.KisaSinav));
    }

    // Görev 37 (Madde 10): varsayılan planda Ara Sınav + Final, derse özel planda Final silinemez
    [Fact]
    public void Required_rows_cannot_be_removed()
    {
        Assert.True(AssessmentPlans.IsRequiredRow(P(ExamType.Vize, 40), defaultPlan: true));
        Assert.True(AssessmentPlans.IsRequiredRow(P(ExamType.Final, 60), defaultPlan: true));
        Assert.False(AssessmentPlans.IsRequiredRow(new PlanComponent(ExamType.Vize, 2, 10), defaultPlan: true));
        Assert.False(AssessmentPlans.IsRequiredRow(P(ExamType.KisaSinav, 10), defaultPlan: true));
        Assert.False(AssessmentPlans.IsRequiredRow(P(ExamType.Vize, 40), defaultPlan: false));
        Assert.True(AssessmentPlans.IsRequiredRow(P(ExamType.Final, 60), defaultPlan: false));

        Assert.Empty(AssessmentPlans.ValidateDefault(AssessmentPlans.Default.ToList()));
        Assert.Contains("Varsayılan planda Ara Sınav satırı silinemez.", AssessmentPlans.ValidateDefault([P(ExamType.Final, 100)]));
        Assert.Contains("Varsayılan planda Final satırı silinemez.", AssessmentPlans.ValidateDefault([P(ExamType.Vize, 100)]));
        Assert.Empty(AssessmentPlans.ValidateCourse([P(ExamType.Final, 100)]));   // derse özel: Ara Sınav silinebilir
        Assert.Contains("Derse özel planda Final satırı silinemez.", AssessmentPlans.ValidateCourse([P(ExamType.Vize, 100)]));
    }
}

/// <summary>
/// Ders değerlendirme planı servisi: varsayılan → derse özel → varsayılana dön, sunucu doğrulaması, sadece SORUMLU değiştirir,
/// kapalı dönem salt okunur, sınavı olan satır silinemez, işlem kaydı, plana göre sınav oluşturma, arşiv.
/// </summary>
public sealed class AssessmentPlanServiceTests : IDisposable
{
    private const UserRole Instructor = UserRole.OgretimUyesi;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly AssessmentPlanService _plans;
    private readonly ExamService _exams;
    private readonly GradingRuleService _rules;
    private readonly AcademicTerm _activeTerm;
    private readonly AcademicTerm _closedTerm;
    private readonly User _owner;
    private readonly User _assistant;
    private readonly User _head;
    private readonly Course _course;
    private readonly Course _closedCourse;

    private static readonly PlanComponent[] DataSciencePlan =
        [new(ExamType.Vize, 1, 30), new(ExamType.KisaSinav, 1, 10), new(ExamType.Proje, 1, 20), new(ExamType.Final, 1, 40)];

    public AssessmentPlanServiceTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        var courses = new CourseService(_db);
        _plans = new AssessmentPlanService(_db, courses);
        _exams = new ExamService(_db, courses);
        _rules = new GradingRuleService(_db);

        _activeTerm = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        _closedTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar, IsActive = false };
        var bm = TestDepartments.New();
        _owner = NewUser("ekaratas", "10004", Instructor, bm);
        _assistant = NewUser("myalin", "10009", Instructor, bm);
        _head = NewUser("myildirim", "10002", UserRole.BolumBaskani, bm);

        _course = NewCourse(_activeTerm, bm);
        _course.CourseInstructors.Add(new CourseInstructor { Course = _course, User = _assistant, Role = InstructorRole.Yardimci });
        _closedCourse = NewCourse(_closedTerm, bm);
        _db.AddRange(_owner, _assistant, _head, _course, _closedCourse);
        _db.GradingRules.AddRange(
            GradingRuleService.CreateRule(_activeTerm, GradeRules.Default),
            GradingRuleService.CreateRule(_closedTerm, GradeRules.Default));
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, bm, _head);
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

    private Course NewCourse(AcademicTerm term, Department department)
    {
        var course = new Course { Code = "3301753", Name = "Veri Bilimi", AcademicTerm = term, Department = department, EducationType = EducationType.Normal, ClassLevel = 4 };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = _owner, Role = InstructorRole.Sorumlu });
        return course;
    }

    private async Task<CoursePlanView> ViewAsync(User user, UserRole role = Instructor)
    {
        _db.ChangeTracker.Clear();
        return await _plans.GetCoursePlanAsync(_course.Id, user.Id, role);
    }

    private void AddExam(ExamType type, int sequence = 1, int? courseId = null)
    {
        _db.Exams.Add(new Exam { CourseId = courseId ?? _course.Id, ExamType = type, Sequence = sequence, Format = ExamFormat.AcikUcLu });
        _db.SaveChanges();
    }

    [Fact]
    public async Task Course_uses_default_plan_then_custom_then_back_to_default()
    {
        var view = await ViewAsync(_owner);
        Assert.True(view.Ok);
        Assert.False(view.IsCustom);                           // "Varsayılan plan" etiketi
        Assert.True(view.CanEdit);
        Assert.Equal(AssessmentPlans.Default, view.Plan);

        // "Derse özel plan oluştur" → düzenle → kaydet
        Assert.True((await _plans.SaveCoursePlanAsync(_course.Id, DataSciencePlan, _owner.Id, Instructor)).Ok);
        view = await ViewAsync(_owner);
        Assert.True(view.IsCustom);
        Assert.Equal(DataSciencePlan, view.Plan);
        Assert.Equal(AssessmentPlans.Default, view.DefaultPlan);

        // "Varsayılana dön": derse özel satırlar silinir
        Assert.True((await _plans.ResetToDefaultAsync(_course.Id, _owner.Id, Instructor)).Ok);
        view = await ViewAsync(_owner);
        Assert.False(view.IsCustom);
        Assert.Equal(AssessmentPlans.Default, view.Plan);
        Assert.False(await _db.CoursePlanItems.AnyAsync());
    }

    [Fact]
    public async Task Server_rejects_plan_not_totalling_100()
    {
        PlanComponent[] plan = [new(ExamType.Vize, 1, 40), new(ExamType.Final, 1, 50)];

        var result = await _plans.SaveCoursePlanAsync(_course.Id, plan, _owner.Id, Instructor);

        Assert.Equal(CoursePlanStatus.Invalid, result.Status);
        Assert.Contains("toplamı 100", result.Message);
        Assert.False(await _db.CoursePlanItems.AnyAsync());
    }

    [Fact]
    public async Task Single_final_and_project_plans_are_accepted()
    {
        Assert.True((await _plans.SaveCoursePlanAsync(_course.Id, [new(ExamType.Final, 1, 100)], _owner.Id, Instructor)).Ok);
        // Görev 37 (Madde 10): derse özel planda Final silinemez (önce "Proje %100" kabul ediliyordu)
        var withoutFinal = await _plans.SaveCoursePlanAsync(_course.Id, [new(ExamType.Proje, 1, 100)], _owner.Id, Instructor);
        Assert.Equal(CoursePlanStatus.Invalid, withoutFinal.Status);
        Assert.Contains("Final satırı silinemez", withoutFinal.Message);
        Assert.True((await _plans.SaveCoursePlanAsync(_course.Id, [new(ExamType.Proje, 1, 60), new(ExamType.Final, 1, 40)], _owner.Id, Instructor)).Ok);
        Assert.Equal([ExamType.Proje, ExamType.Final], (await ViewAsync(_owner)).Plan.Select(p => p.Component));
    }

    [Fact]
    public async Task Only_responsible_instructor_can_change_plan()
    {
        // Yardımcı ve (dersin sorumlusu olmayan) bölüm başkanı planı görür ama değiştiremez
        var assistantView = await ViewAsync(_assistant);
        Assert.True(assistantView.Ok);
        Assert.False(assistantView.CanEdit);
        var headView = await ViewAsync(_head, UserRole.BolumBaskani);
        Assert.True(headView.Ok);
        Assert.False(headView.CanEdit);

        Assert.Equal(CoursePlanStatus.Forbidden, (await _plans.SaveCoursePlanAsync(_course.Id, DataSciencePlan, _assistant.Id, Instructor)).Status);
        Assert.Equal(CoursePlanStatus.Forbidden, (await _plans.SaveCoursePlanAsync(_course.Id, DataSciencePlan, _head.Id, UserRole.BolumBaskani)).Status);
        Assert.Equal(CoursePlanStatus.Forbidden, (await _plans.ResetToDefaultAsync(_course.Id, _assistant.Id, Instructor)).Status);
        Assert.False(await _db.CoursePlanItems.AnyAsync());
    }

    [Fact]
    public async Task Closed_term_plan_is_read_only()
    {
        _db.ChangeTracker.Clear();
        var view = await _plans.GetCoursePlanAsync(_closedCourse.Id, _owner.Id, Instructor);
        Assert.True(view.Ok);
        Assert.False(view.CanEdit);

        var result = await _plans.SaveCoursePlanAsync(_closedCourse.Id, DataSciencePlan, _owner.Id, Instructor);
        Assert.Equal(CoursePlanStatus.TermClosed, result.Status);
        Assert.False(await _db.CoursePlanItems.AnyAsync());
    }

    [Fact]
    public async Task Row_with_an_exam_cannot_be_removed()
    {
        Assert.True((await _plans.SaveCoursePlanAsync(_course.Id, DataSciencePlan, _owner.Id, Instructor)).Ok);
        AddExam(ExamType.Proje);

        // Proje satırı silinmek istenir → reddedilir, plan değişmez
        PlanComponent[] withoutProject = [new(ExamType.Vize, 1, 40), new(ExamType.KisaSinav, 1, 20), new(ExamType.Final, 1, 40)];
        var result = await _plans.SaveCoursePlanAsync(_course.Id, withoutProject, _owner.Id, Instructor);
        Assert.Equal(CoursePlanStatus.Invalid, result.Status);
        Assert.Contains("Bu bileşenin sınavı var; önce sınavı silin.", result.Message);
        Assert.Contains("Proje", result.Message);

        // Varsayılan planda Proje yok → "Varsayılana dön" de reddedilir
        Assert.Equal(CoursePlanStatus.Invalid, (await _plans.ResetToDefaultAsync(_course.Id, _owner.Id, Instructor)).Status);
        Assert.Equal(DataSciencePlan, (await ViewAsync(_owner)).Plan);

        // Ağırlık değişikliği (satır silinmeden) serbest
        PlanComponent[] reweighted = [new(ExamType.Vize, 1, 20), new(ExamType.KisaSinav, 1, 10), new(ExamType.Proje, 1, 30), new(ExamType.Final, 1, 40)];
        Assert.True((await _plans.SaveCoursePlanAsync(_course.Id, reweighted, _owner.Id, Instructor)).Ok);
    }

    [Fact]
    public async Task Final_cannot_be_removed_while_makeup_exam_exists()
    {
        AddExam(ExamType.Butunleme);

        var result = await _plans.SaveCoursePlanAsync(_course.Id, [new(ExamType.Vize, 1, 50), new(ExamType.Proje, 1, 50)], _owner.Id, Instructor);

        // Görev 37 (Madde 10): Final artık hiçbir derse özel planda silinemez (önce sadece Bütünleme sınavı varken reddediliyordu)
        Assert.Equal(CoursePlanStatus.Invalid, result.Status);
        Assert.Contains("Final satırı silinemez", result.Message);
    }

    [Fact]
    public async Task Plan_change_is_written_to_audit_log()
    {
        Assert.True((await _plans.SaveCoursePlanAsync(_course.Id, DataSciencePlan, _owner.Id, Instructor)).Ok);

        var log = Assert.Single(await _db.AuditLogs.Where(a => a.Action == AuditAction.AssessmentPlanChanged).ToListAsync());
        Assert.Equal(_owner.Id, log.UserId);
        Assert.Equal(AuditTargets.Course, log.TargetType);
        Assert.Equal(_course.Id, log.TargetId);
        Assert.Contains("Değerlendirme planı değişti", log.Description);
        Assert.Contains("Ara Sınav %40, Final %60 (varsayılan) → Ara Sınav %30, Kısa Sınav 1 %10, Proje %20, Final %40 (derse özel)", log.Description);

        // Varsayılana dönüş de kayda yazılır; reddedilen değişiklik yazılmaz
        await _plans.ResetToDefaultAsync(_course.Id, _owner.Id, Instructor);
        await _plans.SaveCoursePlanAsync(_course.Id, [new(ExamType.Final, 1, 90)], _owner.Id, Instructor);
        Assert.Equal(2, await _db.AuditLogs.CountAsync(a => a.Action == AuditAction.AssessmentPlanChanged));
    }

    [Fact]
    public async Task Exams_can_only_be_created_for_plan_components()
    {
        // Görev 37 (Madde 10): derse özel planda Final zorunlu (önce Final'siz plan: Kısa 1, Kısa 2, Proje %80)
        PlanComponent[] plan = [new(ExamType.KisaSinav, 1, 10), new(ExamType.KisaSinav, 2, 10), new(ExamType.Proje, 1, 60), new(ExamType.Final, 1, 20)];
        Assert.True((await _plans.SaveCoursePlanAsync(_course.Id, plan, _owner.Id, Instructor)).Ok);

        // Kısa Sınav 2: sıra no ile oluşur; yardımcı da sınav girebilir
        var quiz2 = await _exams.CreateExamAsync(_course.Id, ExamType.KisaSinav, ExamFormat.CoktanSecmeli, _assistant.Id, Instructor, 2);
        Assert.Equal(CreateExamStatus.Created, quiz2.Status);
        Assert.Equal(2, quiz2.Exam!.Sequence);
        Assert.Equal("Kısa Sınav 2", quiz2.Exam.Name);
        Assert.Equal(CreateExamStatus.AlreadyExists,
            (await _exams.CreateExamAsync(_course.Id, ExamType.KisaSinav, ExamFormat.CoktanSecmeli, _owner.Id, Instructor, 2)).Status);

        // Planda olmayan bileşen oluşturulamaz (Final'siz plan artık kaydedilemediği için "Final yokken Bütünleme" durumu AssessmentPlans testinde)
        Assert.Equal(CreateExamStatus.NotInPlan, (await _exams.CreateExamAsync(_course.Id, ExamType.Vize, ExamFormat.AcikUcLu, _owner.Id, Instructor)).Status);
        Assert.Equal(CreateExamStatus.NotInPlan, (await _exams.CreateExamAsync(_course.Id, ExamType.KisaSinav, ExamFormat.AcikUcLu, _owner.Id, Instructor, 3)).Status);
        Assert.Equal(1, await _db.Exams.CountAsync());
    }

    [Fact]
    public async Task Default_plan_change_cannot_orphan_exams_of_courses_using_it()
    {
        // Görev 37 (Madde 10): varsayılan planda Ara Sınav ve Final satırları silinemez (sınav olmasa da) — önceki örnek
        // (Proje %40 + Final %60) artık bu kuralla reddedilir; "sınavı olan satır silinemez" kuralı Ödev satırıyla denenir.
        var withoutMidterm = GradeRules.Default with { Plan = [new(ExamType.Proje, 1, 40), new(ExamType.Final, 1, 60)] };
        var refused = await _rules.SaveRuleAsync(_activeTerm.Id, withoutMidterm, UserRole.Admin);
        Assert.Equal(GradingRuleStatus.Invalid, refused.Status);
        Assert.Contains("Ara Sınav satırı silinemez", refused.Message);

        // Görev 42-D: varsayılan planda sadece Ara Sınav + Final → "sınavı olan satır" kuralı Ara Sınav 2 ile denenir (önceden Ödev)
        var withHomework = GradeRules.Default with { Plan = [new(ExamType.Vize, 1, 30), new(ExamType.Vize, 2, 10), new(ExamType.Final, 1, 60)] };
        Assert.True((await _rules.SaveRuleAsync(_activeTerm.Id, withHomework, UserRole.Admin)).Ok);
        AddExam(ExamType.Vize, 2);   // ders varsayılan planı kullanıyor

        var withoutHomework = GradeRules.Default;
        var result = await _rules.SaveRuleAsync(_activeTerm.Id, withoutHomework, UserRole.Admin);

        Assert.Equal(GradingRuleStatus.Invalid, result.Status);
        Assert.Contains("Ara Sınav 2", result.Message);

        // Ders derse özel plana geçince varsayılan plan serbestçe değişebilir
        Assert.True((await _plans.SaveCoursePlanAsync(_course.Id, [new(ExamType.Vize, 2, 20), new(ExamType.Final, 1, 80)], _owner.Id, Instructor)).Ok);
        Assert.True((await _rules.SaveRuleAsync(_activeTerm.Id, withoutHomework, UserRole.Admin)).Ok);
    }

    [Fact]
    public async Task Closed_term_keeps_its_own_default_plan_when_active_default_changes()
    {
        // Görev 42-D: varsayılan planda Ödev yerine Ara Sınav 2
        var newDefault = GradeRules.Default with { Plan = [new(ExamType.Vize, 1, 30), new(ExamType.Vize, 2, 10), new(ExamType.Final, 1, 60)] };
        Assert.True((await _rules.SaveRuleAsync(_activeTerm.Id, newDefault, UserRole.Admin)).Ok);
        // Kapalı dönemin varsayılan planı değiştirilemez
        Assert.Equal(GradingRuleStatus.TermClosed, (await _rules.SaveRuleAsync(_closedTerm.Id, newDefault, UserRole.Admin)).Status);
        _db.ChangeTracker.Clear();

        Assert.Equal(AssessmentPlans.Default, (await AssessmentPlanService.GetEffectivePlanAsync(_db, _closedCourse.Id)).Items);
        Assert.Equal(newDefault.Plan, (await AssessmentPlanService.GetEffectivePlanAsync(_db, _course.Id)).Items);
    }
}

/// <summary>Migration AddAssessmentPlans: eski Vize/Final ağırlıkları varsayılan plan satırlarına bozulmadan taşınır.</summary>
public sealed class AssessmentPlanMigrationTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Old_weights_become_default_plan_items()
    {
        _connection.Open();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261113072229_AddGradeChangeLogs");

        // Eski şema: GradingRules.MidtermPercent / FinalPercent
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO AcademicTerms (Id, Year, Semester, IsActive) VALUES (1, '2025-2026', 'Bahar', 0), (2, '2026-2027', 'Guz', 1);" +
            "INSERT INTO GradingRules (Id, AcademicTermId, MidtermPercent, FinalPercent) VALUES (1, 1, 40, 60), (2, 2, 0, 100);");

        await migrator.MigrateAsync();

        var items = await db.DefaultPlanItems.AsNoTracking().OrderBy(i => i.GradingRuleId).ThenBy(i => i.Component).ToListAsync();
        Assert.Equal(
            [(1, ExamType.Final, 60), (1, ExamType.Vize, 40), (2, ExamType.Final, 100)],
            items.Select(i => (i.GradingRuleId, i.Component, i.WeightPercent)));
        Assert.All(items, i => Assert.Equal(1, i.Sequence));
        Assert.Equal([40, 60], (await new GradingRuleService(db).GetRuleAsync(1)).Plan.Select(p => p.WeightPercent));
    }
}
