using Microsoft.EntityFrameworkCore;
using Sds.Web.Data.Entities;
using Sds.Web.Services;
using Sds.Web.Services.Reports;

namespace Sds.Tests;

/// <summary>Görev 42-E: dekan yardımcısı — bir fakültede birden fazla Dekanlık hesabı, aynı yetkiler; Rektörlük listeler, aktif/pasif yapar.</summary>
public sealed partial class Gorev42Tests
{
    private async Task<User> NewAdminAsync(string login, string number)
    {
        var user = new User
        {
            Email = login + "@selcuk.edu.tr", Title = "Doç. Dr.", FirstName = "Deneme", LastName = "Yardımcı " + number,
            FullName = "Doç. Dr. Deneme Yardımcı " + number, EmployeeNumber = number, Role = UserRole.Admin, MustChangePassword = false
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return user;
    }

    [Fact]
    public async Task Gorev42E_deputy_dean_has_same_faculty_scope_and_can_be_deactivated()
    {
        var faculties = Get<FacultyService>();
        var rector = await _db.Users.AsNoTracking().SingleAsync(u => u.Role == UserRole.Rektorluk);
        var dean = await UserAsync("hornek");
        var tech = await _db.Faculties.AsNoTracking().SingleAsync(f => f.DeanUserId == dean.Id);
        var deputy = await NewAdminAsync("dekanyrd", "99001");

        // Sadece Rektörlük atar
        Assert.Equal(DepartmentActionStatus.Forbidden, (await faculties.AddDeputyAsync(tech.Id, deputy.Id, UserRole.Admin, dean.Id)).Status);
        Assert.Contains(await faculties.GetDeputyCandidatesAsync(UserRole.Rektorluk), c => c.Id == deputy.Id);
        Assert.DoesNotContain(await faculties.GetDeputyCandidatesAsync(UserRole.Rektorluk), c => c.Id == dean.Id);   // ana Dekanlık hesabı aday değil
        Assert.True((await faculties.AddDeputyAsync(tech.Id, deputy.Id, UserRole.Rektorluk, rector.Id)).Ok);

        // Aynı kapsam (her istekte veritabanından)
        Assert.Equal(new FacultyAccess(true, tech.Id, false), await FacultyScope.DeanAsync(_db, deputy.Id, UserRole.Admin));
        var users = Get<IUserManagementService>();
        // Kullanıcılar: aynı fakülte listesi (her hesap kendini de görür)
        var forDean = (await users.GetUsersAsync(null, dean.Id, UserRole.Admin))!.Select(u => u.Id).Where(id => id != deputy.Id).ToHashSet();
        var forDeputy = (await users.GetUsersAsync(null, deputy.Id, UserRole.Admin))!.Select(u => u.Id).Where(id => id != deputy.Id).ToHashSet();
        Assert.Equal(forDean, forDeputy);
        var spring = await _db.AcademicTerms.Where(t => t.Year == "2025-2026" && t.Semester == Semester.Bahar).Select(t => t.Id).SingleAsync();
        var report = await Get<DepartmentReportService>().GetFacultyReportAsync(spring, deputy.Id, UserRole.Admin);
        Assert.True(report.Ok);
        Assert.Equal(63.20m, report.Departments.Single(d => d.Code == "BM").Mean);
        // Dekan yardımcısının işlemi fakülteye yazılır; ana Dekanlık görür (ve tersi)
        await Get<IAuditService>().LogAsync(AuditAction.UserUpdated, deputy.Id, "42E-yardimci");
        Assert.Contains((await Get<IAuditService>().SearchAsync(new AuditLogFilter(PageSize: 200), UserRole.Admin, dean.Id))!.Rows, r => r.Description == "42E-yardimci");

        // Rektörlük listesinde görünür; başka fakülteye / ana Dekanlığa tekrar atanamaz
        var row = (await faculties.GetFacultiesAsync(UserRole.Rektorluk))!.Single(f => f.Id == tech.Id);
        Assert.Equal((deputy.Id, true), (row.Deputies.Single().UserId, row.Deputies.Single().IsActive));
        var other = (await faculties.AddAsync("Deneme Fakültesi 42E", UserRole.Rektorluk, rector.Id)).FacultyId;
        Assert.Equal(DepartmentActionStatus.Invalid, (await faculties.AddDeputyAsync(other, deputy.Id, UserRole.Rektorluk, rector.Id)).Status);
        Assert.Equal(DepartmentActionStatus.Invalid, (await faculties.SetDeanAsync(other, deputy.Id, UserRole.Rektorluk, rector.Id)).Status);
        Assert.Equal(DepartmentActionStatus.Invalid, (await faculties.AddDeputyAsync(tech.Id, dean.Id, UserRole.Rektorluk, rector.Id)).Status);

        // Pasif → yetki yok; aktif → geri gelir; kaldır → yetki yok
        Assert.True((await faculties.SetDeputyActiveAsync(tech.Id, deputy.Id, false, UserRole.Rektorluk, rector.Id)).Ok);
        Assert.False((await FacultyScope.DeanAsync(_db, deputy.Id, UserRole.Admin)).Allowed);
        Assert.False((await faculties.GetFacultiesAsync(UserRole.Rektorluk))!.Single(f => f.Id == tech.Id).Deputies.Single().IsActive);
        Assert.True((await faculties.SetDeputyActiveAsync(tech.Id, deputy.Id, true, UserRole.Rektorluk, rector.Id)).Ok);
        Assert.True((await FacultyScope.DeanAsync(_db, deputy.Id, UserRole.Admin)).Allowed);
        Assert.True((await faculties.RemoveDeputyAsync(tech.Id, deputy.Id, UserRole.Rektorluk, rector.Id)).Ok);
        Assert.False((await FacultyScope.DeanAsync(_db, deputy.Id, UserRole.Admin)).Allowed);
        // Ana Dekanlık etkilenmedi
        Assert.Equal(tech.Id, (await FacultyScope.DeanAsync(_db, dean.Id, UserRole.Admin)).FacultyId);
    }

    [Fact]
    public async Task Gorev42E_deputy_dean_uses_dean_pages_over_http()
    {
        var rector = await _db.Users.AsNoTracking().SingleAsync(u => u.Role == UserRole.Rektorluk);
        var tech = await _db.Faculties.AsNoTracking().SingleAsync(f => f.Name == "Teknoloji Fakültesi");
        var deputy = await NewAdminAsync("dekanyrd2", "99002");
        Assert.True((await Get<FacultyService>().AddDeputyAsync(tech.Id, deputy.Id, UserRole.Rektorluk, rector.Id)).Ok);

        var client = await LoginAsync("dekanyrd2");
        foreach (var url in new[] { "/yonetim/bolumler", "/yonetim/notlandirma", "/raporlar/fakulte", "/yonetim/islem-kayitlari" })
            Assert.Equal("200", PathOf(await client.GetAsync(url)));
        // Rektörlük sayfaları yok
        Assert.Equal("/erisim-yok", PathOf(await client.GetAsync("/yonetim/fakulteler")));
    }
}
