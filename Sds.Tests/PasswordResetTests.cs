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

        var head = Create("myildirim@selcuk.edu.tr", "10002", UserRole.BolumBaskani);
        var instructor = Create("saydogan@selcuk.edu.tr", "12345", UserRole.OgretimUyesi);
        _db.Users.AddRange(head, instructor);
        _db.SaveChanges();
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
    public async Task Approve_SetsTemporaryPasswordByRule_AndForcesChange()
    {
        await _service.CreateRequestAsync("saydogan@selcuk.edu.tr");

        var result = await _service.ApproveAsync(await RequestIdAsync(_instructorId), _headId, UserRole.BolumBaskani);

        Assert.True(result.Ok);
        Assert.Equal("saydogan12345*", result.TemporaryPassword);

        // Yeni şifreyle giriş yapılabilir, eski şifre artık geçmez, değiştirme zorunlu
        var auth = new AuthService(_db);
        var login = await auth.LoginAsync("saydogan@selcuk.edu.tr", "saydogan12345*");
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

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.OgretimUyesi)]
    public async Task OtherRoles_AreForbidden(UserRole role)
    {
        await _service.CreateRequestAsync("saydogan@selcuk.edu.tr");
        var requestId = await RequestIdAsync(_instructorId);

        Assert.Equal(PasswordResetActionStatus.Forbidden, (await _service.ApproveAsync(requestId, _headId, role)).Status);
        Assert.Equal(PasswordResetActionStatus.Forbidden, (await _service.RejectAsync(requestId, _headId, role)).Status);
        Assert.Null(await _service.GetRequestsAsync(PasswordResetStatus.Bekliyor, _headId, role));
        Assert.Equal(0, await _service.CountPendingAsync(role));

        Assert.Equal(PasswordResetStatus.Bekliyor, (await _db.PasswordResetRequests.SingleAsync()).Status);
    }

    [Fact]
    public async Task Approve_OwnRequest_IsRefused()
    {
        await _service.CreateRequestAsync("myildirim@selcuk.edu.tr");

        var result = await _service.ApproveAsync(await RequestIdAsync(_headId), _headId, UserRole.BolumBaskani);

        Assert.Equal(PasswordResetActionStatus.OwnRequest, result.Status);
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

        var own = Assert.Single(pending!);
        Assert.True(own.IsOwnRequest);
        var done = Assert.Single(approved!);
        Assert.Equal("saydogan@selcuk.edu.tr", done.Email);
        Assert.Equal("myildirim@selcuk.edu.tr", done.ProcessedByName);
        Assert.Equal(1, await _service.CountPendingAsync(UserRole.BolumBaskani));
    }
}
