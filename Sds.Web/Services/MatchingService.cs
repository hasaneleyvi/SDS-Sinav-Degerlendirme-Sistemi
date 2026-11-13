using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class MatchingService(AppDbContext db, IExamService examService, IScoringService scoring,
    IGradeHistoryService? history = null) : IMatchingService
{
    // Not geçmişi (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IGradeHistoryService _history = history ?? new GradeHistoryService(db, examService);

    /// <summary>
    /// Optik satırlarını sınıf listesiyle eşleştirir (veritabanı yok).
    /// 1) Birebir aynı numara → Exact. 2) Aynı uzunlukta, sadece ilk VEYA sadece son hanesi farklı
    /// tek bir boş öğrenci varsa → Suggested. Aynı numara ikinci kez geçerse eşleştirilmez.
    /// </summary>
    public static AutoMatchResult AutoMatch(IReadOnlyList<MatchInputRow> rows, IReadOnlyCollection<string> listNumbers)
    {
        var duplicates = FindDuplicateIds(rows);
        var free = new HashSet<string>(listNumbers);
        var matches = new List<AutoMatch>();
        var pending = new List<MatchInputRow>();

        foreach (var row in rows.Where(r => !r.IsIgnored && !duplicates.Contains(r.OptikRecordId)))
        {
            var number = row.StudentNo.Trim();
            if (free.Remove(number))
                matches.Add(new AutoMatch(row.OptikRecordId, number, MatchMethod.Exact));
            else
                pending.Add(row);
        }

        // Öneriler, tüm birebir eşleşmeler bittikten sonra kalan öğrenciler arasından aranır
        foreach (var row in pending)
        {
            var number = row.StudentNo.Trim();
            var candidates = free.Where(s => IsOneEndDigitOff(number, s)).Take(2).ToList();
            if (candidates.Count != 1) continue;
            free.Remove(candidates[0]);
            matches.Add(new AutoMatch(row.OptikRecordId, candidates[0], MatchMethod.Suggested));
        }

        return new AutoMatchResult(matches, duplicates);
    }

    /// <summary>Daha önceki bir satırla aynı numaraya sahip satırlar (ilk geçen hariç).</summary>
    public static HashSet<int> FindDuplicateIds(IReadOnlyList<MatchInputRow> rows)
    {
        var seen = new HashSet<string>();
        return rows
            .Where(r => r.StudentNo.Trim().Length > 0 && !seen.Add(r.StudentNo.Trim()))
            .Select(r => r.OptikRecordId)
            .ToHashSet();
    }

    // Sadece ilk hane veya sadece son hane farklı mı? (ortadaki farklar öneri sayılmaz)
    private static bool IsOneEndDigitOff(string optik, string listed)
    {
        if (optik.Length < 2 || optik.Length != listed.Length || optik == listed) return false;
        var firstOnly = optik[0] != listed[0] && optik[1..] == listed[1..];
        var lastOnly = optik[^1] != listed[^1] && optik[..^1] == listed[..^1];
        return firstOnly || lastOnly;
    }

    public async Task<MatchingState> GetStateAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new MatchingState { Status = ExamFileService.MapStatus(access.Status) };

        var records = await db.OptikRecords.AsNoTracking()
            .Where(r => r.ExamId == examId && !r.IsKeyLine)
            .OrderBy(r => r.LineNumber)
            .ToListAsync();
        var students = await db.ClassListEntries.AsNoTracking()
            .Where(c => c.ExamId == examId)
            .OrderBy(c => c.StudentNumber)
            .ToListAsync();
        var inputs = records.Select(r => new MatchInputRow(r.Id, r.StudentNoRaw, r.IsIgnored)).ToList();

        var matches = await db.StudentMatches.AsNoTracking().Where(m => m.ExamId == examId).ToListAsync();
        if (matches.Count == 0 && records.Count > 0 && !access.Course!.IsReadOnly)
        {
            // İlk açılış: otomatik eşleştirme sonucu kaydedilir, F5'te aynısı yüklenir (kapalı dönemde hiçbir şey yazılmaz)
            var auto = AutoMatch(inputs, students.Select(s => s.StudentNumber).ToList());
            matches = auto.Matches.Select(m => new StudentMatch
            {
                ExamId = examId,
                OptikRecordId = m.OptikRecordId,
                StudentNumber = m.StudentNumber,
                Method = m.Method,
                Confirmed = m.Method == MatchMethod.Exact
            }).ToList();
            db.StudentMatches.AddRange(matches);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }

        var duplicates = FindDuplicateIds(inputs);
        var byRecord = matches.ToDictionary(m => m.OptikRecordId);
        var names = students.ToDictionary(s => s.StudentNumber, s => s.FullName);

        var rows = records.Select(r =>
        {
            byRecord.TryGetValue(r.Id, out var match);
            var status = r.IsIgnored ? MatchRowStatus.Ignored
                : match is null ? MatchRowStatus.Unmatched
                : match.Confirmed ? MatchRowStatus.Matched
                : MatchRowStatus.Suggested;
            var listNo = status is MatchRowStatus.Matched or MatchRowStatus.Suggested ? match!.StudentNumber : null;
            return new MatchRow(r.Id, r.LineNumber, r.StudentNoRaw, r.Name,
                listNo, listNo is null ? null : names.GetValueOrDefault(listNo), status, duplicates.Contains(r.Id),
                listNo is null ? null : match!.Method);
        }).ToList();

        // Eşleşmesi (veya bekleyen önerisi) olmayan liste öğrencisi sınava girmemiştir
        var taken = matches.Select(m => m.StudentNumber).ToHashSet();
        var absent = students
            .Where(s => !taken.Contains(s.StudentNumber))
            .Select(s => new AbsentStudent(s.StudentNumber, s.FullName))
            .ToList();

        return new MatchingState { Status = ExamFileStatus.Ok, Rows = rows, Absent = absent };
    }

    public async Task<ExamFileStatus> AcceptSuggestionsAsync(
        int examId, IReadOnlyCollection<int>? optikRecordIds, int userId, UserRole role, string? reason = null)
    {
        var status = await CheckAccessAsync(examId, userId, role);
        if (status != ExamFileStatus.Ok) return status;
        // Tamamlanmış sınavda eşleştirme değişikliği toplu yeniden puanlamadır: gerekçe zorunlu
        var scope = await _history.BeginAsync(examId, reason);
        if (scope.Error is not null) return ExamFileStatus.Invalid;

        var query = db.StudentMatches.Where(m => m.ExamId == examId && !m.Confirmed);
        if (optikRecordIds is not null)
            query = query.Where(m => optikRecordIds.Contains(m.OptikRecordId));
        await query.ExecuteUpdateAsync(s => s.SetProperty(m => m.Confirmed, true));
        await ScoresChangedAsync(examId, userId, role, scope);
        return ExamFileStatus.Ok;
    }

    public async Task<ExamFileStatus> RejectSuggestionAsync(int examId, int optikRecordId, int userId, UserRole role, string? reason = null)
    {
        var status = await CheckAccessAsync(examId, userId, role);
        if (status != ExamFileStatus.Ok) return status;
        // Tamamlanmış sınavda eşleştirme değişikliği toplu yeniden puanlamadır: gerekçe zorunlu
        var scope = await _history.BeginAsync(examId, reason);
        if (scope.Error is not null) return ExamFileStatus.Invalid;

        await db.StudentMatches
            .Where(m => m.ExamId == examId && m.OptikRecordId == optikRecordId && !m.Confirmed)
            .ExecuteDeleteAsync();
        await ScoresChangedAsync(examId, userId, role, scope);
        return ExamFileStatus.Ok;
    }

    public async Task<ExamFileStatus> SetIgnoredAsync(int examId, int optikRecordId, bool ignored, int userId, UserRole role, string? reason = null)
    {
        var status = await CheckAccessAsync(examId, userId, role);
        if (status != ExamFileStatus.Ok) return status;
        // Tamamlanmış sınavda eşleştirme değişikliği toplu yeniden puanlamadır: gerekçe zorunlu
        var scope = await _history.BeginAsync(examId, reason);
        if (scope.Error is not null) return ExamFileStatus.Invalid;

        // Sadece eşleşmesi olmayan öğrenci satırı göz ardı edilebilir
        if (await db.StudentMatches.AnyAsync(m => m.ExamId == examId && m.OptikRecordId == optikRecordId))
            return ExamFileStatus.Invalid;
        var updated = await db.OptikRecords
            .Where(r => r.ExamId == examId && r.Id == optikRecordId && !r.IsKeyLine)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.IsIgnored, ignored));
        if (updated == 0) return ExamFileStatus.NotFound;
        await ScoresChangedAsync(examId, userId, role, scope);
        return ExamFileStatus.Ok;
    }

    public async Task<ExamFileStatus> SaveDecisionsAsync(int examId, ManualDecisions decisions, int userId, UserRole role, string? reason = null)
    {
        var status = await CheckAccessAsync(examId, userId, role);
        if (status != ExamFileStatus.Ok) return status;
        if (decisions.IsEmpty) return ExamFileStatus.Ok;
        var scope = await _history.BeginAsync(examId, reason);
        if (scope.Error is not null) return ExamFileStatus.Invalid;

        var records = await db.OptikRecords
            .Where(r => r.ExamId == examId && !r.IsKeyLine)
            .ToDictionaryAsync(r => r.Id);
        var listNumbers = (await db.ClassListEntries.Where(c => c.ExamId == examId)
            .Select(c => c.StudentNumber).ToListAsync()).ToHashSet();
        var matches = await db.StudentMatches.Where(m => m.ExamId == examId).ToListAsync();
        var matchedRecords = matches.Select(m => m.OptikRecordId).ToHashSet();
        var takenStudents = matches.Select(m => m.StudentNumber).ToHashSet();

        // Ekrandaki veri eskimiş olabilir: her karar sunucuda yeniden doğrulanır
        if (!IsValid(decisions, records, listNumbers, matchedRecords, takenStudents))
            return ExamFileStatus.Invalid;

        foreach (var id in decisions.UnignoreIds) records[id].IsIgnored = false;
        foreach (var id in decisions.IgnoreIds) records[id].IsIgnored = true;
        db.StudentMatches.AddRange(decisions.Matches.Select(m => new StudentMatch
        {
            ExamId = examId,
            OptikRecordId = m.OptikRecordId,
            StudentNumber = m.StudentNumber,
            Method = MatchMethod.Manual,
            Confirmed = true
        }));
        await db.SaveChangesAsync();   // tek SaveChanges = tek işlem: hepsi kaydedilir ya da hiçbiri
        await ScoresChangedAsync(examId, userId, role, scope);
        return ExamFileStatus.Ok;
    }

    private static bool IsValid(ManualDecisions d, Dictionary<int, OptikRecord> records, HashSet<string> listNumbers,
        HashSet<int> matchedRecords, HashSet<string> takenStudents)
    {
        var usedRecords = new HashSet<int>();
        var usedStudents = new HashSet<string>();
        foreach (var m in d.Matches)
        {
            // Aynı optik satırı veya aynı öğrenci iki kez eşleştirilemez
            if (!records.TryGetValue(m.OptikRecordId, out var record)
                || matchedRecords.Contains(m.OptikRecordId) || !usedRecords.Add(m.OptikRecordId)
                || !listNumbers.Contains(m.StudentNumber) || takenStudents.Contains(m.StudentNumber)
                || !usedStudents.Add(m.StudentNumber))
                return false;
            // Göz ardı edilmiş satır, ancak aynı istekte geri alınıyorsa eşleştirilebilir
            if (record.IsIgnored && !d.UnignoreIds.Contains(m.OptikRecordId)) return false;
        }
        if (d.IgnoreIds.Any(id => !records.ContainsKey(id) || matchedRecords.Contains(id) || usedRecords.Contains(id)))
            return false;
        return d.UnignoreIds.All(id => records.ContainsKey(id) && !d.IgnoreIds.Contains(id));
    }

    public async Task<ScoringResult> CompleteAsync(int examId, int userId, UserRole role)
    {
        // Kapalı dönemde eşleştirme tamamlanamaz (GetStateAsync sadece okuma yetkisi ister)
        var access = await CheckAccessAsync(examId, userId, role);
        if (access != ExamFileStatus.Ok)
            return new ScoringResult { Status = access };
        var state = await GetStateAsync(examId, userId, role);
        if (state.Status != ExamFileStatus.Ok)
            return new ScoringResult { Status = state.Status };
        if (!state.CanComplete)
            return new ScoringResult
            {
                Status = ExamFileStatus.Invalid,
                Errors = ["Bekleyen öneri veya eşleşmeyen optik satırı var."]
            };

        // Tamamlanmış sınavda puanlar her eşleştirme değişikliğinden hemen sonra (gerekçeyle) yeniden hesaplandı;
        // İleri'de tekrar puanlanmaz, böylece gerekçesiz not değişikliği oluşmaz.
        var completed = await db.Exams.AnyAsync(e => e.Id == examId && e.Status == ExamStatus.Tamamlandi);
        if (completed && await db.ExamScores.AnyAsync(s => s.ExamId == examId))
        {
            var scores = await db.ExamScores.AsNoTracking().Where(s => s.ExamId == examId).ToListAsync();
            return new ScoringResult
            {
                Status = ExamFileStatus.Ok,
                AttendedCount = scores.Count(s => s.Attended),
                AbsentCount = scores.Count(s => !s.Attended),
                WarningCount = scores.Count(s => s.Warning != null)
            };
        }

        var result = await scoring.ScoreExamAsync(examId, userId, role);
        if (!result.Ok) return result;

        var exam = await db.Exams.FirstAsync(e => e.Id == examId);
        exam.CurrentStep = Math.Max(exam.CurrentStep, 4);
        await db.SaveChangesAsync();
        return result;
    }

    private async Task<ExamFileStatus> CheckAccessAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        return ExamFileService.MapStatus(access.Status);
    }

    // Eşleşme değişince eski puanlar geçersizdir. Taslak sınavda silinir (Adım 3'te İleri ile hesaplanır);
    // tamamlanmış sınavda (düzenleme modu) hemen yeniden hesaplanır, böylece Adım 4-5 hiç puansız kalmaz.
    // ScoreAdjustment (bonus, manuel puan, proje notu) ayrı tabloda olduğu için iki durumda da korunur.
    // Tamamlanmış sınavda nihai puanı değişen her öğrenci not geçmişine yazılır (scope: işlemden önceki notlar).
    private async Task ScoresChangedAsync(int examId, int userId, UserRole role, GradeChangeScope scope)
    {
        var completed = await db.Exams.AnyAsync(e => e.Id == examId && e.Status == ExamStatus.Tamamlandi);
        if (completed)
        {
            await scoring.ScoreExamAsync(examId, userId, role);
            await _history.CompleteAsync(scope, GradeChangeKind.Matching, userId);
        }
        else
            await db.ExamScores.Where(s => s.ExamId == examId).ExecuteDeleteAsync();
    }
}
