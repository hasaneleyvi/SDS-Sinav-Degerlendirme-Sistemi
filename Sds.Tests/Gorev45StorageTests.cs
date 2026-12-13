using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.FileProviders;
using Sds.Web.Data;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 45-A (T6): kalıcı dosya yolları (veritabanı, yedekler, anahtarlar) ayardan / ortam değişkeninden; veritabanı sadece
/// Development + DemoVerisiniSifirla ile silinir.
/// </summary>
public sealed class Gorev45StorageTests
{
    private const string Root = @"C:\uygulama";

    private static IConfiguration Config(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

    [Fact]
    public void Without_settings_paths_are_unchanged()
    {
        var storage = StorageSettings.FromConfiguration(Config(("ConnectionStrings:DefaultConnection", "Data Source=sds.db")), Root);

        Assert.Null(storage.DataDirectory);
        Assert.Equal("Data Source=sds.db", storage.ConnectionString);
        Assert.Equal(Path.Combine(Root, "Backups"), storage.BackupDirectory);
        Assert.Equal(Path.Combine(Root, "App_Data", "Anahtarlar"), storage.KeyDirectory);
        Assert.Equal(Path.Combine(Root, "App_Data", "GidenEpostalar"), storage.EmailDirectory);
    }

    [Fact]
    public void Data_directory_holds_database_backups_and_keys()
    {
        var data = Path.Combine(Path.GetTempPath(), "sds-kalici");
        var storage = StorageSettings.FromConfiguration(Config(
            ("ConnectionStrings:DefaultConnection", "Data Source=sds.db"),
            (StorageSettings.DataDirectoryKey, data)), Root);

        Assert.Equal(data, storage.DataDirectory);
        Assert.Equal(Path.Combine(data, "sds.db"), storage.DatabaseFile);
        Assert.Equal(Path.Combine(data, "Backups"), storage.BackupDirectory);
        Assert.Equal(Path.Combine(data, "Anahtarlar"), storage.KeyDirectory);
        Assert.Equal(Path.Combine(data, "GidenEpostalar"), storage.EmailDirectory);
    }

    [Fact]
    public void Individual_settings_override_data_directory()
    {
        var data = Path.Combine(Path.GetTempPath(), "sds-kalici");
        var storage = StorageSettings.FromConfiguration(Config(
            (StorageSettings.DataDirectoryKey, data),
            (StorageSettings.DatabaseFileKey, "vt/ana.db"),
            ("Yedekleme:Klasor", "yedek"),
            (StorageSettings.KeyDirectoryKey, @"D:\anahtar")), Root);

        Assert.Equal(Path.Combine(data, "vt", "ana.db"), storage.DatabaseFile);
        Assert.Equal(Path.Combine(data, "yedek"), storage.BackupDirectory);
        Assert.Equal(@"D:\anahtar", storage.KeyDirectory);
        // Yedekleme ayarı da aynı klasörü kullanır
        Assert.Equal(Path.Combine(data, "yedek"), BackupSettings.FromConfiguration(Config((StorageSettings.DataDirectoryKey, data), ("Yedekleme:Klasor", "yedek")), Root).Directory);
    }

    [Theory]
    [InlineData("Development", "true", true)]
    [InlineData("Development", "false", false)]
    [InlineData("Production", "true", false)]
    [InlineData("Production", null, false)]
    [InlineData("Testing", "true", false)]
    public void Database_is_reset_only_in_development_with_setting(string environment, string? reset, bool expected) =>
        Assert.Equal(expected, StorageSettings.ShouldResetDatabase(new TestEnvironment(environment), Config(("DemoVerisiniSifirla", reset))));

    [Fact]
    public void App_uses_configured_data_directory_and_creates_database_there()
    {
        var data = Path.Combine(Path.GetTempPath(), $"sds-veri-{Guid.NewGuid():N}");
        try
        {
            using (var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.UseSetting(StorageSettings.DataDirectoryKey, data);
            }))
            {
                var storage = factory.Services.GetRequiredService<StorageSettings>();
                Assert.Equal(Path.Combine(data, "sds.db"), storage.DatabaseFile);
                Assert.Equal(storage.ConnectionString, factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("DefaultConnection"));
                Assert.Equal(Path.Combine(data, "Backups"), factory.Services.GetRequiredService<BackupSettings>().Directory);
                using var scope = factory.Services.CreateScope();
                Assert.True(scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Any());
            }
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Assert.True(File.Exists(Path.Combine(data, "sds.db")));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(data))
                Directory.Delete(data, recursive: true);
        }
    }

    [Fact]
    public void Test_connection_string_reaches_startup_before_build()
    {
        // Testlerin geçici veritabanı (UseSetting) açılışta okunan bağlantı dizesine ulaşmalı: gerçek sds.db'ye asla dokunulmaz
        var dbPath = Path.Combine(Path.GetTempPath(), $"sds-test-{Guid.NewGuid():N}.db");
        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={dbPath}");
            });
            Assert.Equal(dbPath, factory.Services.GetRequiredService<StorageSettings>().DatabaseFile);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath))
                File.Delete(dbPath);
        }
    }

    private sealed class TestEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Sds.Web";
        public string ContentRootPath { get; set; } = Root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
