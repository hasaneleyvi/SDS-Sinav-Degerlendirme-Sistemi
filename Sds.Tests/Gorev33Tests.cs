using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 33: Hızlı Tur (tur anahtarı, adımlar, görüldü kaydı), Not 27 (grafik geçen/kalan = rapordaki ≥ 50),
/// Not 29 (kitapçık "Hızlı doldur" döngüsel kaydırma). Not 28 testleri GradeChangeLogTests'te (taslak + gerekçe).
/// </summary>
public sealed class Gorev33Tests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly User _owner;
    private readonly User _assistant;
    private readonly User _head;

    public Gorev33Tests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var bm = TestDepartments.New();
        _owner = NewUser("saydogan", UserRole.OgretimUyesi, bm);
        _assistant = NewUser("myalin", UserRole.OgretimUyesi, bm);
        _head = NewUser("myildirim", UserRole.BolumBaskani, bm);
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, Department = bm, EducationType = EducationType.Normal, ClassLevel = 4 };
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
        Email = $"{name}@selcuk.edu.tr", FullName = name, EmployeeNumber = name, Role = role, PasswordHash = "x", Department = department
    };

    // ---------- Hızlı Tur ----------

    [Fact]
    public void Every_role_tour_has_4_to_7_turkish_steps()
    {
        Assert.Equal(5, QuickTours.AllKeys.Count);
        foreach (var key in QuickTours.AllKeys)
        {
            var steps = QuickTours.Steps(key);
            Assert.InRange(steps.Count, 4, 7);
            Assert.All(steps, s =>
            {
                Assert.False(string.IsNullOrWhiteSpace(s.Title));
                Assert.False(string.IsNullOrWhiteSpace(s.Text));
                // Hedef bulunamazsa kart ortada "Nerede:" ile gösterilir
                Assert.False(string.IsNullOrWhiteSpace(s.Where));
            });
        }
    }

    [Fact]
    public void Instructor_tour_explains_exam_flow()
    {
        var text = string.Join(" ", QuickTours.Steps(QuickTours.Instructor).Select(s => s.Title + " " + s.Text));
        foreach (var expected in new[] { "Derslerim", "Değerlendirme Planı", "Yardımcı Ekle", "Soru Bankası", "Rapor İndir",
                     "Yeni Sınav Girişi", "Dosya Yükleme", "Cevap Anahtarı", "Veri Eşleştirme", "Not Düzenleme", "Öğrenme Çıktıları", "Analiz" })
            Assert.Contains(expected, text);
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
    public async Task Assistant_only_user_gets_assistant_tour_and_owner_gets_instructor_tour()
    {
        var store = new QuickTourStore(_db);
        Assert.Equal(QuickTours.Assistant, await store.KeyForAsync(_assistant.Id, UserRole.OgretimUyesi));
        Assert.Equal(QuickTours.Instructor, await store.KeyForAsync(_owner.Id, UserRole.OgretimUyesi));
        // Bölüm Başkanı: Yönetim ve Derslerim görünümleri ayrı tur
        Assert.Equal(QuickTours.DepartmentHead, await store.KeyForAsync(_head.Id, UserRole.BolumBaskani));
        Assert.Equal(QuickTours.Instructor, await store.KeyForAsync(_head.Id, UserRole.OgretimUyesi));
    }

    [Fact]
    public async Task Seen_is_stored_per_user_and_tour()
    {
        var store = new QuickTourStore(_db);
        Assert.False(await store.IsSeenAsync(_head.Id, QuickTours.DepartmentHead));

        await store.MarkSeenAsync(_head.Id, QuickTours.DepartmentHead);
        await store.MarkSeenAsync(_head.Id, QuickTours.DepartmentHead); // ikinci kez: tek satır

        Assert.True(await store.IsSeenAsync(_head.Id, QuickTours.DepartmentHead));
        Assert.False(await store.IsSeenAsync(_head.Id, QuickTours.Instructor));   // Derslerim görünümü ayrı
        Assert.False(await store.IsSeenAsync(_owner.Id, QuickTours.DepartmentHead)); // başka kullanıcı
        Assert.Equal(1, await _db.UserTourViews.CountAsync());

        await store.MarkSeenAsync(_head.Id, "bilinmeyen");
        Assert.Equal(1, await _db.UserTourViews.CountAsync());
    }

    // Görev 33-B (Not 30): tur kendiliğinden açılmaz (ilk girişte de); görüldü kaydı otomatik açma için okunmaz.
    [Fact]
    public void Quick_tour_does_not_open_automatically()
    {
        var source = File.ReadAllText(WebFile("Components", "Shared", "QuickTour.razor"));
        Assert.DoesNotContain("OnAfterRenderAsync", source);
        Assert.DoesNotContain("IsSeenAsync", source);
        // Tek giriş noktası: üst çubuktaki "?" düğmesi (Faz 4, Not 32: yazı yok, ipucu "Hızlı Tur")
        var layout = File.ReadAllText(WebFile("Components", "Layout", "MainLayout.razor"));
        Assert.Contains("<MudTooltip Text=\"Hızlı Tur\">", layout);
        Assert.Contains("data-tour=\"help\" OnClick=\"StartTourAsync\" />", layout);
        Assert.DoesNotContain("sds-tour-btn__text", layout);
    }

    [Fact]
    public void Tour_texts_point_to_quick_tour_button()
    {
        foreach (var step in QuickTours.AllKeys.SelectMany(QuickTours.Steps))
        {
            Assert.DoesNotContain("? düğme", step.Text);
            Assert.NotEqual("Üst çubuk: ?", step.Where);
        }
        Assert.Contains(QuickTours.Steps(QuickTours.Instructor), s => s.Text.Contains("Hızlı Tur düğmesi"));
    }

    private static string WebFile(params string[] parts) =>
        Path.GetFullPath(Path.Combine([AppContext.BaseDirectory, "..", "..", "..", "..", "Sds.Web", .. parts]));

    // ---------- Not 27: grafik etiketleri ----------

    [Fact]
    public void Chart_pass_count_matches_pass_rate_threshold()
    {
        var statistics = new StatisticsService();
        decimal[] scores = [12, 49.99m, 50, 59.5m, 72, 100, 30, 0];
        var rows = scores.Select((s, i) => new ScoreRow($"23301100{i}", "Öğrenci", true, "A", 0, 0, 0, s, null, s))
            .Append(new ScoreRow("233011099", "Girmedi", false, null, 0, 0, 0, null, null, null))
            .ToList();

        var bins = statistics.CalculateDistribution(rows);
        var pass = bins.Where(b => StatisticsService.IsPassingBin(b)).Sum(b => b.Count);
        var fail = bins.Where(b => !StatisticsService.IsPassingBin(b)).Sum(b => b.Count);

        Assert.Equal(scores.Count(s => s >= StatisticsService.PassingScore), pass);
        Assert.Equal(4, pass);
        Assert.Equal(4, fail);
        Assert.Equal(statistics.CalculatePassRate(rows), Math.Round(pass * 100m / (pass + fail), 1));
        Assert.False(StatisticsService.IsPassingBin(new ScoreBin("40-49", 3)));
        Assert.True(StatisticsService.IsPassingBin(new ScoreBin("90-100", 1)));
    }

    // ---------- Not 29: Hızlı doldur ----------

    [Fact]
    public void Quick_fill_shifts_cyclically()
    {
        var row = BookletMapQuickFill.Shift(25, 3);

        Assert.Equal(25, row.Length);
        Assert.Equal(4, row[0]);    // A1 → 4
        Assert.Equal(25, row[21]);  // A22 → 25
        Assert.Equal(1, row[22]);   // A23 → 1
        Assert.Equal(2, row[23]);   // A24 → 2
        Assert.Equal(3, row[24]);   // A25 → 3
        Assert.Equal(Enumerable.Range(1, 25), row.Select(v => v!.Value).Order());
        Assert.Equal(25, BookletMapQuickFill.FilledCount(row));
    }

    [Fact]
    public void Quick_fill_zero_is_identity_and_large_or_negative_k_wraps()
    {
        Assert.Equal(Enumerable.Range(1, 10).Select(i => (int?)i), BookletMapQuickFill.Shift(10, 0));
        Assert.Equal(BookletMapQuickFill.Shift(10, 3), BookletMapQuickFill.Shift(10, 13));
        Assert.Equal(BookletMapQuickFill.Shift(10, 9), BookletMapQuickFill.Shift(10, -1));
        Assert.Empty(BookletMapQuickFill.Shift(0, 3));
        Assert.Equal(2, BookletMapQuickFill.FilledCount([1, null, 3, null]));
    }
}
