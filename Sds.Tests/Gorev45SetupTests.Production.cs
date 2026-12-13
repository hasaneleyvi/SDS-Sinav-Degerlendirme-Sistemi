using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 45-A/D: Production ortamının kendisi (geçici kalıcı veri klasörü). Demo verisi yok, veritabanı hiçbir açılışta sıfırlanmaz;
/// Sds:DemoVerisiYukle=true ise demo verisi SADECE boş veritabanında BİR KEZ.
/// </summary>
public sealed partial class Gorev45SetupTests
{
    private const string Production = "Production";

    private async Task AddMarkerStudentAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory) =>
        await WithDbAsync(factory, async db =>
        {
            db.Students.Add(new Student { StudentNumber = "999999999", FullName = "Kalıcılık Denemesi" });
            return await db.SaveChangesAsync();
        });

    private static Task<bool> HasMarkerAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory) =>
        WithDbAsync(factory, db => db.Students.AnyAsync(s => s.StudentNumber == "999999999"));

    [Fact]
    public async Task Production_loads_no_demo_data_and_never_resets_database()
    {
        // DemoVerisiniSifirla Production'da yok sayılır (sadece Development)
        var first = Start(Production, ("DemoVerisiniSifirla", "true"), (InitialAccounts.PasswordKey, SharedPassword));
        Assert.False(first.Services.GetRequiredService<StartupSettings>().LoadDemoData);
        Assert.Equal(Path.Combine(_dataDir, "sds.db"), first.Services.GetRequiredService<StorageSettings>().DatabaseFile);
        await WithDbAsync(first, async db =>
        {
            Assert.False(await db.Courses.AnyAsync());
            Assert.False(await db.Students.AnyAsync());
            Assert.Equal(5, await db.Users.CountAsync());
            return 0;
        });
        await AddMarkerStudentAsync(first);

        var second = Start(Production, ("DemoVerisiniSifirla", "true"));
        Assert.True(await HasMarkerAsync(second));
        Assert.Equal(5, await WithDbAsync(second, db => db.Users.CountAsync()));
        Assert.True(File.Exists(Path.Combine(_dataDir, "sds.db")));
        // DataProtection anahtar halkası kalıcı klasörde (yapay zekâ API anahtarı bununla şifrelenir) ve açılışta silinmez
        Assert.True(Directory.Exists(Path.Combine(_dataDir, "Anahtarlar")));
    }

    [Fact]
    public async Task Production_ai_key_survives_restart()
    {
        var first = Start(Production, (InitialAccounts.PasswordKey, SharedPassword));
        string protectedKey;
        using (var scope = first.Services.CreateScope())
        {
            var protector = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>()
                .CreateProtector(AiProviderState.ProtectorPurpose);
            protectedKey = protector.Protect("deneme-anahtar-1234");
        }
        first.Dispose();
        _factories.Remove(first);

        var second = Start(Production);
        using var scope2 = second.Services.CreateScope();
        var protector2 = scope2.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>()
            .CreateProtector(AiProviderState.ProtectorPurpose);
        Assert.Equal("deneme-anahtar-1234", protector2.Unprotect(protectedKey));
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(_dataDir, "Anahtarlar"), "*.xml"));
    }

    [Fact]
    public async Task Production_optional_demo_is_loaded_once_and_not_reset()
    {
        var first = Start(Production, (StartupSettings.LoadDemoDataKey, "true"), ("DemoVerisiniSifirla", "true"),
            (InitialAccounts.PasswordKey, SharedPassword));
        Assert.True(first.Services.GetRequiredService<StartupSettings>().LoadDemoData);
        var counts = await WithDbAsync(first, async db =>
        {
            Assert.Equal(40, await db.Students.CountAsync());
            // Demo referans değerleri (geçmiş dönem tamamlanmış sınavlar) Production'da da yüklenir
            Assert.True(await db.Exams.AnyAsync(e => e.Status == ExamStatus.Tamamlandi));
            // Sadece Development'a ait ek fakülteler Production demosunda yok
            Assert.DoesNotContain(await db.Faculties.Select(f => f.Name).ToListAsync(), n => n == "Mimarlık ve Tasarım Fakültesi");
            // Ortak şifre: demo hesapları da ayardaki şifreyle (kodda sabit şifre yok); ilk girişte değişim zorunlu
            var dean = await db.Users.AsNoTracking().SingleAsync(u => u.Email == InitialAccounts.Dean.Email);
            Assert.True(Verifies(dean, SharedPassword) && dean.MustChangePassword);
            return (await db.Users.CountAsync(), await db.Courses.CountAsync(), await db.Exams.CountAsync());
        });
        await AddMarkerStudentAsync(first);

        // İkinci açılış: demo tekrar yüklenmez, veritabanı sıfırlanmaz
        var second = Start(Production, (StartupSettings.LoadDemoDataKey, "true"), ("DemoVerisiniSifirla", "true"));
        Assert.True(await HasMarkerAsync(second));
        Assert.Equal(counts, await WithDbAsync(second, async db =>
            (await db.Users.CountAsync(), await db.Courses.CountAsync(), await db.Exams.CountAsync())));
        Assert.Equal(41, await WithDbAsync(second, db => db.Students.CountAsync()));
    }

    [Fact]
    public void Optional_demo_is_off_by_default_in_production()
    {
        var web = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Sds.Web"));
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddJsonFile(Path.Combine(web, "appsettings.json"))
            .Build();
        Assert.False(StartupSettings.FromConfiguration(config, new Env(Production)).LoadDemoData);
        Assert.True(StartupSettings.FromConfiguration(new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection([new(StartupSettings.LoadDemoDataKey, "true")]).Build(), new Env(Production)).LoadDemoData);
    }
}
