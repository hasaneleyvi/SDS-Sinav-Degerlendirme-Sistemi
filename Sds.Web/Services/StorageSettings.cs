using Microsoft.Data.Sqlite;

namespace Sds.Web.Services;

/// <summary>
/// Görev 45-A (T6): kalıcı dosyaların yeri — veritabanı, yedek klasörü, DataProtection anahtarları (yapay zekâ API anahtarı bunlarla
/// şifreli), Development'ta "gönderilen" e-postalar. Canlıda hepsi kalıcı bir diske konur; hiçbiri açılışta silinmez
/// (sadece Development + DemoVerisiniSifirla veritabanı dosyasını siler).
/// <para>Ayarlar (appsettings veya ortam değişkeni; ortam değişkeninde ":" yerine "__"):</para>
/// <list type="bullet">
/// <item><c>Sds:VeriKlasoru</c> — kalıcı veri klasörü. Verilirse veritabanı <c>{klasör}/sds.db</c>, yedekler <c>{klasör}/Backups</c>,
/// anahtarlar <c>{klasör}/Anahtarlar</c>, e-posta dosyaları <c>{klasör}/GidenEpostalar</c>.</item>
/// <item><c>Sds:VeritabaniDosyasi</c> — veritabanı dosyası (VeriKlasoru'ndan önce gelir).</item>
/// <item><c>Yedekleme:Klasor</c> — yedek klasörü (göreli ise veri klasörüne göre).</item>
/// <item><c>Sds:AnahtarKlasoru</c> — DataProtection anahtar halkası.</item>
/// </list>
/// Hiçbiri verilmezse eski davranış aynen: <c>ConnectionStrings:DefaultConnection</c>, <c>Backups</c> ve <c>App_Data/...</c> proje klasöründe.
/// </summary>
public sealed class StorageSettings
{
    public const string DataDirectoryKey = "Sds:VeriKlasoru";
    public const string DatabaseFileKey = "Sds:VeritabaniDosyasi";
    public const string KeyDirectoryKey = "Sds:AnahtarKlasoru";
    public const string ConnectionStringKey = "ConnectionStrings:DefaultConnection";
    public const string DatabaseFileName = "sds.db";

    /// <summary>Kalıcı veri klasörü (ayar yoksa boş: eski düzen).</summary>
    public string? DataDirectory { get; init; }
    public string ConnectionString { get; init; } = string.Empty;
    /// <summary>Bağlantı dizesindeki veritabanı dosyası (tam yol, okunabiliyorsa).</summary>
    public string? DatabaseFile { get; init; }
    public string BackupDirectory { get; init; } = string.Empty;
    public string KeyDirectory { get; init; } = string.Empty;
    public string EmailDirectory { get; init; } = string.Empty;

    public static StorageSettings FromConfiguration(IConfiguration configuration, string contentRoot)
    {
        var dataDirectory = configuration[DataDirectoryKey] is { Length: > 0 } dir
            ? Path.GetFullPath(Path.Combine(contentRoot, dir))
            : null;
        var baseDirectory = dataDirectory ?? contentRoot;

        string connectionString;
        if (configuration[DatabaseFileKey] is { Length: > 0 } file)
            connectionString = FileConnectionString(Path.GetFullPath(Path.Combine(baseDirectory, file)));
        else if (dataDirectory is not null)
            connectionString = FileConnectionString(Path.Combine(dataDirectory, DatabaseFileName));
        else
            connectionString = configuration.GetConnectionString("DefaultConnection") ?? $"Data Source={DatabaseFileName}";

        string? databaseFile = null;
        try
        {
            var source = new SqliteConnectionStringBuilder(connectionString).DataSource;
            if (!string.IsNullOrEmpty(source) && source != ":memory:")
                databaseFile = Path.GetFullPath(source);
        }
        catch (ArgumentException)
        {
            // Bağlantı dizesi okunamıyorsa dosya yolu bilinmez; EF Core zaten açıklayıcı hata verir
        }

        return new StorageSettings
        {
            DataDirectory = dataDirectory,
            ConnectionString = connectionString,
            DatabaseFile = databaseFile,
            BackupDirectory = Path.GetFullPath(Path.Combine(baseDirectory,
                configuration["Yedekleme:Klasor"] is { Length: > 0 } backups ? backups : "Backups")),
            KeyDirectory = configuration[KeyDirectoryKey] is { Length: > 0 } keys
                ? Path.GetFullPath(Path.Combine(baseDirectory, keys))
                : dataDirectory is not null
                    ? Path.Combine(dataDirectory, "Anahtarlar")
                    : Path.Combine(contentRoot, "App_Data", "Anahtarlar"),
            EmailDirectory = dataDirectory is not null
                ? Path.Combine(dataDirectory, "GidenEpostalar")
                : Path.Combine(contentRoot, "App_Data", "GidenEpostalar")
        };
    }

    private static string FileConnectionString(string path) =>
        new SqliteConnectionStringBuilder { DataSource = path }.ToString();

    /// <summary>
    /// Klasörleri oluşturur (SQLite olmayan klasörde dosya açamaz) ve çözülmüş bağlantı dizesini yapılandırmaya yazar:
    /// veritabanını kullanan her yer (EF Core, yedekleme, hata kaydı) aynı dosyayı görür.
    /// </summary>
    public void Apply(IConfiguration configuration)
    {
        configuration[ConnectionStringKey] = ConnectionString;
        if (Path.GetDirectoryName(DatabaseFile) is { Length: > 0 } databaseDirectory)
            Directory.CreateDirectory(databaseDirectory);
        if (DataDirectory is not null)
            Directory.CreateDirectory(DataDirectory);
    }

    /// <summary>
    /// Veritabanı açılışta silinir mi? SADECE Development ortamında ve <c>DemoVerisiniSifirla</c> açıkken. Production (ve diğer
    /// ortamlar) ayar ne olursa olsun hiçbir açılışta silmez. Yedekler ve anahtarlar hiçbir ortamda silinmez.
    /// </summary>
    public static bool ShouldResetDatabase(IHostEnvironment environment, IConfiguration configuration) =>
        environment.IsDevelopment() && configuration.GetValue<bool>("DemoVerisiniSifirla");

    /// <summary>Açılışta konsola yazılan özet (şifre/anahtar içermez).</summary>
    public string Describe() =>
        $"Veritabanı: {DatabaseFile ?? ConnectionString} · Yedekler: {BackupDirectory} · Anahtarlar: {KeyDirectory}";
}
