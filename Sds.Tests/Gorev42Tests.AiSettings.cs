using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Görev 42-C: Yapay Zekâ Ayarları (Rektörlük), şifreli anahtar, sağlayıcı seçimi, Claude HTTP sağlayıcısı (sahte HTTP ile; ağ yok).</summary>
public sealed partial class Gorev42Tests
{
    private const string FakeKey = "sk-ant-test-1234567890-WXYZ";

    [Fact]
    public async Task Gorev42C_only_rectorate_manages_ai_settings()
    {
        var settings = Get<AiSettingsService>();
        var dean = await UserAsync("hornek");
        Assert.Null(await settings.GetAsync(UserRole.Admin));
        Assert.Null(await settings.GetAsync(UserRole.BolumBaskani));
        var denied = await settings.SaveAsync(AiProviders.Claude, null, FakeKey, false, dean.Id, UserRole.Admin);
        Assert.True(denied.Forbidden);
        Assert.False(await _db.AiProviderSettings.AnyAsync());

        // Varsayılan: Demo, anahtar yok
        var view = (await settings.GetAsync(UserRole.Rektorluk))!;
        Assert.Equal((AiProviders.Demo, false, AiProviders.Demo), (view.Provider, view.HasApiKey, view.EffectiveProvider));
        Assert.Equal(AiProviders.Demo, Get<IAiService>().ProviderName);

        // Gerçek HTTP: sayfa sadece Rektörlük
        var rector = await LoginAsync("rektorluk");
        Assert.Equal("200", PathOf(await rector.GetAsync("/yonetim/yapay-zeka-ayarlari")));
        Assert.Contains("/yonetim/yapay-zeka-ayarlari", await rector.GetStringAsync("/rektorluk"));
        var deanClient = await LoginAsync("hornek");
        Assert.Equal("/erisim-yok", PathOf(await deanClient.GetAsync("/yonetim/yapay-zeka-ayarlari")));
    }

    [Fact]
    public async Task Gorev42C_api_key_is_encrypted_masked_and_never_logged()
    {
        var settings = Get<AiSettingsService>();
        var rector = await _db.Users.AsNoTracking().SingleAsync(u => u.Role == UserRole.Rektorluk);

        // Claude seçili ama anahtar yok → Demo'da kalır
        Assert.True((await settings.SaveAsync(AiProviders.Claude, "", null, false, rector.Id, UserRole.Rektorluk)).Ok);
        Assert.Equal(AiProviders.Demo, Get<IAiService>().ProviderName);
        Assert.Equal(AiProviders.DefaultClaudeModel, (await settings.GetAsync(UserRole.Rektorluk))!.Model);

        // Anahtar eklenir: veritabanında şifreli, ekranda son 4 karakter
        Assert.True((await settings.SaveAsync(AiProviders.Claude, "claude-opus-5-5", FakeKey, false, rector.Id, UserRole.Rektorluk)).Ok);
        var row = await _db.AiProviderSettings.AsNoTracking().SingleAsync();
        Assert.NotNull(row.EncryptedApiKey);
        Assert.DoesNotContain(FakeKey, row.EncryptedApiKey);
        Assert.Equal("WXYZ", row.ApiKeyLast4);
        var view = (await settings.GetAsync(UserRole.Rektorluk))!;
        Assert.Equal(("••••WXYZ", AiProviders.Claude), (view.MaskedApiKey, view.EffectiveProvider));
        Assert.Equal(AiProviders.Claude, Get<IAiService>().ProviderName);
        Assert.Equal(FakeKey, Get<AiProviderState>().Current.ApiKey);

        // Boş anahtarla kaydetmek mevcut anahtarı korur; sil → Demo
        Assert.True((await settings.SaveAsync(AiProviders.Claude, "claude-sonnet-5-5", null, false, rector.Id, UserRole.Rektorluk)).Ok);
        Assert.Equal(FakeKey, Get<AiProviderState>().Current.ApiKey);
        Assert.True((await settings.SaveAsync(AiProviders.Claude, "claude-sonnet-5-5", null, true, rector.Id, UserRole.Rektorluk)).Ok);
        Assert.Null((await _db.AiProviderSettings.AsNoTracking().SingleAsync()).EncryptedApiKey);
        Assert.Equal(AiProviders.Demo, Get<IAiService>().ProviderName);

        // İşlem kaydı: değişiklikler var, anahtarın kendisi YOK
        var logs = await _db.AuditLogs.AsNoTracking().Where(a => a.Action == AuditAction.AiSettingsChanged).ToListAsync();
        Assert.True(logs.Count >= 4);
        Assert.All(logs, l => Assert.DoesNotContain("1234567890", l.Description));
        Assert.Contains(logs, l => l.Description.Contains("API anahtarı eklendi (••••WXYZ)"));
        Assert.Contains(logs, l => l.Description.Contains("API anahtarı silindi"));

        // Demo testi ağ gerektirmez
        Assert.True((await settings.TestAsync(AiProviders.Demo, null, null, rector.Id, UserRole.Rektorluk)).Ok);
        Assert.False((await settings.TestAsync(AiProviders.Claude, null, null, rector.Id, UserRole.Rektorluk)).Ok);   // anahtar yok
    }

    private sealed class FakeHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Last = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static string ClaudeReply(string json) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            model = "claude-opus-5-5",
            stop_reason = "end_turn",
            content = new object[] { new { type = "thinking", thinking = "" }, new { type = "text", text = json } }
        });

    [Fact]
    public async Task Gorev42C_claude_provider_parses_json_and_reports_errors_in_turkish()
    {
        var config = new AiRuntimeConfig(AiProviders.Claude, "claude-opus-5-5", FakeKey);
        var handler = new FakeHandler(HttpStatusCode.OK, ClaudeReply(
            "{\"questions\":[{\"questionNo\":1,\"text\":\"Soru\",\"options\":[\"a\",\"b\",\"c\",\"d\",\"e\"],\"suggestedAnswer\":\"c\",\"points\":4,\"status\":\"Okundu\"}," +
            "{\"questionNo\":2,\"text\":\"\",\"options\":[],\"suggestedAnswer\":null,\"points\":null,\"status\":\"Okunamadi\",\"note\":\"görsel\"}]}"));
        var claude = new ClaudeAiService(new HttpClient(handler), () => config);
        var result = await claude.ParseAnswerKeyAsync(new AiAnswerKeyRequest("[AD SOYAD] 1. Soru …", 2));
        Assert.Equal("claude-opus-5-5", result.ModelName);
        Assert.Equal(("C", 4m, AiParseStatus.Okundu), (result.Questions[0].SuggestedAnswer, result.Questions[0].Points, result.Questions[0].Status));
        Assert.Equal((null, AiParseStatus.Okunamadi), (result.Questions[1].SuggestedAnswer, result.Questions[1].Status));
        Assert.Equal(5, result.Questions[1].Options.Count);
        // Doğru adres ve başlıklar; anahtar sadece başlıkta, gövdede yok
        Assert.Equal(ClaudeAiService.Endpoint, handler.Last!.RequestUri!.ToString());
        Assert.Equal(FakeKey, handler.Last.Headers.GetValues("x-api-key").Single());
        Assert.Equal(ClaudeAiService.ApiVersion, handler.Last.Headers.GetValues("anthropic-version").Single());
        Assert.DoesNotContain(FakeKey, handler.LastBody);
        Assert.Contains("\"model\":\"claude-opus-5-5\"", handler.LastBody);

        // Soru–çıktı ve iyileştirme biçimleri
        var outcomes = await new ClaudeAiService(new HttpClient(new FakeHandler(HttpStatusCode.OK, ClaudeReply(
            "{\"suggestions\":[{\"questionNo\":3,\"matches\":[{\"outcomeCode\":\"ÖÇ1\",\"role\":\"Birincil\",\"weightPercent\":100}],\"rationale\":\"r\"}]}"))), () => config)
            .SuggestOutcomesAsync(new AiOutcomeRequest([], []));
        Assert.Equal(("ÖÇ1", OutcomeLinkRole.Birincil, 100), (outcomes.Suggestions[0].Matches[0].OutcomeCode, outcomes.Suggestions[0].Matches[0].Role, outcomes.Suggestions[0].Matches[0].WeightPercent));
        var improvements = await new ClaudeAiService(new HttpClient(new FakeHandler(HttpStatusCode.OK, ClaudeReply(
            "{\"items\":[{\"kind\":\"SoruDusuk\",\"priority\":\"Yuksek\",\"text\":\"S7 %35\",\"rationale\":\"r\",\"evidence\":{\"questionNo\":7,\"questionRate\":35.0,\"threshold\":40,\"relatedQuestions\":[7]}}]}"))), () => config)
            .SuggestImprovementsAsync(new AiImprovementRequest("Ara Sınav", "ÇS", 10, 50, 50, 10, 50, 50, [], []));
        Assert.Equal((ImprovementKind.SoruDusuk, 7, 35.0m), (improvements.Items[0].Kind, improvements.Items[0].Evidence.QuestionNo, improvements.Items[0].Evidence.QuestionRate));

        // Hatalar: Türkçe AiException (çağıran servis yakalar; elle işlemler sürer)
        foreach (var (status, text) in new[] { (HttpStatusCode.Unauthorized, "API anahtarı"), (HttpStatusCode.InternalServerError, "Elle devam"), (HttpStatusCode.TooManyRequests, "kota") })
        {
            var ex = await Assert.ThrowsAsync<AiException>(() => new ClaudeAiService(new HttpClient(new FakeHandler(status, "{}")), () => config)
                .ParseAnswerKeyAsync(new AiAnswerKeyRequest("x", 1)));
            Assert.Contains(text, ex.Message);
        }
        var refusal = System.Text.Json.JsonSerializer.Serialize(new { model = "m", stop_reason = "refusal", content = Array.Empty<object>() });
        await Assert.ThrowsAsync<AiException>(() => new ClaudeAiService(new HttpClient(new FakeHandler(HttpStatusCode.OK, refusal)), () => config)
            .ParseAnswerKeyAsync(new AiAnswerKeyRequest("x", 1)));
        await Assert.ThrowsAsync<AiException>(() => new ClaudeAiService(new HttpClient(new FakeHandler(HttpStatusCode.OK, ClaudeReply("JSON değil"))), () => config)
            .ParseAnswerKeyAsync(new AiAnswerKeyRequest("x", 1)));
        // Erişilemeyen servis
        var unreachable = new ClaudeAiService(new HttpClient(new ThrowingHandler()), () => config);
        Assert.Contains("erişilemedi", (await Assert.ThrowsAsync<AiException>(() => unreachable.PingAsync())).Message);
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("ağ yok");
    }
}
