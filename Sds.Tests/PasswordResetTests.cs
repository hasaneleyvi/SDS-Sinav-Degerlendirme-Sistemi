using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>"Şifremi Unuttum" talebi oluşturma, onay, red ve yetki kontrolleri.</summary>
public sealed class PasswordResetTests : IDisposable
{
    private const string OldPassword = "Eski12345*";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly PasswordResetService _service;
    private readonly int _headId;
    private readonly int _instructorId;
    private readonly int _deanId;
    private readonly int _foreignId;

    public PasswordResetTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _service = new PasswordResetService(_db);

        var hasher = new PasswordHasher<User>();
        User Create(string email, string number, UserRole role)
        {
            var user = new User { Email = email, FullName = email, EmployeeNumber = number, Role = role, MustChangePassword = false };
            user.PasswordHash = hasher.HashPassword(user, OldPassword);
            return user;
        }

        var department = TestDepartments.New();
        var otherDepartment = TestDepartments.New("Elektrik-Elektronik Mühendisliği", "EEM", department.Faculty);
        var head = Create("myildirim@selcuk.edu.tr", "10002", UserRole.BolumBaskani);
        var instructor = Create("saydogan@selcuk.edu.tr", "12345", UserRole.OgretimUyesi);
        var dean = Create("hkaplan@selcuk.edu.tr", "10001", UserRole.Admin);
        var foreign = Create("coz@selcuk.edu.tr", "10008", UserRole.OgretimUyesi);
        head.Department = department;
        instructor.Department = department;
        foreign.Department = otherDepartment;
        _db.Users.AddRange(head, instructor, dean, foreign);
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, department, head);
        _deanId = dean.Id;
        _foreignId = foreign.Id;
        _headId = head.Id;
        _instructorId = instructor.Id;
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private async Task<int> RequestIdAsync(int userId) =>
        (await _db.PasswordResetRequests.SingleAsync(r => r.UserId == userId)).Id;

    [Fact]
    public async Task CreateRequest_SavesPendingRequest()
    {
        // Büyük harf ve boşluk olsa da kullanıcı bulunur
        await _service.CreateRequestAsync("  SAydogan@selcuk.edu.tr ");

        var request = await _db.PasswordResetRequests.SingleAsync();
        Assert.Equal(_instructorId, request.UserId);
        Assert.Equal(PasswordResetStatus.Bekliyor, request.Status);
        Assert.Null(request.ProcessedAt);
    }

    [Fact]
    public async Task CreateRequest_WhenPendingExists_DoesNotCreateSecond()
    {
        await _service.CreateRequestAsync("saydogan@selcuk.edu.tr");
        await _service.CreateRequestAsync("saydogan@selcuk.edu.tr");

        Assert.Equal(1, await _db.PasswordResetRequests.CountAsync());
    }

    [Fact]
    public async Task CreateRequest_AfterProcessed_AllowsNewRequest()
    {
        await _service.CreateRequestAsync("saydogan@selcuk.edu.tr");
        await _service.RejectAsync(await RequestIdAsync(_instructorId), _headId, UserRole.BolumBaskani);

        await _service.CreateRequestAsync("saydogan@selcuk.edu.tr");

        Assert.Equal(2, await _db.PasswordResetRequests.CountAsync());
    }

    [Fact]
    public async Task CreateRequest_UnknownEmail_CreatesNothing()
    {
        await _service.CreateRequestAsync("yok@selcuk.edu.tr");

        Assert.Equal(0, await _db.PasswordResetRequests.CountAsync());
    }

    [Fact]
    public async Task Approve_SetsRandomTemporaryPassword_AndForcesChange()
    {
        await _service.CreateRequestAsync("saydogan@selcuk.edu.tr");

        var result = await _service.ApproveAsync(await RequestIdAsync(_instructorId), _headId, UserRole.BolumBaskani);

        Assert.True(result.Ok);
        var password = result.TemporaryPassword!;
        // Eski kurallı şifre (e-posta öneki + sicil + *) artık üretilmez
        Assert.NotEqual("saydogan12345*", password);
        Assert.DoesNotContain("saydogan", password);
        Assert.True(password.Length >= TemporaryPasswordGenerator.MinimumLength);
        // Veritabanında düz metin yok
        var stored = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == _instructorId);
        Assert.DoesNotContain(password, stored.PasswordHash);

        // Yeni şifreyle giriş yapılabilir, eski şifre artık geçmez, değiştirme zorunlu
        var auth = new AuthService(_db);
        var login = await auth.LoginAsync("saydogan@selcuk.edu.tr", password);
        Assert.True(login.Succeeded);
        Assert.True(login.User!.MustChangePassword);
        Assert.False((await auth.LoginAsync("saydogan@selcuk.edu.tr", OldPassword)).Succeeded);

        var request = await _db.PasswordResetRequests.SingleAsync();
        Assert.Equal(PasswordResetStatus.Onaylandi, request.Status);
        Assert.Equal(_headId, request.ProcessedByUserId);
        Assert.NotNull(request.ProcessedAt);
    }

    [Fact]
    public async Task Reject_MarksRejected_AndKeepsPassword()
    {
        await _service.CreateRequestAsync("saydogan@selcuk.edu.tr");

        var result = await _service.RejectAsync(await RequestIdAsync(_instructorId), _headId, UserRole.BolumBaskani);

        Assert.True(result.Ok);
        var request = await _db.PasswordResetRequests.SingleAsync();
        Assert.Equal(PasswordResetStatus.Reddedildi, request.Status);
        Assert.Equal(_headId, request.ProcessedByUserId);
        Assert.NotNull(request.ProcessedAt);

        var login = await new AuthService(_db).LoginAsync("saydogan@selcuk.edu.tr", OldPassword);
        Assert.True(login.Succeeded);
        Assert.False(login.User!.MustChangePassword);
    }

    [Fact]
    public async Task Instructor_IsForbidden()
    {
        const UserRole role = UserRole.OgretimUyesi;
        await _service.CreateRequestAsync("saydogan@selcuk.edu.tr");
        var requestId = await RequestIdAsync(_instructorId);

        Assert.Equal(PasswordResetActionStatus.Forbidden, (await _service.ApproveAsync(requestId, _instructorId, role)).Status);
        Assert.Equal(PasswordResetActionStatus.Forbidden, (await _service.RejectAsync(requestId, _instructorId, role)).Status);
        Assert.Null(await _service.GetRequestsAsync(PasswordResetStatus.Bekliyor, _instructorId, role));
        Assert.Equal(0, await _service.CountPendingAsync(_instructorId, role));

        Assert.Equal(PasswordResetStatus.Bekliyor, (await _db.PasswordResetRequests.SingleAsync()).Status);
    }

    [Fact]
    public async Task Head_CannotSeeOrProcess_OtherDepartmentOrDeanRequests()
    {
        await _service.CreateRequestAsync("coz@selcuk.edu.tr");
        await _service.CreateRequestAsync("hkaplan@selcuk.edu.tr");
        var foreignRequest = await RequestIdAsync(_foreignId);
        var deanRequest = await RequestIdAsync(_deanId);

        Assert.Empty((await _service.GetRequestsAsync(PasswordResetStatus.Bekliyor, _headId, UserRole.BolumBaskani))!);
        Assert.Equal(0, await _service.CountPendingAsync(_headId, UserRole.BolumBaskani));
        Assert.Equal(PasswordResetActionStatus.Forbidden, (await _service.ApproveAsync(foreignRequest, _headId, UserRole.BolumBaskani)).Status);
        Assert.Equal(PasswordResetActionStatus.Forbidden, (await _service.RejectAsync(deanRequest, _headId, UserRole.BolumBaskani)).Status);
        Assert.All(await _db.PasswordResetRequests.ToListAsync(), r => Assert.Equal(PasswordResetStatus.Bekliyor, r.Status));
    }

    [Fact]
    public async Task Dean_SeesAndProcesses_only_department_heads()
    {
        // Görev 37 (Madde 2): Dekanlık sadece bölüm başkanlarının taleplerini görür/onaylar; öğretim elemanı talebi görünmez
        // (önce: tüm bölümlerin tüm kullanıcıları).
        await _service.CreateRequestAsync("coz@selcuk.edu.tr");
        await _service.CreateRequestAsync("saydogan@selcuk.edu.tr");
        await _service.CreateRequestAsync("myildirim@selcuk.edu.tr");

        Assert.Equal(1, await _service.CountPendingAsync(_deanId, UserRole.Admin));
        Assert.Equal(["myildirim@selcuk.edu.tr"], (await _service.GetRequestsAsync(PasswordResetStatus.Bekliyor, _deanId, UserRole.Admin))!.Select(r => r.Email));
        Assert.Equal(PasswordResetActionStatus.Forbidden, (await _service.ApproveAsync(await RequestIdAsync(_foreignId), _deanId, UserRole.Admin)).Status);
        Assert.Equal(PasswordResetActionStatus.Forbidden, (await _service.RejectAsync(await RequestIdAsync(_instructorId), _deanId, UserRole.Admin)).Status);

        var result = await _service.ApproveAsync(await RequestIdAsync(_headId), _deanId, UserRole.Admin);
        Assert.True(result.Ok);
        Assert.Equal(_deanId, (await _db.PasswordResetRequests.SingleAsync(r => r.UserId == _headId)).ProcessedByUserId);
    }

    [Fact]
    public async Task Approve_OwnRequest_IsRefused()
    {
        await _service.CreateRequestAsync("myildirim@selcuk.edu.tr");

        var result = await _service.ApproveAsync(await RequestIdAsync(_headId), _headId, UserRole.BolumBaskani);

        // Görev 37 (Madde 2): başkanın kendi talebi artık başkanın listesinde bile değil (Dekanlık'a gider) → Forbidden (önce OwnRequest)
        Assert.Equal(PasswordResetActionStatus.Forbidden, result.Status);
        Assert.Empty((await _service.GetRequestsAsync(PasswordResetStatus.Bekliyor, _headId, UserRole.BolumBaskani))!);
        Assert.Null(result.TemporaryPassword);
        Assert.Equal(PasswordResetStatus.Bekliyor, (await _db.PasswordResetRequests.SingleAsync()).Status);
    }

    [Fact]
    public async Task Approve_AlreadyProcessed_IsRefused()
    {
        await _service.CreateRequestAsync("saydogan@selcuk.edu.tr");
        var requestId = await RequestIdAsync(_instructorId);
        await _service.RejectAsync(requestId, _headId, UserRole.BolumBaskani);

        var result = await _service.ApproveAsync(requestId, _headId, UserRole.BolumBaskani);

        Assert.Equal(PasswordResetActionStatus.AlreadyProcessed, result.Status);
    }

    [Fact]
    public async Task GetRequests_ListsByStatus_WithProcessorName()
    {
        await _service.CreateRequestAsync("saydogan@selcuk.edu.tr");
        await _service.CreateRequestAsync("myildirim@selcuk.edu.tr");
        await _service.ApproveAsync(await RequestIdAsync(_instructorId), _headId, UserRole.BolumBaskani);

        var pending = await _service.GetRequestsAsync(PasswordResetStatus.Bekliyor, _headId, UserRole.BolumBaskani);
        var approved = await _service.GetRequestsAsync(PasswordResetStatus.Onaylandi, _headId, UserRole.BolumBaskani);

        // Görev 37 (Madde 2): başkanın kendi talebi Dekanlık'ın listesinde (önce başkanın listesinde "kendi talebi" olarak)
        Assert.Empty(pending!);
        var done = Assert.Single(approved!);
        Assert.Equal("saydogan@selcuk.edu.tr", done.Email);
        Assert.Equal("myildirim@selcuk.edu.tr", done.ProcessedByName);
        Assert.Equal(0, await _service.CountPendingAsync(_headId, UserRole.BolumBaskani));
        Assert.True(Assert.Single((await _service.GetRequestsAsync(PasswordResetStatus.Bekliyor, _deanId, UserRole.Admin))!).Email == "myildirim@selcuk.edu.tr");
    }
}
