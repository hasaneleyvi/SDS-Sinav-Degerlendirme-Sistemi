using System.Text.Json;
using System.Text.Json.Serialization;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Bologna'daki bir öğrenme çıktısı: kod (ÖÇ1…) ve metin.</summary>
public record BolognaOutcome(string Code, string Text);

/// <summary>Bologna'daki dersin öğretim elemanı (Görev 43-D): ad ve kurumsal e-posta. Sistemdeki kullanıcıyla E-POSTA ile eşleşir.</summary>
public record BolognaInstructor(string Name, string? Email);

/// <summary>
/// Bologna'daki bir ders: kod, ad, yarıyıl, kredi, AKTS ve öğrenme çıktıları (Bologna'daki sırayla). Görev 43-D (madde 5): tür (Zorunlu /
/// Seçmeli) ve öğretim elemanı (ad, e-posta); ikisi de boş olabilir (Bologna'da yoksa öğretim elemanını bölüm başkanı atar).
/// </summary>
public record BolognaCourse(string Code, string Name, int? Semester, int? Credit, int? Ects, IReadOnlyList<BolognaOutcome> Outcomes,
    CourseKind? Kind = null, BolognaInstructor? Instructor = null);

/// <summary>Seçilebilir kaynak (deneme sağlayıcıda dosya). Gerçek API'de tek kaynak olur.</summary>
public record BolognaSourceOption(string Key, string Name);

/// <summary>Bir bölümün Bologna dersleri. SourceName: ekranda ve işlem kaydında görünen kaynak adı.</summary>
public record BolognaCatalog(string SourceName, IReadOnlyList<BolognaCourse> Courses);

/// <summary>Kaynak okunamadı (dosya yok, biçim hatalı, API hatası). Mesaj kullanıcıya gösterilebilir (Türkçe).</summary>
public class BolognaException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Bologna bilgi sistemi (Yönerge Bölüm 1–2: ders ve öğrenme çıktıları Bologna'dan aktarılır). Gerçek API henüz belli değil
/// (danışmana soruldu); şimdilik <see cref="DemoBolognaService"/> sentetik JSON dosyalarını okur. Gerçek API gelince sadece
/// bu arayüzü uygulayan yeni bir sınıf yazılır ve appsettings "Bologna:Saglayici" değiştirilir; karşılaştırma ve aktarma
/// (<see cref="BolognaImportService"/>) değişmez. Sağlayıcı SADECE okur; veritabanına hiçbir şey yazmaz.
/// </summary>
public interface IBolognaService
{
    /// <summary>Seçilebilir kaynaklar. İlki varsayılandır.</summary>
    IReadOnlyList<BolognaSourceOption> GetSources();

    /// <summary>Bölümün (bölüm kodu, örn. "BM") dersleri. sourceKey null veya listede yoksa varsayılan kaynak. Hata: <see cref="BolognaException"/>.</summary>
    Task<BolognaCatalog> GetDepartmentCoursesAsync(string departmentCode, string? sourceKey = null, CancellationToken cancellationToken = default);
}

/// <summary>appsettings → "Bologna" bölümü.</summary>
public sealed record BolognaSettings(string Provider, string DemoDirectory, string DemoDefaultFile)
{
    public const string SectionName = "Bologna";
    public const string DemoProvider = "Demo";

    public static BolognaSettings FromConfiguration(IConfiguration configuration, string contentRoot)
    {
        var section = configuration.GetSection(SectionName);
        var directory = section["DemoKlasor"];
        return new BolognaSettings(
            string.IsNullOrWhiteSpace(section["Saglayici"]) ? DemoProvider : section["Saglayici"]!,
            Path.Combine(contentRoot, string.IsNullOrWhiteSpace(directory) ? Path.Combine("SampleFiles", "Bologna") : directory),
            string.IsNullOrWhiteSpace(section["DemoDosya"]) ? DemoBolognaService.DefaultFile : section["DemoDosya"]!);
    }
}

/// <summary>
/// Deneme sağlayıcı: SampleFiles/Bologna klasöründeki sentetik JSON dosyaları (gerçek veri yok). Kaynak anahtarı dosya adıdır;
/// sadece klasördeki .json dosyaları seçilebilir (başka yol verilemez). Dosya biçimi BİZİM önerimizdir (gerçek biçim danışmana soruldu).
/// </summary>
public class DemoBolognaService(string directory, string defaultFile = DemoBolognaService.DefaultFile) : IBolognaService
{
    public const string DefaultFile = "bologna-2026-guz.json";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };

    public IReadOnlyList<BolognaSourceOption> GetSources()
    {
        var files = Directory.Exists(directory)
            ? Directory.GetFiles(directory, "*.json").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).ToList()
            : [];
        // Varsayılan dosya önce
        files = [.. files.Where(f => f == defaultFile), .. files.Where(f => f != defaultFile)];
        return files.Select(f => new BolognaSourceOption(f, $"Deneme: {f}")).ToList();
    }

    public async Task<BolognaCatalog> GetDepartmentCoursesAsync(string departmentCode, string? sourceKey = null, CancellationToken cancellationToken = default)
    {
        var sources = GetSources();
        var file = sources.FirstOrDefault(s => s.Key == sourceKey)?.Key ?? sources.FirstOrDefault(s => s.Key == defaultFile)?.Key
            ?? throw new BolognaException("Bologna deneme dosyası bulunamadı.");

        BolognaFile? data;
        try
        {
            await using var stream = File.OpenRead(Path.Combine(directory, file));
            data = await JsonSerializer.DeserializeAsync<BolognaFile>(stream, JsonOptions, cancellationToken);
        }
        catch (JsonException ex)
        {
            throw new BolognaException($"Bologna dosyası okunamadı ({file}): biçim hatalı.", ex);
        }
        if (data is null)
            throw new BolognaException($"Bologna dosyası boş ({file}).");

        var department = data.Departments.FirstOrDefault(d => string.Equals(d.Code?.Trim(), departmentCode.Trim(), StringComparison.OrdinalIgnoreCase));
        var courses = (department?.Courses ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c.Code) && !string.IsNullOrWhiteSpace(c.Name))
            .Select(c => new BolognaCourse(c.Code!.Trim(), c.Name!.Trim(), c.Semester, c.Credit, c.Ects,
                (c.Outcomes ?? []).Where(o => !string.IsNullOrWhiteSpace(o.Code) && !string.IsNullOrWhiteSpace(o.Text))
                    .Select(o => new BolognaOutcome(o.Code!.Trim(), o.Text!.Trim())).ToList(),
                CourseKinds.Parse(c.Kind),
                string.IsNullOrWhiteSpace(c.Instructor?.Name) && string.IsNullOrWhiteSpace(c.Instructor?.Email) ? null
                    : new BolognaInstructor((c.Instructor!.Name ?? string.Empty).Trim(), string.IsNullOrWhiteSpace(c.Instructor.Email) ? null : c.Instructor.Email.Trim())))
            .ToList();
        return new BolognaCatalog(string.IsNullOrWhiteSpace(data.Source) ? $"Bologna (deneme: {file})" : $"{data.Source} ({file})", courses);
    }

    // ---- Dosya biçimi (Türkçe alan adları) ----
    private sealed class BolognaFile
    {
        [JsonPropertyName("kaynak")] public string? Source { get; set; }
        [JsonPropertyName("bolumler")] public List<DepartmentDto> Departments { get; set; } = [];
    }

    private sealed class DepartmentDto
    {
        [JsonPropertyName("bolumKodu")] public string? Code { get; set; }
        [JsonPropertyName("dersler")] public List<CourseDto>? Courses { get; set; }
    }

    private sealed class CourseDto
    {
        [JsonPropertyName("kod")] public string? Code { get; set; }
        [JsonPropertyName("ad")] public string? Name { get; set; }
        [JsonPropertyName("yariyil")] public int? Semester { get; set; }
        [JsonPropertyName("kredi")] public int? Credit { get; set; }
        [JsonPropertyName("akts")] public int? Ects { get; set; }
        [JsonPropertyName("tur")] public string? Kind { get; set; }
        [JsonPropertyName("ogretimElemani")] public InstructorDto? Instructor { get; set; }
        [JsonPropertyName("ogrenmeCiktilari")] public List<OutcomeDto>? Outcomes { get; set; }
    }

    private sealed class InstructorDto
    {
        [JsonPropertyName("ad")] public string? Name { get; set; }
        [JsonPropertyName("eposta")] public string? Email { get; set; }
    }

    private sealed class OutcomeDto
    {
        [JsonPropertyName("kod")] public string? Code { get; set; }
        [JsonPropertyName("metin")] public string? Text { get; set; }
    }
}
