using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 45-B/C/D (T6, T7): temiz kurulum. Gerçek açılış (Program + SeedData), geçici veritabanı. Production'daki varsayılan
/// (demo verisi YOK) Testing ortamında <c>Sds:DemoVerisiYukle=false</c> ile; Production ortamının kendisi ayrı testte.
/// </summary>
public sealed partial class Gorev45SetupTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"sds-test-{Guid.NewGuid():N}.db");
    // Production testleri: kalıcı veri klasörü (veritabanı, yedekler, anahtarlar) geçici klasörde — proje klasörüne hiçbir şey yazılmaz
    private readonly string _dataDir = Path.Combine(Path.GetTempPath(), $"sds-veri-{Guid.NewGuid():N}");
    private readonly List<WebApplicationFactory<Program>> _factories = [];

    public void Dispose()
    {
        foreach (var factory in _factories)
            factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dataDir))
            Directory.Delete(_dataDir, recursive: true);
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
    }

    /// <summary>Uygulamayı açar (açılış verisi çalışır); aynı veritabanıyla tekrar çağrılırsa "ikinci açılış" olur.</summary>
    private WebApplicationFactory<Program> Start(string environment = "Testing", params (string Key, string Value)[] settings)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            if (environment == "Testing")
                builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}");
            else
                builder.UseSetting(StorageSettings.DataDirectoryKey, _dataDir);
            builder.UseSetting("Yedekleme:OtomatikYedek", "false");
            if (environment == "Testing" && settings.All(s => s.Key != StartupSettings.LoadDemoDataKey))
                builder.UseSetting(StartupSettings.LoadDemoDataKey, "false");
            foreach (var (key, value) in settings)
                builder.UseSetting(key, value);
        });
        _ = factory.Services; // açılışı çalıştır
        _factories.Add(factory);
        return factory;
    }

    private static async Task<T> WithDbAsync<T>(WebApplicationFactory<Program> factory, Func<AppDbContext, Task<T>> action)
    {
        using var scope = factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    [Fact]
    public async Task Clean_setup_creates_only_base_structure()
    {
        var factory = Start();

        await WithDbAsync(factory, async db =>
        {
            var faculty = Assert.Single(await db.Faculties.ToListAsync());
            Assert.Equal("Teknoloji Fakültesi", faculty.Name);
            var department = Assert.Single(await db.Departments.ToListAsync());
            Assert.Equal(("Bilgisayar Mühendisliği", "BM", faculty.Id), (department.Name, department.Code, department.FacultyId));
            var term = Assert.Single(await db.AcademicTerms.ToListAsync());
            Assert.Equal(("2026-2027", Semester.Guz, true), (term.Year, term.Semester, term.IsActive));

            // Varsayılan notlandırma kuralı (fakülte + dönem) ve tek hazır optik şablon (varsayılan)
            var rule = Assert.Single(await db.GradingRules.ToListAsync());
            Assert.Equal((term.Id, (int?)faculty.Id), (rule.AcademicTermId, rule.FacultyId));
            var template = Assert.Single(await db.OptikTemplates.ToListAsync());
            Assert.Equal((OptikTemplateStore.FacultyName, true, (int?)faculty.Id), (template.Name, template.IsDefault, template.FacultyId));

            // Öğrenci, ders, sınav, not YOK
            Assert.False(await db.Students.AnyAsync());
            Assert.False(await db.Courses.AnyAsync());
            Assert.False(await db.Exams.AnyAsync());
            Assert.False(await db.ExamScores.AnyAsync());
            return 0;
        });
        Assert.Equal("Selçuk Üniversitesi", Sds.Web.Services.Reports.ReportHeader.UniversityName);
    }

    [Fact]
    public async Task Default_plan_of_clean_setup_is_midterm_and_final()
    {
        var factory = Start();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rule = await db.GradingRules.Include(r => r.PlanItems).SingleAsync();
        Assert.Equal([(ExamType.Vize, 40), (ExamType.Final, 60)],
            rule.PlanItems.OrderBy(p => p.Component == ExamType.Final).Select(p => (p.Component, p.WeightPercent)).ToList());
    }

    [Fact]
    public async Task Second_start_adds_nothing()
    {
        Start();
        var before = await WithDbAsync(Start(), Counts);
        var after = await WithDbAsync(Start(), Counts);
        Assert.Equal(before, after);
        Assert.Equal((1, 1, 1, 1, 1), (before.Faculties, before.Departments, before.Terms, before.Rules, before.Templates));
    }

    private static async Task<(int Faculties, int Departments, int Terms, int Rules, int Templates, int Users, int Audit)> Counts(AppDbContext db) =>
        (await db.Faculties.CountAsync(), await db.Departments.CountAsync(), await db.AcademicTerms.CountAsync(),
            await db.GradingRules.CountAsync(), await db.OptikTemplates.CountAsync(), await db.Users.CountAsync(), await db.AuditLogs.CountAsync());

    [Fact]
    public async Task Testing_and_development_default_is_still_demo_data()
    {
        Assert.True(StartupSettings.FromConfiguration(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new Env("Development")).LoadDemoData);
        Assert.True(StartupSettings.FromConfiguration(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new Env("Testing")).LoadDemoData);
        Assert.False(StartupSettings.FromConfiguration(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new Env("Production")).LoadDemoData);

        // Ayar verilmezse Testing'de demo verisi (mevcut testlerin dayandığı davranış)
        var factory = Start(settings: (StartupSettings.LoadDemoDataKey, "true"));
        Assert.Equal(40, await WithDbAsync(factory, db => db.Students.CountAsync()));
    }

    private sealed class Env(string name) : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Sds.Web";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
