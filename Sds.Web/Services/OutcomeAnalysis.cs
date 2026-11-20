using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Bir öğrencinin bir sorudaki puanı: aldığı (Earned) ve alabileceği (Possible). İptal / değerlendirilemeyen soru yer almaz.</summary>
public readonly record struct QuestionPoints(decimal Earned, decimal Possible);

/// <summary>Çıktının ölçüm durumu (Yönerge §5: hiç ölçülmeyen çıktı "Ölçülmedi / Yetersiz veri").</summary>
public enum OutcomeMeasureStatus
{
    /// <summary>Yeterli öğrenciyle ölçüldü.</summary>
    Olculdu,
    /// <summary>Çıktıya bağlı soru yok.</summary>
    Olculmedi,
    /// <summary>Soru var ama ölçülen öğrenci sayısı <see cref="OutcomeAnalysis.MinStudents"/>'ten az.</summary>
    YetersizVeri
}

/// <summary>
/// "Nasıl hesaplandı?" satırı: bir sorunun çıktıya katkısı. MaxPoints: soru tam puanı (A kitapçığı / soru puanı);
/// WeightedMax = MaxPoints × ağırlık / 100 (çıktının toplam puanına katkı). AverageEarned: ölçülen öğrencilerin bu sorudan aldığı
/// ortalama puan; WeightedAverage = AverageEarned × ağırlık / 100. Cancelled: iptal edilen soru (hesaba girmez).
/// </summary>
public record OutcomeQuestionDetail(
    int QuestionNo, OutcomeLinkRole Role, int WeightPercent, decimal MaxPoints, decimal WeightedMax,
    decimal AverageEarned, decimal WeightedAverage, bool Cancelled = false);

/// <summary>Bir çıktının hesap sonucu (tek sınav).</summary>
public record OutcomeCalculation(int Successful, int Total, decimal WeightedTotal, IReadOnlyList<OutcomeQuestionDetail> Details)
{
    public decimal? Rate => OutcomeAnalysis.Rate(Successful, Total);
}

/// <summary>
/// Öğrenme çıktısı başarısı — TEK hesap yeri (Görev 27, Yönerge §4–5). Sınav Başarı Analiz Raporu, Dönem Analiz Raporu, Excel ve
/// Adım 5 aynı fonksiyonu kullanır (LearningOutcomeService.GetOutcomeSuccessAsync üzerinden).
/// <para>Öğrencinin ÖÇ puanı = Σ (sorudan aldığı puan × ağırlık%) / Σ (soru tam puanı × ağırlık%), sadece o öğrencide değerlendirilen
/// (iptal edilmemiş, kitapçığı çevrilebilen) sorular. Başarılı: ÖÇ puanı ≥ eşik. Bir sorunun ağırlıkları toplamı 100 olduğu için
/// soru puanı çıktılara bölünür, genel toplamda çift sayılmaz (Σ çıktıların ağırlıklı toplam puanı = ilişkili soruların toplam puanı).</para>
/// <para>Tek çıktılı soruların (ağırlık 100) sonucu Görev 27'den önceki hesapla AYNIDIR (Σ aldığı / Σ tam puan ≥ %50).</para>
/// </summary>
public static class OutcomeAnalysis
{
    public const int DefaultThresholdPercent = 50;
    /// <summary>Bu sayıdan az öğrenciyle ölçülen çıktı "Yetersiz veri" (BİZİM EKLEME; hoca farklı isterse sadece bu sabit değişir).</summary>
    public const int MinStudents = 5;

    public const string Formula = "ÖÇ puanı = Σ (alınan puan × ağırlık) / Σ (soru puanı × ağırlık)";

    public static string StatusName(OutcomeMeasureStatus status) => status switch
    {
        OutcomeMeasureStatus.Olculmedi => "Ölçülmedi",
        OutcomeMeasureStatus.YetersizVeri => "Yetersiz veri",
        _ => "Ölçüldü"
    };

    public static OutcomeMeasureStatus StatusOf(int questionCount, int studentCount) =>
        questionCount == 0 ? OutcomeMeasureStatus.Olculmedi
        : studentCount < MinStudents ? OutcomeMeasureStatus.YetersizVeri
        : OutcomeMeasureStatus.Olculdu;

    public static decimal? Rate(int successful, int total) =>
        total == 0 ? null : Math.Round(successful * 100m / total, 1, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Bir çıktının başarısı. links: çıktıya bağlı sorular (ağırlıklarıyla); students: her öğrencinin soru → puan sözlüğü;
    /// questionMax: soru tam puanı (iptal edilen soru yoksa veya 0); cancelled: iptal edilen sorular (ayrıntıda gösterilir).
    /// thresholdPercent: başarı eşiği (%).
    /// </summary>
    public static OutcomeCalculation Calculate(
        IReadOnlyCollection<OutcomeLink> links,
        IReadOnlyCollection<IReadOnlyDictionary<int, QuestionPoints>> students,
        IReadOnlyDictionary<int, decimal> questionMax,
        decimal thresholdPercent,
        IReadOnlySet<int>? cancelled = null)
    {
        var ordered = Ordered(links);
        int successful = 0, total = 0;
        var earnedSum = ordered.ToDictionary(l => l.QuestionNo, _ => 0m);
        var counted = ordered.ToDictionary(l => l.QuestionNo, _ => 0);
        foreach (var student in students)
        {
            var (earned, possible) = WeightedSums(ordered, student);
            if (possible <= 0)
                continue;

            total++;
            if (earned * 100 >= possible * thresholdPercent)
                successful++;
            foreach (var link in ordered.Where(l => student.TryGetValue(l.QuestionNo, out var p) && p.Possible > 0))
            {
                earnedSum[link.QuestionNo] += student[link.QuestionNo].Earned;
                counted[link.QuestionNo]++;
            }
        }

        var details = ordered.Select(l =>
        {
            var isCancelled = cancelled?.Contains(l.QuestionNo) == true;
            var max = isCancelled ? 0 : questionMax.GetValueOrDefault(l.QuestionNo);
            var average = counted[l.QuestionNo] == 0 ? 0 : Math.Round(earnedSum[l.QuestionNo] / counted[l.QuestionNo], 2, MidpointRounding.AwayFromZero);
            return new OutcomeQuestionDetail(l.QuestionNo, l.Role, l.WeightPercent, max, Weighted(max, l.WeightPercent),
                average, Weighted(average, l.WeightPercent), isCancelled);
        }).ToList();
        return new OutcomeCalculation(successful, total, details.Sum(d => d.WeightedMax), details);
    }

    /// <summary>
    /// Tek öğrencinin ÖÇ puanı (%, 1 ondalık) ve başarısı (Görev 29, öğrenci performans raporu) — <see cref="Calculate"/> ile AYNI formül
    /// ve eşik kuralı (ÖÇ puanı ≥ eşik). Öğrencide değerlendirilen sorusu yoksa null.
    /// </summary>
    public static (decimal Percent, bool Successful)? StudentResult(
        IReadOnlyCollection<OutcomeLink> links, IReadOnlyDictionary<int, QuestionPoints> student, decimal thresholdPercent)
    {
        var (earned, possible) = WeightedSums(Ordered(links), student);
        if (possible <= 0)
            return null;
        return (Math.Round(earned * 100 / possible, 1, MidpointRounding.AwayFromZero), earned * 100 >= possible * thresholdPercent);
    }

    private static List<OutcomeLink> Ordered(IEnumerable<OutcomeLink> links) =>
        links.GroupBy(l => l.QuestionNo).Select(g => g.First()).OrderBy(l => l.QuestionNo).ToList();

    // Σ (alınan × ağırlık) ve Σ (soru puanı × ağırlık): öğrencide değerlendirilen sorular
    private static (decimal Earned, decimal Possible) WeightedSums(IEnumerable<OutcomeLink> ordered, IReadOnlyDictionary<int, QuestionPoints> student)
    {
        decimal earned = 0, possible = 0;
        foreach (var link in ordered)
        {
            if (!student.TryGetValue(link.QuestionNo, out var points) || points.Possible <= 0)
                continue;
            earned += points.Earned * link.WeightPercent;
            possible += points.Possible * link.WeightPercent;
        }
        return (earned, possible);
    }

    /// <summary>puan × ağırlık / 100 (2 ondalık).</summary>
    public static decimal Weighted(decimal points, int weightPercent) =>
        Math.Round(points * weightPercent / 100m, 2, MidpointRounding.AwayFromZero);

    // ---------- Öğrenci puanları (sınav türüne göre; veritabanı yok) ----------

    /// <summary>
    /// Çoktan seçmeli: her öğrenci için A soru no → puan. Soru, öğrencinin KENDİ kitapçığındaki karşılığıyla ve kendi anahtarıyla
    /// değerlendirilir (<see cref="LearningOutcomeService.ResultForAQuestion"/>); iptal edilen ve çevrilemeyen soru yer almaz.
    /// </summary>
    public static List<IReadOnlyDictionary<int, QuestionPoints>> MultipleChoicePoints(
        IReadOnlyDictionary<string, List<AnswerKeyQuestion>> keys,
        IReadOnlyDictionary<string, Dictionary<int, int>> map,
        IEnumerable<StudentAnswers> students,
        int questionCount)
    {
        var result = new List<IReadOnlyDictionary<int, QuestionPoints>>();
        foreach (var student in students)
        {
            var points = new Dictionary<int, QuestionPoints>();
            for (var a = 1; a <= questionCount; a++)
            {
                if (LearningOutcomeService.ResultForAQuestion(student, a, keys, map) is not { } r || r.Status == AnswerStatus.Cancelled)
                    continue;
                points[a] = new QuestionPoints(r.Status == AnswerStatus.Correct ? r.Question.Points : 0, r.Question.Points);
            }
            result.Add(points);
        }
        return result;
    }

    /// <summary>Açık uçlu: sınava giren her öğrenci için soru no → (girilen puan, boşsa 0; soru puanı).</summary>
    public static List<IReadOnlyDictionary<int, QuestionPoints>> OpenEndedPoints(
        IReadOnlyDictionary<int, decimal> maxPoints, IEnumerable<IReadOnlyDictionary<int, decimal>> students) =>
        students.Select(s => (IReadOnlyDictionary<int, QuestionPoints>)maxPoints.ToDictionary(
            m => m.Key, m => new QuestionPoints(s.TryGetValue(m.Key, out var p) ? p : 0, m.Value))).ToList();

    /// <summary>
    /// Karma: ÇS soruları (1..mcCount) optik cevaplarıyla; optik kaydı olmayan girenin ÇS soruları 0 (puanı A anahtarından);
    /// açık uçlu sorular girilen puanla.
    /// </summary>
    public static List<IReadOnlyDictionary<int, QuestionPoints>> MixedPoints(
        int mcCount,
        IReadOnlyDictionary<string, List<AnswerKeyQuestion>> keys,
        IReadOnlyDictionary<string, Dictionary<int, int>> map,
        IReadOnlyDictionary<int, decimal> openMaxPoints,
        IEnumerable<MixedStudentResult> students)
    {
        var keyA = keys.TryGetValue("A", out var a) ? a.ToDictionary(q => q.QuestionNo) : [];
        var result = new List<IReadOnlyDictionary<int, QuestionPoints>>();
        foreach (var student in students)
        {
            var points = student.Answers is { } answers
                ? new Dictionary<int, QuestionPoints>(MultipleChoicePoints(keys, map, [answers], mcCount)[0])
                : keyA.Values.Where(q => q.QuestionNo <= mcCount && !q.IsCancelled)
                    .ToDictionary(q => q.QuestionNo, q => new QuestionPoints(0, q.Points));
            foreach (var (q, max) in openMaxPoints)
                points[q] = new QuestionPoints(student.OpenScores.TryGetValue(q, out var p) ? p : 0, max);
            result.Add(points);
        }
        return result;
    }

    /// <summary>Dönemin (sınavın dersinin dönemi) çıktı başarı eşiği; kural kaydı yoksa varsayılan %50.</summary>
    /// <summary>Görev 36: dersin (dönem + fakülte) Notlandırma Kuralları eşiği; kural kaydı yoksa varsayılan %50.</summary>
    public static async Task<int> ThresholdForCourseAsync(AppDbContext db, int courseId) =>
        await (await GradingRuleService.CourseRuleQueryAsync(db, courseId)).AsNoTracking()
            .Select(r => (int?)r.OutcomeThresholdPercent)
            .FirstOrDefaultAsync() ?? DefaultThresholdPercent;

    public static async Task<int> ThresholdForTermAsync(AppDbContext db, int termId) =>
        await db.GradingRules.AsNoTracking()
            .Where(r => r.AcademicTermId == termId)
            .Select(r => (int?)r.OutcomeThresholdPercent)
            .FirstOrDefaultAsync() ?? DefaultThresholdPercent;
}
