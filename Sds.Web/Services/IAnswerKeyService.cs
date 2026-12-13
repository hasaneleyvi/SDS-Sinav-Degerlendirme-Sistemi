using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Cevap anahtarı ayarları. Görev 37 (Madde 17): QuestionCount = Adım 2'de düzenlenen soru sayısı (null = değişmez);
/// 1 ile optik şablonun cevap alanı uzunluğu arasında.
/// </summary>
public record AnswerKeySettings(decimal MaxScore, int BookletCount, bool DynamicScoring, bool AllowMultipleCorrect, int? QuestionCount = null);

/// <summary>Anahtardaki bir soru. IsCancelled: iptal edilen soru (bu kitapçıktaki numarasıyla).</summary>
public record AnswerKeyQuestion(int QuestionNo, string CorrectAnswers, decimal Points, bool IsCancelled = false);

/// <summary>Kitapçığın yapay zekâ durumu (Görev 26). Corrections: "S14 AI: D → Öğretim elemanı: C".</summary>
public record AiBookletSummary(bool Approved, string? Model, List<string> Corrections);

/// <summary>"Optikten seç" listesindeki bir satır.</summary>
public record OptikLineOption(int LineNumber, bool IsKeyLine, string Label, string Booklet, string Answers);

public class AnswerKeyState
{
    public ExamFileStatus Status { get; init; }
    public AnswerKeySettings Settings { get; init; } = new(100, 1, true, false);
    /// <summary>Sınavın soru sayısı. Görev 37: varsayılan = anahtar satırındaki son dolu cevaba kadar; Adım 2'de değiştirilebilir.</summary>
    public int QuestionCount { get; init; }
    /// <summary>Görev 37 (Madde 17): optik şablonun okuyabildiği en fazla soru (cevap alanı uzunluğu).</summary>
    public int MaxQuestionCount { get; init; }
    public List<string> SavedBooklets { get; init; } = [];
    /// <summary>İptal edilen soru varsa kullanılan yöntem.</summary>
    public CancelMethod CancelMethod { get; init; }
    public Dictionary<string, List<AnswerKeyQuestion>> Keys { get; init; } = [];
    public List<OptikLineOption> OptikLines { get; init; } = [];
    /// <summary>Görev 26: yapay zekâ önerisi olan kitapçıklar (taslak veya onaylı).</summary>
    public Dictionary<string, AiBookletSummary> AiBooklets { get; init; } = [];
}

public class SaveBookletResult
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    /// <summary>Tamamlanmış sınavda puanlar yeni anahtarla yeniden hesaplandı.</summary>
    public bool Rescored { get; init; }
    /// <summary>Tamamlanmış sınavda nihai puanı değişen öğrenci sayısı (not geçmişine yazıldı).</summary>
    public int ChangedStudents { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
}

public interface IAnswerKeyService
{
    Task<AnswerKeyState> GetStateAsync(int examId, int userId, UserRole role);

    /// <summary>
    /// Bir kitapçığın anahtarını kaydeder. answers: soru sırasıyla doğru şıklar ("C", "AC").
    /// points: DynamicScoring kapalıyken kullanıcının puanları; açıkken yok sayılır.
    /// </summary>
    Task<SaveBookletResult> SaveBookletAsync(
        int examId, AnswerKeySettings settings, string booklet,
        IReadOnlyList<string> answers, IReadOnlyList<decimal>? points, int userId, UserRole role, string? reason = null, string? method = null);

    /// <summary>
    /// Henüz kitapçık kaydedilmemişken ayarları (maks. puan, kitapçık sayısı, dinamik puan, çoklu doğru)
    /// hemen kaydeder; böylece adım yeniden açılınca kullanıcının seçimi kaybolmaz.
    /// </summary>
    Task<SaveBookletResult> SaveSettingsAsync(int examId, AnswerKeySettings settings, int userId, UserRole role);

    /// <summary>Tüm kitapçık anahtarlarını siler.</summary>
    Task<SaveBookletResult> ResetAsync(int examId, int userId, UserRole role);
}
