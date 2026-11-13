using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Karma sınav (çoktan seçmeli + açık uçlu aynı sınavda, Görev 23-B) kuralları — TEK yer.
/// Yönerge sadece "sınav türü: çoktan seçmeli, açık uçlu, karma" der; aşağıdaki kurallar BİZİM YORUMUMUZDUR
/// (BELİRSİZ, danışmana soru olarak not edildi):
/// <list type="bullet">
/// <item>Maksimum Puan = ÇS bölüm puanı + açık uçlu soru puanları toplamı (örn. 60 + 40 = 100).</item>
/// <item>ÇS soruları optik sırasıyla 1..N (A kitapçığı); açık uçlu sorular N+1'den devam eder (26, 27, 28).</item>
/// <item>Ham puan = ÇS puanı + açık uçlu soru puanları toplamı.</item>
/// <item>Katılım: optik kaydı VEYA en az bir açık uçlu puanı olan öğrenci "girdi"; eksik bölüm 0 sayılır (uyarı).</item>
/// </list>
/// </summary>
public static class MixedExam
{
    /// <summary>Yeni karma sınavda ÇS bölümünün varsayılan puanı (açık uçlu bölüm 100 − 60 = 40).</summary>
    public const decimal DefaultMultipleChoiceMax = 60;

    public const string NoOptikWarning = "Optik kaydı yok (çoktan seçmeli bölüm 0 sayıldı)";
    public const string NoOpenWarning = "Açık uçlu puanı yok (açık uçlu bölüm 0 sayıldı)";

    public static bool IsMixed(ExamFormat format) => format == ExamFormat.Karma;

    /// <summary>Sınavda optik / cevap anahtarı bölümü var mı (çoktan seçmeli veya karma).</summary>
    public static bool HasMultipleChoice(ExamFormat format) => format != ExamFormat.AcikUcLu;

    /// <summary>Sınavda soru bazlı puan girilen bölüm var mı (açık uçlu veya karma).</summary>
    public static bool HasOpenEnded(ExamFormat format) => format != ExamFormat.CoktanSecmeli;

    /// <summary>Sihirbazdaki adım sayısı: karmada "Açık Uçlu Notlar" adımı eklenir (6).</summary>
    public static int StepCount(ExamFormat format) => IsMixed(format) ? 6 : 5;

    /// <summary>
    /// Cevap anahtarı dağıtımında ve optik puanının tavanında kullanılan puan: karmada ÇS bölüm puanı,
    /// çoktan seçmelide sınavın maksimum puanı.
    /// </summary>
    public static decimal MultipleChoiceMax(Exam exam) =>
        IsMixed(exam.Format) ? exam.MultipleChoiceMaxScore ?? DefaultMultipleChoiceMax : exam.MaxScore;

    /// <summary>İlk açık uçlu sorudan önceki numara: karmada ÇS soru sayısı (N), açık uçluda 0.</summary>
    public static int OpenNumberOffset(Exam exam) => IsMixed(exam.Format) ? exam.QuestionCount : 0;

    /// <summary>index. açık uçlu sorunun numarası (0 tabanlı index): offset + index + 1.</summary>
    public static int OpenQuestionNo(int offset, int index) => offset + index + 1;

    /// <summary>
    /// Karma soru ayarlarını doğrular (veritabanı yok): ÇS bölümü 0'dan büyük ve maksimum puandan küçük,
    /// 1-50 açık uçlu soru, her biri 0'dan büyük ve ÇS + açık uçlu toplamı = maksimum puan.
    /// </summary>
    public static List<string> ValidateParts(decimal maxScore, decimal multipleChoiceMax, IReadOnlyList<decimal> openPoints)
    {
        var errors = new List<string>();
        if (maxScore <= 0 || maxScore > OpenEndedExamService.MaxExamScore)
            errors.Add($"Maksimum puan 0'dan büyük ve en fazla {ExamLabels.Points(OpenEndedExamService.MaxExamScore)} olmalıdır.");
        if (multipleChoiceMax <= 0)
            errors.Add("Çoktan seçmeli bölüm puanı 0'dan büyük olmalıdır.");
        else if (multipleChoiceMax >= maxScore)
            errors.Add($"Çoktan seçmeli bölüm puanı ({ExamLabels.Points(multipleChoiceMax)}) sınavın maksimum puanından " +
                       $"({ExamLabels.Points(maxScore)}) küçük olmalıdır.");
        if (openPoints.Count < 1 || openPoints.Count > OpenEndedExamService.MaxQuestionCount)
            errors.Add($"Açık uçlu soru sayısı 1 ile {OpenEndedExamService.MaxQuestionCount} arasında olmalıdır.");
        if (openPoints.Any(p => p <= 0))
            errors.Add("Her açık uçlu sorunun puanı 0'dan büyük olmalıdır.");
        var open = openPoints.Sum();
        if (errors.Count == 0 && multipleChoiceMax + open != maxScore)
            errors.Add($"Çoktan seçmeli bölüm ({ExamLabels.Points(multipleChoiceMax)}) + açık uçlu sorular ({ExamLabels.Points(open)}) = " +
                       $"{ExamLabels.Points(multipleChoiceMax + open)}; sınavın maksimum puanına ({ExamLabels.Points(maxScore)}) eşit olmalıdır.");
        return errors;
    }

    /// <summary>Kayıtlı açık uçlu sorular karma kurallarına uyuyor mu (numaralar N+1.., toplam tutuyor)?</summary>
    public static bool OpenQuestionsValid(Exam exam, IReadOnlyList<OpenQuestionInfo> questions)
    {
        var offset = OpenNumberOffset(exam);
        return questions.Count > 0
            && questions.Select((q, i) => q.QuestionNo == OpenQuestionNo(offset, i)).All(ok => ok)
            && ValidateParts(exam.MaxScore, MultipleChoiceMax(exam), questions.Select(q => q.MaxPoints).ToList()).Count == 0;
    }

    /// <summary>Katılım: optik kaydı VEYA en az bir açık uçlu puanı.</summary>
    public static bool Attended(bool hasOptik, bool hasOpen) => hasOptik || hasOpen;

    /// <summary>Ham puan = ÇS puanı (optik yoksa 0) + açık uçlu soru puanları toplamı; 2 ondalık, en fazla maksimum puan.</summary>
    public static decimal RawScore(decimal? multipleChoiceScore, IEnumerable<decimal> openPoints, decimal maxScore) =>
        Math.Min(Math.Round((multipleChoiceScore ?? 0) + openPoints.Sum(), 2, MidpointRounding.AwayFromZero), maxScore);

    /// <summary>Giren öğrencide eksik bölüm uyarısı (Adım 4 uyarı ikonu); iki bölüm de varsa null.</summary>
    public static string? PartWarning(bool hasOptik, bool hasOpen) =>
        !Attended(hasOptik, hasOpen) ? null : !hasOptik ? NoOptikWarning : !hasOpen ? NoOpenWarning : null;

    /// <summary>
    /// Optik dosyası yeniden yüklenip ÇS soru sayısı değiştiyse (taslak) açık uçlu soruları, puanlarını ve çıktı ilişkilerini
    /// yeni numaralara kaydırır (N+1'den devam etsin). Yeni N'yi aşan eski ÇS çıktı ilişkileri silinir.
    /// </summary>
    public static async Task RenumberOpenQuestionsAsync(AppDbContext db, int examId, int oldOffset, int newOffset)
    {
        if (oldOffset == newOffset)
            return;
        var delta = newOffset - oldOffset;
        // Benzersiz indekslerle geçici çakışma olmasın: önce açık uçlu satırlar eksiye alınır, sonra yeni numaraya
        await db.ExamQuestions.Where(q => q.ExamId == examId && q.QuestionNo > oldOffset)
            .ExecuteUpdateAsync(s => s.SetProperty(q => q.QuestionNo, q => -q.QuestionNo));
        await db.QuestionScores.Where(q => q.ExamId == examId && q.QuestionNo > oldOffset)
            .ExecuteUpdateAsync(s => s.SetProperty(q => q.QuestionNo, q => -q.QuestionNo));
        await db.OutcomeQuestions.Where(q => q.ExamId == examId && q.QuestionNo > oldOffset)
            .ExecuteUpdateAsync(s => s.SetProperty(q => q.QuestionNo, q => -q.QuestionNo));
        // Artık olmayan ÇS sorularının çıktı ilişkileri
        await db.OutcomeQuestions.Where(q => q.ExamId == examId && q.QuestionNo > newOffset).ExecuteDeleteAsync();

        await db.ExamQuestions.Where(q => q.ExamId == examId && q.QuestionNo < 0)
            .ExecuteUpdateAsync(s => s.SetProperty(q => q.QuestionNo, q => -q.QuestionNo + delta));
        await db.QuestionScores.Where(q => q.ExamId == examId && q.QuestionNo < 0)
            .ExecuteUpdateAsync(s => s.SetProperty(q => q.QuestionNo, q => -q.QuestionNo + delta));
        await db.OutcomeQuestions.Where(q => q.ExamId == examId && q.QuestionNo < 0)
            .ExecuteUpdateAsync(s => s.SetProperty(q => q.QuestionNo, q => -q.QuestionNo + delta));
    }
}
