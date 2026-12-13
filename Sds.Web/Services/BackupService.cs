using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Yedeğin nasıl alındığı (yan dosyada adıyla saklanır).</summary>
public enum BackupKind
{
    /// <summary>Rektörlük "Şimdi Yedek Al" (Görev 36; önce Dekanlık).</summary>
    Elle,
    /// <summary>Uygulama açılışında günde bir kez; en fazla <see cref="BackupSettings.MaxAutomaticBackups"/> tanesi tutulur.</summary>
    Otomatik,
    /// <summary>Geri yüklemeden hemen önce mevcut durum (silinmez).</summary>
    GeriYuklemeOncesi
}

/// <summary>Yedekleme ayarları (appsettings "Yedekleme"): klasör (içerik köküne göre), otomatik yedek açık mı.</summary>
public sealed class BackupSettings
{
    public const int MaxAutomaticBackups = 10;
    public string Directory { get; init; } = string.Empty;
    public bool AutomaticBackup { get; init; } = true;

    public static BackupSettings FromConfiguration(IConfiguration configuration, string contentRoot) =>
        FromConfiguration(configuration, StorageSettings.FromConfiguration(configuration, contentRoot));

    /// <summary>Görev 45-A: klasör <see cref="StorageSettings.BackupDirectory"/> (Yedekleme:Klasor; göreli ise Sds:VeriKlasoru'na göre).</summary>
    public static BackupSettings FromConfiguration(IConfiguration configuration, StorageSettings storage) => new()
    {
        Directory = storage.BackupDirectory,
        AutomaticBackup = configuration.GetValue("Yedekleme:OtomatikYedek", true)
    };
}

/// <summary>Listedeki yedek: dosya adı, zaman, boyut, tür, alan kullanıcı, not.</summary>
public record BackupInfo(string FileName, DateTime CreatedAt, long SizeBytes, BackupKind Kind, string CreatedBy, string? Note)
{
    public string SizeLabel => SizeBytes >= 1024 * 1024
        ? $"{(SizeBytes / 1024d / 1024d).ToString("0.0", CultureInfo.GetCultureInfo("tr-TR"))} MB"
        : $"{Math.Max(1, SizeBytes / 1024)} KB";
}

public enum BackupStatus
{
    Ok,
    Forbidden,
    NotFound,
    /// <summary>Şifre yanlış.</summary>
    WrongPassword,
    /// <summary>Dosya geçerli bir SQLite / SDS veritabanı değil.</summary>
    Invalid,
    Failed
}

public record BackupResult(BackupStatus Status, string? Message = null, BackupInfo? Backup = null)
{
    public bool Ok => Status == BackupStatus.Ok;
}

/// <summary>Geri yükleme sonucu: başarılıysa önce alınan "geri yükleme öncesi" yedeğin adı; tüm oturumlar sonlandırıldı.</summary>
public record RestoreResult(BackupStatus Status, string? Message = null, string? PreRestoreBackup = null)
{
    public bool Ok => Status == BackupStatus.Ok;
}

/// <summary>Yedek dosyasını doğrulama sonucu.</summary>
public record BackupValidation(bool Valid, string? Error = null);

/// <summary>
/// Yedekleme ve geri yükleme (Yönerge §6: "yedekleme, veri kurtarma ve işlem geri alma mekanizmaları bulunur"; Görev 30-B) — TEK yer.
/// <list type="bullet">
/// <item>Yedek: SQLite çevrimiçi yedekleme API'si (<see cref="SqliteConnection.BackupDatabase(SqliteConnection)"/>): uygulama çalışırken
/// tutarlı kopya. Dosya <c>Backups/sds-yedek-YYYYMMDD-HHmmss.db</c> + yan dosya <c>.json</c> (tür, alan kullanıcı, not). Bilgiler
/// veritabanında DEĞİL: geri yükleme veritabanını değiştirdiğinde yedek listesi kaybolmasın.</item>
/// <item>Geri yükleme: sadece Rektörlük + şifre yeniden; dosya doğrulanır (SQLite bütünlüğü + __EFMigrationsHistory + uygulamanın son
/// migration'ı); önce "geri yükleme öncesi" yedek alınır; yedek aynı API ile ÇALIŞAN veritabanının üzerine yazılır (yeniden başlatma
/// gerekmez), bağlantı havuzu ve EF izleyicisi temizlenir, tüm oturumlar sonlandırılır (<see cref="AppBootId.Rotate"/>).</item>
/// <item>Otomatik: açılışta günde bir kez; en fazla 10 otomatik yedek tutulur (elle ve "geri yükleme öncesi" yedekler silinmez).</item>
/// </list>
/// Yedek alma, indirme ve geri yükleme işlem kaydına yazılır.
/// </summary>
public partial class BackupService(
    AppDbContext db, IConfiguration configuration, BackupSettings settings, IAuditService audit, AppBootId bootId,
    ILogger<BackupService>? logger = null, AiProviderState? aiState = null)
{
    public const string FilePrefix = "sds-yedek-";
    private const string TimeFormat = "yyyyMMdd-HHmmss";
    // Aynı anda tek yedek/geri yükleme (iki yönetici aynı anda basarsa)
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    [GeneratedRegex(@"^sds-yedek-\d{8}-\d{6}(-\d{1,3})?\.db$")]
    private static partial Regex FileNamePattern();

    /// <summary>Görev 36: yedekleme tüm veritabanını (tüm fakülteleri) etkilediği için sadece Rektörlük.</summary>
    public static bool CanManage(UserRole role) => role == UserRole.Rektorluk;

    public static bool IsValidFileName(string? name) => name is not null && FileNamePattern().IsMatch(name);

    private string ConnectionString => configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Veritabanı bağlantısı tanımlı değil.");

    // ---------- Liste ----------

    /// <summary>Yedekler (yeni üstte). Rektörlük dışına null.</summary>
    public List<BackupInfo>? List(UserRole role) => CanManage(role) ? ListFiles() : null;

    private List<BackupInfo> ListFiles()
    {
        if (!System.IO.Directory.Exists(settings.Directory))
            return [];
        return new DirectoryInfo(settings.Directory).GetFiles(FilePrefix + "*.db")
            .Where(f => IsValidFileName(f.Name))
            .Select(ReadInfo)
            .OrderByDescending(b => b.CreatedAt).ThenByDescending(b => b.FileName, StringComparer.Ordinal)
            .ToList();
    }

    private sealed record Meta(BackupKind Kind, int? CreatedByUserId, string CreatedBy, string? Note, DateTime CreatedAt);

    private BackupInfo ReadInfo(FileInfo file)
    {
        Meta? meta = null;
        try
        {
            var metaPath = Path.ChangeExtension(file.FullName, ".json");
            if (File.Exists(metaPath))
                meta = JsonSerializer.Deserialize<Meta>(File.ReadAllText(metaPath), Json);
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Yedek bilgisi okunamadı: {File}", file.Name);
        }
        return new BackupInfo(file.Name, meta?.CreatedAt ?? file.LastWriteTimeUtc, file.Length,
            meta?.Kind ?? BackupKind.Elle, meta?.CreatedBy ?? "-", meta?.Note);
    }

    public string? PathOf(string fileName) =>
        IsValidFileName(fileName) && File.Exists(Path.Combine(settings.Directory, fileName)) ? Path.Combine(settings.Directory, fileName) : null;

    // ---------- Yedek alma ----------

    /// <summary>"Şimdi Yedek Al" (sadece Rektörlük). Not isteğe bağlı (en fazla 200 karakter).</summary>
    public async Task<BackupResult> CreateAsync(int userId, UserRole role, string? note)
    {
        if (!CanManage(role))
            return new BackupResult(BackupStatus.Forbidden);
        await Gate.WaitAsync();
        try
        {
            var info = await CreateCoreAsync(BackupKind.Elle, userId, note);
            await audit.LogAsync(AuditAction.BackupCreated, userId,
                $"Yedek alındı: {info.FileName} ({info.SizeLabel}){(string.IsNullOrWhiteSpace(note) ? "" : $" · Not: {info.Note}")}.");
            return new BackupResult(BackupStatus.Ok, Backup: info);
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "Yedek alınamadı.");
            return new BackupResult(BackupStatus.Failed, "Yedek alınamadı: " + ex.Message);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<BackupInfo> CreateCoreAsync(BackupKind kind, int? userId, string? note)
    {
        System.IO.Directory.CreateDirectory(settings.Directory);
        var now = DateTime.Now;
        var name = $"{FilePrefix}{now.ToString(TimeFormat, CultureInfo.InvariantCulture)}.db";
        for (var i = 2; File.Exists(Path.Combine(settings.Directory, name)); i++)
            name = $"{FilePrefix}{now.ToString(TimeFormat, CultureInfo.InvariantCulture)}-{i}.db";
        var path = Path.Combine(settings.Directory, name);

        // Çevrimiçi yedekleme API'si: diğer bağlantılar açıkken de tutarlı anlık kopya
        using (var source = new SqliteConnection(ConnectionString))
        using (var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
        {
            source.Open();
            target.Open();
            source.BackupDatabase(target);
        }

        var createdBy = kind == BackupKind.Otomatik ? "Sistem (otomatik)"
            : userId is int id ? await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.FullName).FirstOrDefaultAsync() ?? "-"
            : "-";
        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(200, note.Trim().Length)];
        var meta = new Meta(kind, userId, createdBy, trimmedNote, DateTime.UtcNow);
        await File.WriteAllTextAsync(Path.ChangeExtension(path, ".json"), JsonSerializer.Serialize(meta, Json));
        return ReadInfo(new FileInfo(path));
    }

    /// <summary>
    /// Uygulama açılışında: bugün otomatik yedek alınmadıysa alır, sonra en eski otomatik yedekleri siler (en fazla 10 kalır).
    /// Elle ve "geri yükleme öncesi" yedeklere dokunulmaz. Alınan yedeğin adı (alınmadıysa null).
    /// </summary>
    public async Task<string?> RunDailyAutomaticBackupAsync()
    {
        await Gate.WaitAsync();
        try
        {
            var today = DateTime.Now.Date;
            string? created = null;
            if (!ListFiles().Any(b => b.Kind == BackupKind.Otomatik && b.CreatedAt.ToLocalTime().Date == today))
            {
                var info = await CreateCoreAsync(BackupKind.Otomatik, null, "Günlük otomatik yedek");
                created = info.FileName;
                await audit.LogAsync(AuditAction.BackupCreated, null, $"Otomatik yedek alındı: {info.FileName} ({info.SizeLabel}).", userName: "Sistem");
            }
            PruneAutomatic();
            return created;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>En yeni <see cref="BackupSettings.MaxAutomaticBackups"/> otomatik yedek kalır; diğer türler silinmez.</summary>
    public void PruneAutomatic()
    {
        foreach (var old in ListFiles().Where(b => b.Kind == BackupKind.Otomatik).Skip(BackupSettings.MaxAutomaticBackups))
        {
            var path = Path.Combine(settings.Directory, old.FileName);
            File.Delete(path);
            File.Delete(Path.ChangeExtension(path, ".json"));
        }
    }

    // ---------- İndirme ----------

    /// <summary>İndirilecek dosyanın yolu (sadece Rektörlük); indirme işlem kaydına yazılır.</summary>
    public async Task<(BackupStatus Status, string? Path)> PrepareDownloadAsync(string fileName, int userId, UserRole role)
    {
        if (!CanManage(role))
            return (BackupStatus.Forbidden, null);
        if (PathOf(fileName) is not { } path)
            return (BackupStatus.NotFound, null);
        await audit.LogAsync(AuditAction.BackupDownloaded, userId, $"Yedek indirildi: {fileName}.");
        return (BackupStatus.Ok, path);
    }

    // ---------- Doğrulama ----------

    /// <summary>Uygulamanın bildiği son migration (yedek bununla aynı şemada olmalı).</summary>
    public string LatestMigration => db.Database.GetMigrations().Last();

    /// <summary>
    /// Yedek dosyası geçerli mi: açılabilen SQLite + bütünlük denetimi "ok" + __EFMigrationsHistory tablosu + son kayıtlı migration
    /// uygulamanın son migration'ı + uygulamanın bilmediği migration yok (salt okunur açılır, dosya değişmez).
    /// </summary>
    public static BackupValidation Validate(string path, IReadOnlyCollection<string> knownMigrations)
    {
        if (!File.Exists(path))
            return new BackupValidation(false, "Yedek dosyası bulunamadı.");
        try
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false
            }.ToString());
            connection.Open();
            using (var check = connection.CreateCommand())
            {
                check.CommandText = "PRAGMA quick_check;";
                if (check.ExecuteScalar() as string != "ok")
                    return new BackupValidation(false, "Veritabanı bütünlük denetiminden geçmedi (dosya bozuk).");
            }
            using (var table = connection.CreateCommand())
            {
                table.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsHistory';";
                if (Convert.ToInt32(table.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
                    return new BackupValidation(false, "Dosya SDS veritabanı değil (__EFMigrationsHistory tablosu yok).");
            }
            var applied = new List<string>();
            using (var history = connection.CreateCommand())
            {
                history.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId;";
                using var reader = history.ExecuteReader();
                while (reader.Read())
                    applied.Add(reader.GetString(0));
            }
            var latest = knownMigrations.Last();
            if (applied.Count == 0 || applied[^1] != latest)
                return new BackupValidation(false,
                    $"Yedeğin şema sürümü uygulamayla aynı değil (yedek: {(applied.Count == 0 ? "yok" : applied[^1])}, uygulama: {latest}).");
            if (applied.Any(m => !knownMigrations.Contains(m)))
                return new BackupValidation(false, "Yedekte uygulamanın tanımadığı şema değişiklikleri var.");
            return new BackupValidation(true);
        }
        catch (SqliteException)
        {
            return new BackupValidation(false, "Dosya geçerli bir SQLite veritabanı değil.");
        }
    }

    // ---------- Geri yükleme ----------

    /// <summary>
    /// Seçilen yedeği geri yükler (sadece Rektörlük + şifre). Başarılıysa tüm oturumlar sonlandırılır; kullanıcı yeniden giriş yapmalıdır.
    /// </summary>
    public async Task<RestoreResult> RestoreAsync(string fileName, string? password, int userId, UserRole role)
    {
        if (!CanManage(role))
            return new RestoreResult(BackupStatus.Forbidden, "Bu işlem sadece Üniversite Yönetimi (Rektörlük) içindir.");
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null || !AuthService.IsPasswordCorrect(user, password))
        {
            await audit.LogAsync(AuditAction.BackupRestoreFailed, userId, $"Geri yükleme reddedildi: {fileName} (şifre hatalı).");
            return new RestoreResult(BackupStatus.WrongPassword, "Şifre hatalı.");
        }
        if (PathOf(fileName) is not { } path)
            return new RestoreResult(BackupStatus.NotFound, "Yedek dosyası bulunamadı.");

        var validation = Validate(path, db.Database.GetMigrations().ToList());
        if (!validation.Valid)
        {
            await audit.LogAsync(AuditAction.BackupRestoreFailed, userId, $"Geri yükleme reddedildi: {fileName} ({validation.Error}).");
            return new RestoreResult(BackupStatus.Invalid, validation.Error);
        }

        await Gate.WaitAsync();
        try
        {
            // 1) Mevcut durumun yedeği (geri yükleme yanlışsa bununla geri dönülür)
            var before = await CreateCoreAsync(BackupKind.GeriYuklemeOncesi, userId, $"{fileName} geri yüklenmeden önce");

            // 2) Yedeği çalışan veritabanının üzerine yaz (çevrimiçi yedekleme API'si; uygulama kapanmaz)
            db.ChangeTracker.Clear();
            SqliteConnection.ClearAllPools();
            using (var source = new SqliteConnection(new SqliteConnectionStringBuilder
                   {
                       DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false
                   }.ToString()))
            using (var target = new SqliteConnection(ConnectionString))
            {
                source.Open();
                target.Open();
                source.BackupDatabase(target);
            }
            // 3) Eski bağlantılar ve EF önbelleği kullanılmasın; tüm oturumlar sonlandırılır
            SqliteConnection.ClearAllPools();
            db.ChangeTracker.Clear();
            bootId.Rotate();
            // Görev 42-C: yapay zekâ ayarı da geri yüklenen veritabanından okunur
            if (aiState is not null)
                await aiState.ReloadAsync(db);

            // İşlem kaydı GERİ YÜKLENEN veritabanına yazılır (önceki kayıtlar "geri yükleme öncesi" yedekte)
            await audit.LogAsync(AuditAction.BackupRestored, userId,
                $"Yedekten geri yüklendi: {fileName}. Önceki durum yedeği: {before.FileName}. Tüm oturumlar sonlandırıldı.",
                userName: user.FullName);
            return new RestoreResult(BackupStatus.Ok, PreRestoreBackup: before.FileName);
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "Geri yükleme başarısız: {File}", fileName);
            return new RestoreResult(BackupStatus.Failed, "Geri yükleme başarısız: " + ex.Message);
        }
        finally
        {
            Gate.Release();
        }
    }
}
