namespace Sds.Web.Services;

/// <summary>Ekrandaki renk kodu (Renk Kodları açıklamasıyla aynı).</summary>
public enum MatchDisplayStatus
{
    /// <summary>Yeşil: numara birebir aynı, otomatik eşleşti.</summary>
    Auto,
    /// <summary>Sarı/turuncu: ilk veya son hane farklı, sistem önerdi.</summary>
    Suggested,
    /// <summary>Mavi: öğretim üyesi elle eşleştirdi.</summary>
    Manual,
    /// <summary>Henüz eşleştirilmedi veya göz ardı edilmedi.</summary>
    Unprocessed,
    /// <summary>Kırmızı: göz ardı edildi, puanlanmaz.</summary>
    Ignored,
    /// <summary>Gri: listede var, optikte yok (sınava girmedi).</summary>
    Absent
}

public record PendingMatch(MatchRow Optik, AbsentStudent Student);

/// <summary>Tüm kayıtlar tablosunun bir satırı. Pending = henüz kaydedilmemiş karar.</summary>
public record MatchOverviewRow(
    string? OptikNo, string? OptikName, string? ListNo, string? ListName, MatchDisplayStatus Status, bool Pending);

/// <summary>
/// Adım 3'teki manuel kararların taslağı (veritabanı yok). Kayıtlı durumu (MatchingState) değiştirmez;
/// bekleyen eşleştirmeleri ve göz ardı kararlarını tutar. İleri basılınca ToDecisions() kaydedilir.
/// </summary>
public class MatchingDraft
{
    private readonly MatchingState _state;
    private readonly List<PendingMatch> _pending = [];
    // Göz ardı edilecek satırlar (kayıtlı durumda göz ardı edilmemiş)
    private readonly HashSet<int> _ignore = [];
    // Kayıtlı durumda göz ardı edilmiş, geri alınacak satırlar
    private readonly HashSet<int> _unignore = [];

    public MatchingDraft(MatchingState state) => _state = state;

    public IReadOnlyList<PendingMatch> PendingMatches => _pending;

    /// <summary>Eşleşmemiş optik satırları (öneriler, eşleşenler ve göz ardı edilenler hariç).</summary>
    public List<MatchRow> UnmatchedOptik => _state.Rows
        .Where(r => (r.Status is MatchRowStatus.Unmatched or MatchRowStatus.Ignored)
                    && !IsIgnored(r) && !IsPending(r.OptikRecordId))
        .ToList();

    public List<MatchRow> IgnoredRows => _state.Rows.Where(IsIgnored).ToList();

    /// <summary>Eşleşmemiş öğrenciler = şu anki kararlarla "Girmedi" sayılacak öğrenciler.</summary>
    public List<AbsentStudent> UnmatchedStudents => _state.Absent
        .Where(s => _pending.All(p => p.Student.StudentNumber != s.StudentNumber))
        .ToList();

    public int SuggestedCount => _state.SuggestedCount;

    /// <summary>Her optik satırı eşleşti veya göz ardı edildi; onay bekleyen öneri yok.</summary>
    public bool AllProcessed => _state.Rows.Count > 0 && SuggestedCount == 0 && UnmatchedOptik.Count == 0;

    public bool HasChanges => _pending.Count > 0 || _ignore.Count > 0 || _unignore.Count > 0;

    /// <summary>Bir optik satırını bir öğrenciyle eşleştirir; ikisinden biri zaten kullanılmışsa false.</summary>
    public bool Match(int optikRecordId, string studentNumber)
    {
        var row = UnmatchedOptik.FirstOrDefault(r => r.OptikRecordId == optikRecordId);
        var student = UnmatchedStudents.FirstOrDefault(s => s.StudentNumber == studentNumber);
        if (row is null || student is null) return false;
        _pending.Add(new PendingMatch(row, student));
        return true;
    }

    public bool UndoMatch(int optikRecordId) =>
        _pending.RemoveAll(p => p.Optik.OptikRecordId == optikRecordId) > 0;

    /// <summary>Eşleşmemiş satırları göz ardı eder; göz ardı edilen satır sayısını döndürür.</summary>
    public int Ignore(IEnumerable<int> optikRecordIds)
    {
        var unmatched = UnmatchedOptik.ToDictionary(r => r.OptikRecordId);
        var count = 0;
        foreach (var id in optikRecordIds.Distinct())
        {
            if (!unmatched.TryGetValue(id, out var row)) continue;
            // Kayıtlıda zaten göz ardıysa sadece "geri al" kararı silinir
            if (row.Status == MatchRowStatus.Ignored) _unignore.Remove(id);
            else _ignore.Add(id);
            count++;
        }
        return count;
    }

    public bool Unignore(int optikRecordId)
    {
        if (_ignore.Remove(optikRecordId)) return true;
        var row = _state.Rows.FirstOrDefault(r => r.OptikRecordId == optikRecordId);
        return row is { Status: MatchRowStatus.Ignored } && _unignore.Add(optikRecordId);
    }

    public ManualDecisions ToDecisions() => new(
        _pending.Select(p => new ManualMatchPair(p.Optik.OptikRecordId, p.Student.StudentNumber)).ToList(),
        _ignore.ToList(),
        _unignore.ToList());

    /// <summary>Kayıtlı durum yeniden yüklenince (ör. öneri kabul edilince) geçerli kararları korur.</summary>
    public MatchingDraft Rebase(MatchingState state)
    {
        var draft = new MatchingDraft(state);
        foreach (var id in _unignore) draft.Unignore(id);
        foreach (var p in _pending) draft.Match(p.Optik.OptikRecordId, p.Student.StudentNumber);
        draft.Ignore(_ignore);
        return draft;
    }

    /// <summary>Tüm optik satırları + girmeyen öğrenciler, renk koduyla.</summary>
    public List<MatchOverviewRow> Overview()
    {
        var rows = _state.Rows.Select(r =>
        {
            var pending = _pending.FirstOrDefault(p => p.Optik.OptikRecordId == r.OptikRecordId);
            if (pending is not null)
                return new MatchOverviewRow(r.OptikNo, r.OptikName, pending.Student.StudentNumber,
                    pending.Student.FullName, MatchDisplayStatus.Manual, true);
            if (IsIgnored(r))
                return new MatchOverviewRow(r.OptikNo, r.OptikName, null, null, MatchDisplayStatus.Ignored,
                    _ignore.Contains(r.OptikRecordId));
            var status = r.Status switch
            {
                MatchRowStatus.Suggested => MatchDisplayStatus.Suggested,
                MatchRowStatus.Matched => r.Method switch
                {
                    Data.Entities.MatchMethod.Manual => MatchDisplayStatus.Manual,
                    Data.Entities.MatchMethod.Suggested => MatchDisplayStatus.Suggested,
                    _ => MatchDisplayStatus.Auto
                },
                _ => MatchDisplayStatus.Unprocessed
            };
            return new MatchOverviewRow(r.OptikNo, r.OptikName, r.ListNo, r.ListName, status,
                _unignore.Contains(r.OptikRecordId));
        }).ToList();

        rows.AddRange(UnmatchedStudents.Select(s =>
            new MatchOverviewRow(null, null, s.StudentNumber, s.FullName, MatchDisplayStatus.Absent, false)));
        return rows;
    }

    private bool IsPending(int optikRecordId) => _pending.Any(p => p.Optik.OptikRecordId == optikRecordId);

    private bool IsIgnored(MatchRow row) =>
        _ignore.Contains(row.OptikRecordId)
        || (row.Status == MatchRowStatus.Ignored && !_unignore.Contains(row.OptikRecordId));
}
