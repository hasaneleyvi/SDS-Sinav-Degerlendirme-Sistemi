using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Kullanıcı yönetimi: rol kuralları, kendine işlem, son Admin, pasif giriş ve şifre sıfırlama.</summary>
public sealed class UserManagementTests : IDisposable
{
    private const string OwnPassword = "Kendi12345*";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly UserManagementService _service;
    private readonly User _admin;
    private readonly User _head;
    private readonly User _otherHead;
    private readonly User _instructor;
    private readonly User _foreignInstructor;
    private readonly Department _department;
    private readonly Department _otherDepartment;

    public UserManagementTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _service = new UserManagementService(_db);

        var hasher = new PasswordHasher<User>();
        User Create(string email, string number, UserRole role)
        {
            var user = new User
            {
                Email = email, FirstName = email, LastName = "Test", FullName = email,
                EmployeeNumber = number, Role = role, MustChangePassword = false
            };
            user.PasswordHash = hasher.HashPassword(user, OwnPassword);
            return user;
        }

        _admin = Create("hkaplan@selcuk.edu.tr", "10001", UserRole.Admin);
        _head = Create("myildirim@selcuk.edu.tr", "10002", UserRole.BolumBaskani);
        _otherHead = Create("baskan2@selcuk.edu.tr", "10005", UserRole.BolumBaskani);
        _instructor = Create("saydogan@selcuk.edu.tr", "10003", UserRole.OgretimUyesi);
        _department = TestDepartments.New();
        _otherDepartment = TestDepartments.New("Elektrik-Elektronik Mühendisliği", "EEM", _department.Faculty);
        _head.Department = _department;
        _instructor.Department = _department;
        _otherHead.Department = _otherDepartment;
        _foreignInstructor = Create("coz@selcuk.edu.tr", "10008", UserRole.OgretimUyesi);
        _foreignInstructor.Department = _otherDepartment;
        _db.Users.AddRange(_admin, _head, _otherHead, _instructor, _foreignInstructor);
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, _department, _head);
        TestDepartments.MakeHead(_db, _otherDepartment, _otherHead);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static UserForm Form(UserRole role = UserRole.OgretimUyesi, string email = "akaya@selcuk.edu.tr", string number = "20001") => new()
    {
        Title = "Dr. Öğr. Üyesi", FirstName = "Ayşe", LastName = "Kaya", Email = email, EmployeeNumber = number, Role = role
    };

    private static UserForm FormOf(User user, UserRole? role = null) => new()
    {
        Title = "", FirstName = user.FirstName, LastName = user.LastName, Email = user.Email,
        EmployeeNumber = user.EmployeeNumber, Role = role ?? user.Role, DepartmentId = user.DepartmentId
    };

    private async Task<User> ReloadAsync(int id) => await _db.Users.AsNoTracking().SingleAsync(u => u.Id == id);

    // ---------- Ekleme ----------

    [Fact]
    public async Task Head_creates_instructor_with_random_temporary_password_and_forced_change()
    {
        var result = await _service.CreateAsync(Form(), _head.Id, UserRole.BolumBaskani);

        Assert.True(result.Ok, result.Message);
        var user = await ReloadAsync(result.UserId);
        Assert.Equal("Dr. Öğr. Üyesi Ayşe Kaya", user.FullName);
        Assert.Equal(UserRole.OgretimUyesi, user.Role);
        Assert.True(user.MustChangePassword);
        Assert.True(user.IsActive);
        // Geçici şifre bir kez döner; veritabanında düz metin değil hash vardır
        Assert.NotNull(result.TemporaryPassword);
        Assert.True(AuthService.IsPasswordCorrect(user, result.TemporaryPassword!));
        Assert.NotEqual(result.TemporaryPassword, user.PasswordHash);
        Assert.DoesNotContain(result.TemporaryPassword!, user.PasswordHash);
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.BolumBaskani)]
    public async Task Head_cannot_create_admin_or_head(UserRole role)
    {
        var result = await _service.CreateAsync(Form(role), _head.Id, UserRole.BolumBaskani);

        Assert.Equal(UserActionStatus.Forbidden, result.Status);
        Assert.False(await _db.Users.AnyAsync(u => u.Email == "akaya@selcuk.edu.tr"));
    }

    [Fact]
    public async Task Only_rectorate_can_create_dean_account()
    {
        // Görev 36: Dekanlık hesabını Rektörlük oluşturur; Dekanlık artık Dekanlık hesabı oluşturamaz
        Assert.Equal(UserActionStatus.Forbidden, (await _service.CreateAsync(Form(UserRole.Admin), _admin.Id, UserRole.Admin)).Status);

        var result = await _service.CreateAsync(Form(UserRole.Admin), RectorateId, UserRole.Rektorluk);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(UserRole.Admin, (await ReloadAsync(result.UserId)).Role);
    }

    /// <summary>Görev 36: Rektörlük işlemlerinde işlemi yapan (servis Rektörlük için kullanıcıya bakmaz).</summary>
    private const int RectorateId = 0;

    [Fact]
    public async Task Instructor_cannot_manage_users()
    {
        Assert.Equal(UserActionStatus.Forbidden, (await _service.CreateAsync(Form(), _instructor.Id, UserRole.OgretimUyesi)).Status);
        Assert.Null(await _service.GetUsersAsync(null, _instructor.Id, UserRole.OgretimUyesi));
    }

    [Theory]
    [InlineData("akaya@gmail.com")]
    [InlineData("akaya")]
    [InlineData("")]
    public async Task Email_must_be_selcuk_domain(string email)
    {
        var result = await _service.CreateAsync(Form(email: email), _head.Id, UserRole.BolumBaskani);

        Assert.Equal(UserActionStatus.Invalid, result.Status);
    }

    [Fact]
    public async Task Email_is_normalized_to_lowercase()
    {
        var result = await _service.CreateAsync(Form(email: "  AKaya@Selcuk.edu.tr "), _head.Id, UserRole.BolumBaskani);

        Assert.True(result.Ok, result.Message);
        Assert.Equal("akaya@selcuk.edu.tr", (await ReloadAsync(result.UserId)).Email);
    }

    // Görev 40-B: sicil no formdan alınmaz → formdaki mevcut sicil (10003) yok sayılır, sunucu en büyük + 1 verir
    [Fact]
    public async Task Duplicate_email_is_rejected_and_typed_employee_number_is_ignored()
    {
        var sameEmail = await _service.CreateAsync(Form(email: "SAYDOGAN@selcuk.edu.tr"), _head.Id, UserRole.BolumBaskani);
        var expected = await _service.NextEmployeeNumberAsync();
        var sameNumber = await _service.CreateAsync(Form(number: "10003"), _head.Id, UserRole.BolumBaskani);

        Assert.Equal(UserActionStatus.Invalid, sameEmail.Status);
        Assert.Contains(sameEmail.Errors, e => e.Contains("e-posta"));
        Assert.True(sameNumber.Ok, sameNumber.Message);
        Assert.Equal(expected, (await ReloadAsync(sameNumber.UserId)).EmployeeNumber);
        Assert.NotEqual("10003", expected);
    }

    [Fact]
    public async Task Employee_number_is_max_plus_one_unique_and_unchanged_on_update()
    {
        var max = (await _db.Users.Select(u => u.EmployeeNumber).ToListAsync())
            .Where(n => n.All(char.IsAsciiDigit)).Select(long.Parse).Max();

        var first = await _service.CreateAsync(Form(number: ""), _head.Id, UserRole.BolumBaskani);
        var second = await _service.CreateAsync(Form(email: "bkaya@selcuk.edu.tr", number: "abc"), _head.Id, UserRole.BolumBaskani);
        Assert.True(first.Ok && second.Ok);
        var firstUser = await ReloadAsync(first.UserId);
        Assert.Equal((max + 1).ToString(), firstUser.EmployeeNumber);
        Assert.Equal((max + 2).ToString(), (await ReloadAsync(second.UserId)).EmployeeNumber);
        Assert.Equal(5, firstUser.EmployeeNumber.Length);

        // Düzenle: formdaki farklı sicil yok sayılır
        var form = FormOf(firstUser);
        form.EmployeeNumber = "77777";
        Assert.True((await _service.UpdateAsync(firstUser.Id, form, _head.Id, UserRole.BolumBaskani)).Ok);
        Assert.Equal((max + 1).ToString(), (await ReloadAsync(firstUser.Id)).EmployeeNumber);
    }

    [Fact]
    public async Task Employee_number_is_unique_in_database()
    {
        _db.Users.Add(new User { Email = "kopya@selcuk.edu.tr", FullName = "Kopya", EmployeeNumber = "10003", Role = UserRole.OgretimUyesi, PasswordHash = "x" });
        await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());
    }

    // ---------- Düzenleme ve rol kuralları ----------

    [Fact]
    public async Task Head_cannot_edit_admin_or_other_head()
    {
        var admin = await _service.UpdateAsync(_admin.Id, FormOf(_admin), _head.Id, UserRole.BolumBaskani);
        var otherHead = await _service.UpdateAsync(_otherHead.Id, FormOf(_otherHead), _head.Id, UserRole.BolumBaskani);

        Assert.Equal(UserActionStatus.Forbidden, admin.Status);
        Assert.Equal(UserActionStatus.Forbidden, otherHead.Status);
        Assert.Equal(UserActionStatus.Forbidden, (await _service.SetActiveAsync(_admin.Id, false, _head.Id, UserRole.BolumBaskani)).Status);
        Assert.Equal(UserActionStatus.Forbidden, (await _service.ResetPasswordAsync(_otherHead.Id, _head.Id, UserRole.BolumBaskani)).Status);
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.BolumBaskani)]
    public async Task Head_cannot_promote_instructor(UserRole role)
    {
        var result = await _service.UpdateAsync(_instructor.Id, FormOf(_instructor, role), _head.Id, UserRole.BolumBaskani);

        Assert.Equal(UserActionStatus.Forbidden, result.Status);
        Assert.Equal(UserRole.OgretimUyesi, (await ReloadAsync(_instructor.Id)).Role);
    }

    [Fact]
    public async Task Head_edits_instructor_names_and_full_name_is_rebuilt()
    {
        var form = FormOf(_instructor);
        form.Title = "Doç. Dr.";
        form.FirstName = "Şükrü";
        form.LastName = "Aydoğan";

        var result = await _service.UpdateAsync(_instructor.Id, form, _head.Id, UserRole.BolumBaskani);

        Assert.True(result.Ok, result.Message);
        Assert.Equal("Doç. Dr. Şükrü Aydoğan", (await ReloadAsync(_instructor.Id)).FullName);
    }

    [Fact]
    public async Task Admin_can_change_role_but_head_role_only_from_departments_page()
    {
        // Bölüm Başkanı rolü kullanıcı formundan verilmez (Bölümler sayfası)
        var head = await _service.UpdateAsync(_instructor.Id, FormOf(_instructor, UserRole.BolumBaskani), _admin.Id, UserRole.Admin);
        Assert.Equal(UserActionStatus.Forbidden, head.Status);

        // Görev 36: Dekanlık rolü de formdan verilemez (Dekanlık hesapları Rektörlüğün; fakülteye Fakülteler sayfasından atanır)
        var result = await _service.UpdateAsync(_instructor.Id, FormOf(_instructor, UserRole.Admin), _admin.Id, UserRole.Admin);

        Assert.Equal(UserActionStatus.Forbidden, result.Status);
        var user = await ReloadAsync(_instructor.Id);
        Assert.Equal(UserRole.OgretimUyesi, user.Role);
        Assert.NotNull(user.DepartmentId);
    }

    [Fact]
    public async Task Head_can_edit_own_details_but_not_own_role()
    {
        var details = FormOf(_head);
        details.FirstName = "Murat Can";
        Assert.True((await _service.UpdateAsync(_head.Id, details, _head.Id, UserRole.BolumBaskani)).Ok);

        var lower = await _service.UpdateAsync(_head.Id, FormOf(_head, UserRole.OgretimUyesi), _head.Id, UserRole.BolumBaskani);
        Assert.Equal(UserActionStatus.SelfAction, lower.Status);
        Assert.Equal(UserRole.BolumBaskani, (await ReloadAsync(_head.Id)).Role);
    }

    [Fact]
    public async Task Nobody_can_deactivate_self()
    {
        // İkinci aktif Admin varken bile kendini pasifleştirme reddedilir (Görev 36: ikinci Dekanlık hesabını Rektörlük oluşturur)
        Assert.True((await _service.CreateAsync(Form(UserRole.Admin), RectorateId, UserRole.Rektorluk)).Ok);

        var admin = await _service.SetActiveAsync(_admin.Id, false, _admin.Id, UserRole.Admin);
        var head = await _service.SetActiveAsync(_head.Id, false, _head.Id, UserRole.BolumBaskani);

        Assert.Equal(UserActionStatus.SelfAction, admin.Status);
        Assert.Equal(UserActionStatus.SelfAction, head.Status);
        Assert.True((await ReloadAsync(_admin.Id)).IsActive);
        Assert.True((await ReloadAsync(_head.Id)).IsActive);
    }

    [Fact]
    public async Task Last_active_admin_is_protected()
    {
        // Tek aktif Admin: rolü düşürülemez, pasifleştirilemez
        var demote = await _service.UpdateAsync(_admin.Id, FormOf(_admin, UserRole.BolumBaskani), _admin.Id, UserRole.Admin);
        var deactivate = await _service.SetActiveAsync(_admin.Id, false, _admin.Id, UserRole.Admin);

        Assert.Equal(UserActionStatus.LastAdmin, demote.Status);
        Assert.Equal(UserActionStatus.LastAdmin, deactivate.Status);
        var admin = await ReloadAsync(_admin.Id);
        Assert.Equal(UserRole.Admin, admin.Role);
        Assert.True(admin.IsActive);
    }

    [Fact]
    public async Task Second_admin_can_be_deactivated_but_then_first_is_last()
    {
        var second = (await _service.CreateAsync(Form(UserRole.Admin), RectorateId, UserRole.Rektorluk)).UserId;

        Assert.True((await _service.SetActiveAsync(second, false, _admin.Id, UserRole.Admin)).Ok);
        // Pasif Admin sayılmaz: ikinci Admin (aynı ekrandan, eski oturumla) birinciyi pasifleştiremez
        var result = await _service.SetActiveAsync(_admin.Id, false, second, UserRole.Admin);
        Assert.Equal(UserActionStatus.LastAdmin, result.Status);
    }

    // ---------- Pasif kullanıcı ve şifre sıfırlama ----------

    [Fact]
    public async Task Inactive_user_cannot_login_and_reactivated_user_can()
    {
        var auth = new AuthService(_db);
        Assert.True((await _service.SetActiveAsync(_instructor.Id, false, _head.Id, UserRole.BolumBaskani)).Ok);

        var login = await auth.LoginAsync("saydogan@selcuk.edu.tr", OwnPassword);
        Assert.False(login.Succeeded);
        Assert.Equal("Hesabınız pasif. Bölüm başkanı ile iletişime geçin.", login.ErrorMessage);

        Assert.True((await _service.SetActiveAsync(_instructor.Id, true, _head.Id, UserRole.BolumBaskani)).Ok);
        Assert.True((await auth.LoginAsync("saydogan@selcuk.edu.tr", OwnPassword)).Succeeded);
    }

    [Fact]
    public async Task Reset_password_sets_new_random_password_and_forces_change()
    {
        var result = await _service.ResetPasswordAsync(_instructor.Id, _head.Id, UserRole.BolumBaskani);
        var second = await _service.ResetPasswordAsync(_instructor.Id, _head.Id, UserRole.BolumBaskani);

        Assert.True(result.Ok, result.Message);
        Assert.NotEqual(result.TemporaryPassword, second.TemporaryPassword);
        Assert.False((await new AuthService(_db).LoginAsync("saydogan@selcuk.edu.tr", result.TemporaryPassword!)).Succeeded);
        var login = await new AuthService(_db).LoginAsync("saydogan@selcuk.edu.tr", second.TemporaryPassword!);
        Assert.True(login.Succeeded);
        Assert.True(login.User!.MustChangePassword);
        Assert.False((await new AuthService(_db).LoginAsync("saydogan@selcuk.edu.tr", OwnPassword)).Succeeded);
    }

    [Fact]
    public async Task Cannot_reset_own_password_here()
    {
        var result = await _service.ResetPasswordAsync(_head.Id, _head.Id, UserRole.BolumBaskani);

        Assert.Equal(UserActionStatus.SelfAction, result.Status);
        Assert.True(AuthService.IsPasswordCorrect(await ReloadAsync(_head.Id), OwnPassword));
    }

    // ---------- Liste ----------

    [Fact]
    public async Task Search_is_turkish_insensitive_and_edit_flags_follow_rules()
    {
        var form = FormOf(_instructor);
        form.FirstName = "Şükrü";
        form.LastName = "Aydoğan";
        await _service.UpdateAsync(_instructor.Id, form, _admin.Id, UserRole.Admin);

        var found = await _service.GetUsersAsync("sukru aydogan", _head.Id, UserRole.BolumBaskani);
        Assert.Equal(_instructor.Id, Assert.Single(found!).Id);

        // Başkan sadece kendi bölümünü görür (Dekanlık ve başka bölüm listede yok)
        var all = (await _service.GetUsersAsync(null, _head.Id, UserRole.BolumBaskani))!.ToDictionary(u => u.Id);
        Assert.Equal(new[] { _head.Id, _instructor.Id }.Order(), all.Keys.Order());
        Assert.True(all[_instructor.Id].CanEdit);
        Assert.True(all[_head.Id].CanEdit);
        Assert.True(all[_head.Id].IsSelf);
        Assert.Equal("Bilgisayar Mühendisliği", all[_instructor.Id].DepartmentName);

        // Admin herkesi görür ve düzenleyebilir
        var dean = (await _service.GetUsersAsync(null, _admin.Id, UserRole.Admin))!;
        Assert.Equal(5, dean.Count);
        Assert.All(dean, u => Assert.True(u.CanEdit));
    }

    // ---------- Bölüm kapsamı (Görev 21) ----------

    [Fact]
    public async Task Admin_filters_users_by_department()
    {
        var eem = await _service.GetUsersAsync(null, _admin.Id, UserRole.Admin, _otherDepartment.Id);

        Assert.Equal(new[] { _otherHead.Id, _foreignInstructor.Id }.Order(), eem!.Select(u => u.Id).Order());
    }

    [Fact]
    public async Task Head_cannot_manage_other_department_user()
    {
        Assert.Equal(UserActionStatus.Forbidden, (await _service.UpdateAsync(_foreignInstructor.Id, FormOf(_foreignInstructor), _head.Id, UserRole.BolumBaskani)).Status);
        Assert.Equal(UserActionStatus.Forbidden, (await _service.SetActiveAsync(_foreignInstructor.Id, false, _head.Id, UserRole.BolumBaskani)).Status);
        Assert.Equal(UserActionStatus.Forbidden, (await _service.ResetPasswordAsync(_foreignInstructor.Id, _head.Id, UserRole.BolumBaskani)).Status);
        Assert.True((await ReloadAsync(_foreignInstructor.Id)).IsActive);
    }

    [Fact]
    public async Task Head_created_user_goes_to_heads_department_even_if_form_says_otherwise()
    {
        var form = Form();
        form.DepartmentId = _otherDepartment.Id;

        var result = await _service.CreateAsync(form, _head.Id, UserRole.BolumBaskani);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(_department.Id, (await ReloadAsync(result.UserId)).DepartmentId);
    }

    [Fact]
    public async Task Head_cannot_move_user_to_other_department()
    {
        var form = FormOf(_instructor);
        form.DepartmentId = _otherDepartment.Id;

        Assert.True((await _service.UpdateAsync(_instructor.Id, form, _head.Id, UserRole.BolumBaskani)).Ok);
        Assert.Equal(_department.Id, (await ReloadAsync(_instructor.Id)).DepartmentId);
    }

    [Fact]
    public async Task Admin_must_choose_department_for_non_admin_and_admin_has_none()
    {
        var missing = await _service.CreateAsync(Form(), _admin.Id, UserRole.Admin);
        Assert.Equal(UserActionStatus.Invalid, missing.Status);
        Assert.Contains("Bölüm seçilmelidir.", missing.Errors);

        var form = Form();
        form.DepartmentId = _otherDepartment.Id;
        var ok = await _service.CreateAsync(form, _admin.Id, UserRole.Admin);
        Assert.True(ok.Ok, ok.Message);
        Assert.Equal(_otherDepartment.Id, (await ReloadAsync(ok.UserId)).DepartmentId);

        var adminForm = Form(UserRole.Admin, "yeniadmin@selcuk.edu.tr", "20002");
        adminForm.DepartmentId = _department.Id;
        var admin = await _service.CreateAsync(adminForm, RectorateId, UserRole.Rektorluk);   // Görev 36: Dekanlık hesabını Rektörlük oluşturur
        // Görev 31 (Not 15): Dekanlık hesabının bölümü isteğe bağlıdır ("ders verdiği bölüm"; sadece Rektörlük verir)
        Assert.Equal(_department.Id, (await ReloadAsync(admin.UserId)).DepartmentId);
        var noDepartment = Form(UserRole.Admin, "yeniadmin2@selcuk.edu.tr", "20003");
        var admin2 = await _service.CreateAsync(noDepartment, RectorateId, UserRole.Rektorluk);
        Assert.Null((await ReloadAsync(admin2.UserId)).DepartmentId);
    }

    [Fact]
    public async Task Head_role_and_department_cannot_change_through_user_form()
    {
        var demote = await _service.UpdateAsync(_otherHead.Id, FormOf(_otherHead, UserRole.OgretimUyesi), _admin.Id, UserRole.Admin);
        var move = FormOf(_otherHead);
        move.DepartmentId = _department.Id;
        var moved = await _service.UpdateAsync(_otherHead.Id, move, _admin.Id, UserRole.Admin);
        var deactivate = await _service.SetActiveAsync(_otherHead.Id, false, _admin.Id, UserRole.Admin);

        Assert.Equal(UserActionStatus.Invalid, demote.Status);
        Assert.Equal(UserActionStatus.Invalid, moved.Status);
        Assert.Equal(UserActionStatus.Invalid, deactivate.Status);
        var head = await ReloadAsync(_otherHead.Id);
        Assert.Equal((UserRole.BolumBaskani, _otherDepartment.Id, true), (head.Role, head.DepartmentId, head.IsActive));
    }

    [Theory]
    [InlineData("Prof. Dr.", "Hüseyin", "Kaplan", "Prof. Dr. Hüseyin Kaplan")]
    [InlineData("", "Ayşe", "Kaya", "Ayşe Kaya")]
    [InlineData(" Doç. Dr. ", " Ali ", " Veli ", "Doç. Dr. Ali Veli")]
    public void BuildFullName_joins_non_empty_parts(string title, string first, string last, string expected)
    {
        Assert.Equal(expected, User.BuildFullName(title, first, last));
    }
}
