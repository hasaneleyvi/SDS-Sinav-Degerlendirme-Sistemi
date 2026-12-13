using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 44-A: Hızlı Tur — rol turları (6–8 adım), ilk girişte bir kez kendiliğinden açılma (zorunlu şifre değişiminden sonra),
/// "görüldü" kaydı ve menü hedeflerinin bugünkü menüyle uyumu.
/// </summary>
public sealed class Gorev44TourTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly User _owner;
    private readonly User _assistant;
    private readonly User _head;

    public Gorev44TourTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        // Gerçek açılıştaki gibi migration'larla: UserTourViews tablosu yeni migration ile gelir
        _db.Database.Migrate();

        var term = new AcademicTerm { Year = "2030-2031", Semester = Semester.Guz };
        var bm = TestDepartments.New("Tur Bölümü", "TUR", new Faculty { Name = "Tur Fakültesi" });
        _owner = NewUser("sorumlu", UserRole.OgretimUyesi, bm);
        _assistant = NewUser("yardimci", UserRole.OgretimUyesi, bm);
        _head = NewUser("baskan", UserRole.BolumBaskani, bm);
        var course = new Course { Code = "TUR101", Name = "Tur Dersi", AcademicTerm = term, Department = bm, EducationType = EducationType.Normal, ClassLevel = 4 };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = _owner, Role = InstructorRole.Sorumlu });
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = _assistant, Role = InstructorRole.Yardimci });
        _db.AddRange(_owner, _assistant, _head, course);
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static User NewUser(string name, UserRole role, Department department) => new()
    {
        Email = $"{name}.tur@selcuk.edu.tr", FullName = name, EmployeeNumber = "TUR-" + name, Role = role, PasswordHash = "x", Department = department
    };

    private static ClaimsPrincipal Principal(User user, bool mustChange = false, UserRole? view = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Role, user.Role.ToString())
        };
        if (mustChange)
            claims.Add(new Claim(UserClaims.MustChangePasswordType, "true"));
        if (view is not null)
            claims.Add(new Claim(UserClaims.ActiveRoleType, view.ToString()!));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    [Fact]
    public void Every_role_tour_has_6_to_8_short_turkish_steps()
    {
        Assert.Equal(5, QuickTours.AllKeys.Count);
        foreach (var key in QuickTours.AllKeys)
        {
            var steps = QuickTours.Steps(key);
            Assert.InRange(steps.Count, 6, 8);
            Assert.All(steps, s =>
            {
                Assert.False(string.IsNullOrWhiteSpace(s.Title));
                Assert.InRange(s.Text.Length, 20, 200);
                // Hedef bulunamazsa kart ortada "Nerede:" ile gösterilir
                Assert.False(string.IsNullOrWhiteSpace(s.Where));
            });
            // İlk adım "?" ile tekrar açılabileceğini söyler
            Assert.Contains("? düğmesiyle", steps[0].Text);
        }
    }

    [Theory]
    [InlineData(QuickTours.Rectorate, "Yapay Zekâ Ayarları|dekan yardımcı|Yedekleme")]
    [InlineData(QuickTours.Dean, "Bütünleme|Optik Şablonlar|gönderilmiş")]
    [InlineData(QuickTours.DepartmentHead, "Revizyon İste|Bologna|Derslerim")]
    [InlineData(QuickTours.Instructor, "Bütünleme|soruları ve şıkları|renkli Örnek Kâğıtlar|Sınavın Genel Değerlendirmesi|Bölüm Başkanlığına")]
    [InlineData(QuickTours.Assistant, "soruları ve şıkları|renkli Örnek Kâğıtlar|Sınavın Genel Değerlendirmesi|Bölüm Başkanlığına")]
    public void Tour_mentions_new_screens_of_the_role(string key, string expected)
    {
        var text = string.Join(" ", QuickTours.Steps(key).Select(s => s.Title + " " + s.Text));
        foreach (var part in expected.Split('|'))
            Assert.Contains(part, text);
    }

    [Fact]
    public void Removed_screens_are_not_in_rectorate_tour() =>
        Assert.DoesNotContain(QuickTours.Steps(QuickTours.Rectorate),
            s => s.Target?.Contains("/raporlar/") == true || s.Title.Contains("Fakülte Raporu"));

    [Fact]
    public void Menu_targets_and_page_anchors_exist()
    {
        var layout = File.ReadAllText(WebFile("Components", "Layout", "MainLayout.razor"));
        var components = string.Join("\n", Directory
            .EnumerateFiles(WebFile("Components"), "*.razor", SearchOption.AllDirectories).Select(File.ReadAllText));
        foreach (var target in QuickTours.AllKeys.SelectMany(QuickTours.Steps).Select(s => s.Target!))
        {
            var menu = Regex.Match(target, @"a\[href='([^']+)'\]");
            if (menu.Success)
                Assert.Contains($"Href=\"{menu.Groups[1].Value}\"", layout);
            else
                Assert.Contains($"data-tour=\"{Regex.Match(target, @"data-tour='([^']+)'").Groups[1].Value}\"", components);
        }
    }

    [Theory]
    [InlineData(UserRole.Rektorluk, false, QuickTours.Rectorate)]
    [InlineData(UserRole.Admin, false, QuickTours.Dean)]
    [InlineData(UserRole.BolumBaskani, false, QuickTours.DepartmentHead)]
    [InlineData(UserRole.OgretimUyesi, false, QuickTours.Instructor)]
    [InlineData(UserRole.OgretimUyesi, true, QuickTours.Assistant)]
    public void Tour_key_follows_active_view(UserRole view, bool assistantOnly, string expected) =>
        Assert.Equal(expected, QuickTours.KeyFor(view, assistantOnly));

    [Fact]
    public async Task Tour_auto_starts_once_and_not_after_skip_or_finish()
    {
        var store = new QuickTourStore(_db);
        Assert.Equal(QuickTours.Instructor, await store.AutoStartKeyAsync(Principal(_owner)));

        // Atla ve Bitir aynı kaydı yazar
        await store.MarkSeenAsync(_owner.Id, QuickTours.Instructor);
        await store.MarkSeenAsync(_owner.Id, QuickTours.Instructor); // ikinci kez: tek satır

        Assert.Null(await store.AutoStartKeyAsync(Principal(_owner)));
        Assert.Equal(1, await _db.UserTourViews.CountAsync());
        // Başka kullanıcı etkilenmez; yardımcı kendi turunu görür
        Assert.Equal(QuickTours.Assistant, await store.AutoStartKeyAsync(Principal(_assistant)));

        await store.MarkSeenAsync(_owner.Id, "bilinmeyen");
        Assert.Equal(1, await _db.UserTourViews.CountAsync());
    }

    [Fact]
    public async Task Tour_does_not_start_before_forced_password_change_or_without_login()
    {
        var store = new QuickTourStore(_db);
        Assert.Null(await store.AutoStartKeyAsync(Principal(_owner, mustChange: true)));
        Assert.Null(await store.AutoStartKeyAsync(new ClaimsPrincipal(new ClaimsIdentity())));
    }

    [Fact]
    public async Task Head_gets_each_view_tour_once()
    {
        var store = new QuickTourStore(_db);
        Assert.Equal(QuickTours.DepartmentHead, await store.AutoStartKeyAsync(Principal(_head)));
        await store.MarkSeenAsync(_head.Id, QuickTours.DepartmentHead);

        Assert.Null(await store.AutoStartKeyAsync(Principal(_head)));
        Assert.Equal(QuickTours.Instructor, await store.AutoStartKeyAsync(Principal(_head, view: UserRole.OgretimUyesi)));
    }

    [Fact]
    public void Component_auto_starts_and_has_skip_finish_and_help_button()
    {
        var tour = File.ReadAllText(WebFile("Components", "Shared", "QuickTour.razor"));
        Assert.Contains("OnAfterRenderAsync", tour);
        Assert.Contains("AutoStartKeyAsync", tour);
        Assert.Contains(">Atla</MudButton>", tour);
        Assert.Contains(">Bitir</MudButton>", tour);
        var layout = File.ReadAllText(WebFile("Components", "Layout", "MainLayout.razor"));
        Assert.Contains("<MudTooltip Text=\"Hızlı Tur\">", layout);
        Assert.Contains("data-tour=\"help\" OnClick=\"StartTourAsync\"", layout);
        Assert.Contains("js/quick-tour.js", File.ReadAllText(WebFile("Components", "App.razor")));
    }

    private static string WebFile(params string[] parts) =>
        Path.GetFullPath(Path.Combine([AppContext.BaseDirectory, "..", "..", "..", "..", "Sds.Web", .. parts]));
}
