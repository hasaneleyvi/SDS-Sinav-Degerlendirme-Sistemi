using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Görev 42-C: seçilebilen yapay zekâ sağlayıcıları.</summary>
public static class AiProviders
{
    /// <summary>Kurala dayalı deneme sağlayıcı (<see cref="DemoAiService"/>); anahtar gerekmez.</summary>
    public const string Demo = AiSettings.DemoProvider;
    /// <summary>Anthropic Claude — Messages API, basit HTTP istemcisi (<see cref="ClaudeAiService"/>).</summary>
    public const string Claude = "Claude";
    public const string DefaultClaudeModel = "claude-opus-5-5";

    public static string Label(string provider) => provider == Claude ? "Claude (Anthropic)" : "Demo (kurala dayalı, gerçek yapay zekâ değil)";
}

/// <summary>Çalışan uygulamadaki geçerli yapay zekâ ayarı (çözülmüş anahtarla; sadece bellekte).</summary>
public sealed record AiRuntimeConfig(string Provider, string Model, string? ApiKey)
{
    public static AiRuntimeConfig Demo { get; } = new(AiProviders.Demo, string.Empty, null);

    /// <summary>Gerçek sağlayıcı ancak anahtar VARSA kullanılır; yoksa Demo'da kalınır.</summary>
    public bool UsesRealProvider => Provider == AiProviders.Claude && !string.IsNullOrWhiteSpace(ApiKey);

    /// <summary>Kayıtlarda ve ekranda görünen sağlayıcı adı.</summary>
    public string EffectiveProvider => UsesRealProvider ? AiProviders.Claude : AiProviders.Demo;
}

/// <summary>
/// Görev 42-C: geçerli ayarın bellekteki kopyası (singleton). Açılışta ve her kaydetmede veritabanından yeniden okunur. Anahtar
/// DataProtection ile çözülür; çözülemezse (başka makinedeki yedekten geri yükleme, anahtar halkası değişti) Demo'da kalınır.
/// </summary>
public sealed class AiProviderState(IDataProtectionProvider protection, ILogger<AiProviderState>? logger = null)
{
    public const string ProtectorPurpose = "Sds.YapayZeka.ApiAnahtari";
    private volatile AiRuntimeConfig _current = AiRuntimeConfig.Demo;

    public AiRuntimeConfig Current => _current;

    public IDataProtector Protector => protection.CreateProtector(ProtectorPurpose);

    public async Task ReloadAsync(AppDbContext db)
    {
        var row = await db.AiProviderSettings.AsNoTracking().FirstOrDefaultAsync();
        _current = row is null ? AiRuntimeConfig.Demo : new AiRuntimeConfig(row.Provider, row.Model, TryUnprotect(row.EncryptedApiKey));
    }

    public string? TryUnprotect(string? encrypted)
    {
        if (string.IsNullOrEmpty(encrypted))
            return null;
        try
        {
            return Protector.Unprotect(encrypted);
        }
        catch (CryptographicException ex)
        {
            logger?.LogWarning(ex, "Yapay zekâ API anahtarı çözülemedi; Demo sağlayıcıda kalınıyor.");
            return null;
        }
    }
}

/// <summary>Ayar sayfasının görüntüsü (anahtarın kendisi YOK; sadece son 4 karakter).</summary>
public sealed record AiSettingsView(
    string Provider, string Model, bool HasApiKey, string? MaskedApiKey, bool KeyUnreadable,
    string EffectiveProvider, DateTime? UpdatedAt, string? UpdatedByName);

public sealed record AiSettingsResult(bool Ok, string? Message = null, bool Forbidden = false);

/// <summary>
/// Görev 42-C — Yapay Zekâ Ayarları (sadece Rektörlük; sunucuda). Sağlayıcı (Demo / Claude), model adı, API anahtarı.
/// Anahtar DataProtection ile şifreli saklanır, ekranda maskeli (son 4 karakter), değişiklik İşlem Kayıtları'na yazılır — anahtarın
/// kendisi hiçbir kayda, loga veya ekrana yazılmaz. Gerçek sağlayıcı seçili ama anahtar yoksa <see cref="AiServiceRouter"/> Demo'yu kullanır.
/// </summary>
public class AiSettingsService(AppDbContext db, AiProviderState state, IAuditService audit, IHttpClientFactory? httpFactory = null)
{
    public static bool CanManage(UserRole role) => role == UserRole.Rektorluk;

    public static string Mask(string? last4) => string.IsNullOrEmpty(last4) ? string.Empty : "••••" + last4;

    public async Task<AiSettingsView?> GetAsync(UserRole role)
    {
        if (!CanManage(role))
            return null;
        var row = await db.AiProviderSettings.AsNoTracking().FirstOrDefaultAsync();
        if (row is null)
            return new AiSettingsView(AiProviders.Demo, AiProviders.DefaultClaudeModel, false, null, false, AiProviders.Demo, null, null);
        var unreadable = row.EncryptedApiKey is not null && state.TryUnprotect(row.EncryptedApiKey) is null;
        return new AiSettingsView(row.Provider, string.IsNullOrWhiteSpace(row.Model) ? AiProviders.DefaultClaudeModel : row.Model,
            row.EncryptedApiKey is not null, Mask(row.ApiKeyLast4), unreadable, state.Current.EffectiveProvider, row.UpdatedAt, row.UpdatedByName);
    }

    /// <summary>
    /// Kaydeder. newApiKey boşsa mevcut anahtar korunur; removeApiKey = true anahtarı siler. İşlem kaydında sadece NE değiştiği yazar
    /// ("API anahtarı değiştirildi (••••abcd)") — anahtarın kendisi asla.
    /// </summary>
    public async Task<AiSettingsResult> SaveAsync(string provider, string? model, string? newApiKey, bool removeApiKey, int actorUserId, UserRole role)
    {
        if (!CanManage(role))
            return new AiSettingsResult(false, "Bu ayarı sadece Rektörlük değiştirebilir.", true);
        if (provider is not (AiProviders.Demo or AiProviders.Claude))
            return new AiSettingsResult(false, "Geçersiz sağlayıcı.");
        model = (model ?? string.Empty).Trim();
        if (provider == AiProviders.Claude && model.Length == 0)
            model = AiProviders.DefaultClaudeModel;
        if (model.Length > 100 || model.Any(char.IsWhiteSpace))
            return new AiSettingsResult(false, "Model adı geçersiz (boşluk içermemeli, en fazla 100 karakter).");
        var key = newApiKey?.Trim();
        if (!string.IsNullOrEmpty(key) && (key.Length < 8 || key.Length > 500 || key.Any(char.IsWhiteSpace)))
            return new AiSettingsResult(false, "API anahtarı geçersiz görünüyor.");

        var row = await db.AiProviderSettings.FirstOrDefaultAsync();
        if (row is null)
        {
            row = new AiProviderSetting { Id = 1 };
            db.AiProviderSettings.Add(row);
        }
        var changes = new List<string>();
        if (row.Provider != provider)
            changes.Add($"sağlayıcı {AiProviders.Label(row.Provider)} → {AiProviders.Label(provider)}");
        if ((row.Model ?? string.Empty) != model)
            changes.Add($"model \"{row.Model}\" → \"{model}\"");
        if (!string.IsNullOrEmpty(key))
        {
            var last4 = key[^4..];
            changes.Add(row.EncryptedApiKey is null ? $"API anahtarı eklendi ({Mask(last4)})" : $"API anahtarı değiştirildi ({Mask(last4)})");
            row.EncryptedApiKey = state.Protector.Protect(key);
            row.ApiKeyLast4 = last4;
        }
        else if (removeApiKey && row.EncryptedApiKey is not null)
        {
            changes.Add("API anahtarı silindi");
            row.EncryptedApiKey = null;
            row.ApiKeyLast4 = null;
        }
        if (changes.Count == 0)
            return new AiSettingsResult(true, "Değişiklik yok.");

        row.Provider = provider;
        row.Model = model;
        row.UpdatedAt = DateTime.UtcNow;
        row.UpdatedByUserId = actorUserId;
        row.UpdatedByName = await db.Users.Where(u => u.Id == actorUserId).Select(u => u.FullName).FirstOrDefaultAsync();
        await db.SaveChangesAsync();
        await state.ReloadAsync(db);

        var effective = state.Current.UsesRealProvider ? "" : provider == AiProviders.Claude ? " Anahtar olmadığı için Demo kullanılıyor." : "";
        await audit.LogAsync(AuditAction.AiSettingsChanged, actorUserId, $"Yapay zekâ ayarı değişti: {string.Join("; ", changes)}.{effective}");
        return new AiSettingsResult(true, "Kaydedildi." + effective);
    }

    /// <summary>
    /// "Bağlantıyı test et": Claude seçiliyse kısa bir istek gönderir (formdaki yeni anahtar, yoksa kayıtlı anahtar). Öğrenci/ders
    /// verisi GİTMEZ. Demo için her zaman başarılı. Sonuç işlem kaydına yazılır (anahtar yazılmaz).
    /// </summary>
    public async Task<AiSettingsResult> TestAsync(string provider, string? model, string? newApiKey, int actorUserId, UserRole role,
        CancellationToken cancellationToken = default)
    {
        if (!CanManage(role))
            return new AiSettingsResult(false, "Bu ayarı sadece Rektörlük test edebilir.", true);
        AiSettingsResult result;
        if (provider != AiProviders.Claude)
            result = new AiSettingsResult(true, "Demo sağlayıcı çalışıyor (gerçek yapay zekâ değil; ağ bağlantısı gerekmez).");
        else
        {
            var key = string.IsNullOrWhiteSpace(newApiKey) ? state.TryUnprotect(
                await db.AiProviderSettings.AsNoTracking().Select(s => s.EncryptedApiKey).FirstOrDefaultAsync(cancellationToken)) : newApiKey.Trim();
            if (string.IsNullOrEmpty(key))
                result = new AiSettingsResult(false, "API anahtarı yok. Önce anahtarı girin.");
            else
            {
                var config = new AiRuntimeConfig(AiProviders.Claude, string.IsNullOrWhiteSpace(model) ? AiProviders.DefaultClaudeModel : model.Trim(), key);
                try
                {
                    var reply = await new ClaudeAiService(httpFactory?.CreateClient(ClaudeAiService.HttpClientName) ?? new HttpClient(), () => config)
                        .PingAsync(cancellationToken);
                    result = new AiSettingsResult(true, $"Bağlantı başarılı ({reply}).");
                }
                catch (AiException ex)
                {
                    result = new AiSettingsResult(false, ex.Message);
                }
            }
        }
        await audit.LogAsync(AuditAction.AiConnectionTested, actorUserId,
            $"Yapay zekâ bağlantı testi ({AiProviders.Label(provider)}): {(result.Ok ? "başarılı" : "başarısız")}. {result.Message}");
        return result;
    }
}

/// <summary>
/// Görev 42-C: <see cref="IAiService"/> uygulaması olarak kayıtlı yönlendirici (singleton). Her istekte geçerli ayara bakar: Claude
/// seçili VE anahtar varsa <see cref="ClaudeAiService"/>, aksi halde <see cref="DemoAiService"/>. Sağlayıcıya erişilemezse
/// <see cref="AiException"/> fırlar; çağıran servisler (cevap anahtarı, ÖÇ eşleştirme, iyileştirme) bunu yakalar, kullanıcıya mesaj
/// gösterir ve elle yapılan işlemler (anahtarı elle girme, elle eşleştirme…) etkilenmeden çalışmaya devam eder.
/// </summary>
public sealed class AiServiceRouter(AiProviderState state, IHttpClientFactory httpFactory) : IAiService
{
    private readonly DemoAiService _demo = new();

    public string ProviderName => state.Current.EffectiveProvider;

    private IAiService Active
    {
        get
        {
            var config = state.Current;
            return config.UsesRealProvider
                ? new ClaudeAiService(httpFactory.CreateClient(ClaudeAiService.HttpClientName), () => config)
                : _demo;
        }
    }

    public Task<AiAnswerKeyResult> ParseAnswerKeyAsync(AiAnswerKeyRequest request, CancellationToken cancellationToken = default) =>
        Active.ParseAnswerKeyAsync(request, cancellationToken);

    public Task<AiOutcomeResult> SuggestOutcomesAsync(AiOutcomeRequest request, CancellationToken cancellationToken = default) =>
        Active.SuggestOutcomesAsync(request, cancellationToken);

    public Task<AiImprovementResult> SuggestImprovementsAsync(AiImprovementRequest request, CancellationToken cancellationToken = default) =>
        Active.SuggestImprovementsAsync(request, cancellationToken);

    public Task<AiBookletMapResult> SuggestBookletMapAsync(AiBookletMapRequest request, CancellationToken cancellationToken = default) =>
        Active.SuggestBookletMapAsync(request, cancellationToken);

    public Task<AiEvaluationResult> DraftExamEvaluationAsync(AiEvaluationRequest request, CancellationToken cancellationToken = default) =>
        Active.DraftExamEvaluationAsync(request, cancellationToken);
}
