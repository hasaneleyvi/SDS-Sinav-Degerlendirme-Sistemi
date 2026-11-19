using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Saf eşleştirme girdisi: bir optik satırı (satır sırasıyla verilir).</summary>
/// <summary>Name: optikteki ad soyad (Görev 34: tek hane farkı / okunamayan hane önerisinde karşılaştırılır).</summary>
public record MatchInputRow(int OptikRecordId, string StudentNo, bool IsIgnored = false, string Name = "");

/// <summary>Saf eşleştirme çıktısı: bir optik satırı → liste numarası.</summary>
public record AutoMatch(int OptikRecordId, string StudentNumber, MatchMethod Method);

public record AutoMatchResult(List<AutoMatch> Matches, HashSet<int> DuplicateIds);

public enum MatchRowStatus
{
    /// <summary>Yeşil: onaylı eşleşme.</summary>
    Matched,
    /// <summary>Sarı: onay bekleyen öneri.</summary>
    Suggested,
    /// <summary>Kırmızı: listede karşılığı yok.</summary>
    Unmatched,
    Ignored
}

public record MatchRow(
    int OptikRecordId, int LineNumber, string OptikNo, string OptikName,
    string? ListNo, string? ListName, MatchRowStatus Status, bool IsDuplicate, MatchMethod? Method = null,
    string? Reason = null);
// Reason: önerinin gerekçesi, örn. "8. hane okunamadı · ad soyad aynı" (Görev 34; sadece öneri satırında dolu)

public record AbsentStudent(string StudentNumber, string FullName);

public class MatchingState
{
    public ExamFileStatus Status { get; init; }
    public List<MatchRow> Rows { get; init; } = [];
    /// <summary>Listede olup optikte olmayan öğrenciler (Girmedi).</summary>
    public List<AbsentStudent> Absent { get; init; } = [];

    public int MatchedCount => Rows.Count(r => r.Status == MatchRowStatus.Matched);
    public int SuggestedCount => Rows.Count(r => r.Status == MatchRowStatus.Suggested);
    public int UnmatchedCount => Rows.Count(r => r.Status == MatchRowStatus.Unmatched);
    public int IgnoredCount => Rows.Count(r => r.Status == MatchRowStatus.Ignored);
    public int DuplicateCount => Rows.Count(r => r.IsDuplicate);

    /// <summary>İleri: bekleyen öneri yok, her satır onaylı veya göz ardı edilmiş.</summary>
    public bool CanComplete => Status == ExamFileStatus.Ok && Rows.Count > 0 && SuggestedCount == 0 && UnmatchedCount == 0;
}

/// <summary>Adım 3'te ekranda biriken kararlar; İleri basılınca birlikte kaydedilir.</summary>
public record ManualDecisions(
    IReadOnlyList<ManualMatchPair> Matches,
    IReadOnlyCollection<int> IgnoreIds,
    IReadOnlyCollection<int> UnignoreIds)
{
    public bool IsEmpty => Matches.Count == 0 && IgnoreIds.Count == 0 && UnignoreIds.Count == 0;
}

public record ManualMatchPair(int OptikRecordId, string StudentNumber);

public interface IMatchingService
{
    /// <summary>Manuel eşleştirmeleri ve göz ardı kararlarını tek seferde kaydeder (hepsi ya da hiçbiri).</summary>
    Task<ExamFileStatus> SaveDecisionsAsync(int examId, ManualDecisions decisions, int userId, UserRole role, string? reason = null);

    /// <summary>Kayıtlı eşleşmeleri getirir; hiç kayıt yoksa otomatik eşleştirmeyi çalıştırıp kaydeder.</summary>
    Task<MatchingState> GetStateAsync(int examId, int userId, UserRole role);

    /// <summary>Önerileri onaylar; optikRecordIds null ise bekleyen tüm öneriler.</summary>
    Task<ExamFileStatus> AcceptSuggestionsAsync(int examId, IReadOnlyCollection<int>? optikRecordIds, int userId, UserRole role, string? reason = null);

    /// <summary>Öneriyi siler; satır eşleşmeyen optik olur.</summary>
    Task<ExamFileStatus> RejectSuggestionAsync(int examId, int optikRecordId, int userId, UserRole role, string? reason = null);

    /// <summary>Eşleşmeyen optik satırını göz ardı eder veya geri alır.</summary>
    Task<ExamFileStatus> SetIgnoredAsync(int examId, int optikRecordId, bool ignored, int userId, UserRole role, string? reason = null);

    /// <summary>Eşleştirmeyi tamamlar: kontrol eder, puanları hesaplar, sihirbazı 4. adıma geçirir.</summary>
    Task<ScoringResult> CompleteAsync(int examId, int userId, UserRole role);
}
