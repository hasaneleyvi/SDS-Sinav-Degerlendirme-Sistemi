using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Tek öğrencinin puanlama sonucu.</summary>
public record ScoreOutcome(string? Booklet, int CorrectCount, int WrongCount, int BlankCount, decimal RawScore, string? Warning)
{
    /// <summary>Çift işaretli soru sayısı (0 puan).</summary>
    public int DoubleCount { get; init; }
    /// <summary>Geçersiz karakterli soru sayısı (0 puan).</summary>
    public int InvalidCount { get; init; }
}

/// <summary>Adım 4 uyarı listesinin bir satırı: öğrencinin kendi kitapçığındaki soru no ve dosyadaki karakter.</summary>
public record MarkIssue(string StudentNumber, string FullName, int QuestionNo, string Booklet, MarkKind Kind, string Character);

public class MarkIssuesResult
{
    public ExamFileStatus Status { get; init; }
    public List<MarkIssue> Issues { get; init; } = [];
    public int StudentCount => Issues.Select(i => i.StudentNumber).Distinct().Count();
    public int DoubleCount => Issues.Count(i => i.Kind == MarkKind.Double);
    public int InvalidCount => Issues.Count(i => i.Kind == MarkKind.Invalid);
    public bool Ok => Status == ExamFileStatus.Ok;
}

public class ScoringResult
{
    public ExamFileStatus Status { get; init; }
    public int AttendedCount { get; init; }
    public int AbsentCount { get; init; }
    public int WarningCount { get; init; }
    public List<string> Errors { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>Proje notu oranları (toplamı 100), örn. Sınav %80 + Proje %20.</summary>
public record ProjectWeights(int ExamPercent, int ProjectPercent);

/// <summary>
/// Not Düzenleme tablosu ve Excel için bir öğrenci satırı (sınıf listesindeki sırayla).
/// AdjustedScore = Düzeltilmiş Puan; ScoringService.CalculateAdjustedScore ile hesaplanır.
/// </summary>
public record ScoreRow(
    string StudentNumber, string FullName, bool Attended, string? Booklet,
    int CorrectCount, int WrongCount, int BlankCount, decimal? RawScore, string? Warning,
    decimal? AdjustedScore)
{
    /// <summary>Çift işaretli soru sayısı.</summary>
    public int DoubleCount { get; init; }
    /// <summary>Geçersiz karakterli soru sayısı.</summary>
    public int InvalidCount { get; init; }
    /// <summary>Toplam bonus (0 = yok).</summary>
    public decimal Bonus { get; init; }
    /// <summary>İtiraz sonrası elle girilen sınav puanı.</summary>
    public decimal? ManualScore { get; init; }
    public string? ManualNote { get; init; }
    /// <summary>Yüklenen proje notu; proje var ama notu yoksa null (hesapta 0).</summary>
    public decimal? ProjectScore { get; init; }
    /// <summary>Proje yüklendi ama bu girenin proje notu yok (satır uyarı rengiyle gösterilir).</summary>
    public bool ProjectMissing { get; init; }

    /// <summary>Karma: çoktan seçmeli bölüm puanı (optik kaydı yoksa null → 0 sayıldı).</summary>
    public decimal? MultipleChoiceScore { get; init; }
    /// <summary>Karma: açık uçlu bölüm puanı (soru puanları toplamı; puanı yoksa null → 0 sayıldı).</summary>
    public decimal? OpenScore { get; init; }
    /// <summary>Karma: eksik bölüm uyarısı ("Optik kaydı yok" / "Açık uçlu puanı yok"); yoksa null.</summary>
    public string? PartWarning { get; init; }

    /// <summary>
    /// Ekranda gösterilen ve istatistik, grafik ve OBİS Excel'de kullanılan puan (tek yer):
    /// Düzeltilmiş Puan. Sınava girmeyen için null.
    /// </summary>
    public decimal? DisplayScore => Attended ? AdjustedScore : null;
}

public class ExamScoresResult
{
    public ExamFileStatus Status { get; init; }
    public string CourseCode { get; init; } = string.Empty;
    public ExamType ExamType { get; init; }
    /// <summary>Sıra no (Kısa Sınav 2); ad için ExamName.</summary>
    public int ExamSequence { get; init; } = 1;
    public string ExamName => ExamLabels.ExamName(ExamType, ExamSequence);
    public ExamFormat Format { get; init; }
    public bool Mixed => MixedExam.IsMixed(Format);
    public decimal MaxScore { get; init; } = 100;
    /// <summary>Karma: çoktan seçmeli bölüm puanı (açık uçlu bölüm = MaxScore − bu); diğerlerinde null.</summary>
    public decimal? MultipleChoiceMaxScore { get; init; }
    /// <summary>Karma: ilk açık uçlu soru no (ÇS soru sayısı + 1); diğerlerinde null.</summary>
    public int? OpenFrom { get; init; }
    /// <summary>Proje notu yüklendiyse oranlar; yoksa null.</summary>
    public ProjectWeights? Project { get; init; }
    /// <summary>Sınıf listesindeki tüm öğrenciler; puanı olmayan "girmedi" sayılır.</summary>
    public List<ScoreRow> Rows { get; init; } = [];
    /// <summary>Görev 34: yüklenen sınıf listesinin sayfa adı (OBİS Excel aynı adla); eski sınavlarda null.</summary>
    public string? ClassListSheetName { get; init; }
    /// <summary>Görev 34: sınıf listesi başlıkları sütun sırasıyla (";" ile); eski sınavlarda null.</summary>
    public string? ClassListHeaders { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
}

public interface IScoringService
{
    /// <summary>Hesaplanmış puanları sınıf listesindeki adlarla birlikte döner.</summary>
    Task<ExamScoresResult> GetScoresAsync(int examId, int userId, UserRole role);

    /// <summary>Sınavın puanlarını yeniden hesaplar (önce eski ExamScore kayıtlarını siler).</summary>
    Task<ScoringResult> ScoreExamAsync(int examId, int userId, UserRole role);

    /// <summary>
    /// Puanlanan (onaylı eşleşmesi olan, giren) öğrencilerin çift ve geçersiz işaretleri (Adım 4 uyarı kutusu).
    /// </summary>
    Task<MarkIssuesResult> GetMarkIssuesAsync(int examId, int userId, UserRole role);

    /// <summary>Sınav için hesaplanmış puan var mı?</summary>
    Task<bool> HasScoresAsync(int examId, int userId, UserRole role);
}
