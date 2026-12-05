using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Bir öğrencinin o anki not durumu (karşılaştırma için).</summary>
public record StudentGradeState(
    bool Attended, decimal? RawScore, decimal Bonus, decimal? ManualScore, decimal? ProjectScore,
    IReadOnlyDictionary<int, decimal> QuestionScores, decimal? FinalScore);

/// <summary>Sınavdaki tüm öğrencilerin not durumu (değişiklikten önce / sonra).</summary>
public class GradeSnapshot
{
    public Dictionary<string, StudentGradeState> Students { get; init; } = [];
}

/// <summary>
/// Bir not değiştiren işlemin kaydı. <see cref="IGradeHistoryService.BeginAsync"/> ile açılır, işlem kaydedildikten sonra
/// <see cref="IGradeHistoryService.CompleteAsync"/> ile kapanır. Sınav Taslak ise Tracking=false (kayıt yok, gerekçe istenmez).
/// </summary>
public class GradeChangeScope
{
    public int ExamId { get; init; }
    public bool Tracking { get; init; }
    /// <summary>Gerekçe geçersizse hata mesajı: işlem YAPILMAMALI.</summary>
    public string? Error { get; init; }
    public string Reason { get; init; } = string.Empty;
    public GradeSnapshot? Before { get; init; }
}

public record GradeHistoryRow(
    int Id, DateTime ChangedAt, string UserName, string StudentNumber, string StudentName,
    GradeField Field, int? QuestionNo, decimal? OldValue, decimal? NewValue, decimal? OldFinalScore, decimal? NewFinalScore,
    string Reason, Guid OperationGroupId, GradeChangeKind Kind, bool IsBulk, int? RevertedLogId,
    /// <summary>Geri Al butonu açık mı.</summary>
    bool CanRevert,
    /// <summary>Geri alınamıyorsa nedeni (buton ipucu).</summary>
    string? RevertBlockedReason);

public class GradeHistoryResult
{
    public ExamFileStatus Status { get; init; }
    public string ExamTitle { get; init; } = string.Empty;
    public int CourseId { get; init; }
    /// <summary>Kullanıcı geri alma yapabilir mi (sınavın eğitmeni / bölüm başkanı ve dönem açık).</summary>
    public bool CanEdit { get; init; }
    public List<GradeHistoryRow> Rows { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

public class GradeRevertResult
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>
/// Not değişikliği geçmişi (Yönerge Bölüm 3 madde 4 ve Bölüm 6) — TEK yer.
/// Kural: sınav Taslak iken yapılan otomatik girişler (anahtar, eşleştirme, ilk not girişi) "değişiklik" sayılmaz; elle yapılan
/// değişiklikler (bonus, manuel puan, proje notu, geri alma) Taslak dahil hep sayılır (Görev 33). Sınav Tamamlandı olduktan sonra yapılan HER not
/// değişikliğinde gerekçe zorunludur (sunucuda kontrol) ve öğrenci × alan başına bir satır yazılır.
/// </summary>
public interface IGradeHistoryService
{
    /// <summary>
    /// İşlemden ÖNCE çağrılır (yetki kontrolünden sonra). Sınav Tamamlandı ise gerekçeyi doğrular ve mevcut notları saklar.
    /// Görev 33 (Not 28, Yönerge §3): manual = elle yapılan not değişikliği (bonus, manuel puan, proje notu, geri alma)
    /// → Taslak dahil HER durumda gerekçe zorunlu ve değişiklik not geçmişine yazılır. Otomatik puanlama
    /// (cevap anahtarı, eşleştirme, ilk not girişi) manual=false ile eski kuralda kalır (sadece Tamamlandı'da).
    /// Dönen Error doluysa işlem yapılmamalıdır.
    /// </summary>
    Task<GradeChangeScope> BeginAsync(int examId, string? reason, bool manual = false);

    /// <summary>
    /// İşlem kaydedildikten SONRA çağrılır: önce/sonra karşılaştırılır, değişen her öğrenci için satır yazılır
    /// (değişiklik yoksa kayıt yok) ve işlem kaydına özet düşülür. Notu değişen öğrenci sayısını döner.
    /// </summary>
    Task<int> CompleteAsync(GradeChangeScope scope, GradeChangeKind kind, int userId);

    /// <summary>Sınavın not geçmişi (yeni en üstte). studentNumber verilirse sadece o öğrenci.</summary>
    Task<GradeHistoryResult> GetHistoryAsync(int examId, string? studentNumber, int userId, UserRole role);

    /// <summary>Tekil bir değişikliği geri alır (gerekçe zorunlu). Toplu işlem satırları geri alınamaz.</summary>
    Task<GradeRevertResult> RevertAsync(int logId, string? reason, int userId, UserRole role);
}

public class GradeHistoryService(AppDbContext db, IExamService examService, IAuditService? audit = null) : IGradeHistoryService
{
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    public const int MinReasonLength = 5;
    public const int MaxReasonLength = 500;
    public const string ReasonRequiredMessage = "Değişiklik gerekçesi zorunludur (en az 5 karakter).";
    public const string ChangedAgainMessage = "Bu değer sonradan tekrar değişti; geri alınamaz.";

    /// <summary>Gerekçe kuralı (arayüz ve sunucu aynı kuralı kullanır). Hata yoksa null.</summary>
    public static string? ValidateReason(string? reason)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length < MinReasonLength)
            return ReasonRequiredMessage;
        if (trimmed.Length > MaxReasonLength)
            return $"Gerekçe en fazla {MaxReasonLength} karakter olabilir.";
        return null;
    }

    /// <summary>Toplu yeniden puanlama türleri: tek gerekçe, sadece nihai puanı değişen öğrenciler, geri alma yok.</summary>
    public static bool IsBulkKind(GradeChangeKind kind) =>
        kind is GradeChangeKind.ProjectScores or GradeChangeKind.AnswerKey or GradeChangeKind.CancelledQuestions or GradeChangeKind.Matching;

    /// <summary>Tek tek geri alınabilen alanlar.</summary>
    public static bool IsRevertibleField(GradeField field) =>
        field is GradeField.Bonus or GradeField.ManualScore or GradeField.QuestionScore;

    public static string FieldName(GradeField field, int? questionNo = null) => field switch
    {
        GradeField.Bonus => "Bonus",
        GradeField.ManualScore => "Manuel puan",
        GradeField.ProjectScore => "Proje notu",
        GradeField.QuestionScore => $"Soru {questionNo} puanı",
        GradeField.RawScore => "Ham puan",
        _ => field.ToString()
    };

    public static string KindName(GradeChangeKind kind) => kind switch
    {
        GradeChangeKind.Bonus => "bonus",
        GradeChangeKind.ManualScore => "manuel puan (itiraz)",
        GradeChangeKind.ProjectScores => "proje notları",
        GradeChangeKind.OpenEndedGrades => "soru puanları",
        GradeChangeKind.AnswerKey => "cevap anahtarı",
        GradeChangeKind.CancelledQuestions => "iptal edilen sorular",
        GradeChangeKind.Matching => "veri eşleştirme",
        GradeChangeKind.Revert => "geri alma",
        _ => kind.ToString()
    };

    // ---------- Kayıt ----------

    public async Task<GradeChangeScope> BeginAsync(int examId, string? reason, bool manual = false)
    {
        var completed = manual
            || await db.Exams.AsNoTracking().AnyAsync(e => e.Id == examId && e.Status == ExamStatus.Tamamlandi);
        if (!completed)
            return new GradeChangeScope { ExamId = examId, Tracking = false };
        if (ValidateReason(reason) is string error)
            return new GradeChangeScope { ExamId = examId, Tracking = true, Error = error };
        return new GradeChangeScope
        {
            ExamId = examId,
            Tracking = true,
            Reason = reason!.Trim(),
            Before = await SnapshotAsync(examId)
        };
    }

    public async Task<int> CompleteAsync(GradeChangeScope scope, GradeChangeKind kind, int userId)
    {
        if (!scope.Tracking || scope.Before is null || scope.Error is not null)
            return 0;

        var logs = Diff(scope.Before, await SnapshotAsync(scope.ExamId), kind);
        var changedStudents = logs.Select(l => l.StudentNumber).Distinct().Count();
        var (label, department) = await _audit.DescribeExamAsync(scope.ExamId);

        if (logs.Count > 0)
        {
            var userName = await UserNameAsync(userId);
            var group = Guid.NewGuid();
            var now = DateTime.UtcNow;
            foreach (var log in logs)
            {
                log.ExamId = scope.ExamId;
                log.UserId = userId;
                log.UserName = userName;
                log.ChangedAt = now;
                log.Reason = scope.Reason;
                log.OperationGroupId = group;
                log.Kind = kind;
                log.IsBulk = IsBulkKind(kind);
            }
            db.GradeChangeLogs.AddRange(logs);
            await db.SaveChangesAsync();
            await _audit.LogAsync(AuditAction.GradeChanged, userId,
                $"{label}: {changedStudents} öğrencinin notu değişti ({KindName(kind)}). Gerekçe: {scope.Reason}",
                AuditTargets.Exam, scope.ExamId, department);
        }
        else if (IsBulkKind(kind))
        {
            // Toplu düzenleme (ör. cevap anahtarı) notu değiştirmese de sınav düzenlemesi olarak kaydedilir
            await _audit.LogAsync(AuditAction.ExamEdited, userId,
                $"Sınav düzenlendi: {label} — {KindName(kind)} değişti; hiçbir öğrencinin notu değişmedi. Gerekçe: {scope.Reason}",
                AuditTargets.Exam, scope.ExamId, department);
        }
        return changedStudents;
    }

    /// <summary>Sınavdaki tüm öğrencilerin not durumu; nihai puan ScoreRow.DisplayScore ile aynı formülle.</summary>
    public async Task<GradeSnapshot> SnapshotAsync(int examId)
    {
        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        var project = ScoringService.GetProjectWeights(exam);
        var students = await db.ClassListEntries.AsNoTracking().Where(c => c.ExamId == examId).Select(c => c.StudentNumber).ToListAsync();
        var scores = await db.ExamScores.AsNoTracking().Where(s => s.ExamId == examId).ToDictionaryAsync(s => s.StudentNumber);
        var adjustments = await db.ScoreAdjustments.AsNoTracking().Where(a => a.ExamId == examId).ToDictionaryAsync(a => a.StudentNumber);
        var questions = (await db.QuestionScores.AsNoTracking().Where(q => q.ExamId == examId).ToListAsync())
            .GroupBy(q => q.StudentNumber)
            .ToDictionary(g => g.Key, g => (IReadOnlyDictionary<int, decimal>)g.ToDictionary(q => q.QuestionNo, q => q.Points));

        var snapshot = new GradeSnapshot();
        foreach (var number in students.Distinct())
        {
            scores.TryGetValue(number, out var s);
            adjustments.TryGetValue(number, out var a);
            var attended = s?.Attended ?? false;
            var final = ScoringService.CalculateAdjustedScore(attended, s?.RawScore, a?.Bonus ?? 0, a?.ManualScore,
                exam.MaxScore, project, a?.ProjectScore);
            snapshot.Students[number] = new StudentGradeState(attended, attended ? s?.RawScore : null, a?.Bonus ?? 0,
                a?.ManualScore, a?.ProjectScore, questions.GetValueOrDefault(number) ?? new Dictionary<int, decimal>(), final);
        }
        return snapshot;
    }

    /// <summary>
    /// Önce/sonra karşılaştırması (veritabanı yok). Tekil işlemde değişen her alan için bir satır; toplu işlemde
    /// sadece nihai puanı değişen öğrenciler (alan değişmediyse ham puan / proje notu satırı).
    /// </summary>
    public static List<GradeChangeLog> Diff(GradeSnapshot before, GradeSnapshot after, GradeChangeKind kind)
    {
        var result = new List<GradeChangeLog>();
        var bulk = IsBulkKind(kind);
        foreach (var number in before.Students.Keys.Union(after.Students.Keys).Order(StringComparer.Ordinal))
        {
            var b = before.Students.GetValueOrDefault(number);
            var a = after.Students.GetValueOrDefault(number);
            if (b is null || a is null)
                continue;   // sınıf listesi tamamlanmış sınavda değişmez

            var rows = new List<GradeChangeLog>();
            void Add(GradeField field, decimal? oldValue, decimal? newValue, int? questionNo = null) =>
                rows.Add(new GradeChangeLog
                {
                    StudentNumber = number, Field = field, QuestionNo = questionNo, OldValue = oldValue, NewValue = newValue,
                    OldFinalScore = b.FinalScore, NewFinalScore = a.FinalScore
                });

            if (b.Bonus != a.Bonus) Add(GradeField.Bonus, b.Bonus, a.Bonus);
            if (b.ManualScore != a.ManualScore) Add(GradeField.ManualScore, b.ManualScore, a.ManualScore);
            if (b.ProjectScore != a.ProjectScore) Add(GradeField.ProjectScore, b.ProjectScore, a.ProjectScore);

            var questionRows = 0;
            if (b.Attended && a.Attended)
            {
                foreach (var q in b.QuestionScores.Keys.Union(a.QuestionScores.Keys).Order())
                {
                    decimal? oldPoints = b.QuestionScores.TryGetValue(q, out var o) ? o : null;
                    decimal? newPoints = a.QuestionScores.TryGetValue(q, out var n) ? n : null;
                    if (oldPoints != newPoints)
                    {
                        Add(GradeField.QuestionScore, oldPoints, newPoints, q);
                        questionRows++;
                    }
                }
            }
            // Ham puan satırı: soru puanlarından türemediyse (girdi/girmedi değişimi, yeniden puanlama)
            if (questionRows == 0 && (b.Attended != a.Attended || b.RawScore != a.RawScore))
                Add(GradeField.RawScore, b.RawScore, a.RawScore);

            if (bulk)
            {
                if (b.FinalScore == a.FinalScore)
                    continue;
                if (rows.Count == 0)   // örn. sadece proje oranı değişti
                    Add(kind == GradeChangeKind.ProjectScores ? GradeField.ProjectScore : GradeField.RawScore,
                        kind == GradeChangeKind.ProjectScores ? b.ProjectScore : b.RawScore,
                        kind == GradeChangeKind.ProjectScores ? a.ProjectScore : a.RawScore);
            }
            result.AddRange(rows);
        }
        return result;
    }

    // ---------- Görüntüleme ----------

    /// <summary>
    /// Not geçmişini görme: sınavın sorumlu ve yardımcı eğitmenleri, bölüm başkanı (kendi bölümü) ve Dekanlık (tüm sınavlar,
    /// sadece görüntüleme). Diğer herkese Forbidden.
    /// </summary>
    public async Task<GradeHistoryResult> GetHistoryAsync(int examId, string? studentNumber, int userId, UserRole role)
    {
        var exam = await db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == examId);
        if (exam is null)
            return new GradeHistoryResult { Status = ExamFileStatus.NotFound };

        var canEdit = false;
        // Görev 31 (Not 15): Dekanlık hesabı eğitmeni olduğu derste öğretim elemanı gibidir (geri alma dahil)
        var ownAccess = role == UserRole.Admin ? await examService.GetExamForUserAsync(examId, userId, role) : null;
        if (ownAccess is { Status: CourseAccessStatus.Allowed })
            canEdit = CourseService.CanEdit(ownAccess.Course!);
        else if (role == UserRole.Admin)
        {
            // Görev 36: Dekanlık sadece kendi fakültesinin sınavlarının geçmişini görür
            var facultyId = await db.Exams.AsNoTracking().Where(e => e.Id == examId).Select(e => (int?)e.Course.Department.FacultyId).FirstOrDefaultAsync();
            if (!(await FacultyScope.DeanAsync(db, userId, role)).Includes(facultyId))
                return new GradeHistoryResult { Status = ExamFileStatus.Forbidden };
        }
        else
        {
            var access = await examService.GetExamForUserAsync(examId, userId, role);
            if (access.Status != CourseAccessStatus.Allowed)
                return new GradeHistoryResult { Status = ExamFileService.MapStatus(access.Status) };
            // Geri Al sadece dersin eğitmenine ve açık dönemde (bölüm başkanı başkasının dersinde sadece görür)
            canEdit = CourseService.CanEdit(access.Course!);
        }

        var query = db.GradeChangeLogs.AsNoTracking().Where(l => l.ExamId == examId);
        if (studentNumber is not null)
            query = query.Where(l => l.StudentNumber == studentNumber);
        var logs = await query.OrderByDescending(l => l.ChangedAt).ThenByDescending(l => l.Id).ToListAsync();

        var names = await db.ClassListEntries.AsNoTracking().Where(c => c.ExamId == examId)
            .ToDictionaryAsync(c => c.StudentNumber, c => c.FullName);
        var reverted = await db.GradeChangeLogs.AsNoTracking()
            .Where(l => l.ExamId == examId && l.RevertedLogId != null)
            .Select(l => l.RevertedLogId!.Value)
            .ToListAsync();
        var revertedSet = reverted.ToHashSet();
        var current = logs.Count > 0 ? await SnapshotAsync(examId) : new GradeSnapshot();
        var (label, _) = await _audit.DescribeExamAsync(examId);

        var rows = logs.Select(l =>
        {
            var blocked = canEdit ? RevertBlockedReason(l, revertedSet, current) : "Geri alma yetkiniz yok veya dönem kapalı.";
            return new GradeHistoryRow(l.Id, l.ChangedAt, l.UserName, l.StudentNumber, names.GetValueOrDefault(l.StudentNumber) ?? "-",
                l.Field, l.QuestionNo, l.OldValue, l.NewValue, l.OldFinalScore, l.NewFinalScore, l.Reason, l.OperationGroupId,
                l.Kind, l.IsBulk, l.RevertedLogId, blocked is null, blocked);
        }).ToList();

        return new GradeHistoryResult { Status = ExamFileStatus.Ok, ExamTitle = label, CourseId = exam.CourseId, CanEdit = canEdit, Rows = rows };
    }

    /// <summary>Satır neden geri alınamaz? Geri alınabiliyorsa null.</summary>
    private static string? RevertBlockedReason(GradeChangeLog log, HashSet<int> reverted, GradeSnapshot current)
    {
        if (log.IsBulk || !IsRevertibleField(log.Field))
            return "Toplu yeniden puanlama satırları tek tek geri alınamaz; Sınavı Düzenle ile tekrar değiştirin.";
        if (log.RevertedLogId is not null)
            return "Geri alma kaydı geri alınamaz.";
        if (reverted.Contains(log.Id))
            return "Bu değişiklik zaten geri alındı.";
        if (!current.Students.TryGetValue(log.StudentNumber, out var state) || !state.Attended)
            return "Öğrenci artık sınava girmiş görünmüyor.";
        return CurrentValue(state, log) == log.NewValue ? null : ChangedAgainMessage;
    }

    private static decimal? CurrentValue(StudentGradeState state, GradeChangeLog log) => log.Field switch
    {
        GradeField.Bonus => state.Bonus,
        GradeField.ManualScore => state.ManualScore,
        GradeField.QuestionScore => state.QuestionScores.TryGetValue(log.QuestionNo ?? 0, out var p) ? p : null,
        _ => null
    };

    // ---------- Geri alma ----------

    public async Task<GradeRevertResult> RevertAsync(int logId, string? reason, int userId, UserRole role)
    {
        var log = await db.GradeChangeLogs.AsNoTracking().FirstOrDefaultAsync(l => l.Id == logId);
        if (log is null)
            return Fail(ExamFileStatus.NotFound);

        // Değişiklik yetkisi + kapalı dönem (Dekanlık ders işlemi yapmaz → Forbidden)
        var access = await examService.GetExamForEditAsync(log.ExamId, userId, role);
        if (access.Status == CourseAccessStatus.TermClosed)
            return Fail(ExamFileStatus.Forbidden, TermClosedText.Message);
        if (access.Status != CourseAccessStatus.Allowed)
            return Fail(ExamFileService.MapStatus(access.Status));

        var current = await SnapshotAsync(log.ExamId);
        var reverted = (await db.GradeChangeLogs.AsNoTracking()
                .Where(l => l.ExamId == log.ExamId && l.RevertedLogId != null)
                .Select(l => l.RevertedLogId!.Value).ToListAsync())
            .ToHashSet();
        if (RevertBlockedReason(log, reverted, current) is string blocked)
            return Fail(ExamFileStatus.Invalid, blocked);

        // Geri alma da elle yapılan değişikliktir: taslakta da gerekçe zorunlu (Görev 33, Not 28)
        var scope = await BeginAsync(log.ExamId, reason, manual: true);
        if (scope.Error is not null)
            return Fail(ExamFileStatus.Invalid, scope.Error);

        await ApplyOldValueAsync(log);

        var logs = Diff(scope.Before!, await SnapshotAsync(log.ExamId), GradeChangeKind.Revert);
        var userName = await UserNameAsync(userId);
        var group = Guid.NewGuid();
        var now = DateTime.UtcNow;
        foreach (var row in logs)
        {
            row.ExamId = log.ExamId;
            row.UserId = userId;
            row.UserName = userName;
            row.ChangedAt = now;
            row.Reason = scope.Reason;
            row.OperationGroupId = group;
            row.Kind = GradeChangeKind.Revert;
            row.RevertedLogId = log.Id;
        }
        db.GradeChangeLogs.AddRange(logs);
        await db.SaveChangesAsync();

        var (label, department) = await _audit.DescribeExamAsync(log.ExamId);
        await _audit.LogAsync(AuditAction.GradeChangeReverted, userId,
            $"{label}: {log.StudentNumber} öğrencisinin {FieldName(log.Field, log.QuestionNo).ToLower(new System.Globalization.CultureInfo("tr-TR"))} değişikliği geri alındı " +
            $"({ExamLabels.Points(log.NewValue)} → {ExamLabels.Points(log.OldValue)}). Gerekçe: {scope.Reason}",
            AuditTargets.Exam, log.ExamId, department);
        return new GradeRevertResult { Status = ExamFileStatus.Ok };
    }

    // Alanı kaydın eski değerine döndürür (DisplayScore ve istatistikler okunurken yeniden hesaplanır)
    private async Task ApplyOldValueAsync(GradeChangeLog log)
    {
        switch (log.Field)
        {
            case GradeField.Bonus:
            case GradeField.ManualScore:
            {
                var adjustment = await db.ScoreAdjustments.FirstOrDefaultAsync(a => a.ExamId == log.ExamId && a.StudentNumber == log.StudentNumber);
                if (adjustment is null)
                {
                    adjustment = new ScoreAdjustment { ExamId = log.ExamId, StudentNumber = log.StudentNumber };
                    db.ScoreAdjustments.Add(adjustment);
                }
                if (log.Field == GradeField.Bonus)
                    adjustment.Bonus = log.OldValue ?? 0;
                else
                {
                    adjustment.ManualScore = log.OldValue;
                    if (log.OldValue is null)
                        adjustment.ManualNote = null;
                }
                break;
            }
            case GradeField.QuestionScore:
            {
                var q = log.QuestionNo!.Value;
                var cell = await db.QuestionScores.FirstOrDefaultAsync(s => s.ExamId == log.ExamId && s.StudentNumber == log.StudentNumber && s.QuestionNo == q);
                if (log.OldValue is null)
                {
                    if (cell is not null) db.QuestionScores.Remove(cell);
                }
                else if (cell is null)
                    db.QuestionScores.Add(new QuestionScore { ExamId = log.ExamId, StudentNumber = log.StudentNumber, QuestionNo = q, Points = log.OldValue.Value });
                else
                    cell.Points = log.OldValue.Value;
                await db.SaveChangesAsync();

                var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == log.ExamId);
                // Karma: ham puan = ÇS + açık uçlu, katılım = optik VEYA açık uçlu (puanlamanın tek yeri)
                if (MixedExam.IsMixed(exam.Format))
                {
                    await ScoringService.RescoreAsync(db, log.ExamId);
                    break;
                }
                // Ham puan = soru puanları toplamı (OpenEndedExamService.RawScore ile aynı kural)
                var points = await db.QuestionScores.Where(s => s.ExamId == log.ExamId && s.StudentNumber == log.StudentNumber)
                    .Select(s => (decimal?)s.Points).ToListAsync();
                var score = await db.ExamScores.FirstAsync(s => s.ExamId == log.ExamId && s.StudentNumber == log.StudentNumber);
                score.RawScore = Math.Min(OpenEndedExamService.RawScore(points), exam.MaxScore);
                break;
            }
        }
        await db.SaveChangesAsync();
    }

    private async Task<string> UserNameAsync(int userId) =>
        await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync() ?? string.Empty;

    private static GradeRevertResult Fail(ExamFileStatus status, params string[] errors) =>
        new() { Status = status, Errors = [.. errors] };
}
