using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;
using Sds.Web.Services.Reports;

namespace Sds.Tests;

/// <summary>
/// Görev 36 — çok fakülteli kullanım (Yönerge §6) + Üniversite Yönetimi (Rektörlük) rolü (danışman 18-11 önerisi).
/// İki fakülte: Teknoloji (Dekanlık hkaplan, bölüm BM, ders + sınav) ve Mimarlık ve Tasarım (Dekanlık ftekin, bölüm MIM, ders).
/// Kurallar SUNUCUDA: Rektörlük ders/sınav/not yapamaz; Dekanlık sadece kendi fakültesi (her istekte veritabanından);
/// optik şablonlar ve notlandırma kuralları fakülte bazlı; yedekleme sadece Rektörlük.
/// </summary>
public sealed class MultiFacultyTests : IDisposable
{
    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Sds.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly Faculty _tech;
    private readonly Faculty _arch;
    private readonly Department _bm;
    private readonly Department _mim;
    private readonly User _hkaplan;
    private readonly User _ftekin;
    private readonly User _rector;
    private readonly User _bmHead;
    private readonly User _bmInstructor;
    private readonly User _mimInstructor;
    private readonly AcademicTerm _term;
    private readonly Course _bmCourse;
    private readonly Course _mimCourse;
    private readonly Exam _exam;

    static MultiFacultyTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public MultiFacultyTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        _tech = new Faculty { Name = "Teknoloji Fakültesi" };
        _arch = new Faculty { Name = "Mimarlık ve Tasarım Fakültesi" };
        _bm = new Department { Name = "Bilgisayar Mühendisliği", Code = "BM", Faculty = _tech };
        _mim = new Department { Name = "Mimarlık", Code = "MIM", Faculty = _arch };
        _hkaplan = NewUser("hkaplan", "10001", UserRole.Admin, null);
        _ftekin = NewUser("ftekin", "10012", UserRole.Admin, null);
        _rector = NewUser("rektorluk", "10011", UserRole.Rektorluk, null);
        _bmHead = NewUser("myildirim", "10002", UserRole.BolumBaskani, _bm);
        _bmInstructor = NewUser("saydogan", "10003", UserRole.OgretimUyesi, _bm);
        _mimInstructor = NewUser("mhoca", "10013", UserRole.OgretimUyesi, _mim);
        _term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        _bmCourse = NewCourse("3301767", "Bulut Bilişim", _bm, _bmInstructor);
        _mimCourse = NewCourse("MIM101", "Mimari Tasarım", _mim, _mimInstructor);
        _exam = new Exam { Course = _bmCourse, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(_hkaplan, _ftekin, _rector, _bmHead, _bmInstructor, _mimInstructor, _bmCourse, _mimCourse, _exam);
        var techRule = GradingRuleService.CreateRule(_term, GradeRules.Default);
        techRule.Faculty = _tech;
        _db.GradingRules.Add(techRule);
        _db.SaveChanges();
        _bm.HeadUserId = _bmHead.Id;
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

    private Course NewCourse(string code, string name, Department department, User instructor)
    {
        var course = new Course { Code = code, Name = name, AcademicTerm = _term, Department = department, EducationType = EducationType.Normal, ClassLevel = 1 };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = instructor, Role = InstructorRole.Sorumlu });
        return course;
    }

    private CourseService Courses => new(_db);
    private ExamService Exams => new(_db, Courses);
    private OptikSettingsService Templates => new(_db, new OptikParser(), new TestEnvironment());
    private GradingRuleService Rules => new(_db);
    private DepartmentReportService Reports => new(_db, new TermEvaluationService(_db, Courses, Rules));

    // ---------- 1. Rektörlük: ders, sınav, not, Bologna işlemi YAPAMAZ ----------

    [Fact]
    public async Task Rectorate_cannot_access_courses_exams_grades_or_bologna()
    {
        var id = _rector.Id;
        const UserRole role = UserRole.Rektorluk;

        Assert.Equal(CourseAccessStatus.Forbidden, (await Courses.GetCourseForUserAsync(_bmCourse.Id, id, role)).Status);
        Assert.Equal(CourseAccessStatus.Forbidden, (await Courses.GetCourseForEditAsync(_bmCourse.Id, id, role)).Status);
        Assert.Empty(await Courses.GetTermCoursesAsync(null, id, role));
        Assert.Empty(await Courses.GetTermCourseRowsAsync(_term.Id, id, role));
        Assert.Equal(CourseAddStatus.Forbidden, (await Courses.AddCourseAsync(new NewCourseForm { Code = "1", Name = "X" }, id, role)).Status);
        Assert.Equal(InstructorUpdateStatus.Forbidden, (await Courses.SetCourseInstructorsAsync(_bmCourse.Id, [_bmInstructor.Id], id, role)).Status);
        Assert.Equal(CreateExamStatus.Forbidden, (await Exams.CreateExamAsync(_bmCourse.Id, ExamType.Final, ExamFormat.CoktanSecmeli, id, role)).Status);
        Assert.NotEqual(CourseAccessStatus.Allowed, (await Exams.GetExamForUserAsync(_exam.Id, id, role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await new GradeHistoryService(_db, Exams).GetHistoryAsync(_exam.Id, null, id, role)).Status);
        Assert.False(BolognaImportService.CanView(role));
        Assert.False(BolognaImportService.CanApply(role));
        // Notlandırma kuralları ve optik şablonlar fakültelerin işidir
        Assert.Equal(GradingRuleStatus.Forbidden, (await Rules.SaveRuleAsync(_term.Id, GradeRules.Default, role, id)).Status);
        Assert.Null(await Templates.ListAsync(role, id));
        // Bölümler sayfası Dekanlığındır
        Assert.Null(await new DepartmentService(_db).GetDepartmentsAsync(role, id));
    }

    // ---------- 2. Dekanlık kendi fakültesiyle sınırlı ----------

    [Fact]
    public async Task Architecture_dean_cannot_see_or_change_technology_departments()
    {
        var departments = new DepartmentService(_db);

        Assert.Equal(["MIM"], (await departments.GetDepartmentsAsync(UserRole.Admin, _ftekin.Id))!.Select(d => d.Code));
        Assert.Equal(DepartmentActionStatus.Forbidden,
            (await departments.UpdateAsync(_bm.Id, new DepartmentForm { Name = "X", Code = "XX" }, UserRole.Admin, _ftekin.Id)).Status);
        Assert.Equal(DepartmentActionStatus.Forbidden, (await departments.SetHeadAsync(_bm.Id, _bmInstructor.Id, UserRole.Admin, _ftekin.Id)).Status);
        Assert.Empty(await departments.GetHeadCandidatesAsync(_bm.Id, UserRole.Admin, _ftekin.Id));
        Assert.Equal(["MIM"], (await departments.GetOptionsForAsync(_ftekin.Id, UserRole.Admin)).Select(d => d.Code));

        // Yeni bölüm Dekanlığın kendi fakültesine eklenir
        var added = await departments.AddAsync(new DepartmentForm { Name = "İç Mimarlık", Code = "ICM" }, UserRole.Admin, _ftekin.Id);
        Assert.True(added.Ok, added.Message);
        Assert.Equal(_arch.Id, await FacultyScope.OfDepartmentAsync(_db, added.DepartmentId));
        // BM değişmedi
        Assert.Equal("Bilgisayar Mühendisliği", (await _db.Departments.AsNoTracking().SingleAsync(d => d.Id == _bm.Id)).Name);
        Assert.Equal(_bmHead.Id, (await _db.Departments.AsNoTracking().SingleAsync(d => d.Id == _bm.Id)).HeadUserId);
    }

    [Fact]
    public async Task Architecture_dean_cannot_see_or_change_technology_users_and_password_requests()
    {
        var users = new UserManagementService(_db);

        var visible = (await users.GetUsersAsync(null, _ftekin.Id, UserRole.Admin))!;
        Assert.DoesNotContain(visible, u => u.DepartmentId == _bm.Id);
        Assert.DoesNotContain(visible, u => u.Id == _hkaplan.Id);
        Assert.Contains(visible, u => u.Id == _mimInstructor.Id);
        Assert.Equal(UserActionStatus.Forbidden, (await users.ResetPasswordAsync(_bmInstructor.Id, _ftekin.Id, UserRole.Admin)).Status);
        Assert.Equal(UserActionStatus.Forbidden, (await users.SetActiveAsync(_bmInstructor.Id, false, _ftekin.Id, UserRole.Admin)).Status);
        Assert.Equal(UserActionStatus.Forbidden, (await users.ResetPasswordAsync(_hkaplan.Id, _ftekin.Id, UserRole.Admin)).Status);

        // Başka fakültenin bölümüne kullanıcı eklenemez ("bulunamadı")
        var form = new UserForm { FirstName = "Ali", LastName = "Kaya", Email = "akaya@selcuk.edu.tr", EmployeeNumber = "20001", DepartmentId = _bm.Id };
        var created = await users.CreateAsync(form, _ftekin.Id, UserRole.Admin);
        Assert.Equal(UserActionStatus.Invalid, created.Status);
        Assert.Contains("Seçilen bölüm bulunamadı.", created.Errors);
        Assert.False(await _db.Users.AnyAsync(u => u.Email == "akaya@selcuk.edu.tr"));
        // Kendi fakültesine eklenir
        form.DepartmentId = _mim.Id;
        Assert.True((await users.CreateAsync(form, _ftekin.Id, UserRole.Admin)).Ok);

        // Şifre talepleri: sadece kendi fakültesi. Görev 37 (Madde 2): Dekanlık sadece bölüm başkanlarının taleplerini görür
        // (öğretim elemanı talepleri bölüm başkanına gider; önce: fakültenin tüm kullanıcıları).
        var resets = new PasswordResetService(_db);
        await resets.CreateRequestAsync(_bmInstructor.Email);
        await resets.CreateRequestAsync(_mimInstructor.Email);
        await resets.CreateRequestAsync(_bmHead.Email);
        Assert.Equal(0, await resets.CountPendingAsync(_ftekin.Id, UserRole.Admin));
        Assert.Equal(1, await resets.CountPendingAsync(_hkaplan.Id, UserRole.Admin));
        var headRequest = await _db.PasswordResetRequests.Where(r => r.UserId == _bmHead.Id).Select(r => r.Id).SingleAsync();
        Assert.Equal(PasswordResetActionStatus.Forbidden, (await resets.ApproveAsync(headRequest, _ftekin.Id, UserRole.Admin)).Status);
        var bmRequest = await _db.PasswordResetRequests.Where(r => r.UserId == _bmInstructor.Id).Select(r => r.Id).SingleAsync();
        Assert.Equal(PasswordResetActionStatus.Forbidden, (await resets.ApproveAsync(bmRequest, _hkaplan.Id, UserRole.Admin)).Status);
    }

    [Fact]
    public async Task Technology_dean_cannot_see_architecture()
    {
        Assert.Equal(["BM"], (await new DepartmentService(_db).GetDepartmentsAsync(UserRole.Admin, _hkaplan.Id))!.Select(d => d.Code));
        Assert.Equal(DepartmentActionStatus.Forbidden,
            (await new DepartmentService(_db).UpdateAsync(_mim.Id, new DepartmentForm { Name = "X", Code = "XX" }, UserRole.Admin, _hkaplan.Id)).Status);
        var users = (await new UserManagementService(_db).GetUsersAsync(null, _hkaplan.Id, UserRole.Admin))!;
        Assert.DoesNotContain(users, u => u.Id == _mimInstructor.Id || u.Id == _ftekin.Id || u.Id == _rector.Id);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.GetDepartmentReportAsync(_mim.Id, _term.Id, _hkaplan.Id, UserRole.Admin)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.GetFacultyReportAsync(_term.Id, _hkaplan.Id, UserRole.Admin, _arch.Id)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await new EvaluationStatusService(_db).GetAsync(_mim.Id, _hkaplan.Id, UserRole.Admin)).Status);
        Assert.Equal(InstructorUpdateStatus.Forbidden,
            (await Courses.SetCourseInstructorsAsync(_mimCourse.Id, [_mimInstructor.Id], _hkaplan.Id, UserRole.Admin)).Status);
        Assert.Equal(["3301767"], (await Courses.GetTermCourseRowsAsync(_term.Id, _hkaplan.Id, UserRole.Admin)).Select(c => c.Code));
    }

    [Fact]
    public async Task Reports_are_limited_to_own_faculty_and_rectorate_sees_all()
    {
        Assert.Equal(ReportStatus.Forbidden, (await Reports.GetDepartmentReportAsync(_bm.Id, _term.Id, _ftekin.Id, UserRole.Admin)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.GetFacultyReportAsync(_term.Id, _ftekin.Id, UserRole.Admin, _tech.Id)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await new EvaluationStatusService(_db).GetAsync(_bm.Id, _ftekin.Id, UserRole.Admin)).Status);

        var own = await Reports.GetFacultyReportAsync(_term.Id, _ftekin.Id, UserRole.Admin);
        Assert.True(own.Ok);
        Assert.Equal("Mimarlık ve Tasarım Fakültesi", own.FacultyName);
        Assert.Equal(["MIM"], own.Departments.Select(d => d.Code));

        // Görev 42-A: Rektörlük Fakülte Raporu'nu görmez (hiçbir fakülte); bölüm raporu da yok
        Assert.Equal(ReportStatus.Forbidden, (await Reports.GetFacultyReportAsync(_term.Id, _rector.Id, UserRole.Rektorluk, _tech.Id)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await Reports.GetFacultyReportAsync(_term.Id, _rector.Id, UserRole.Rektorluk, _arch.Id)).Status);
        var tech = await Reports.GetFacultyReportAsync(_term.Id, _hkaplan.Id, UserRole.Admin);
        Assert.Equal(["BM"], tech.Departments.Select(d => d.Code));
        Assert.Single(await Reports.GetFacultyOptionsAsync(_hkaplan.Id, UserRole.Admin));
        Assert.Equal(ReportStatus.Forbidden, (await Reports.GetDepartmentReportAsync(_bm.Id, _term.Id, _rector.Id, UserRole.Rektorluk)).Status);
    }

    [Fact]
    public async Task Audit_and_error_logs_are_limited_to_own_faculty_rectorate_filters()
    {
        var audit = new AuditService(_db);
        await audit.LogAsync(AuditAction.UserCreated, _hkaplan.Id, "Teknoloji kaydı", AuditTargets.User, _bmInstructor.Id, _bm.Id);
        await audit.LogAsync(AuditAction.UserCreated, _ftekin.Id, "Mimarlık kaydı", AuditTargets.User, _mimInstructor.Id, _mim.Id);
        await audit.LogAsync(AuditAction.GradingRuleChanged, _ftekin.Id, "Mimarlık kuralı (bölümsüz: Dekanlığın fakültesi)");

        var arch = (await audit.SearchAsync(new AuditLogFilter(), UserRole.Admin, _ftekin.Id))!;
        Assert.Equal(2, arch.TotalCount);
        Assert.Contains(arch.Rows, r => r.Description == "Mimarlık kaydı");
        Assert.Contains(arch.Rows, r => r.Description == "Mimarlık kuralı (bölümsüz: Dekanlığın fakültesi)");
        var tech = (await audit.SearchAsync(new AuditLogFilter(), UserRole.Admin, _hkaplan.Id))!;
        Assert.Equal(["Teknoloji kaydı"], tech.Rows.Select(r => r.Description));
        Assert.DoesNotContain((await audit.GetUserOptionsAsync(UserRole.Admin, _ftekin.Id))!, u => u.Id == _bmInstructor.Id);

        Assert.Equal(3, (await audit.SearchAsync(new AuditLogFilter(), UserRole.Rektorluk, _rector.Id))!.TotalCount);
        Assert.Equal(1, (await audit.SearchAsync(new AuditLogFilter(FacultyId: _tech.Id), UserRole.Rektorluk, _rector.Id))!.TotalCount);
        // Görev 31 (Not 19): bölüm başkanı artık sadece kendi bölümündeki kullanıcıların kayıtlarını görür (Dekanlık kayıtları yok)
        Assert.Equal(0, (await audit.SearchAsync(new AuditLogFilter(), UserRole.BolumBaskani, _bmHead.Id))!.TotalCount);

        // Hata kayıtları: kullanıcının fakültesine göre
        var errors = new ErrorLogService(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        await errors.LogAsync(new InvalidOperationException("BM hatası"), "/x", _bmInstructor.Id);
        await errors.LogAsync(new InvalidOperationException("MIM hatası"), "/y", _mimInstructor.Id);
        Assert.Equal(["MIM hatası"], (await errors.SearchAsync(0, 25, UserRole.Admin, _ftekin.Id))!.Rows.Select(r => r.Message));
        Assert.Equal(["BM hatası"], (await errors.SearchAsync(0, 25, UserRole.Admin, _hkaplan.Id))!.Rows.Select(r => r.Message));
        // Görev 37 (Madde 6): Hata Kayıtları Rektörlük'ten kaldırıldı (önce: tümü + fakülte filtresi)
        Assert.Null(await errors.SearchAsync(0, 25, UserRole.Rektorluk, _rector.Id));
        Assert.Null(await errors.SearchAsync(0, 25, UserRole.Rektorluk, _rector.Id, _tech.Id));
    }

    // ---------- 3. Fakülte bazlı optik şablonlar ve notlandırma kuralları ----------

    [Fact]
    public async Task Optik_templates_are_per_faculty()
    {
        var arch = (await Templates.ListAsync(UserRole.Admin, _ftekin.Id))!;
        var tech = (await Templates.ListAsync(UserRole.Admin, _hkaplan.Id))!;
        // Her fakültenin kendi hazır şablonu ve kendi varsayılanı (Faz 4: tek hazır şablon Fakülte Formu)
        Assert.Single(arch);
        Assert.Single(tech);
        Assert.Empty(arch.Select(r => r.Id).Intersect(tech.Select(r => r.Id)));
        Assert.Equal(OptikTemplateStore.FacultyName, arch.Single(r => r.IsDefault).Name);
        Assert.Equal(OptikTemplateStore.FacultyName, tech.Single(r => r.IsDefault).Name);
        // Görev 37 (Madde 9): bölüm başkanı Optik Şablonlar'ı göremez (önce kendi fakültesininkileri görüyordu)
        Assert.Null(await Templates.ListAsync(UserRole.BolumBaskani, _bmHead.Id));

        // Her Dekanlık kendi fakültesinde yeni şablon tanımlar (aynı ad iki fakültede kullanılabilir)
        Assert.True((await Templates.CreateAsync(TestSamples.AlternativeForm(), UserRole.Admin, _hkaplan.Id)).Ok);
        Assert.True((await Templates.CreateAsync(TestSamples.AlternativeForm(), UserRole.Admin, _ftekin.Id)).Ok);
        arch = (await Templates.ListAsync(UserRole.Admin, _ftekin.Id))!;
        tech = (await Templates.ListAsync(UserRole.Admin, _hkaplan.Id))!;
        Assert.Equal((2, 2), (arch.Count, tech.Count));

        // ftekin Teknoloji şablonunu değiştiremez
        var techStandard = tech.Single(r => r.Name == OptikTemplateStore.FacultyName);
        var form = techStandard.Form.Copy();
        form.AnswersStart += 1;
        Assert.Equal(OptikSettingsStatus.Forbidden, (await Templates.UpdateAsync(techStandard.Id, form, UserRole.Admin, _ftekin.Id)).Status);
        Assert.Equal(OptikSettingsStatus.Forbidden, (await Templates.SetDefaultAsync(techStandard.Id, UserRole.Admin, _ftekin.Id)).Status);
        Assert.Equal(OptikSettingsStatus.Forbidden, (await Templates.SetActiveAsync(tech.Single(r => !r.IsDefault && r.Id != techStandard.Id).Id, false, UserRole.Admin, _ftekin.Id)).Status);

        // ftekin kendi Alternatif Form'unu varsayılan yapar → Teknoloji'nin varsayılanı değişmez
        var archStandard = arch.Single(r => r.Name == "Alternatif Form");
        Assert.True((await Templates.SetDefaultAsync(archStandard.Id, UserRole.Admin, _ftekin.Id)).Ok);
        Assert.Equal(OptikTemplateStore.FacultyName, (await Templates.ListAsync(UserRole.Admin, _hkaplan.Id))!.Single(r => r.IsDefault).Name);
        // Aynı ad başka fakültede kullanılabilir; kendi fakültesinde kullanılamaz
        var copy = archStandard.Form.Copy();
        copy.Name = "Alternatif Form";
        Assert.Equal(OptikSettingsStatus.Invalid, (await Templates.CreateAsync(copy, UserRole.Admin, _ftekin.Id)).Status);

        // Sihirbaz: dersin fakültesinin şablonları; başka fakültenin şablonuyla okuma yapılamaz
        var wizard = await Templates.ActiveTemplatesAsync(_bmCourse.Id);
        Assert.Equal(tech.Select(r => r.Id).Order(), wizard.Select(t => t.Id).Order());
        var files = new ExamFileService(_db, Exams, new OptikParser(), new ClassListReader());
        await using var optik = File.OpenRead(TestSamples.File("optik-ornek.txt"));
        var preview = await files.PreviewOptikAsync(_exam.Id, optik, archStandard.Id, _bmInstructor.Id, UserRole.OgretimUyesi);
        Assert.Equal(OptikSettingsStatus.Invalid, preview.Status);
        optik.Position = 0;
        Assert.Equal(OptikSettingsStatus.Ok, (await files.PreviewOptikAsync(_exam.Id, optik, techStandard.Id, _bmInstructor.Id, UserRole.OgretimUyesi)).Status);
    }

    [Fact]
    public async Task Grading_rules_are_per_faculty_and_versioning_rules_still_apply()
    {
        var custom = GradeRules.Default with { Plan = [new(ExamType.Vize, 1, 30), new(ExamType.Final, 1, 70)], OutcomeThresholdPercent = 60 };

        // ftekin kendi fakültesinin kuralını kaydeder; Teknoloji'nin kuralı değişmez
        Assert.True((await Rules.SaveRuleAsync(_term.Id, custom, UserRole.Admin, _ftekin.Id)).Ok);
        Assert.Equal([40, 60], (await Rules.GetCourseRuleAsync(_bmCourse.Id)).Plan.Select(p => p.WeightPercent));
        Assert.Equal([30, 70], (await Rules.GetCourseRuleAsync(_mimCourse.Id)).Plan.Select(p => p.WeightPercent));
        Assert.Equal(50, await OutcomeAnalysis.ThresholdForCourseAsync(_db, _bmCourse.Id));
        Assert.Equal(60, await OutcomeAnalysis.ThresholdForCourseAsync(_db, _mimCourse.Id));
        Assert.Equal([30, 70], (await AssessmentPlanService.GetEffectivePlanAsync(_db, _mimCourse.Id)).Items.Select(p => p.WeightPercent));
        Assert.Equal([40, 60], (await AssessmentPlanService.GetEffectivePlanAsync(_db, _bmCourse.Id)).Items.Select(p => p.WeightPercent));

        // Sayfa: her Dekanlık kendi fakültesinin kuralını görür; bölüm başkanı kendi fakültesininkini (salt okunur)
        Assert.Equal(30, (await Rules.GetRulePageAsync(_term.Id, UserRole.Admin, _ftekin.Id)).Rule.Plan[0].WeightPercent);
        Assert.Equal(40, (await Rules.GetRulePageAsync(_term.Id, UserRole.Admin, _hkaplan.Id)).Rule.Plan[0].WeightPercent);
        var headPage = await Rules.GetRulePageAsync(_term.Id, UserRole.BolumBaskani, _bmHead.Id);
        Assert.Equal(40, headPage.Rule.Plan[0].WeightPercent);
        Assert.False(headPage.CanEdit);
        Assert.Equal("Teknoloji Fakültesi", headPage.FacultyName);

        // Arşiv kuralı aynen: kapalı dönemin kuralı değiştirilemez
        var closed = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar, IsActive = false };
        _db.AcademicTerms.Add(closed);
        await _db.SaveChangesAsync();
        Assert.Equal(GradingRuleStatus.TermClosed, (await Rules.SaveRuleAsync(closed.Id, custom, UserRole.Admin, _ftekin.Id)).Status);

        // Yeni dönem: her fakültenin kuralı kendi aktif dönem kuralından kopyalanır
        var added = await new TermService(_db).AddTermAsync("2026-2027", Semester.Bahar, UserRole.Admin, _hkaplan.Id);
        Assert.True(added.Ok, added.Message);
        Assert.Equal([40, 60], (await Rules.GetRuleAsync(added.TermId, _tech.Id)).Plan.Select(p => p.WeightPercent));
        Assert.Equal([30, 70], (await Rules.GetRuleAsync(added.TermId, _arch.Id)).Plan.Select(p => p.WeightPercent));
    }

    // ---------- 4. Rektörlük: fakülteler ve Dekanlık hesapları ----------

    [Fact]
    public async Task Rectorate_manages_faculties_and_dean_accounts_and_old_dean_loses_access_immediately()
    {
        var faculties = new FacultyService(_db);
        var users = new UserManagementService(_db);

        // Sadece Rektörlük
        Assert.Null(await faculties.GetFacultiesAsync(UserRole.Admin));
        Assert.Equal(DepartmentActionStatus.Forbidden, (await faculties.AddAsync("Tıp Fakültesi", UserRole.Admin, _hkaplan.Id)).Status);

        var added = await faculties.AddAsync(" Tıp Fakültesi ", UserRole.Rektorluk, _rector.Id);
        Assert.True(added.Ok, added.Message);
        Assert.Equal(DepartmentActionStatus.Invalid, (await faculties.AddAsync("tıp fakültesi", UserRole.Rektorluk, _rector.Id)).Status);
        Assert.True((await faculties.RenameAsync(added.FacultyId, "Tıp", UserRole.Rektorluk, _rector.Id)).Ok);
        // Faz 4 (Not 24): yeni fakülte tek hazır şablonla (Fakülte Formu, varsayılan) başlar
        Assert.Equal(OptikTemplateStore.FacultyName,
            (await _db.OptikTemplates.AsNoTracking().SingleAsync(t => t.FacultyId == added.FacultyId && t.IsDefault)).Name);
        Assert.Equal(1, await _db.OptikTemplates.CountAsync(t => t.FacultyId == added.FacultyId));

        // Rektörlük sadece Dekanlık hesabı oluşturur; öğretim elemanını düzenleyemez
        Assert.Equal(UserActionStatus.Forbidden, (await users.CreateAsync(
            new UserForm { FirstName = "A", LastName = "B", Email = "ab@selcuk.edu.tr", EmployeeNumber = "30001", Role = UserRole.OgretimUyesi, DepartmentId = _bm.Id },
            _rector.Id, UserRole.Rektorluk)).Status);
        var dean = await users.CreateAsync(
            new UserForm { Title = "Prof. Dr.", FirstName = "Yeni", LastName = "Dekan", Email = "ydekan@selcuk.edu.tr", EmployeeNumber = "30002", Role = UserRole.Admin },
            _rector.Id, UserRole.Rektorluk);
        Assert.True(dean.Ok, dean.Message);
        Assert.True(dean.TemporaryPassword!.Length >= 12);   // aynı güvenli geçici şifre kuralı
        Assert.Equal(UserActionStatus.Forbidden, (await users.ResetPasswordAsync(_bmInstructor.Id, _rector.Id, UserRole.Rektorluk)).Status);
        var reset = await users.ResetPasswordAsync(_hkaplan.Id, _rector.Id, UserRole.Rektorluk);
        Assert.True(reset.Ok);
        Assert.True((await _db.Users.AsNoTracking().SingleAsync(u => u.Id == _hkaplan.Id)).MustChangePassword);
        var rectorView = (await users.GetUsersAsync(null, _rector.Id, UserRole.Rektorluk))!;
        Assert.All(rectorView.Where(u => !u.IsSelf), u => Assert.Equal(UserRole.Admin, u.Role));
        Assert.Equal("Teknoloji Fakültesi", rectorView.Single(u => u.Id == _hkaplan.Id).DeanOfFaculty);

        // Atanmış Dekanlık hesabı başka fakülteye atanamaz (Görev 31: pasifleştirme artık serbest, fakülte dekansız kalır — Gorev31Tests)
        Assert.Equal(DepartmentActionStatus.Invalid, (await faculties.SetDeanAsync(added.FacultyId, _hkaplan.Id, UserRole.Rektorluk, _rector.Id)).Status);
        Assert.Equal(DepartmentActionStatus.Invalid, (await faculties.SetDeanAsync(added.FacultyId, _bmInstructor.Id, UserRole.Rektorluk, _rector.Id)).Status);

        // Dekan değişti: Teknoloji'ye yeni hesap → hkaplan tekrar giriş yapmadan yetkisini kaybeder
        Assert.True((await faculties.SetDeanAsync(_tech.Id, dean.UserId, UserRole.Rektorluk, _rector.Id)).Ok);
        Assert.Null(await new DepartmentService(_db).GetDepartmentsAsync(UserRole.Admin, _hkaplan.Id));
        Assert.Null(await users.GetUsersAsync(null, _hkaplan.Id, UserRole.Admin));
        Assert.Equal(["BM"], (await new DepartmentService(_db).GetDepartmentsAsync(UserRole.Admin, dean.UserId))!.Select(d => d.Code));
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == AuditAction.FacultyDeanAssigned));
    }

    [Fact]
    public async Task Backup_is_rectorate_only()
    {
        Assert.True(BackupService.CanManage(UserRole.Rektorluk));
        Assert.False(BackupService.CanManage(UserRole.Admin));
        Assert.False(BackupService.CanManage(UserRole.BolumBaskani));
        Assert.False(BackupService.CanManage(UserRole.OgretimUyesi));
        await Task.CompletedTask;
    }

    [Fact]
    public void Rectorate_goes_to_its_own_panel_and_has_single_role()
    {
        Assert.Equal("/rektorluk", UserRole.Rektorluk.GetHomeUrl());
        Assert.Equal("/yonetim", UserRole.Admin.GetHomeUrl());
        Assert.False(RoleViews.HasMultiple(UserRole.Rektorluk));
        Assert.Equal([UserRole.Admin], UserManagementService.AssignableRoles(UserRole.Rektorluk));
        Assert.Equal([UserRole.OgretimUyesi], UserManagementService.AssignableRoles(UserRole.Admin));
    }

    // ---------- 5. Migration: mevcut veriler Teknoloji Fakültesi'ne ----------

    [Fact]
    public async Task Migration_binds_existing_rules_templates_logs_and_dean_to_first_faculty()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        var migrator = Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>(db);
        await migrator.MigrateAsync("20261119084330_AddRepeatDropThreshold");

        // Görev 36 öncesi: tek fakülte, iki Dekanlık hesabı (ilk aktif olan atanır), bir kural, bir şablon, bölümlü ve bölümsüz iki kayıt
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO Faculties (Id, Name) VALUES (1, 'Teknoloji Fakültesi');" +
            "INSERT INTO Departments (Id, Name, Code, FacultyId) VALUES (1, 'Bilgisayar Mühendisliği', 'BM', 1);" +
            "INSERT INTO Users (Id, Email, Title, FirstName, LastName, FullName, EmployeeNumber, PasswordHash, Role, MustChangePassword, IsActive, CreatedAt) VALUES " +
            "(1, 'pasif@selcuk.edu.tr', '', 'P', 'D', 'P D', '1', 'x', 'Admin', 0, 0, '2026-01-01'), " +
            "(2, 'hkaplan@selcuk.edu.tr', '', 'H', 'K', 'H K', '2', 'x', 'Admin', 0, 1, '2026-01-01');" +
            "INSERT INTO AcademicTerms (Id, Year, Semester, IsActive) VALUES (1, '2026-2027', 'Guz', 1);" +
            "INSERT INTO GradingRules (Id, AcademicTermId, OutcomeThresholdPercent, RepeatDropThresholdPoints) VALUES (1, 1, 55, 10);" +
            "INSERT INTO OptikTemplates (Id, Name, IsActive, IsDefault, CreatedAt) VALUES (1, 'Standart Form', 1, 1, '2026-01-01');" +
            "INSERT INTO AuditLogs (Id, CreatedAt, UserId, UserName, Action, DepartmentId, Description) VALUES " +
            "(1, '2026-01-01', 2, 'H K', 'UserCreated', 1, 'bölümlü'), (2, '2026-01-01', 2, 'H K', 'TermCreated', NULL, 'bölümsüz');");

        await migrator.MigrateAsync();

        Assert.Equal(2, (await db.Faculties.AsNoTracking().SingleAsync()).DeanUserId);
        var rule = await db.GradingRules.AsNoTracking().SingleAsync();
        Assert.Equal((1, 55), (rule.FacultyId!.Value, rule.OutcomeThresholdPercent));
        Assert.Equal(1, (await db.OptikTemplates.AsNoTracking().SingleAsync()).FacultyId);
        Assert.All(await db.AuditLogs.AsNoTracking().ToListAsync(), l => Assert.Equal(1, l.FacultyId));
        Assert.True((await FacultyScope.DeanAsync(db, 2, UserRole.Admin)) is { Allowed: true, Unrestricted: false, FacultyId: 1 });
        Assert.False((await FacultyScope.DeanAsync(db, 1, UserRole.Admin)).Allowed);
    }

    // ---------- 6. Tek fakülte uyumluluğu (Görev 36 öncesi kurulum) ----------

    [Fact]
    public async Task Single_faculty_without_dean_keeps_old_behaviour_until_a_dean_is_assigned()
    {
        // Mimarlık yok ve hiç Dekanlık ataması yok → eski kurulum: Dekanlık tüm sistemi yönetir
        await _db.Faculties.ExecuteUpdateAsync(s => s.SetProperty(f => f.DeanUserId, (int?)null));
        await _db.OptikTemplates.Where(t => t.FacultyId == _arch.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.FacultyId, _tech.Id).SetProperty(t => t.Name, t => t.Name + " (M)"));
        await _db.Departments.Where(d => d.Id == _mim.Id).ExecuteUpdateAsync(s => s.SetProperty(d => d.FacultyId, _tech.Id));
        await _db.Faculties.Where(f => f.Id == _arch.Id).ExecuteDeleteAsync();

        var scope = await FacultyScope.DeanAsync(_db, _ftekin.Id, UserRole.Admin);
        Assert.True(scope is { Allowed: true, Unrestricted: true });
        Assert.Equal(2, (await new DepartmentService(_db).GetDepartmentsAsync(UserRole.Admin, _ftekin.Id))!.Count);

        // Bir Dekanlık atanınca kural kapanır: atanmamış Dekanlık hesabı yetkisiz
        await _db.Faculties.Where(f => f.Id == _tech.Id).ExecuteUpdateAsync(s => s.SetProperty(f => f.DeanUserId, _hkaplan.Id));
        Assert.False((await FacultyScope.DeanAsync(_db, _ftekin.Id, UserRole.Admin)).Allowed);
        Assert.Null(await new DepartmentService(_db).GetDepartmentsAsync(UserRole.Admin, _ftekin.Id));
        Assert.True((await FacultyScope.DeanAsync(_db, _hkaplan.Id, UserRole.Admin)) is { Allowed: true, Unrestricted: false });
    }
}
