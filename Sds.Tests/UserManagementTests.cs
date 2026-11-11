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
    private const string DefaultPassword = "Varsayilan123*";
    private const string OwnPassword = "Kendi12345*";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly UserManagementService _service;
    private readonly User _admin;
    private readonly User _head;
    private readonly User _otherHead;
    private readonly User _instructor;

    public UserManagementTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _service = new UserManagementService(_db, new AccountSettings(DefaultPassword));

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
        _db.Users.AddRange(_admin, _head, _otherHead, _instructor);
        _db.SaveChanges();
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
        EmployeeNumber = user.EmployeeNumber, Role = role ?? user.Role
    };

    private async Task<User> ReloadAsync(int id) => await _db.Users.AsNoTracking().SingleAsync(u => u.Id == id);

    // ---------- Ekleme ----------

    [Fact]
    public async Task Head_creates_instructor_with_default_password_and_forced_change()
    {
        var result = await _service.CreateAsync(Form(), _head.Id, UserRole.BolumBaskani);

        Assert.True(result.Ok, result.Message);
        var user = await ReloadAsync(result.UserId);
        Assert.Equal("Dr. Öğr. Üyesi Ayşe Kaya", user.FullName);
        Assert.Equal(UserRole.OgretimUyesi, user.Role);
        Assert.True(user.MustChangePassword);
        Assert.True(user.IsActive);
        Assert.True(AuthService.IsPasswordCorrect(user, DefaultPassword));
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
    public async Task Admin_can_create_admin()
    {
        var result = await _service.CreateAsync(Form(UserRole.Admin), _admin.Id, UserRole.Admin);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(UserRole.Admin, (await ReloadAsync(result.UserId)).Role);
    }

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

    [Fact]
    public async Task Duplicate_email_and_employee_number_are_rejected()
    {
        var sameEmail = await _service.CreateAsync(Form(email: "SAYDOGAN@selcuk.edu.tr"), _head.Id, UserRole.BolumBaskani);
        var sameNumber = await _service.CreateAsync(Form(number: "10003"), _head.Id, UserRole.BolumBaskani);

        Assert.Equal(UserActionStatus.Invalid, sameEmail.Status);
        Assert.Contains(sameEmail.Errors, e => e.Contains("e-posta"));
        Assert.Equal(UserActionStatus.Invalid, sameNumber.Status);
        Assert.Contains(sameNumber.Errors, e => e.Contains("sicil"));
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
    public async Task Admin_can_change_role()
    {
        var result = await _service.UpdateAsync(_instructor.Id, FormOf(_instructor, UserRole.BolumBaskani), _admin.Id, UserRole.Admin);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(UserRole.BolumBaskani, (await ReloadAsync(_instructor.Id)).Role);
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
        // İkinci aktif Admin varken bile kendini pasifleştirme reddedilir
        await _service.CreateAsync(Form(UserRole.Admin), _admin.Id, UserRole.Admin);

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
        var second = (await _service.CreateAsync(Form(UserRole.Admin), _admin.Id, UserRole.Admin)).UserId;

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
    public async Task Reset_password_sets_default_and_forces_change()
    {
        var result = await _service.ResetPasswordAsync(_instructor.Id, _head.Id, UserRole.BolumBaskani);

        Assert.True(result.Ok, result.Message);
        var login = await new AuthService(_db).LoginAsync("saydogan@selcuk.edu.tr", DefaultPassword);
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

        var all = (await _service.GetUsersAsync(null, _head.Id, UserRole.BolumBaskani))!.ToDictionary(u => u.Id);
        Assert.False(all[_admin.Id].CanEdit);
        Assert.False(all[_otherHead.Id].CanEdit);
        Assert.True(all[_instructor.Id].CanEdit);
        Assert.True(all[_head.Id].CanEdit);
        Assert.True(all[_head.Id].IsSelf);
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
