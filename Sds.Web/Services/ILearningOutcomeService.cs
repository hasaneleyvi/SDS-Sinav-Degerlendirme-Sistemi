using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Basit işlem sonucu (kaydet/sil/tamamla).</summary>
public class OutcomeOperationResult
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    /// <summary>Çıktı düzenlemesinde yürürlükteki kaydın Id'si (yeni sürüm oluştuysa değişir).</summary>
    public int? NewOutcomeId { get; init; }
    /// <summary>Kullanıcıya bildirilecek notlar (örn. taslak sınavdan kaldırılan bağlantılar).</summary>
    public List<string> Notes { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>
/// Kitapçık soru eşleştirmesinin durumu. Rows: kitapçık (B, C, D) → A sorusu sırasına göre
/// o kitapçıktaki soru numarası (dizi indeksi = A soru no - 1; boş hücre = null).
/// </summary>
public class BookletMapState
{
    public ExamFileStatus Status { get; init; }
    public int BookletCount { get; init; } = 1;
    public int QuestionCount { get; init; }
    /// <summary>Kitapçık sayısı 1 ise eşleştirme gerekmez.</summary>
    public bool Required => BookletCount > 1;
    /// <summary>Tüm kitapçıklar için eksiksiz eşleştirme kaydedilmiş mi.</summary>
    public bool Saved { get; init; }
    public Dictionary<string, int?[]> Rows { get; init; } = [];
    /// <summary>Görev 43-A: kitapçık → A sorusu sırasıyla şık eşlemesi ("CABDE"; null = şıklar aynı). Kural: BookletOptions.</summary>
    public Dictionary<string, string?[]> OptionRows { get; init; } = [];
    /// <summary>Kayıtlı eşleştirme ile iptal edilen sorular çelişiyorsa uyarı metinleri.</summary>
    public List<string> CancelConflicts { get; init; } = [];
    /// <summary>Kayıtlı eşleştirmede doğru cevapları farklı olan soru çiftleri (yanlış eşleştirme uyarısı).</summary>
    public List<string> KeyConflicts { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>Ekrandaki öğrenme çıktısı. Code kalıcı koddur (ÖÇ1, ÖÇ2…; silinen çıktı numarasını diğerlerine vermez).</summary>
/// <summary>
/// Ekrandaki öğrenme çıktısı. Code kalıcı koddur (ÖÇ1, ÖÇ2…; silinen çıktı numarasını diğerlerine vermez). Version: sürüm no;
/// Retired: eski (emekli) sürüm — sadece bu sürüme bağlı tamamlanmış sınavlarda görünür, değiştirilemez (Görev 24-B).
/// </summary>
public record OutcomeItem(int Id, string Code, string Text, OutcomeSource Source = OutcomeSource.Manuel, int Version = 1, bool Retired = false)
{
    /// <summary>Ekrandaki etiket: "ÖÇ3"; 2. sürümden itibaren veya eski sürümse "ÖÇ3 (s2)".</summary>
    public string Label => OutcomeCodes.Label(Code, Version, Retired);
}

public class OutcomeListResult
{
    public ExamFileStatus Status { get; init; }
    public List<OutcomeItem> Outcomes { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>Sınavın çıktı-soru matrisi. Links: (çıktı Id, A soru no).</summary>
public class OutcomeMatrixState
{
    public ExamFileStatus Status { get; init; }
    /// <summary>Matristeki soru sayısı (karmada ÇS + açık uçlu).</summary>
    public int QuestionCount { get; init; }
    /// <summary>İlk açık uçlu soru no (karmada N+1, açık uçluda 1); çoktan seçmelide null. Etiket: ExamLabels.QuestionLabel.</summary>
    public int? OpenFrom { get; init; }
    public List<OutcomeItem> Outcomes { get; init; } = [];
    public HashSet<(int OutcomeId, int QuestionNo)> Links { get; init; } = [];
    /// <summary>Kayıtlı ilişkilerin rol, ağırlık, gerekçe ve kaynağı (Görev 27). Links'teki her çift için bir kayıt.</summary>
    public Dictionary<(int OutcomeId, int QuestionNo), OutcomeLink> Details { get; init; } = [];
    /// <summary>Kitapçık eşleştirmesi gerekli ama kaydedilmemişse matris kullanılamaz.</summary>
    public bool BookletMapMissing { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>
/// Bir çıktının başarı oranı (yüzde, 1 ondalık). Sorusu yoksa Rate null. Label: ekrandaki etiket (ÖÇ1…), Text: çıktı metni.
/// Görev 27: ağırlıklı toplam puan, durum (Ölçüldü / Ölçülmedi / Yetersiz veri), kullanılan eşik ve "Nasıl hesaplandı?" ayrıntısı.
/// </summary>
public record OutcomeSuccess(int OutcomeId, string Label, List<int> QuestionNos, int SuccessfulCount, int StudentCount, decimal? Rate, string Text = "")
{
    /// <summary>Σ (soru puanı × ağırlık / 100) — çıktının sınavdaki ağırlıklı toplam puanı.</summary>
    public decimal WeightedTotal { get; init; }
    public OutcomeMeasureStatus Status { get; init; } = OutcomeMeasureStatus.Olculmedi;
    /// <summary>Kullanılan başarı eşiği (%).</summary>
    public int ThresholdPercent { get; init; } = OutcomeAnalysis.DefaultThresholdPercent;
    public IReadOnlyList<OutcomeQuestionDetail> Details { get; init; } = [];
}

/// <summary>
/// Tek öğrencinin bir çıktıdaki sonucu (Görev 29): ÖÇ puanı (%, ağırlıklı) ve eşiğe göre başarılı mı. Öğrencide değerlendirilen sorusu
/// yoksa Percent / Successful null.
/// </summary>
public record StudentOutcomeResult(string Label, string Text, List<int> QuestionNos, decimal? Percent, bool? Successful, int ThresholdPercent);

/// <summary>Bir öğrencinin kitapçığı ve cevapları (başarı oranı hesabı için).</summary>
public record StudentAnswers(string Booklet, string Answers);

/// <summary>Karma sınavda giren öğrenci: optik cevapları (yoksa null → ÇS bölümü 0) ve açık uçlu soru puanları.</summary>
public record MixedStudentResult(StudentAnswers? Answers, IReadOnlyDictionary<int, decimal> OpenScores);

/// <summary>Öğrencinin bir A sorusundaki sonucu: kendi kitapçığındaki soru, işaretlediği şık ve durumu.</summary>
public record AQuestionResult(AnswerKeyQuestion Question, char? Mark, AnswerStatus Status);

public interface ILearningOutcomeService
{
    // --- Bölüm A: kitapçık soru eşleştirme (sınav seviyesi) ---
    Task<BookletMapState> GetBookletMapAsync(int examId, int userId, UserRole role);

    /// <summary>
    /// rows: kitapçık → A sorusu sırasına göre o kitapçıktaki soru no. Tüm hücreler dolu ve
    /// her satırda tekrar yok olmalı. Eski eşleştirme silinip yenisi yazılır.
    /// </summary>
    Task<OutcomeOperationResult> SaveBookletMapAsync(int examId, Dictionary<string, int?[]> rows, int userId, UserRole role);

    /// <summary>Görev 43-A: soru + şık eşleştirmesi (options: kitapçık → A sırasıyla şık eşlemesi, boş = aynı). Kaydetmek = onay.</summary>
    Task<OutcomeOperationResult> SaveBookletMapAsync(int examId, Dictionary<string, int?[]> rows, Dictionary<string, string?[]>? options,
        int userId, UserRole role, string? aiNote = null);

    // --- Bölüm B: öğrenme çıktıları (ders seviyesi) ---
    Task<OutcomeListResult> GetOutcomesAsync(int courseId, int userId, UserRole role);
    Task<OutcomeOperationResult> AddOutcomeAsync(int courseId, string text, int userId, UserRole role);
    Task<OutcomeOperationResult> UpdateOutcomeAsync(int outcomeId, string text, int userId, UserRole role);

    /// <summary>Çıktının ilişkilendirildiği diğer sınavların adları (Vize, Final…); exceptExamId hariç.</summary>
    Task<List<string>> GetOtherExamUsagesAsync(int outcomeId, int exceptExamId, int userId, UserRole role);

    /// <summary>Çıktıyı ve tüm sınavlardaki ilişkilerini siler.</summary>
    Task<OutcomeOperationResult> DeleteOutcomeAsync(int outcomeId, int userId, UserRole role);

    // --- Bölüm C: çıktı ↔ soru ilişkilendirmesi (sınav seviyesi) ---
    Task<OutcomeMatrixState> GetMatrixAsync(int examId, int userId, UserRole role);

    /// <summary>Sınavın tüm ilişkilerini verilenlerle değiştirir (soru no = A kitapçığı).</summary>
    Task<OutcomeOperationResult> SaveMatrixAsync(int examId, IEnumerable<(int OutcomeId, int QuestionNo)> links, int userId, UserRole role);

    /// <summary>Görev 27: ilişkileri rol, ağırlık ve gerekçeyle kaydeder (soru başına toplam %100, en fazla bir birincil).</summary>
    Task<OutcomeOperationResult> SaveLinksAsync(int examId, IReadOnlyList<OutcomeLink> links, int userId, UserRole role);

    /// <summary>Sınavı "Tamamlandı" yapar (kitapçık eşleştirmesi gerekiyorsa kaydedilmiş olmalı).</summary>
    Task<OutcomeOperationResult> CompleteExamAsync(int examId, int userId, UserRole role);

    /// <summary>
    /// Her çıktının başarı oranı (kayıtlı puanlar, kitapçık eşleştirmesi ve soru–çıktı ağırlıkları dikkate alınır; hesap
    /// <see cref="OutcomeAnalysis"/>). thresholdPercent: geçici eşik (sınav analiz sayfası); null → dönemin Notlandırma Kuralları eşiği.
    /// </summary>
    Task<List<OutcomeSuccess>?> GetOutcomeSuccessAsync(int examId, int userId, UserRole role, int? thresholdPercent = null);
}
