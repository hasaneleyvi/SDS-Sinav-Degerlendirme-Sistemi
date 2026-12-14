using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Görev 42-C: gerçek yapay zekâ sağlayıcısı — Anthropic Claude, Messages API (<c>POST https://api.anthropic.com/v1/messages</c>), basit HTTP
/// istemcisi (yeni NuGet paketi yok). Anahtar ve model <see cref="AiProviderState"/>'ten (Rektörlük → Yapay Zekâ Ayarları) gelir.
/// Sağlayıcı SADECE öneri üretir; kimliksizleştirme, kayıt, onay ve doğrulama (<see cref="AiAnswerKeyService"/>, <see cref="AiOutcomeService"/>,
/// <see cref="ImprovementVerifier"/>) değişmez. Giden metin çağıran serviste zaten kimliksizleştirilmiştir. Her hata Türkçe
/// <see cref="AiException"/> olur (bağlantı, anahtar, kota, biçim); çağıran servis yakalar, elle işlemler etkilenmez.
/// </summary>
public sealed class ClaudeAiService(HttpClient http, Func<AiRuntimeConfig> config) : IAiService
{
    public const string HttpClientName = "claude";
    public const string Endpoint = "https://api.anthropic.com/v1/messages";
    public const string ApiVersion = "2026-10-21";
    /// <summary>Reddedilen (refusal) istek için sunucu tarafı yedek model (Anthropic'in önerdiği varsayılan).</summary>
    private const string FallbackBeta = "server-side-fallback-2026-07-01";
    private static readonly HashSet<string> FallbackModels = ["claude-fable-5-2", "claude-fable-5-1", "claude-opus-5-5", "claude-opus-5", "claude-sonnet-5-5"];

    public string ProviderName => AiProviders.Claude;

    private const string CommonRules =
        "Sen bir üniversitenin Sınav Değerlendirme Sistemi için çalışan yardımcısın. Sadece ÖNERİ üretirsin; son kararı öğretim elemanı verir. " +
        "Emin olmadığın şeyi UYDURMA. Yanıtın SADECE tek bir JSON nesnesi olsun: açıklama, markdown veya kod bloğu ekleme. Metinler Türkçe olsun.";

    // ---------- Bağlantı testi ----------

    /// <summary>Kısa bir istek ("OK" bekler). Öğrenci/ders verisi göndermez. Dönüş: yanıt veren model adı.</summary>
    public async Task<string> PingAsync(CancellationToken cancellationToken = default)
    {
        var (_, model) = await SendAsync("Bağlantı testi. Sadece {\"durum\":\"OK\"} yaz.", "Test", 1024, cancellationToken);
        return model;
    }

    // ---------- 1) Cevap anahtarı ayrıştırma ----------

    public async Task<AiAnswerKeyResult> ParseAnswerKeyAsync(AiAnswerKeyRequest request, CancellationToken cancellationToken = default)
    {
        var system = CommonRules + "\nGörev: soru kitapçığı metninden soruları ve cevap anahtarını ayrıştır. Biçim: " +
            "{\"questions\":[{\"questionNo\":1,\"text\":\"…\",\"options\":[\"A seçeneği\",\"B…\",\"C…\",\"D…\",\"E…\"],\"suggestedAnswer\":\"C\",\"points\":4,\"status\":\"Okundu\",\"note\":null}]}. " +
            "options A–E sırasıyla, okunamayan seçenek null. status: Okundu | Okunamadi | DusukGuven. Cevap metinde açıkça yoksa veya okunamıyorsa " +
            "suggestedAnswer null ve status Okunamadi. Belirsizse (birden fazla işaret, eksik seçenek) DusukGuven ve note'ta nedeni. " +
            "[GÖRSEL] görselin yeridir, içeriği okunamaz. points metinde yazmıyorsa null.";
        var user = $"Soru sayısı: {request.QuestionCount}. Birden fazla doğru şık: {(request.AllowMultipleCorrect ? "olabilir (ör. \"AC\")" : "olamaz")}.\n\n" +
            $"Kitapçık metni:\n{request.Text}";
        var (json, model) = await SendJsonAsync(system, user, cancellationToken);
        var questions = new List<AiParsedQuestion>();
        foreach (var q in Array(json, "questions"))
        {
            var no = Int(q, "questionNo");
            if (no is null)
                continue;
            var options = Array(q, "options").Select(o => o is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).Take(5).ToList();
            while (options.Count < 5)
                options.Add(null);
            questions.Add(new AiParsedQuestion(no.Value, Str(q, "text") ?? string.Empty, options,
                NullIfEmpty(Str(q, "suggestedAnswer"))?.ToUpperInvariant(), Dec(q, "points"),
                Enum.TryParse<AiParseStatus>(Str(q, "status"), true, out var status) ? status : AiParseStatus.DusukGuven, Str(q, "note")));
        }
        return new AiAnswerKeyResult(model, ApiVersion, questions);
    }

    // ---------- 2) Soru ↔ öğrenme çıktısı ----------

    public async Task<AiOutcomeResult> SuggestOutcomesAsync(AiOutcomeRequest request, CancellationToken cancellationToken = default)
    {
        var system = CommonRules + "\nGörev: her soru için en uygun öğrenme çıktısını (Birincil) ve gerekiyorsa ikincil çıktıları öner. Biçim: " +
            "{\"suggestions\":[{\"questionNo\":1,\"matches\":[{\"outcomeCode\":\"ÖÇ1\",\"role\":\"Birincil\",\"weightPercent\":70},{\"outcomeCode\":\"ÖÇ3\",\"role\":\"Ikincil\",\"weightPercent\":30}],\"rationale\":\"…\",\"note\":null}]}. " +
            "role: Birincil | Ikincil; en fazla bir Birincil; bir sorunun ağırlıkları toplamı 100 (tam sayı). Sadece verilen outcomeCode değerlerini kullan. " +
            "Emin değilsen matches boş dizi olsun ve note'ta nedeni yaz.";
        var user = "Sorular ve öğrenme çıktıları (JSON):\n" + JsonSerializer.Serialize(request, JsonOptions);
        var (json, model) = await SendJsonAsync(system, user, cancellationToken);
        var suggestions = new List<AiOutcomeSuggestion>();
        foreach (var s in Array(json, "suggestions"))
        {
            if (Int(s, "questionNo") is not int no)
                continue;
            var matches = Array(s, "matches")
                .Where(m => Str(m, "outcomeCode") is { Length: > 0 })
                .Select(m => new AiOutcomeMatch(Str(m, "outcomeCode")!,
                    Enum.TryParse<OutcomeLinkRole>(Str(m, "role"), true, out var role) ? role : OutcomeLinkRole.Ikincil,
                    Int(m, "weightPercent") ?? 0))
                .ToList();
            suggestions.Add(new AiOutcomeSuggestion(no, matches, Str(s, "rationale"), Str(s, "note")));
        }
        return new AiOutcomeResult(model, ApiVersion, suggestions);
    }

    // ---------- 3) İyileştirme önerileri ----------

    public async Task<AiImprovementResult> SuggestImprovementsAsync(AiImprovementRequest request, CancellationToken cancellationToken = default)
    {
        var system = CommonRules + "\nGörev: sınavın TOPLU istatistiklerinden iyileştirme önerileri üret. Her öneri kanıtıyla gelir; kanıttaki ve " +
            "metindeki her sayı verilen veriyle AYNI olmalı (sunucu doğrular, tutmayan öneri atılır). Biçim: " +
            "{\"items\":[{\"kind\":\"SoruDusuk\",\"priority\":\"Yuksek\",\"text\":\"…\",\"rationale\":\"…\",\"evidence\":{\"questionNo\":7,\"questionLabel\":\"S7\"," +
            "\"questionRate\":35.5,\"option\":\"B\",\"optionPercent\":40.0,\"correctAnswers\":\"C\",\"correctPercent\":35.5,\"discrimination\":0.12," +
            "\"outcomeCode\":\"ÖÇ3\",\"outcomeRate\":61.8,\"outcomeSuccessful\":47,\"outcomeTotal\":76,\"threshold\":40,\"previousRate\":null,\"drop\":null," +
            "\"relatedQuestions\":[7],\"relatedOutcomes\":[\"ÖÇ3\"]}}]}. " +
            $"kind: {string.Join(" | ", Enum.GetNames<ImprovementKind>())}. priority: {string.Join(" | ", Enum.GetNames<ImprovementPriority>())}. " +
            $"Eşikler: ÖÇ başarı eşiği %{ImprovementRules.OutcomeTarget(request)} (Notlandırma Kuralları; çıktı önerisinde threshold bu değer), soru başarısı < %{ImprovementRules.QuestionLowRate} Yuksek / < %{ImprovementRules.QuestionWeakRate} Orta; " +
            "kullanılmayan kanıt alanları null. Veri yoksa items boş dizi.";
        var user = "Sınav istatistikleri (JSON):\n" + JsonSerializer.Serialize(request, JsonOptions);
        var (json, model) = await SendJsonAsync(system, user, cancellationToken);
        var items = new List<AiImprovementItem>();
        foreach (var i in Array(json, "items"))
        {
            if (!Enum.TryParse<ImprovementKind>(Str(i, "kind"), true, out var kind))
                continue;
            var e = i?["evidence"];
            var evidence = new ImprovementEvidence
            {
                QuestionNo = Int(e, "questionNo"),
                QuestionLabel = Str(e, "questionLabel"),
                QuestionRate = Dec(e, "questionRate"),
                Option = Str(e, "option") is { Length: > 0 } o ? char.ToUpperInvariant(o[0]) : null,
                OptionPercent = Dec(e, "optionPercent"),
                CorrectAnswers = Str(e, "correctAnswers"),
                CorrectPercent = Dec(e, "correctPercent"),
                Discrimination = Dec(e, "discrimination"),
                OutcomeCode = Str(e, "outcomeCode"),
                OutcomeRate = Dec(e, "outcomeRate"),
                OutcomeSuccessful = Int(e, "outcomeSuccessful"),
                OutcomeTotal = Int(e, "outcomeTotal"),
                Threshold = Dec(e, "threshold"),
                PreviousRate = Dec(e, "previousRate"),
                Drop = Dec(e, "drop"),
                RelatedQuestions = Array(e, "relatedQuestions").Select(n => Int(n)).OfType<int>().ToList(),
                RelatedOutcomes = Array(e, "relatedOutcomes").Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).OfType<string>().ToList()
            };
            items.Add(new AiImprovementItem(kind,
                Enum.TryParse<ImprovementPriority>(Str(i, "priority"), true, out var priority) ? priority : ImprovementPriority.Orta,
                Str(i, "text") ?? string.Empty, Str(i, "rationale") ?? string.Empty, evidence));
        }
        return new AiImprovementResult(model, ApiVersion, items);
    }

    // ---------- 4) Kitapçık soru + şık eşleştirmesi (Görev 43-A) ----------

    public async Task<AiBookletMapResult> SuggestBookletMapAsync(AiBookletMapRequest request, CancellationToken cancellationToken = default)
    {
        var system = CommonRules + $"\nGörev: {request.Booklet} kitapçığındaki her sorunun ana (A) kitapçıktaki karşılığını ve şık eşlemesini bul. Biçim: " +
            "{\"matches\":[{\"questionNo\":1,\"aQuestionNo\":4,\"optionMap\":\"CABDE\",\"note\":null}]}. " +
            "optionMap 5 harftir: i. karakter, bu kitapçıktaki A,B,C,D,E şıkkının A kitapçığındaki karşılığıdır (şıklar aynıysa \"ABCDE\"). " +
            "Her A sorusu en fazla bir kez kullanılır. Emin değilsen aQuestionNo null ve note'ta nedeni yaz; şıkları eşleştiremezsen optionMap null.";
        var user = "Sorular (JSON):\n" + JsonSerializer.Serialize(request, JsonOptions);
        var (json, model) = await SendJsonAsync(system, user, cancellationToken);
        var matches = new List<AiBookletMatch>();
        foreach (var m in Array(json, "matches"))
        {
            if (Int(m, "questionNo") is not int no)
                continue;
            var (optionMap, error) = BookletOptions.Normalize(Str(m, "optionMap"));
            matches.Add(new AiBookletMatch(no, Int(m, "aQuestionNo"), error is null ? optionMap : null,
                error is null ? Str(m, "note") : DemoBookletMatcher.OptionsUnmatched));
        }
        return new AiBookletMapResult(model, ApiVersion, matches);
    }

    // ---------- 5) Sınavın genel değerlendirmesi taslağı (Görev 43-C) ----------

    public async Task<AiEvaluationResult> DraftExamEvaluationAsync(AiEvaluationRequest request, CancellationToken cancellationToken = default)
    {
        var system = CommonRules + "\nGörev: sınavın TOPLU istatistiklerinden Türkçe, kısa bir genel değerlendirme taslağı yaz. Bölüm başlıkları SIRAYLA: " +
            string.Join(" | ", EvaluationHeadings.Main) + ". Ayrıca her soru için tek cümlelik kısa değerlendirme (güçlük, ayırt edicilik, çeldirici). " +
            "Sadece verilen sayıları kullan, sayı uydurma; veri yoksa 'ölçülmedi' yaz. Biçim: " +
            "{\"sections\":[{\"heading\":\"Genel başarı durumu\",\"text\":\"…\"}],\"questionNotes\":[{\"heading\":\"S1\",\"text\":\"…\"}]}. " +
            $"Eşikler: ÖÇ başarı eşiği %{ImprovementRules.OutcomeTarget(request.Data)} (Notlandırma Kuralları), soru başarısı < %{ImprovementRules.QuestionWeakRate} zorlanılan soru. " +
            "Güçlük ve ayırt edicilik için SADECE şu etiketleri aynen kullan (Madde Güçlük ve Ayırt Edicilik tablosuyla aynı): güçlük " +
            "Çok Kolay | Kolay | Orta | Zor | Çok Zor (verideki difficulty); ayırt edicilik Ters ayırt ediyor (D < 0) | Zayıf (< 0,20) | " +
            "Düzeltilebilir (< 0,30) | İyi (< 0,40) | Çok iyi.";
        var user = "Sınav istatistikleri ve kabul edilen iyileştirme önerileri (JSON):\n" + JsonSerializer.Serialize(request, JsonOptions);
        var (json, model) = await SendJsonAsync(system, user, cancellationToken);
        static List<AiEvaluationSection> Read(JsonNode? node, string name) =>
            Array(node, name)
                .Select(s => new AiEvaluationSection(Str(s, "heading") ?? string.Empty, Str(s, "text") ?? string.Empty))
                .Where(s => s.Heading.Length > 0 && s.Text.Length > 0)
                .ToList();
        var sections = Read(json, "sections");
        if (sections.Count == 0)
            throw new AiException("Yapay zekâ değerlendirme taslağı boş döndü.");
        return new AiEvaluationResult(model, ApiVersion, sections, Read(json, "questionNotes"));
    }

    // ---------- HTTP ----------

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private async Task<(JsonNode Json, string Model)> SendJsonAsync(string system, string user, CancellationToken cancellationToken)
    {
        var (text, model) = await SendAsync(user, system, 16000, cancellationToken);
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
            throw new AiException("Yapay zekâ yanıtı beklenen biçimde değil (JSON yok).");
        try
        {
            return (JsonNode.Parse(text[start..(end + 1)]) ?? throw new JsonException(), model);
        }
        catch (JsonException ex)
        {
            throw new AiException("Yapay zekâ yanıtı okunamadı (geçersiz JSON).", ex);
        }
    }

    /// <summary>İsteği gönderir; metin bloklarını birleştirip yanıt veren modelle döndürür. Anahtar hiçbir mesaja/loga yazılmaz.</summary>
    private async Task<(string Text, string Model)> SendAsync(string user, string system, int maxTokens, CancellationToken cancellationToken)
    {
        var settings = config();
        if (string.IsNullOrWhiteSpace(settings.ApiKey))
            throw new AiException("Yapay zekâ API anahtarı tanımlı değil (Rektörlük → Yapay Zekâ Ayarları).");
        var model = string.IsNullOrWhiteSpace(settings.Model) ? AiProviders.DefaultClaudeModel : settings.Model;
        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = maxTokens,
            ["system"] = system,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = user })
        };
        var useFallback = FallbackModels.Contains(model);
        if (useFallback)
            body["fallbacks"] = "default";
        if (model is "claude-opus-5-5" or "claude-haiku-5-5")
            body["output_config"] = new JsonObject { ["effort"] = "high" };

        using var message = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        };
        message.Headers.Add("x-api-key", settings.ApiKey);
        message.Headers.Add("anthropic-version", ApiVersion);
        if (useFallback)
            message.Headers.Add("anthropic-beta", FallbackBeta);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(message, cancellationToken);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AiException("Yapay zekâ servisi zamanında yanıt vermedi. Elle devam edebilirsiniz.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new AiException("Yapay zekâ servisine erişilemedi (ağ bağlantısı). Elle devam edebilirsiniz.", ex);
        }
        using (response)
        {
            var raw = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new AiException(response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "API anahtarı geçersiz veya yetkisiz.",
                    HttpStatusCode.NotFound => $"Model bulunamadı: {model}.",
                    HttpStatusCode.TooManyRequests => "Yapay zekâ servisi kota/hız sınırına ulaştı; biraz sonra tekrar deneyin.",
                    HttpStatusCode.BadRequest => "Yapay zekâ servisi isteği reddetti (400). Model adını kontrol edin.",
                    _ when (int)response.StatusCode >= 500 => "Yapay zekâ servisi şu an yanıt vermiyor. Elle devam edebilirsiniz.",
                    _ => $"Yapay zekâ servisi hata verdi ({(int)response.StatusCode})."
                });
            JsonNode? json;
            try
            {
                json = JsonNode.Parse(raw);
            }
            catch (JsonException ex)
            {
                throw new AiException("Yapay zekâ servisinden okunamayan yanıt geldi.", ex);
            }
            var stop = Str(json, "stop_reason");
            if (stop == "refusal")
                throw new AiException("Yapay zekâ bu isteği yanıtlamayı reddetti. Elle devam edebilirsiniz.");
            if (stop == "max_tokens")
                throw new AiException("Yapay zekâ yanıtı uzunluk sınırında kesildi; daha kısa bir dosyayla deneyin.");
            var text = string.Concat(Array(json, "content").Where(b => Str(b, "type") == "text").Select(b => Str(b, "text")));
            return (text, Str(json, "model") ?? model);
        }
    }

    // ---------- JSON yardımcıları (sağlayıcı alan türlerinde esnek) ----------

    private static IEnumerable<JsonNode?> Array(JsonNode? node, string name) => node?[name] is JsonArray a ? a : [];

    private static string? Str(JsonNode? node, string name) =>
        node?[name] is JsonValue v ? v.TryGetValue<string>(out var s) ? s : v.ToJsonString().Trim('"') : null;

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static decimal? Dec(JsonNode? node, string name) => Dec(node?[name]);

    private static decimal? Dec(JsonNode? value) => value is JsonValue v
        ? v.TryGetValue<decimal>(out var d) ? d
        : v.TryGetValue<string>(out var s) && decimal.TryParse(s.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var p) ? p : null
        : null;

    private static int? Int(JsonNode? node, string name) => Int(node?[name]);

    private static int? Int(JsonNode? value) => Dec(value) is decimal d ? (int)Math.Round(d) : null;
}
