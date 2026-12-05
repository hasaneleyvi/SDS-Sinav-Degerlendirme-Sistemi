using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public enum ExamReportStatus
{
    Ok,
    NotFound,
    Forbidden,
    /// <summary>Sınav henüz "Tamamlandı" değil; rapor açılmaz.</summary>
    NotCompleted
}

/// <summary>
/// Soru bazlı başarı (A kitapçığı numarasıyla). Rate yüzde (1 ondalık): çoktan seçmelide doğru oranı,
/// açık uçluda ortalama / soru puanı. İptal edilen soruda Rate null. MostChosenWrong sadece çoktan seçmelide.
/// </summary>
public record QuestionSuccess(int QuestionNo, decimal? Rate, bool IsCancelled, char? MostChosenWrong)
{
    /// <summary>Açık uçlu soru (karmada ÇS sorularından sonra; başarı = ortalama / soru puanı).</summary>
    public bool IsOpen { get; init; }
    /// <summary>Doğru yapan öğrenci sayısı (çoktan seçmeli).</summary>
    public int CorrectCount { get; init; }
    /// <summary>Madde ayırt edicilik indeksi D (Görev 28, <see cref="ItemDiscrimination"/>); iptal edilen soruda veya yetersiz veride null.</summary>
    public decimal? Discrimination { get; init; }
    /// <summary>Güçlük düzeyi (1 Çok Kolay … 5 Çok Zor; <see cref="QuestionAnalysisService.Difficulty"/>); iptalde null.</summary>
    public int? Difficulty => IsCancelled || Rate is null ? null : QuestionAnalysisService.Difficulty(Rate.Value);
}

/// <summary>Şık dağılımı satırı (A'ya göre birleştirilmiş): A–E yüzdeleri ve boş yüzdesi.</summary>
public record OptionDistributionRow(int QuestionNo, string CorrectAnswers, List<OptionShare> Options, decimal BlankPercent, bool IsCancelled);

/// <summary>
/// Raporda bir öğrenme çıktısı: metni, ilişkili A soruları ve başarı oranı (sorusu yoksa null). Görev 27: ağırlıklı toplam puan,
/// durum (Ölçüldü / Ölçülmedi / Yetersiz veri), kullanılan eşik ve "Nasıl hesaplandı?" ayrıntısı (soru, rol, ağırlık, katkı).
/// </summary>
public record OutcomeReportRow(string Label, string Text, List<int> QuestionNos, int SuccessfulCount, int StudentCount, decimal? Rate)
{
    public decimal WeightedTotal { get; init; }
    public OutcomeMeasureStatus Status { get; init; } = OutcomeMeasureStatus.Olculmedi;
    public int ThresholdPercent { get; init; } = OutcomeAnalysis.DefaultThresholdPercent;
    public IReadOnlyList<OutcomeQuestionDetail> Details { get; init; } = [];
}

/// <summary>Öğrenci seçme kutusundaki öğrenci (sadece sınava girenler).</summary>
public record ReportStudent(string StudentNumber, string FullName);

public enum AnswerStatus
{
    Correct,
    Wrong,
    Blank,
    Cancelled,
    /// <summary>Çift işaret (0 puan).</summary>
    Double,
    /// <summary>Geçersiz karakter (0 puan).</summary>
    Invalid
}

/// <summary>
/// Öğrencinin bir sorusu. Çoktan seçmeli: QuestionNo = kendi kitapçığındaki no, AQuestionNo = A karşılığı.
/// Açık uçlu: Points / MaxPoints dolu, cevap alanları boş.
/// </summary>
public record StudentQuestionRow(
    int QuestionNo, int? AQuestionNo, char? Answer, string CorrectAnswers, AnswerStatus Status,
    decimal? Points = null, decimal? MaxPoints = null);

public class StudentReport
{
    public ExamReportStatus Status { get; init; }
    public ScoreRow? Score { get; init; }
    public List<StudentQuestionRow> Questions { get; init; } = [];
    /// <summary>Karma: açık uçlu soruların tablosu (Questions = ÇS soruları).</summary>
    public List<StudentQuestionRow> OpenQuestions { get; init; } = [];
    /// <summary>Çoktan seçmelide kitapçığı okunamadıysa (karmada optik kaydı yoksa) ÇS soru tablosu yoktur.</summary>
    public string? Warning { get; init; }
    /// <summary>Görev 29 (Yönerge §5 öğrenci bazlı "çıktı başarısı"): öğrencinin ÖÇ puanı ve eşiğe göre sonucu (sınıf hesabıyla aynı formül).</summary>
    public List<StudentOutcomeResult> Outcomes { get; init; } = [];
    public bool Ok => Status == ExamReportStatus.Ok;
}

public class ExamReport
{
    public ExamReportStatus Status { get; init; }

    // Genel bilgiler
    public int CourseId { get; init; }
    public string CourseName { get; init; } = string.Empty;
    public string CourseCode { get; init; } = string.Empty;
    public string TermName { get; init; } = string.Empty;
    public ExamType ExamType { get; init; }
    /// <summary>Sıra no (Kısa Sınav 2); ad için ExamName.</summary>
    public int ExamSequence { get; init; } = 1;
    public string ExamName => ExamLabels.ExamName(ExamType, ExamSequence);
    public ExamFormat Format { get; init; }
    public int QuestionCount { get; init; }
    public decimal MaxScore { get; init; }
    public int BookletCount { get; init; }
    /// <summary>Optik dosyasını okuyan şablon sürümü, örn. "Fakülte Formu (2026) (Sürüm 1)"; optik yoksa null (Görev 25-E).</summary>
    public string? OptikTemplateLabel { get; init; }
    /// <summary>İptal edilen sorular (A kitapçığı numarası).</summary>
    public List<int> CancelledQuestions { get; init; } = [];
    /// <summary>Kitapçık eşleştirmesi cevap anahtarıyla uyuşmuyorsa uyarılar (LearningOutcomeService.FindKeyConflicts).</summary>
    public List<string> MapKeyConflicts { get; init; } = [];

    // Özet
    public int TotalStudents { get; init; }
    public ScoreStatistics Statistics { get; init; } = new(0, 0, 0, 0, 0, 0);
    /// <summary>Puanı ≥ 50 olan girenlerin yüzdesi.</summary>
    public decimal PassRate { get; init; }
    public IReadOnlyList<ScoreBin> Distribution { get; init; } = [];

    // Soru analizi
    public List<QuestionSuccess> Questions { get; init; } = [];
    public List<QuestionSuccess> MostMissed { get; init; } = [];
    /// <summary>Ayırt edicilikte sayılan öğrenci (puanı olan giren); <see cref="ItemDiscrimination.MinStudents"/>'ten azsa D hesaplanmaz.</summary>
    public int DiscriminationStudentCount { get; init; }
    public bool HasDiscrimination => DiscriminationStudentCount >= ItemDiscrimination.MinStudents;
    /// <summary>Sadece çoktan seçmeli.</summary>
    public List<OptionDistributionRow> Options { get; init; } = [];
    /// <summary>
    /// Çoktan seçmeli: A'ya göre birleştirilmiş soru sayımları (doğru / yanlış / boş / çift / geçersiz) — şık dağılımıyla aynı
    /// <see cref="ExamReportService.AnalyzeMerged"/> sonucu (Görev 29: sınav raporundaki soru analizi tablosu).
    /// </summary>
    public List<QuestionStat> MergedQuestions { get; init; } = [];

    public List<ReportStudent> Students { get; init; } = [];
    public List<OutcomeReportRow> Outcomes { get; init; } = [];
    /// <summary>Çıktı tablosunda kullanılan başarı eşiği (%) — geçici değer verildiyse o, yoksa dönemin eşiği.</summary>
    public int OutcomeThresholdPercent { get; init; } = OutcomeAnalysis.DefaultThresholdPercent;
    /// <summary>Dönemin Notlandırma Kuralları eşiği (Dekanlık varsayılanı).</summary>
    public int DefaultOutcomeThresholdPercent { get; init; } = OutcomeAnalysis.DefaultThresholdPercent;
    public bool OutcomeThresholdIsTemporary => OutcomeThresholdPercent != DefaultOutcomeThresholdPercent;

    /// <summary>Optik / ÇS bölümü var mı (çoktan seçmeli ve karma): kitapçık, şık dağılımı, D/Y/B gösterilir.</summary>
    public bool IsMultipleChoice => MixedExam.HasMultipleChoice(Format);
    public bool IsMixed => MixedExam.IsMixed(Format);
    /// <summary>İlk açık uçlu soru no (karmada N+1, açık uçluda 1; çoktan seçmelide null).</summary>
    public int? OpenFrom { get; init; }
    /// <summary>Açık uçlu soru analizi (açık uçlu ve karma).</summary>
    public List<OpenQuestionStat> OpenQuestions { get; init; } = [];
    /// <summary>Karma: ÇS ve açık uçlu bölüm özetleri; diğerlerinde null.</summary>
    public MixedPartSummary? Parts { get; init; }
    public bool Ok => Status == ExamReportStatus.Ok;
}

/// <summary>
/// Sınav Başarı Analiz Raporu. Mevcut hesaplamaları (istatistik, soru analizi, çıktı başarısı)
/// bir araya getirir. Sadece dersin eğitmeni / bölüm başkanı ve sadece tamamlanmış sınav.
/// </summary>
public interface IExamReportService
{
    /// <summary>outcomeThresholdPercent: çıktı başarısı için geçici eşik (%); null → dönemin Notlandırma Kuralları eşiği (Görev 27).</summary>
    Task<ExamReport> GetReportAsync(int examId, int userId, UserRole role, int? outcomeThresholdPercent = null);

    /// <summary>Seçilen öğrencinin soru soru sonucu ve ÖÇ sonuçları (sınava girmeyen için NotFound). outcomeThresholdPercent: rapordaki geçici eşik.</summary>
    Task<StudentReport> GetStudentReportAsync(int examId, string studentNumber, int userId, UserRole role, int? outcomeThresholdPercent = null);
}

/// <summary>
/// Karma sınavda bölüm özeti (girenler; eksik bölüm 0): bölüm puanı, ortalama, başarı (ortalama / bölüm puanı, %),
/// optik kaydı olmayan ve açık uçlu puanı olmayan giren sayısı.
/// </summary>
public record MixedPartSummary(
    decimal MultipleChoiceMax, decimal MultipleChoiceMean, decimal MultipleChoiceRate,
    decimal OpenMax, decimal OpenMean, decimal OpenRate,
    int MissingOptikCount, int MissingOpenCount);
