using Microsoft.EntityFrameworkCore;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Web.Data;

/// <summary>
/// Demo: geçmiş dönemde TAMAMLANMIŞ Vize ve Final sınavları. Veri elle yazılmaz; sihirbazın kullandığı servisler
/// örnek dosyalarla (SampleFiles/Demo-Veri: optik-ornek.txt / optik-final-ornek.txt + sinif-listesi-ornek.xlsx; Faz 4: "Fakülte Formu (2026)"
/// düzeninde) çalıştırılır, puanlar gerçek hesaplanır.
/// Servisler kapalı dönemde değişikliği reddettiği için çağıran, dersin dönemini bu sırada aktif tutmalıdır.
/// </summary>
public static class DemoPastTermSeeder
{
    public const int QuestionCount = 25;

    /// <summary>README'deki doğru kitapçık eşleştirmesi: A'daki i. soru B'de ((i + 2) mod 25) + 1. sırada (B = A + 3).</summary>
    public static int?[] CorrectBookletRow() =>
        Enumerable.Range(1, QuestionCount).Select(a => (int?)((a + 2) % QuestionCount + 1)).ToArray();

    public static readonly string[] OutcomeTexts =
    [
        "Bulut bilişim kavramlarını ve hizmet modellerini (IaaS, PaaS, SaaS) açıklar.",
        "Sanallaştırma ve konteyner teknolojilerini karşılaştırır.",
        "Bulut üzerinde ölçeklenebilir ve güvenli bir uygulama mimarisi tasarlar."
    ];

    /// <summary>
    /// 2024-2025 Güz (Görev 23-C karşılaştırma demosu): ÖÇ3'ün metni sonradan değişmiştir
    /// (bu dönemin ÖÇ3'ü "ölçeklenebilir ve güvenli" der) → "Değişen çıktı tanımları" örneği.
    /// </summary>
    public static readonly string[] OlderOutcomeTexts =
    [
        OutcomeTexts[0],
        OutcomeTexts[1],
        "Bulut üzerinde basit bir uygulama mimarisi tasarlar."
    ];

    public const string VizeOptikFile = "optik-ornek.txt";
    public const string FinalOptikFile = "optik-final-ornek.txt";
    public const string ClassListFile = "sinif-listesi-ornek.xlsx";

    /// <summary>Faz 4 (Not 25): demo veritabanının kaynak dosyalarının klasörü (SampleFiles altında).</summary>
    public const string DemoFolder = "Demo-Veri";

    /// <summary>2025-2026 Bahar soru → ÖÇ (0 tabanlı sıra): ÖÇ1 → 1-8, ÖÇ2 → 9-16, ÖÇ3 → 17-25.</summary>
    public static int SpringOutcomeIndex(int question) => question <= 8 ? 0 : question <= 16 ? 1 : 2;

    /// <summary>
    /// Faz 4 (MÜDEK / Sürekli İyileştirme demosu): 2024-2025 Güz'de ÖÇ3 sadece bu sorularla ölçüldü (iki sınavda da);
    /// 18, 19, 21, 22, 24, 25 ÖÇ2'ye bağlıydı. Güz ÖÇ3 %61,8 (47/76) → karar → Bahar ÖÇ3 %86,8 (66/76). Puanlar DEĞİŞMEZ
    /// (sadece soru ↔ ÖÇ ilişkisi): Güz dönem ortalaması 62,00 / %85,0 aynı.
    /// </summary>
    public static readonly int[] OlderOutcome3Questions = [17, 20, 23];

    /// <summary>2024-2025 Güz soru → ÖÇ (0 tabanlı sıra): ÖÇ1 → 1-8, ÖÇ3 → 17, 20, 23, ÖÇ2 → diğerleri.</summary>
    public static int OlderOutcomeIndex(int question) =>
        question <= 8 ? 0 : OlderOutcome3Questions.Contains(question) ? 2 : 1;

    /// <summary>
    /// 2024-2025 Güz Bulut Bilişim (Görev 23-C karşılaştırma + Faz 4 MÜDEK demosu): aynı iki dosya TERS sırayla (Ara Sınav =
    /// optik-final-ornek.txt, Final = optik-ornek.txt), eski ÖÇ3 metni ve <see cref="OlderOutcomeIndex"/> eşleştirmesi.
    /// Servisler kapalı dönemde değişikliği reddettiği için çağıran dönemi bu sırada aktif tutmalıdır.
    /// </summary>
    public static async Task CreateOlderTermExamsAsync(IServiceProvider services, int courseId, int instructorId, string sampleDir)
    {
        await CreateCompletedExamAsync(services, courseId, instructorId, sampleDir, ExamType.Vize, FinalOptikFile, OlderOutcomeTexts, OlderOutcomeIndex);
        await CreateCompletedExamAsync(services, courseId, instructorId, sampleDir, ExamType.Final, VizeOptikFile, OlderOutcomeTexts, OlderOutcomeIndex);
    }

    /// <summary>Vize'yi oluşturur, sihirbazın 5 adımını çalıştırır ve dersin öğrenme çıktılarını ekler. Başarılıysa sınav Id'si, yoksa hata fırlatır.</summary>
    public static Task<int> CreateCompletedVizeAsync(IServiceProvider services, int courseId, int instructorId, string sampleDir) =>
        CreateCompletedExamAsync(services, courseId, instructorId, sampleDir, ExamType.Vize, VizeOptikFile);

    /// <summary>
    /// Final'i optik-final-ornek.txt ile oluşturur (aynı sınıf listesi, aynı kitapçık düzeni). Öğrenme çıktıları
    /// Vize'de eklendiyse onlar kullanılır, yoksa eklenir. Başarılıysa sınav Id'si, yoksa hata fırlatır.
    /// </summary>
    public static Task<int> CreateCompletedFinalAsync(IServiceProvider services, int courseId, int instructorId, string sampleDir) =>
        CreateCompletedExamAsync(services, courseId, instructorId, sampleDir, ExamType.Final, FinalOptikFile);

    public static async Task<int> CreateCompletedExamAsync(IServiceProvider services, int courseId, int instructorId,
        string sampleDir, ExamType examType, string optikFile, IReadOnlyList<string>? outcomeTexts = null,
        Func<int, int>? outcomeIndexOfQuestion = null)
    {
        const UserRole role = UserRole.OgretimUyesi;
        var exams = services.GetRequiredService<IExamService>();
        var files = services.GetRequiredService<IExamFileService>();
        var keys = services.GetRequiredService<IAnswerKeyService>();
        var matching = services.GetRequiredService<IMatchingService>();
        var outcomes = services.GetRequiredService<ILearningOutcomeService>();
        var db = services.GetRequiredService<AppDbContext>();

        var created = await exams.CreateExamAsync(courseId, examType, ExamFormat.CoktanSecmeli, instructorId, role);
        Ensure(created.Status == CreateExamStatus.Created, $"Sınav oluşturulamadı: {created.Status}");
        var examId = created.Exam!.Id;

        // Adım 1: dosyalar. Faz 4 (Not 24): örnek dosyalar "Fakülte Formu (2026)" düzeninde → şablon seçilmez, dersin fakültesinin
        // VARSAYILAN şablonu (Fakülte Formu) kullanılır (sihirbazdaki gibi)
        await using (var optik = File.OpenRead(Path.Combine(sampleDir, optikFile)))
        await using (var list = File.OpenRead(Path.Combine(sampleDir, ClassListFile)))
        {
            var upload = await files.UploadAsync(examId, new ExamUploadFile(optikFile, optik),
                [new ExamUploadFile(ClassListFile, list)], instructorId, role, null);
            Ensure(upload.Status == ExamFileStatus.Ok, string.Join("; ", upload.Errors));
        }
        await exams.SaveCurrentStepAsync(examId, 2, instructorId, role);

        // Adım 2: dosyadaki iki anahtar satırı A ve B kitapçığının anahtarı (100 puan, 25 soru)
        var keyLines = await db.OptikRecords.AsNoTracking()
            .Where(r => r.ExamId == examId && r.IsKeyLine)
            .OrderBy(r => r.LineNumber)
            .ToListAsync();
        foreach (var line in keyLines)
        {
            var saved = await keys.SaveBookletAsync(examId, new AnswerKeySettings(100, 2, true, false), line.Booklet,
                line.Answers.Select(c => c.ToString()).ToList(), null, instructorId, role);
            Ensure(saved.Ok, string.Join("; ", saved.Errors));
        }
        await exams.SaveCurrentStepAsync(examId, 3, instructorId, role);

        // Adım 3: otomatik eşleştirme + hatalı numara önerilerini kabul et, puanla
        await matching.GetStateAsync(examId, instructorId, role);
        Ensure(await matching.AcceptSuggestionsAsync(examId, null, instructorId, role) == ExamFileStatus.Ok, "Öneriler kabul edilemedi.");
        var scored = await matching.CompleteAsync(examId, instructorId, role);
        Ensure(scored.Ok, string.Join("; ", scored.Errors));

        // Adım 5: kitapçık eşleştirmesi (B = A + 3), dersin öğrenme çıktıları ve soru ilişkileri
        var map = await outcomes.SaveBookletMapAsync(examId, new() { ["B"] = CorrectBookletRow() }, instructorId, role);
        Ensure(map.Ok, string.Join("; ", map.Errors));
        // Çıktılar ders seviyesindedir: Vize eklediyse Final aynı çıktıları kullanır
        if ((await outcomes.GetOutcomesAsync(courseId, instructorId, role)).Outcomes.Count == 0)
        {
            foreach (var text in outcomeTexts ?? OutcomeTexts)
                Ensure((await outcomes.AddOutcomeAsync(courseId, text, instructorId, role)).Ok, "Öğrenme çıktısı eklenemedi.");
        }
        var outcomeIds = (await outcomes.GetOutcomesAsync(courseId, instructorId, role)).Outcomes.Select(o => o.Id).ToList();
        // Varsayılan (Bahar): ÖÇ1 → 1-8, ÖÇ2 → 9-16, ÖÇ3 → 17-25; Güz: OlderOutcomeIndex
        var indexOf = outcomeIndexOfQuestion ?? SpringOutcomeIndex;
        var links = Enumerable.Range(1, QuestionCount)
            .Select(q => (outcomeIds[indexOf(q)], q))
            .ToList();
        Ensure((await outcomes.SaveMatrixAsync(examId, links, instructorId, role)).Ok, "Çıktı-soru ilişkisi kaydedilemedi.");
        var done = await outcomes.CompleteExamAsync(examId, instructorId, role);
        Ensure(done.Ok, string.Join("; ", done.Errors));
        return examId;
    }

    private static void Ensure(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException("Demo geçmiş dönem sınavı oluşturulamadı: " + message);
    }
}
