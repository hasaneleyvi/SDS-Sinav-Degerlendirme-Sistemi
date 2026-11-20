using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 30-B (Yönerge §6): yedekleme ve geri yükleme. Gerçek dosya veritabanı (migration'larla) + geçici yedek klasörü.
/// Yedek al → veri değiştir → geri yükle → eski değer gelir (yeniden başlatmadan); geçersiz dosya ve yanlış şifre reddedilir;
/// geri yüklemeden önce otomatik yedek; sadece Dekanlık.
/// </summary>
public sealed class BackupTests : IDisposable
{
    private const string Password = "Dekanlik-Test-2026!";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sds-backup-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _connectionString;
    private readonly ServiceProvider _provider;
    private readonly AppBootId _bootId = new();
    private readonly BackupSettings _settings;
    private readonly int _adminId;
    private readonly int _instructorId;
    private readonly int _termId;

    public BackupTests()
    {
        Directory.CreateDirectory(_dir);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(_dir, "sds.db") }.ToString();
        _settings = new BackupSettings { Directory = Path.Combine(_dir, "Backups") };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = _connectionString })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connectionString));
        services.AddScoped<IAuditService, AuditService>();
        services.AddSingleton(_settings);
        services.AddSingleton(_bootId);
        services.AddScoped<BackupService>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.Migrate();
        var admin = new User { Email = "dekan@test", FullName = "Prof. Dr. Hüseyin Kaplan", EmployeeNumber = "1", Role = UserRole.Rektorluk };
        admin.PasswordHash = new PasswordHasher<User>().HashPassword(admin, Password);
        var instructor = new User { Email = "hoca@test", FullName = "Hoca", EmployeeNumber = "2", Role = UserRole.OgretimUyesi, PasswordHash = "x" };
        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        db.AddRange(admin, instructor, term);
        db.SaveChanges();
        (_adminId, _instructorId, _termId) = (admin.Id, instructor.Id, term.Id);
    }

    public void Dispose()
    {
        _provider.Dispose();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Her işlem yeni kapsamda (yeni DbContext): sayfa yenilenmesi / başka kullanıcı gibi.</summary>
    private async Task<T> InScopeAsync<T>(Func<BackupService, AppDbContext, Task<T>> action)
    {
        using var scope = _provider.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<BackupService>(), scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<string> TermYearAsync() => InScopeAsync((_, db) => db.AcademicTerms.Where(t => t.Id == _termId).Select(t => t.Year).FirstAsync());

    private Task SetTermYearAsync(string year) => InScopeAsync(async (_, db) =>
        await db.AcademicTerms.Where(t => t.Id == _termId).ExecuteUpdateAsync(s => s.SetProperty(t => t.Year, year)));

    private Task<BackupResult> CreateAsync(string? note = null) => InScopeAsync((b, _) => b.CreateAsync(_adminId, UserRole.Rektorluk, note));

    [Fact]
    public async Task Create_WritesConsistentCopyAndMetadata_AndAuditLog()
    {
        var result = await CreateAsync("Dönem sonu");
        Assert.True(result.Ok, result.Message);
        var info = result.Backup!;
        Assert.Matches(@"^sds-yedek-\d{8}-\d{6}\.db$", info.FileName);
        Assert.True(File.Exists(Path.Combine(_settings.Directory, info.FileName)));
        Assert.Equal(BackupKind.Elle, info.Kind);
        Assert.Equal("Prof. Dr. Hüseyin Kaplan", info.CreatedBy);
        Assert.Equal("Dönem sonu", info.Note);
        Assert.True(info.SizeBytes > 0);

        var listed = await InScopeAsync((b, _) => Task.FromResult(b.List(UserRole.Rektorluk)!));
        Assert.Single(listed);
        var known = await InScopeAsync((_, db) => Task.FromResult(db.Database.GetMigrations().ToList()));
        Assert.True(BackupService.Validate(Path.Combine(_settings.Directory, info.FileName), known).Valid);
        Assert.True(await InScopeAsync((_, db) => db.AuditLogs.AnyAsync(a => a.Action == AuditAction.BackupCreated && a.UserId == _adminId)));
    }

    [Fact]
    public async Task Restore_BringsBackOldValue_WithoutRestart_AndTakesPreRestoreBackup()
    {
        var backup = (await CreateAsync()).Backup!;
        await SetTermYearAsync("2099-2100");
        Assert.Equal("2099-2100", await TermYearAsync());
        var bootBefore = _bootId.Value;

        var result = await InScopeAsync((b, _) => b.RestoreAsync(backup.FileName, Password, _adminId, UserRole.Rektorluk));

        Assert.True(result.Ok, result.Message);
        Assert.Equal("2026-2027", await TermYearAsync());
        // Geri yükleme öncesi durumun yedeği alındı ve içinde değişmiş değer var
        var list = await InScopeAsync((b, _) => Task.FromResult(b.List(UserRole.Rektorluk)!));
        var pre = list.Single(b => b.Kind == BackupKind.GeriYuklemeOncesi);
        Assert.Equal(result.PreRestoreBackup, pre.FileName);
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
               { DataSource = Path.Combine(_settings.Directory, pre.FileName), Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT Year FROM AcademicTerms WHERE Id = {_termId}";
            Assert.Equal("2099-2100", command.ExecuteScalar());
        }
        // Tüm oturumlar sonlandırıldı; işlem kaydı geri yüklenen veritabanında
        Assert.NotEqual(bootBefore, _bootId.Value);
        Assert.True(await InScopeAsync((_, db) => db.AuditLogs.AnyAsync(a => a.Action == AuditAction.BackupRestored)));
    }

    [Fact]
    public async Task Restore_InvalidFile_IsRejected_AndNothingChanges()
    {
        Directory.CreateDirectory(_settings.Directory);
        var garbage = "sds-yedek-20200101-000000.db";
        await File.WriteAllTextAsync(Path.Combine(_settings.Directory, garbage), "bu bir veritabanı değil");
        // Geçerli SQLite ama bizim şemamız değil
        var foreign = "sds-yedek-20200101-000001.db";
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
               { DataSource = Path.Combine(_settings.Directory, foreign), Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE Notlar (Id INTEGER PRIMARY KEY, Metin TEXT); INSERT INTO Notlar (Metin) VALUES ('x');";
            command.ExecuteNonQuery();
        }
        await SetTermYearAsync("2099-2100");

        foreach (var file in new[] { garbage, foreign })
        {
            var result = await InScopeAsync((b, _) => b.RestoreAsync(file, Password, _adminId, UserRole.Rektorluk));
            Assert.Equal(BackupStatus.Invalid, result.Status);
            Assert.False(string.IsNullOrEmpty(result.Message));
        }
        Assert.Equal("2099-2100", await TermYearAsync());
        var list = await InScopeAsync((b, _) => Task.FromResult(b.List(UserRole.Rektorluk)!));
        Assert.DoesNotContain(list, b => b.Kind == BackupKind.GeriYuklemeOncesi);
        Assert.Equal(2, await InScopeAsync((_, db) => db.AuditLogs.CountAsync(a => a.Action == AuditAction.BackupRestoreFailed)));
    }

    [Fact]
    public async Task Validate_OlderSchema_IsRejected()
    {
        var backup = (await CreateAsync()).Backup!;
        var path = Path.Combine(_settings.Directory, backup.FileName);
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM __EFMigrationsHistory WHERE MigrationId = (SELECT MAX(MigrationId) FROM __EFMigrationsHistory);";
            command.ExecuteNonQuery();
        }
        var known = await InScopeAsync((_, db) => Task.FromResult(db.Database.GetMigrations().ToList()));
        var validation = BackupService.Validate(path, known);
        Assert.False(validation.Valid);
        Assert.Contains("şema sürümü", validation.Error);
    }

    [Fact]
    public async Task Restore_WrongPassword_IsRejected()
    {
        var backup = (await CreateAsync()).Backup!;
        await SetTermYearAsync("2099-2100");
        var bootBefore = _bootId.Value;

        var result = await InScopeAsync((b, _) => b.RestoreAsync(backup.FileName, "yanlis-sifre", _adminId, UserRole.Rektorluk));

        Assert.Equal(BackupStatus.WrongPassword, result.Status);
        Assert.Equal("2099-2100", await TermYearAsync());
        Assert.Equal(bootBefore, _bootId.Value);
        Assert.True(await InScopeAsync((_, db) => db.AuditLogs.AnyAsync(a => a.Action == AuditAction.BackupRestoreFailed)));
        var audit = await InScopeAsync((_, db) => db.AuditLogs.Select(a => a.Description).ToListAsync());
        Assert.DoesNotContain(audit, d => d.Contains("yanlis-sifre"));
    }

    [Fact]
    public async Task OnlyRectorate_CanCreateListDownloadAndRestore()
    {
        var backup = (await CreateAsync()).Backup!;
        // Görev 36: yedekleme sadece Rektörlük (Dekanlık dahil diğer roller reddedilir)
        foreach (var role in new[] { UserRole.OgretimUyesi, UserRole.BolumBaskani, UserRole.Admin })
        {
            Assert.Equal(BackupStatus.Forbidden, (await InScopeAsync((b, _) => b.CreateAsync(_instructorId, role, null))).Status);
            Assert.Null(await InScopeAsync((b, _) => Task.FromResult(b.List(role))));
            Assert.Equal(BackupStatus.Forbidden, (await InScopeAsync((b, _) => b.PrepareDownloadAsync(backup.FileName, _instructorId, role))).Status);
            Assert.Equal(BackupStatus.Forbidden, (await InScopeAsync((b, _) => b.RestoreAsync(backup.FileName, Password, _instructorId, role))).Status);
        }
        var download = await InScopeAsync((b, _) => b.PrepareDownloadAsync(backup.FileName, _adminId, UserRole.Rektorluk));
        Assert.Equal(BackupStatus.Ok, download.Status);
        Assert.True(await InScopeAsync((_, db) => db.AuditLogs.AnyAsync(a => a.Action == AuditAction.BackupDownloaded)));
        // Yol gezintisi / geçersiz ad
        Assert.Equal(BackupStatus.NotFound, (await InScopeAsync((b, _) => b.PrepareDownloadAsync("..\\sds.db", _adminId, UserRole.Rektorluk))).Status);
        Assert.False(BackupService.IsValidFileName("../sds-yedek-20260101-000000.db"));
    }

    [Fact]
    public async Task AutomaticBackup_OncePerDay_KeepsLastTen_ManualAndPreRestoreKept()
    {
        Assert.NotNull(await InScopeAsync((b, _) => b.RunDailyAutomaticBackupAsync()));
        Assert.Null(await InScopeAsync((b, _) => b.RunDailyAutomaticBackupAsync()));   // aynı gün ikinci kez alınmaz

        // Önceki günlerden 12 otomatik + 1 elle + 1 geri yükleme öncesi yedek
        var source = Directory.GetFiles(_settings.Directory, "*.db").Single();
        void Fake(int day, string kind)
        {
            var name = $"sds-yedek-202601{day:00}-030000.db";
            File.Copy(source, Path.Combine(_settings.Directory, name));
            File.WriteAllText(Path.Combine(_settings.Directory, Path.ChangeExtension(name, ".json")), JsonSerializer.Serialize(new
            {
                Kind = kind, CreatedByUserId = (int?)null, CreatedBy = "Sistem", Note = (string?)null,
                CreatedAt = new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc)
            }));
        }
        for (var day = 1; day <= 12; day++)
            Fake(day, "Otomatik");
        Fake(20, "Elle");
        Fake(21, "GeriYuklemeOncesi");

        await InScopeAsync((b, _) => { b.PruneAutomatic(); return Task.FromResult(0); });

        var list = await InScopeAsync((b, _) => Task.FromResult(b.List(UserRole.Rektorluk)!));
        Assert.Equal(BackupSettings.MaxAutomaticBackups, list.Count(b => b.Kind == BackupKind.Otomatik));
        Assert.Single(list, b => b.Kind == BackupKind.Elle);
        Assert.Single(list, b => b.Kind == BackupKind.GeriYuklemeOncesi);
        // En eskiler (1-3 Ocak) silindi, bugünkü kaldı
        Assert.DoesNotContain(list, b => b.FileName.StartsWith("sds-yedek-20260103", StringComparison.Ordinal));
        Assert.Contains(list, b => b.FileName.StartsWith("sds-yedek-20260104", StringComparison.Ordinal));
        Assert.Equal(list.Count, Directory.GetFiles(_settings.Directory, "*.json").Length);
    }
}
