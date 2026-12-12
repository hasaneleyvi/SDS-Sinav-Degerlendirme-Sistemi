using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 22-A: işlem (denetim) kaydı ve hata kaydı. Her ana işlem türünden kayıt düşer, şifre/geçici şifre/hash
/// kayda yazılmaz, kayıtları sadece Dekanlık görür, hata kaydı uygulamayı çökertmez.
/// </summary>
public sealed class AuditLogTests : IDisposable
{
    private const string OwnPassword = "Sifre1234x";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly AppDbContext _db;
    private readonly Department _bm;
    private readonly Department _eem;
    private readonly User _dean;
    private readonly User _head;
    private readonly User _owner;
    private readonly User _colleague;
    private readonly AcademicTerm _term;
    private readonly Course _course;

    public AuditLogTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        _db = new AppDbContext(_options);
        _db.Database.EnsureCreated();

        _term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        _bm = TestDepartments.New();
        _eem = TestDepartments.New("Elektrik-Elektronik Mühendisliği", "EEM", _bm.Faculty);
        _dean = NewUser("hkaplan", "10001", UserRole.Admin, null);
        _head = NewUser("myildirim", "10002", UserRole.BolumBaskani, _bm);
        _owner = NewUser("saydogan", "10003", UserRole.OgretimUyesi, _bm);
        _colleague = NewUser("ekaratas", "10004", UserRole.OgretimUyesi, _bm);
        _course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = _term, Department = _bm, EducationType = EducationType.Normal, ClassLevel = 4 };
        _course.CourseInstructors.Add(new CourseInstructor { Course = _course, User = _owner, Role = InstructorRole.Sorumlu });
        _db.AddRange(_dean, _head, _owner, _colleague, _course, _eem);
        _db.GradingRules.Add(GradingRuleService.CreateRule(_term, GradeRules.Default));
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, _bm, _head);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static User NewUser(string name, string number, UserRole role, Department? department)
    {
        var user = new User
        {
            Email = $"{name}@selcuk.edu.tr", FullName = $"Ad {name}", EmployeeNumber = number, Role = role,
            Department = department, MustChangePassword = false
        };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, OwnPassword);
        return user;
    }

    private Task<List<AuditLog>> LogsAsync(AuditAction action) =>
        _db.AuditLogs.AsNoTracking().Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync();

    private async Task<AuditLog> SingleLogAsync(AuditAction action) => Assert.Single(await LogsAsync(action));

    // Hiçbir kayıtta şifre, geçici şifre veya hash geçmez
    private async Task AssertNoSecretsAsync(params string[] secrets)
    {
        var hashes = await _db.Users.AsNoTracking().Select(u => u.PasswordHash).ToListAsync();
        foreach (var log in await _db.AuditLogs.AsNoTracking().ToListAsync())
        {
            foreach (var secret in secrets.Concat(hashes).Where(s => !string.IsNullOrEmpty(s)))
            {
                Assert.DoesNotContain(secret, log.Description);
                Assert.DoesNotContain(secret, log.UserName);
            }
        }
    }

    // ---------- Giriş / çıkış / şifre ----------

    [Fact]
    public async Task Login_Success_IsLoggedWithUserAndDepartment()
    {
        var result = await new AuthService(_db).LoginAsync("saydogan@selcuk.edu.tr", OwnPassword);

        Assert.True(result.Succeeded);
        var log = await SingleLogAsync(AuditAction.LoginSucceeded);
        Assert.Equal(_owner.Id, log.UserId);
        Assert.Equal(_owner.FullName, log.UserName);
        Assert.Equal(_bm.Id, log.DepartmentId);
        await AssertNoSecretsAsync(OwnPassword);
    }

    [Fact]
    public async Task Login_WrongPassword_IsLoggedAsFailed_WithoutPassword()
    {
        await new AuthService(_db).LoginAsync("saydogan@selcuk.edu.tr", "YanlisSifre99");

        var log = await SingleLogAsync(AuditAction.LoginFailed);
        Assert.Equal(_owner.Id, log.UserId);
        Assert.Contains("hatalı şifre", log.Description);
        Assert.Empty(await LogsAsync(AuditAction.LoginSucceeded));
        await AssertNoSecretsAsync("YanlisSifre99", OwnPassword);
    }

    [Fact]
    public async Task Login_UnknownEmail_IsLoggedWithoutUserId()
    {
        await new AuthService(_db).LoginAsync("yok@selcuk.edu.tr", "Deneme123");

        var log = await SingleLogAsync(AuditAction.LoginFailed);
        Assert.Null(log.UserId);
        Assert.Equal("yok@selcuk.edu.tr", log.UserName);
        await AssertNoSecretsAsync("Deneme123");
    }

    [Fact]
    public async Task ChangePassword_IsLogged_WithoutOldOrNewPassword()
    {
        var result = await new AuthService(_db).ChangePasswordAsync(_owner.Id, OwnPassword, "YeniSifre2026!");

        Assert.True(result.Succeeded);
        var log = await SingleLogAsync(AuditAction.PasswordChanged);
        Assert.Equal(_owner.Id, log.UserId);
        await AssertNoSecretsAsync(OwnPassword, "YeniSifre2026!");
    }

    // ---------- Kullanıcılar ----------

    [Fact]
    public async Task CreateUser_IsLogged_WithoutTemporaryPassword()
    {
        var service = new UserManagementService(_db);
        var result = await service.CreateAsync(new UserForm
        {
            Title = "Arş. Gör.", FirstName = "Mert", LastName = "Yalın", Email = "myalin@selcuk.edu.tr",
            EmployeeNumber = "10009", Role = UserRole.OgretimUyesi, DepartmentId = _bm.Id
        }, _dean.Id, UserRole.Admin);

        Assert.True(result.Ok);
        var log = await SingleLogAsync(AuditAction.UserCreated);
        Assert.Equal(_dean.Id, log.UserId);
        Assert.Equal(AuditTargets.User, log.TargetType);
        Assert.Equal(result.UserId, log.TargetId);
        Assert.Equal(_bm.Id, log.DepartmentId);
        Assert.Contains("myalin@selcuk.edu.tr", log.Description);
        await AssertNoSecretsAsync(result.TemporaryPassword!);
    }

    [Fact]
    public async Task ResetPassword_IsLogged_WithoutTemporaryPassword()
    {
        var result = await new UserManagementService(_db).ResetPasswordAsync(_owner.Id, _dean.Id, UserRole.Admin);

        Assert.True(result.Ok);
        var log = await SingleLogAsync(AuditAction.PasswordReset);
        Assert.Equal(_owner.Id, log.TargetId);
        await AssertNoSecretsAsync(result.TemporaryPassword!);
    }

    [Fact]
    public async Task UpdateUser_WithRoleChange_LogsUpdateAndRoleChange()
    {
        var service = new UserManagementService(_db);
        // Görev 36: Dekanlık rolü artık formdan verilemez (Öğretim Üyesi → Dekanlık yerine ters yön denenir): ikinci bir Dekanlık
        // hesabı (eski veri) Öğretim Üyesi yapılır. Kayıt kuralı aynı: düzenleme + rol değişikliği iki ayrı satır.
        _colleague.Role = UserRole.Admin;
        _colleague.DepartmentId = null;
        await _db.SaveChangesAsync();
        var result = await service.UpdateAsync(_colleague.Id, new UserForm
        {
            FirstName = "Elif", LastName = "Karataş", Email = _colleague.Email, EmployeeNumber = _colleague.EmployeeNumber,
            Role = UserRole.OgretimUyesi, DepartmentId = _bm.Id
        }, _dean.Id, UserRole.Admin);

        Assert.True(result.Ok);
        Assert.Single(await LogsAsync(AuditAction.UserUpdated));
        var role = await SingleLogAsync(AuditAction.UserRoleChanged);
        Assert.Contains("→", role.Description);
    }

    [Fact]
    public async Task SetActive_LogsDeactivateAndActivate()
    {
        var service = new UserManagementService(_db);
        await service.SetActiveAsync(_colleague.Id, false, _dean.Id, UserRole.Admin);
        await service.SetActiveAsync(_colleague.Id, true, _dean.Id, UserRole.Admin);

        Assert.Single(await LogsAsync(AuditAction.UserDeactivated));
        Assert.Single(await LogsAsync(AuditAction.UserActivated));
    }

    [Fact]
    public async Task ForbiddenAction_WritesNoLog()
    {
        // Öğretim üyesi kullanıcı ekleyemez → kayıt da yok
        var result = await new UserManagementService(_db).CreateAsync(new UserForm
        {
            FirstName = "X", LastName = "Y", Email = "xy@selcuk.edu.tr", EmployeeNumber = "99999", Role = UserRole.OgretimUyesi
        }, _owner.Id, UserRole.OgretimUyesi);

        Assert.False(result.Ok);
        Assert.Empty(await _db.AuditLogs.ToListAsync());
    }

    // ---------- Şifre talepleri ----------

    [Fact]
    public async Task PasswordRequest_ApproveAndReject_AreLogged_WithoutTemporaryPassword()
    {
        var service = new PasswordResetService(_db);
        await service.CreateRequestAsync(_owner.Email);
        await service.CreateRequestAsync(_colleague.Email);
        var requests = await _db.PasswordResetRequests.OrderBy(r => r.Id).ToListAsync();

        var approved = await service.ApproveAsync(requests[0].Id, _head.Id, UserRole.BolumBaskani);
        await service.RejectAsync(requests[1].Id, _head.Id, UserRole.BolumBaskani);

        Assert.Equal(PasswordResetActionStatus.Ok, approved.Status);
        var approveLog = await SingleLogAsync(AuditAction.PasswordRequestApproved);
        Assert.Equal(_head.Id, approveLog.UserId);
        Assert.Equal(_bm.Id, approveLog.DepartmentId);
        Assert.Single(await LogsAsync(AuditAction.PasswordRequestRejected));
        await AssertNoSecretsAsync(approved.TemporaryPassword!);
    }

    // ---------- Bölümler ----------

    [Fact]
    public async Task Department_AddUpdateAndHead_AreLogged()
    {
        var service = new DepartmentService(_db);
        var added = await service.AddAsync(new DepartmentForm { Name = "Makine Mühendisliği", Code = "MM" }, UserRole.Admin, _dean.Id);
        await service.UpdateAsync(added.DepartmentId, new DepartmentForm { Name = "Makine Müh.", Code = "MM" }, UserRole.Admin, _dean.Id);
        await service.SetHeadAsync(_bm.Id, _colleague.Id, UserRole.Admin, _dean.Id);

        Assert.Equal(added.DepartmentId, (await SingleLogAsync(AuditAction.DepartmentCreated)).DepartmentId);
        Assert.Single(await LogsAsync(AuditAction.DepartmentUpdated));
        var head = await SingleLogAsync(AuditAction.DepartmentHeadAssigned);
        Assert.Equal(_dean.Id, head.UserId);
        Assert.Contains(_colleague.FullName, head.Description);
        Assert.Contains(_head.FullName, head.Description);   // önceki başkan
    }

    // ---------- Ders eğitmenleri ve yardımcılar ----------

    [Fact]
    public async Task Assistant_AssignAndRemove_AreLogged()
    {
        var courses = new CourseService(_db);
        await courses.AddAssistantAsync(_course.Id, _colleague.Id, _owner.Id, UserRole.OgretimUyesi);
        await courses.RemoveAssistantAsync(_course.Id, _colleague.Id, _owner.Id, UserRole.OgretimUyesi);

        var assigned = await SingleLogAsync(AuditAction.AssistantAssigned);
        Assert.Equal(_owner.Id, assigned.UserId);
        Assert.Equal(_course.Id, assigned.TargetId);
        Assert.Equal(_bm.Id, assigned.DepartmentId);
        Assert.Contains(_colleague.FullName, assigned.Description);
        Assert.Contains("3301767", assigned.Description);
        Assert.Single(await LogsAsync(AuditAction.AssistantRemoved));
    }

    [Fact]
    public async Task CourseInstructors_AssignAndRemove_AreLogged()
    {
        var courses = new CourseService(_db);
        await courses.SetCourseInstructorsAsync(_course.Id, [_colleague.Id], _head.Id, UserRole.BolumBaskani);

        Assert.Contains(_colleague.FullName, (await SingleLogAsync(AuditAction.CourseInstructorAssigned)).Description);
        Assert.Contains(_owner.FullName, (await SingleLogAsync(AuditAction.CourseInstructorRemoved)).Description);
    }

    // ---------- Dönemler, kurallar, optik ----------

    [Fact]
    public async Task Term_AddActivateAndTransfer_AreLogged()
    {
        var terms = new TermService(_db);
        var added = await terms.AddTermAsync("2026-2027", Semester.Bahar, UserRole.Admin, _dean.Id);
        await terms.CopyCoursesAsync(_term.Id, added.TermId, _dean.Id, UserRole.Admin);
        await terms.SetActiveAsync(added.TermId, UserRole.Admin, _dean.Id);

        Assert.Contains("2026-2027 Bahar", (await SingleLogAsync(AuditAction.TermCreated)).Description);
        Assert.Contains("1 ders kopyalandı", (await SingleLogAsync(AuditAction.CoursesTransferred)).Description);
        Assert.Equal(added.TermId, (await SingleLogAsync(AuditAction.TermActivated)).TargetId);
    }

    [Fact]
    public async Task GradingRule_Save_IsLogged()
    {
        var result = await new GradingRuleService(_db).SaveRuleAsync(_term.Id, GradeRules.Default, UserRole.Admin, _dean.Id);

        Assert.True(result.Ok);
        Assert.Contains("Ara Sınav %40, Final %60", (await SingleLogAsync(AuditAction.GradingRuleChanged)).Description);
    }

    private sealed class TestEnvironment : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Sds.Web";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    [Fact]
    public async Task OptikSettings_Save_IsLogged()
    {
        var service = new OptikSettingsService(_db, new OptikParser(), new TestEnvironment());
        var result = await service.SaveAsync(service.GetDefaults(), UserRole.Admin, _dean.Id);

        Assert.Equal(OptikSettingsStatus.Ok, result.Status);
        var log = await SingleLogAsync(AuditAction.OptikSettingsChanged);
        Assert.Equal(_dean.Id, log.UserId);
        Assert.Contains("öğrenci no", log.Description);
    }

    // ---------- Sınavlar ----------

    [Fact]
    public async Task Exam_CreateAndDelete_AreLogged_WithoutPassword()
    {
        var exams = new ExamService(_db, new CourseService(_db));
        var created = await exams.CreateExamAsync(_course.Id, ExamType.Vize, ExamFormat.CoktanSecmeli, _owner.Id, UserRole.OgretimUyesi);
        var deleted = await exams.DeleteExamAsync(created.Exam!.Id, OwnPassword, _owner.Id, UserRole.OgretimUyesi);

        Assert.Equal(DeleteExamStatus.Deleted, deleted);
        var create = await SingleLogAsync(AuditAction.ExamCreated);
        Assert.Equal(AuditTargets.Exam, create.TargetType);
        Assert.Equal(_bm.Id, create.DepartmentId);
        Assert.Contains("Ara Sınav", create.Description);
        Assert.Contains("Ara Sınav", (await SingleLogAsync(AuditAction.ExamDeleted)).Description);
        await AssertNoSecretsAsync(OwnPassword);
    }

    [Fact]
    public async Task Exam_DeleteWithWrongPassword_IsNotLoggedAsDeleted()
    {
        var exams = new ExamService(_db, new CourseService(_db));
        var created = await exams.CreateExamAsync(_course.Id, ExamType.Vize, ExamFormat.CoktanSecmeli, _owner.Id, UserRole.OgretimUyesi);
        await exams.DeleteExamAsync(created.Exam!.Id, "yanlis", _owner.Id, UserRole.OgretimUyesi);

        Assert.Empty(await LogsAsync(AuditAction.ExamDeleted));
    }

    // ---------- İşlem Kayıtları sayfası: yetki ve filtre ----------

    [Theory]
    [InlineData(UserRole.BolumBaskani)]
    [InlineData(UserRole.OgretimUyesi)]
    public async Task Search_NonAdmin_IsDenied(UserRole role)
    {
        var audit = new AuditService(_db);
        await audit.LogAsync(AuditAction.LoginSucceeded, _owner.Id, "Giriş yapıldı.");

        Assert.Null(await audit.SearchAsync(new AuditLogFilter(), role));
        Assert.Null(await audit.GetUserOptionsAsync(role));
        Assert.Null(await new ErrorLogService(_options).SearchAsync(0, 25, role));
    }

    [Fact]
    public async Task Search_Admin_FiltersAndOrdersNewestFirst()
    {
        var audit = new AuditService(_db);
        await audit.LogAsync(AuditAction.LoginSucceeded, _owner.Id, "1", departmentId: _bm.Id);
        await audit.LogAsync(AuditAction.ExamCreated, _owner.Id, "2", departmentId: _bm.Id);
        await audit.LogAsync(AuditAction.LoginSucceeded, _dean.Id, "3");
        await audit.LogAsync(AuditAction.LoginSucceeded, _head.Id, "4", departmentId: _eem.Id);

        var all = await audit.SearchAsync(new AuditLogFilter(), UserRole.Admin);
        Assert.Equal(["4", "3", "2", "1"], all!.Rows.Select(r => r.Description));
        Assert.Equal(4, all.TotalCount);

        var logins = await audit.SearchAsync(new AuditLogFilter(Action: AuditAction.LoginSucceeded), UserRole.Admin);
        Assert.Equal(3, logins!.TotalCount);
        var byUser = await audit.SearchAsync(new AuditLogFilter(UserId: _owner.Id), UserRole.Admin);
        Assert.Equal(["2", "1"], byUser!.Rows.Select(r => r.Description));
        var byDepartment = await audit.SearchAsync(new AuditLogFilter(DepartmentId: _bm.Id), UserRole.Admin);
        Assert.Equal(2, byDepartment!.TotalCount);
        Assert.All(byDepartment.Rows, r => Assert.Equal(_bm.Name, r.DepartmentName));

        // Tarih: bugün dahil → hepsi; yarından itibaren → hiçbiri
        var today = DateTime.Now.Date;
        Assert.Equal(4, (await audit.SearchAsync(new AuditLogFilter(today, today), UserRole.Admin))!.TotalCount);
        Assert.Equal(0, (await audit.SearchAsync(new AuditLogFilter(today.AddDays(1)), UserRole.Admin))!.TotalCount);

        // Sayfalama
        var page = await audit.SearchAsync(new AuditLogFilter(Page: 1, PageSize: 3), UserRole.Admin);
        Assert.Equal(["1"], page!.Rows.Select(r => r.Description));
    }

    [Fact]
    public async Task Log_CopiesUserNameAtThatTime_AndKeepsIp()
    {
        var audit = new AuditService(_db, new ClientInfo { IpAddress = "10.0.0.5" });
        await audit.LogAsync(AuditAction.LoginSucceeded, _owner.Id, "Giriş yapıldı.");
        _owner.FullName = "Yeni Ad";
        await _db.SaveChangesAsync();

        var log = await SingleLogAsync(AuditAction.LoginSucceeded);
        Assert.Equal("Ad saydogan", log.UserName);
        Assert.Equal("10.0.0.5", log.IpAddress);
    }

    // ---------- Hata kaydı ----------

    [Fact]
    public async Task ErrorLog_WritesMessageDetailPathAndUser()
    {
        var errors = new ErrorLogService(_options);
        await errors.LogAsync(new InvalidOperationException("Deneme hatası"), "/sinav/5/giris", _owner.Id);

        var page = await errors.SearchAsync(0, 25, UserRole.Admin);
        var row = Assert.Single(page!.Rows);
        Assert.Equal("Deneme hatası", row.Message);
        Assert.Equal("/sinav/5/giris", row.Path);
        Assert.Equal(_owner.FullName, row.UserName);
        Assert.Contains("InvalidOperationException", row.Detail);
    }

    [Fact]
    public async Task ErrorLog_WhenDatabaseFails_DoesNotThrow()
    {
        // Tablosu olmayan boş veritabanı: yazma başarısız olur ama exception dışarı çıkmaz
        using var empty = new SqliteConnection("DataSource=:memory:");
        empty.Open();
        var broken = new ErrorLogService(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(empty).Options);

        await broken.LogAsync(new Exception("x"), "/", null);
    }

    [Fact]
    public async Task ExceptionHandler_LogsAndLetsErrorPageRender()
    {
        var errors = new ErrorLogService(_options);
        var context = new DefaultHttpContext();
        context.Request.Path = "/sinav/7/excel";

        var handled = await new ErrorLogExceptionHandler(errors).TryHandleAsync(context, new Exception("Excel hatası"), default);

        Assert.False(handled);   // yanıtı UseExceptionHandler("/Error") üretir
        var log = Assert.Single(await _db.ErrorLogs.ToListAsync());
        Assert.Equal("/sinav/7/excel", log.Path);
        Assert.Null(log.UserId);
    }

    [Fact]
    public async Task AuditLog_WhenWriteFails_DoesNotBreakTheCaller()
    {
        // Çok uzun açıklama kesilir; ayrıca tablo yoksa da işlem çağıranı bozmaz
        var audit = new AuditService(_db);
        await audit.LogAsync(AuditAction.LoginSucceeded, _owner.Id, new string('a', 5000));
        Assert.Equal(AuditService.MaxDescriptionLength, (await SingleLogAsync(AuditAction.LoginSucceeded)).Description.Length);

        using var empty = new SqliteConnection("DataSource=:memory:");
        empty.Open();
        using var brokenDb = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(empty).Options);
        await new AuditService(brokenDb).LogAsync(AuditAction.Logout, null, "x");
    }
}
