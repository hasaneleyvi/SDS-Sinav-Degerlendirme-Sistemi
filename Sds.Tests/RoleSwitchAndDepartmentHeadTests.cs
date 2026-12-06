using System.Security.Claims;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;
using Sds.Web.Services.Reports;

namespace Sds.Tests;

/// <summary>
/// Görev 35: rol değiştirme (danışman 18-11) ve Bölüm Başkanlığı yetkileri (Yönerge §2): öğretim elemanı atama,
/// hesap / şifre talebi yönetimi kendi bölümüyle sınırlı, Değerlendirme Durumu (sadece görüntüleme).
/// Kurulum: BM (başkan myildirim, saydogan, myalin) ve EEM (başkan akurt, coz); aktif dönem 2026-2027 Güz.
/// </summary>
public sealed class RoleSwitchAndDepartmentHeadTests : IDisposable
{
    private const UserRole Head = UserRole.BolumBaskani;
    private const UserRole Instructor = UserRole.OgretimUyesi;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly CourseService _courses;
    private readonly Department _bm;
    private readonly Department _eem;
    private readonly User _head;          // myildirim, BM başkanı, Büyük Veri Analitiği sorumlusu, Veri Bilimi yardımcısı
    private readonly User _instructor;    // saydogan, BM
    private readonly User _candidate;     // myalin, BM (atama için)
    private readonly User _otherHead;     // akurt, EEM başkanı
    private readonly User _foreign;       // coz, EEM
    private readonly User _dean;          // hkaplan, Dekanlık
    private readonly Course _headsCourse;     // 3301778: Ara Sınav Tamamlandı + Final Tamamlandı → hazır
    private readonly Course _cloudCourse;     // 3301767: Ara Sınav Tamamlandı + Final Taslak → hazır değil
    private readonly Course _dataCourse;      // 3301753: sınav yok; başkan yardımcı
    private readonly Course _foreignCourse;   // 3302101 (EEM)

    public RoleSwitchAndDepartmentHeadTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _courses = new CourseService(_db);

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        _bm = TestDepartments.New();
        _eem = TestDepartments.New("Elektrik-Elektronik Mühendisliği", "EEM", _bm.Faculty);
        _head = NewUser("myildirim", "10002", Head, _bm);
        _instructor = NewUser("saydogan", "10003", Instructor, _bm);
        _candidate = NewUser("myalin", "10009", Instructor, _bm);
        _otherHead = NewUser("akurt", "10007", Head, _eem);
        _foreign = NewUser("coz", "10008", Instructor, _eem);
        _dean = NewUser("hkaplan", "10001", UserRole.Admin, null);

        _headsCourse = NewCourse(term, _bm, "3301778", "Büyük Veri Analitiği", _head);
        _cloudCourse = NewCourse(term, _bm, "3301767", "Bulut Bilişim", _instructor);
        _dataCourse = NewCourse(term, _bm, "3301753", "Veri Bilimi", _instructor);
        _dataCourse.CourseInstructors.Add(new CourseInstructor { Course = _dataCourse, User = _head, Role = InstructorRole.Yardimci });
        _foreignCourse = NewCourse(term, _eem, "3302101", "Devre Analizi", _foreign);

        _db.AddRange(_head, _instructor, _candidate, _otherHead, _foreign, _dean, _headsCourse, _cloudCourse, _dataCourse, _foreignCourse);
        _db.AddRange(
            Exam(_headsCourse, ExamType.Vize, ExamStatus.Tamamlandi), Exam(_headsCourse, ExamType.Final, ExamStatus.Tamamlandi),
            Exam(_cloudCourse, ExamType.Vize, ExamStatus.Tamamlandi), Exam(_cloudCourse, ExamType.Final, ExamStatus.Taslak),
            Exam(_foreignCourse, ExamType.Vize, ExamStatus.Taslak));
        _db.GradingRules.Add(GradingRuleService.CreateRule(term, GradeRules.Default));   // varsayılan plan: Ara Sınav %40 + Final %60
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, _bm, _head);
        TestDepartments.MakeHead(_db, _eem, _otherHead);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static User NewUser(string name, string number, UserRole role, Department? department) => new()
    {
        Email = $"{name}@selcuk.edu.tr", FirstName = name, LastName = "Test", FullName = name, EmployeeNumber = number,
        Role = role, PasswordHash = "x", MustChangePassword = false, Department = department
    };

    private static Course NewCourse(AcademicTerm term, Department department, string code, string name, User responsible)
    {
        var course = new Course { Code = code, Name = name, AcademicTerm = term, Department = department, EducationType = EducationType.Normal, ClassLevel = 4 };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = responsible, Role = InstructorRole.Sorumlu });
        return course;
    }

    private static Exam Exam(Course course, ExamType type, ExamStatus status) =>
        new() { Course = course, ExamType = type, Format = ExamFormat.AcikUcLu, Status = status };

    private static ClaimsPrincipal Principal(User user, bool mustChange = false) =>
        UserClaims.CreatePrincipal(new AuthenticatedUser(user.Id, user.Email, user.FullName, user.Role, mustChange), new AppBootId());

    // ---------- 1. Rol değiştirme: menü / ana sayfa ----------

    [Fact]
    public void Only_multi_role_user_gets_role_menu()
    {
        Assert.Equal([Head, Instructor], RoleViews.Available(Head));
        Assert.True(RoleViews.HasMultiple(Head));
        // Tek rollü kullanıcıda menü yok
        Assert.False(RoleViews.HasMultiple(Instructor));
        // Görev 31 (Not 15): Dekanlık hesabı da ders verebilir → cookie düzeyinde iki görünüm; anahtarın gösterilmesi ve geçiş
        // veritabanına bağlı (hesabın bölümü olmalı: RoleSwitchService.ViewsAsync)
        Assert.Equal([UserRole.Admin, Instructor], RoleViews.Available(UserRole.Admin));
        Assert.False(RoleViews.HasMultiple(UserRole.Rektorluk));
        Assert.Equal("Bölüm Başkanı", RoleViews.DisplayName(Head));
        Assert.Equal("Öğretim Elemanı", RoleViews.DisplayName(Instructor));
    }

    [Fact]
    public void Switching_view_changes_home_page_but_not_authorization_role()
    {
        var principal = Principal(_head);
        // Varsayılan görünüm: Bölüm Başkanı → bölüm yönetimi sayfaları
        Assert.Equal(Head, principal.GetActiveRole());
        Assert.Equal("/yonetim", principal.GetStartUrl());

        var asInstructor = principal.WithActiveRole(Instructor)!;
        Assert.Equal(Instructor, asInstructor.GetActiveRole());
        Assert.Equal("/derslerim", asInstructor.GetStartUrl());
        // Yetki rolü (sunucudaki tüm kontroller) DEĞİŞMEZ; kimlik ve oturum bilgileri korunur
        Assert.Equal(Head, asInstructor.GetRole());
        Assert.Equal(_head.Id, asInstructor.GetUserId());
        Assert.Equal(principal.FindFirstValue(UserClaims.BootIdType), asInstructor.FindFirstValue(UserClaims.BootIdType));
        Assert.True(asInstructor.IsInRole(RoleNames.BolumBaskani));

        // Geri dönüş: tek görünüm claim'i kalır
        var back = asInstructor.WithActiveRole(Head)!;
        Assert.Equal(Head, back.GetActiveRole());
        Assert.Single(back.FindAll(UserClaims.ActiveRoleType));
    }

    [Fact]
    public void Single_role_user_cannot_pick_other_view()
    {
        Assert.Null(Principal(_instructor).WithActiveRole(Head));
        Assert.Null(Principal(_dean).WithActiveRole(Head));
        Assert.Equal("/derslerim", Principal(_instructor).GetStartUrl());
        Assert.Equal("/yonetim", Principal(_dean).GetStartUrl());
    }

    [Fact]
    public void Forged_active_role_claim_is_ignored()
    {
        // Elle eklenmiş geçersiz görünüm (tek rollü kullanıcıda Bölüm Başkanı) → asıl rol kullanılır
        var principal = Principal(_instructor);
        ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim(UserClaims.ActiveRoleType, nameof(UserRole.BolumBaskani)));
        Assert.Equal(Instructor, principal.GetActiveRole());
        Assert.Equal("/derslerim", principal.GetStartUrl());
    }

    [Fact]
    public async Task Role_switch_is_written_to_audit_log_and_invalid_requests_are_refused()
    {
        var service = new RoleSwitchService(_db, new AuditService(_db));

        var switched = await service.SwitchAsync(Principal(_head), "OgretimUyesi");
        Assert.NotNull(switched);
        var log = await _db.AuditLogs.SingleAsync();
        Assert.Equal(AuditAction.RoleViewSwitched, log.Action);
        Assert.Equal(_head.Id, log.UserId);
        Assert.Equal(_bm.Id, log.DepartmentId);
        Assert.Equal("Rol değiştirildi: Bölüm Başkanı → Öğretim Elemanı (yetki değişmez).", log.Description);
        Assert.Equal("Rol değiştirme", AuditLabels.ActionName(log.Action));

        // Aynı görünüm tekrar seçilirse kayıt yazılmaz; geçersiz istekler reddedilir ve kayıt yazılmaz
        Assert.NotNull(await service.SwitchAsync(switched!, "OgretimUyesi"));
        Assert.Null(await service.SwitchAsync(Principal(_instructor), "BolumBaskani"));
        Assert.Null(await service.SwitchAsync(Principal(_dean), "OgretimUyesi"));
        Assert.Null(await service.SwitchAsync(Principal(_head), "Admin"));
        Assert.Null(await service.SwitchAsync(Principal(_head), "99"));
        Assert.Null(await service.SwitchAsync(Principal(_head), null));
        Assert.Null(await service.SwitchAsync(Principal(_head, mustChange: true), "OgretimUyesi"));
        Assert.Null(await service.SwitchAsync(new ClaimsPrincipal(new ClaimsIdentity()), "OgretimUyesi"));
        Assert.Equal(1, await _db.AuditLogs.CountAsync());
    }

    [Fact]
    public async Task Instructor_view_lists_only_own_and_assistant_courses()
    {
        // Bölüm Başkanı görünümü: bölümün tüm dersleri (başka bölüm yok)
        var all = await _courses.GetTermCoursesAsync(null, _head.Id, Head);
        Assert.Equal(["3301753", "3301767", "3301778"], all.Select(c => c.Code).Order());

        // Öğretim Elemanı görünümü: kendi dersi + yardımcı olduğu ders
        Assert.True(RoleViews.OwnCoursesOnly(Head, Instructor));
        Assert.False(RoleViews.OwnCoursesOnly(Head, Head));
        Assert.False(RoleViews.OwnCoursesOnly(Instructor, Instructor));
        var own = await _courses.GetTermCoursesAsync(null, _head.Id, Head, ownOnly: true);
        Assert.Equal(["3301753", "3301778"], own.Select(c => c.Code).Order());
        Assert.True(own.Single(c => c.Code == "3301753").IsAssistant);
    }

    [Fact]
    public async Task Authorization_is_the_same_in_both_views()
    {
        // Görünüm Öğretim Elemanı olsa da sunucu asıl rolü (Bölüm Başkanı) kullanır: bölüm dersi görüntülenir,
        // başka bölüm yine kapalı, eğitmeni olmadığı ders yine salt okunur
        var asInstructor = Principal(_head).WithActiveRole(Instructor)!;
        var role = asInstructor.GetRole();
        Assert.Equal(CourseAccessStatus.Allowed, (await _courses.GetCourseForUserAsync(_cloudCourse.Id, _head.Id, role)).Status);
        Assert.Equal(CourseAccessStatus.Forbidden, (await _courses.GetCourseForEditAsync(_cloudCourse.Id, _head.Id, role)).Status);
        Assert.Equal(CourseAccessStatus.Forbidden, (await _courses.GetCourseForUserAsync(_foreignCourse.Id, _head.Id, role)).Status);
        Assert.True((await new EvaluationStatusService(_db).GetAsync(null, _head.Id, role)).Ok);
    }

    // ---------- 2a. Derslere öğretim elemanı atama (Yönerge §2) ----------

    [Fact]
    public async Task Head_assigns_and_removes_instructors_only_in_own_department()
    {
        var audit = new AuditService(_db);
        var courses = new CourseService(_db, audit);

        // Birden fazla öğretim elemanı atanır
        Assert.Equal(InstructorUpdateStatus.Ok,
            (await courses.SetCourseInstructorsAsync(_cloudCourse.Id, [_instructor.Id, _candidate.Id], _head.Id, Head)).Status);
        var instructors = await courses.GetCourseInstructorsAsync(_cloudCourse.Id, _head.Id, Head);
        Assert.Equal(["myalin", "saydogan"], instructors.Where(i => i.Role == InstructorRole.Sorumlu).Select(i => i.FullName).Order());

        // Kaldırılır
        Assert.Equal(InstructorUpdateStatus.Ok,
            (await courses.SetCourseInstructorsAsync(_cloudCourse.Id, [_candidate.Id], _head.Id, Head)).Status);
        Assert.Equal(["myalin"], (await courses.GetCourseInstructorsAsync(_cloudCourse.Id, _head.Id, Head)).Select(i => i.FullName));
        Assert.Contains(await _db.AuditLogs.Select(a => a.Action).ToListAsync(), a => a == AuditAction.CourseInstructorRemoved);

        // Başka bölümün dersi ve başka bölümün öğretim elemanı: sunucuda reddedilir
        Assert.Equal(InstructorUpdateStatus.Forbidden,
            (await courses.SetCourseInstructorsAsync(_foreignCourse.Id, [_candidate.Id], _head.Id, Head)).Status);
        Assert.Empty(await courses.GetAssignableInstructorsAsync(_foreignCourse.Id, _head.Id, Head));
        Assert.Equal(InstructorUpdateStatus.Invalid,
            (await courses.SetCourseInstructorsAsync(_cloudCourse.Id, [_foreign.Id], _head.Id, Head)).Status);
        // Öğretim elemanı atama yapamaz
        Assert.Equal(InstructorUpdateStatus.Forbidden,
            (await courses.SetCourseInstructorsAsync(_cloudCourse.Id, [_instructor.Id], _instructor.Id, Instructor)).Status);
        Assert.Equal(["myalin"], (await courses.GetCourseInstructorsAsync(_cloudCourse.Id, _head.Id, Head)).Select(i => i.FullName));
    }

    // ---------- 2b. Hesaplar ve şifre talepleri: sadece kendi bölümü ----------

    [Fact]
    public async Task Head_manages_accounts_of_own_department_only()
    {
        var users = new UserManagementService(_db);
        // Kendi bölümü: pasifleştir / aktif yap / geçici şifre (rastgele, ilk girişte değişim zorunlu)
        Assert.Equal(UserActionStatus.Ok, (await users.SetActiveAsync(_candidate.Id, false, _head.Id, Head)).Status);
        Assert.Equal(UserActionStatus.Ok, (await users.SetActiveAsync(_candidate.Id, true, _head.Id, Head)).Status);
        var reset = await users.ResetPasswordAsync(_candidate.Id, _head.Id, Head);
        Assert.True(reset.Ok);
        Assert.True(reset.TemporaryPassword!.Length >= 12);
        Assert.True((await _db.Users.AsNoTracking().SingleAsync(u => u.Id == _candidate.Id)).MustChangePassword);

        // Başka bölümün kullanıcısı: sunucuda reddedilir, listede görünmez
        Assert.Equal(UserActionStatus.Forbidden, (await users.SetActiveAsync(_foreign.Id, false, _head.Id, Head)).Status);
        Assert.Equal(UserActionStatus.Forbidden, (await users.ResetPasswordAsync(_foreign.Id, _head.Id, Head)).Status);
        var list = await users.GetUsersAsync(null, _head.Id, Head);
        Assert.DoesNotContain(list!, u => u.Id == _foreign.Id || u.Id == _otherHead.Id);
        Assert.True((await _db.Users.AsNoTracking().SingleAsync(u => u.Id == _foreign.Id)).IsActive);
        // Dekanlık tüm fakülteyi görür
        Assert.Contains((await users.GetUsersAsync(null, _dean.Id, UserRole.Admin))!, u => u.Id == _foreign.Id);
    }

    [Fact]
    public async Task Head_processes_password_requests_of_own_department_only()
    {
        var resets = new PasswordResetService(_db);
        await resets.CreateRequestAsync("myalin@selcuk.edu.tr");
        await resets.CreateRequestAsync("coz@selcuk.edu.tr");
        var own = await _db.PasswordResetRequests.Where(r => r.UserId == _candidate.Id).Select(r => r.Id).SingleAsync();
        var foreign = await _db.PasswordResetRequests.Where(r => r.UserId == _foreign.Id).Select(r => r.Id).SingleAsync();

        Assert.Equal([own], (await resets.GetRequestsAsync(PasswordResetStatus.Bekliyor, _head.Id, Head))!.Select(r => r.Id));
        Assert.Equal(PasswordResetActionStatus.Forbidden, (await resets.ApproveAsync(foreign, _head.Id, Head)).Status);
        Assert.Equal(PasswordResetActionStatus.Forbidden, (await resets.RejectAsync(foreign, _head.Id, Head)).Status);

        var approved = await resets.ApproveAsync(own, _head.Id, Head);
        Assert.True(approved.Ok);
        Assert.True(approved.TemporaryPassword!.Length >= 12);
        Assert.True((await _db.Users.AsNoTracking().SingleAsync(u => u.Id == _candidate.Id)).MustChangePassword);
        Assert.Equal(PasswordResetStatus.Bekliyor, (await _db.PasswordResetRequests.AsNoTracking().SingleAsync(r => r.Id == foreign)).Status);
        // EEM başkanı kendi bölümünün talebini görür. Görev 37 (Madde 2): Dekanlık öğretim elemanı taleplerini görmez (önce 1)
        Assert.Equal([foreign], (await resets.GetRequestsAsync(PasswordResetStatus.Bekliyor, _otherHead.Id, Head))!.Select(r => r.Id));
        Assert.Equal(0, await resets.CountPendingAsync(_dean.Id, UserRole.Admin));
    }

    // ---------- 2c. Değerlendirme Durumu ----------

    [Fact]
    public async Task Evaluation_status_counts_components_per_course()
    {
        var report = await new EvaluationStatusService(_db).GetAsync(null, _head.Id, Head);
        Assert.True(report.Ok);
        Assert.Equal("Bilgisayar Mühendisliği", report.DepartmentName);
        Assert.Equal("2026-2027 Güz", report.TermName);
        Assert.Equal(["3301753", "3301767", "3301778"], report.Courses.Select(c => c.Code).Order());

        var heads = report.Courses.Single(c => c.Code == "3301778");
        Assert.True(heads.Ready);
        Assert.Equal((2, 0, 0), (heads.CompletedCount, heads.DraftCount, heads.NotEnteredCount));

        var cloud = report.Courses.Single(c => c.Code == "3301767");
        Assert.False(cloud.Ready);
        Assert.Equal(["Final"], cloud.Missing);
        Assert.Equal(["Ara Sınav %40 Tamamlandı", "Final %60 Taslak"],
            cloud.Components.Select(c => $"{c.Name} %{c.WeightPercent} {c.StateText}"));

        var data = report.Courses.Single(c => c.Code == "3301753");
        Assert.False(data.Ready);
        Assert.Equal((0, 0, 2), (data.CompletedCount, data.DraftCount, data.NotEnteredCount));
        Assert.Equal("saydogan", data.Instructors);   // sadece sorumlu (başkan yardımcı)

        // Bölüm toplamı
        Assert.Equal(1, report.ReadyCount);
        Assert.Equal((3, 1, 2), (report.CompletedCount, report.DraftCount, report.NotEnteredCount));
    }

    [Fact]
    public void Makeup_counts_for_final_like_term_evaluation_card()
    {
        ExamInfo Info(ExamType type, ExamStatus status) => new(0, 0, type, ExamFormat.AcikUcLu, status, 1);
        var exams = new[] { Info(ExamType.Vize, ExamStatus.Tamamlandi), Info(ExamType.Butunleme, ExamStatus.Tamamlandi) };

        var components = EvaluationStatusService.Components(AssessmentPlans.Default, exams);
        Assert.Equal(["Ara Sınav Tamamlandı", "Final Girilmedi", "Bütünleme Tamamlandı"], components.Select(c => $"{c.Name} {c.StateText}"));
        Assert.Null(components[^1].WeightPercent);
        Assert.Empty(AssessmentPlans.MissingComponents(AssessmentPlans.Default, exams));   // Dönem Değerlendirme açılır
    }

    [Fact]
    public async Task Evaluation_status_is_department_scoped_on_server()
    {
        var service = new EvaluationStatusService(_db);
        // Başkan başka bölümü isteyemez; öğretim elemanı hiç göremez
        Assert.Equal(ReportStatus.Forbidden, (await service.GetAsync(_eem.Id, _head.Id, Head)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await service.GetAsync(null, _instructor.Id, Instructor)).Status);
        Assert.Equal([_bm.Id], (await service.GetDepartmentOptionsAsync(_head.Id, Head)).Select(d => d.Id));

        // EEM başkanı kendi bölümü
        var eem = await service.GetAsync(null, _otherHead.Id, Head);
        Assert.Equal(["3302101"], eem.Courses.Select(c => c.Code));
        Assert.Equal((0, 1, 1), (eem.CompletedCount, eem.DraftCount, eem.NotEnteredCount));
        // Görev 37 (Madde 11): Değerlendirme Durumu Dekanlık'tan kaldırıldı (önce her bölümü görüyordu) — sunucuda Forbidden
        Assert.Equal(ReportStatus.Forbidden, (await service.GetAsync(_eem.Id, _dean.Id, UserRole.Admin)).Status);
        Assert.Equal(ReportStatus.Forbidden, (await service.GetAsync(_bm.Id, _dean.Id, UserRole.Admin)).Status);
        Assert.False(EvaluationStatusService.CanView(UserRole.Admin));
    }

    // ---------- 3. Dosya adı ve Soru Bankası bağlama alanı ----------

    [Theory]
    [InlineData(ExamType.Vize, 1, "AraSinav")]
    [InlineData(ExamType.Vize, 2, "AraSinav2")]
    [InlineData(ExamType.Final, 1, "Final")]
    [InlineData(ExamType.Butunleme, 1, "Butunleme")]
    [InlineData(ExamType.Proje, 1, "Proje")]
    [InlineData(ExamType.Odev, 1, "Odev1")]
    [InlineData(ExamType.Uygulama, 1, "Uygulama")]
    [InlineData(ExamType.KisaSinav, 2, "KisaSinav2")]
    public void File_names_use_real_component_name(ExamType type, int sequence, string expected)
    {
        Assert.Equal(expected, ExamLabels.FileKey(type, sequence));
        Assert.DoesNotContain("Vize", ExamLabels.FileKey(type, sequence));
        Assert.Equal($"SoruAnalizi_3301767_{expected}.xlsx", QuestionAnalysisExcel.FileName("3301767", type, sequence));
    }

    [Fact]
    public void Link_field_typing_filters_but_never_selects()
    {
        BankQuestion Q(string key, string text) => new(key, text, []);
        var picker = new LinkTargetPicker([Q("k1", "Bulut bilişimin temel özelliği nedir?"), Q("k2", "IaaS hangi hizmet modelidir?"), Q("k3", "Bulut maliyet modeli")]);

        picker.SetFilter("bulut");
        Assert.Equal(["k1", "k3"], picker.Visible.Select(q => q.Key));
        Assert.Null(picker.SelectedKey);           // önceden ilk öğe kendiliğinden seçiliyordu
        picker.SetFilter("BULUT BİLİŞİM");          // Türkçe büyük harf
        Assert.Equal(["k1"], picker.Visible.Select(q => q.Key));
        Assert.Null(picker.SelectedKey);

        picker.Select("k1");                        // kullanıcı tıkladı
        Assert.Equal("k1", picker.SelectedKey);
        picker.SetFilter("hizmet");                 // tekrar yazmak seçimi değiştirmez
        Assert.Equal(["k2"], picker.Visible.Select(q => q.Key));
        Assert.Equal("k1", picker.SelectedKey);
        picker.Select("yok");                       // listede olmayan anahtar yok sayılır
        Assert.Equal("k1", picker.SelectedKey);
        picker.SetFilter(null);
        Assert.Equal(3, picker.Visible.Count);
    }
}
