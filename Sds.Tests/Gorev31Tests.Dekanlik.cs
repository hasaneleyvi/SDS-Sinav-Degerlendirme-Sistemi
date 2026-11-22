using Microsoft.EntityFrameworkCore;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Görev 31-B — Dekanlık: Dönemler'de bölüm seçimi (Not 17), tek rol (Not 7), Dekanlık hesabının ders vermesi (Not 15).</summary>
public sealed partial class Gorev31Tests
{
    // ---------- B5 (Not 17): Dönemler → bölüm seçimi (satırlar bölüm kimliğini taşır) ----------

    [Fact]
    public async Task Term_course_rows_carry_department_for_dean_filter()
    {
        var rows = await Courses.GetTermCourseRowsAsync(_term.Id, _hkaplan.Id, UserRole.Admin);
        Assert.Equal(["3301767", "3301778"], rows.Where(r => r.DepartmentId == _bm.Id).Select(r => r.Code).Order());
        Assert.Equal(["3302101"], rows.Where(r => r.DepartmentId == _eem.Id).Select(r => r.Code));
        // Seçenekler: fakültedeki tüm bölümler (başka fakülte yok)
        Assert.Equal(["Bilgisayar Mühendisliği", "Elektrik-Elektronik Mühendisliği"],
            (await new DepartmentService(_db).GetOptionsForAsync(_hkaplan.Id, UserRole.Admin)).Select(d => d.Name));
    }

    // ---------- B6 (Not 7): Kullanıcılar formunda verilebilecek tek rol ----------

    [Fact]
    public void Dean_and_head_can_give_only_one_role()
    {
        Assert.Equal([UserRole.OgretimUyesi], UserManagementService.AssignableRoles(UserRole.Admin));
        Assert.Equal([UserRole.OgretimUyesi], UserManagementService.AssignableRoles(UserRole.BolumBaskani));
        Assert.Equal([UserRole.Admin], UserManagementService.AssignableRoles(UserRole.Rektorluk));
    }

    // ---------- B7 (Not 15): Dekanlık hesabı ders verebilir ----------

    private async Task<UserActionResult> SetDeanDepartmentAsync(int? departmentId, int actorId, UserRole actorRole)
    {
        var dean = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == _hkaplan.Id);
        return await Users.UpdateAsync(dean.Id, new UserForm
        {
            Title = dean.Title, FirstName = dean.FirstName, LastName = dean.LastName, Email = dean.Email,
            EmployeeNumber = dean.EmployeeNumber, Role = UserRole.Admin, DepartmentId = departmentId
        }, actorId, actorRole);
    }

    private System.Security.Claims.ClaimsPrincipal DeanPrincipal() =>
        UserClaims.CreatePrincipal(new AuthenticatedUser(_hkaplan.Id, _hkaplan.Email, "hkaplan", UserRole.Admin, false), new AppBootId());

    [Fact]
    public async Task Dean_with_department_is_assigned_by_head_and_teaches_like_instructor()
    {
        // Bölümü yokken: başkanın eğitmen listesinde yok, "Derslerim"e geçemez
        Assert.DoesNotContain(await Courses.GetAssignableInstructorsAsync(_headCourse.Id, _bmHead.Id, UserRole.BolumBaskani), i => i.Id == _hkaplan.Id);
        var roleSwitch = new RoleSwitchService(_db, new AuditService(_db));
        Assert.Equal([UserRole.Admin], await roleSwitch.ViewsAsync(_hkaplan.Id, UserRole.Admin));

        // Rektörlük Dekanlık hesabına "kendi bölümü" verir
        Assert.True((await SetDeanDepartmentAsync(_bm.Id, _rector.Id, UserRole.Rektorluk)).Ok);
        Assert.Equal(_bm.Id, (await _db.Users.AsNoTracking().SingleAsync(u => u.Id == _hkaplan.Id)).DepartmentId);
        Assert.Equal([UserRole.Admin, UserRole.OgretimUyesi], await roleSwitch.ViewsAsync(_hkaplan.Id, UserRole.Admin));

        // BM başkanı "Eğitmenleri Düzenle"de Dekanlığı seçip derse atar; EEM başkanı bu dersi yönetemez
        Assert.Contains(await Courses.GetAssignableInstructorsAsync(_headCourse.Id, _bmHead.Id, UserRole.BolumBaskani), i => i.Id == _hkaplan.Id);
        Assert.Empty(await Courses.GetAssignableInstructorsAsync(_headCourse.Id, _eemHead.Id, UserRole.BolumBaskani));
        Assert.True((await Courses.SetCourseInstructorsAsync(_headCourse.Id, [_bmHead.Id, _hkaplan.Id], _bmHead.Id, UserRole.BolumBaskani)).Ok);

        // Dekanlık "Derslerim": sadece eğitmeni olduğu ders; ders sayfasında öğretim elemanı gibi (sınav, yardımcı)
        Assert.Equal(["3301778"], (await Courses.GetTermCoursesAsync(null, _hkaplan.Id, UserRole.Admin)).Select(c => c.Code));
        Assert.Equal(CourseAccessStatus.Allowed, (await Courses.GetCourseForEditAsync(_headCourse.Id, _hkaplan.Id, UserRole.Admin)).Status);
        Assert.True(await Courses.CanManageAssistantsAsync(_headCourse.Id, _hkaplan.Id, UserRole.Admin));
        var exam = await new ExamService(_db, Courses).CreateExamAsync(_headCourse.Id, ExamType.Vize, ExamFormat.CoktanSecmeli, _hkaplan.Id, UserRole.Admin);
        Assert.Equal(CreateExamStatus.Created, exam.Status);

        // Yetkisi DEĞİŞMEDİ: eğitmeni olmadığı dersleri (kendi fakültesinde bile) ders sayfasından açamaz
        Assert.Equal(CourseAccessStatus.Forbidden, (await Courses.GetCourseForUserAsync(_bmCourse.Id, _hkaplan.Id, UserRole.Admin)).Status);
        Assert.Equal(CourseAccessStatus.Forbidden, (await Courses.GetCourseForUserAsync(_eemCourse.Id, _hkaplan.Id, UserRole.Admin)).Status);
        Assert.False(await Courses.CanManageAssistantsAsync(_bmCourse.Id, _hkaplan.Id, UserRole.Admin));
        Assert.Equal(CourseAccessStatus.Forbidden, (await Courses.GetCourseForUserAsync(_headCourse.Id, _ftekin.Id, UserRole.Admin)).Status);
        Assert.NotNull(await Users.GetUsersAsync(null, _hkaplan.Id, UserRole.Admin));

        // Görünüm geçişi: yetki rolü aynı, ana sayfa Derslerim, işlem kaydına yazılır
        var switched = await roleSwitch.SwitchAsync(DeanPrincipal(), "OgretimUyesi");
        Assert.NotNull(switched);
        Assert.Equal(UserRole.OgretimUyesi, switched!.GetActiveRole());
        Assert.Equal(UserRole.Admin, switched.GetRole());
        Assert.Equal("/derslerim", switched.GetStartUrl());
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == AuditAction.RoleViewSwitched && a.UserId == _hkaplan.Id
            && a.Description == "Rol değiştirildi: Dekanlık → Öğretim Elemanı (yetki değişmez)."));

        // Bölüm başkanının kullanıcı listesinde Dekanlık hesabı görünmez
        Assert.DoesNotContain((await Users.GetUsersAsync(null, _bmHead.Id, UserRole.BolumBaskani))!, u => u.Id == _hkaplan.Id);
    }

    [Fact]
    public async Task Dean_without_department_cannot_switch_and_department_must_match_faculty()
    {
        var roleSwitch = new RoleSwitchService(_db, new AuditService(_db));
        Assert.Null(await roleSwitch.SwitchAsync(DeanPrincipal(), "OgretimUyesi"));
        Assert.False(await _db.AuditLogs.AnyAsync());

        // Teknoloji Dekanlığı hesabına başka fakültenin bölümü verilemez
        var mim = await _db.Departments.AsNoTracking().SingleAsync(d => d.Code == "MIM");
        Assert.Equal(UserActionStatus.Invalid, (await SetDeanDepartmentAsync(mim.Id, _rector.Id, UserRole.Rektorluk)).Status);
        // Dekanlık kendini düzenlerken "kendi bölümü" değişmez (sadece Rektörlük verir)
        Assert.True((await SetDeanDepartmentAsync(_bm.Id, _hkaplan.Id, UserRole.Admin)).Ok);
        Assert.Null((await _db.Users.AsNoTracking().SingleAsync(u => u.Id == _hkaplan.Id)).DepartmentId);

        // Bölümü BM olan (atanmamış) hesap Mimarlık ve Tasarım Fakültesi'nin Dekanlığına atanamaz
        var spare = await Users.CreateAsync(new UserForm
        {
            FirstName = "Yedek", LastName = "Dekan", Email = "ydekan@selcuk.edu.tr", EmployeeNumber = "30010", Role = UserRole.Admin, DepartmentId = _bm.Id
        }, _rector.Id, UserRole.Rektorluk);
        Assert.True(spare.Ok, spare.Message);
        var faculties = new FacultyService(_db);
        Assert.Equal(DepartmentActionStatus.Invalid, (await faculties.SetDeanAsync(_arch.Id, spare.UserId, UserRole.Rektorluk, _rector.Id)).Status);
        Assert.True((await faculties.SetDeanAsync(_tech.Id, spare.UserId, UserRole.Rektorluk, _rector.Id)).Ok);
    }
}
