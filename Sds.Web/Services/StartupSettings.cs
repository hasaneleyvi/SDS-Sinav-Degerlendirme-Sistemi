namespace Sds.Web.Services;

/// <summary>
/// Görev 45-B/D: boş veritabanına açılışta ne konacağı.
/// <list type="bullet">
/// <item><b>Demo verisi</b> (Development ve Testing'de varsayılan): dersler, sahte öğrenciler, geçmiş dönem sınavları (SeedData).</item>
/// <item><b>Temiz kurulum</b> (Production'da varsayılan): sadece temel yapı + başlangıç hesapları (<see cref="Data.InitialSetupSeeder"/>).</item>
/// </list>
/// <c>Sds:DemoVerisiYukle</c> (ortam değişkeni <c>Sds__DemoVerisiYukle</c>) açıkça verilirse ortamdan bağımsız o kullanılır: Production'da
/// <c>true</c> → demo verisi SADECE veritabanı boşken BİR KEZ yüklenir (veritabanı Production'da hiç silinmediği için sonra
/// sıfırlanmaz). Veritabanı doluysa iki kipte de hiçbir şey eklenmez.
/// </summary>
public sealed class StartupSettings
{
    public const string LoadDemoDataKey = "Sds:DemoVerisiYukle";

    public bool LoadDemoData { get; init; }

    public static StartupSettings FromConfiguration(IConfiguration configuration, IHostEnvironment environment) => new()
    {
        LoadDemoData = configuration.GetValue<bool?>(LoadDemoDataKey)
            ?? (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
    };

    public string Describe() => LoadDemoData ? "demo verisi (veritabanı boşsa)" : "temiz kurulum (veritabanı boşsa)";
}
