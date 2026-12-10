using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class GradeAdjustmentService(AppDbContext db, IExamService examService, IClassListReader reader,
    IGradeHistoryService? history = null, IAuditService? audit = null) : IGradeAdjustmentService
{
    // Görev 31 (Not 19): bonus, tekil not değişikliği ve proje Excel'i işlem kaydına yazılır (taslak sınav dahil).
    // Görev 33 (Not 28): bu servisteki tüm işlemler elle yapılan değişikliktir → Taslak dahil gerekçe zorunlu + not geçmişi.
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    // Not geçmişi (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IGradeHistoryService _history = history ?? new GradeHistoryService(db, examService);

    public const int ManualNoteMaxLength = 200;

    /// <summary>Oranlar 0-100 arasında ve toplamı 100 olmalı. Hata yoksa null.</summary>
    public static string? ValidateWeights(int examPercent, int projectPercent)
    {
        if (examPercent < 0 || projectPercent < 0 || examPercent > 100 || projectPercent > 100)
            return "Oranlar 0 ile 100 arasında olmalıdır.";
        if (examPercent + projectPercent != 100)
            return "Sınav ve proje oranlarının toplamı 100 olmalıdır.";
        return null;
    }

    public async Task<AdjustmentResult> AddBonusAsync(int examId, decimal amount, IReadOnlyCollection<string>? studentNumbers, int userId, UserRole role, string? reason = null)
    {
        var (status, exam) = await AccessAsync(examId, userId, role);
        if (status != ExamFileStatus.Ok)
            return Fail(status);

        amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount == 0)
            return Fail(ExamFileStatus.Invalid, "Bonus puanı 0 olamaz.");
        if (Math.Abs(amount) > exam!.MaxScore)
            return Fail(ExamFileStatus.Invalid, $"Bonus en fazla ±{ExamLabels.Points(exam.MaxScore)} olabilir.");

        // Girmeyenlere bonus uygulanmaz
        var targets = await AttendedTargetsAsync(examId, studentNumbers);
        if (targets.Count == 0)
            return Fail(ExamFileStatus.Invalid, "Bonus uygulanacak, sınava giren öğrenci yok.");

        // Tamamlanmış sınavda gerekçe zorunlu (sunucu kontrolü); değişiklikten önceki notlar saklanır
        var scope = await _history.BeginAsync(examId, reason, manual: true);
        if (scope.Error is not null)
            return Fail(ExamFileStatus.Invalid, scope.Error);

        var adjustments = await GetOrCreateAsync(examId, targets);
        foreach (var a in adjustments)
            a.Bonus += amount;
        // Görev 41-C (madde 7): bonus nihai notu maksimum puanın (100) üstüne çıkaramaz — CalculateExamScore sınırlar; kaç öğrencinin
        // sınırlandığı kullanıcıya açıkça söylenir (elle verilen puanı olan öğrenci sayılmaz: bonus ona uygulanmaz)
        var raw = await db.ExamScores.AsNoTracking().Where(s => s.ExamId == examId && targets.Contains(s.StudentNumber))
            .ToDictionaryAsync(s => s.StudentNumber, s => s.RawScore ?? 0);
        var capped = adjustments.Count(a => a.ManualScore is null && raw.GetValueOrDefault(a.StudentNumber) + a.Bonus > exam.MaxScore);
        await db.SaveChangesAsync();
        await _history.CompleteAsync(scope, GradeChangeKind.Bonus, userId);
        await _audit.LogExamAsync(AuditAction.BonusChanged, userId, examId, ExamAudit.WithReason(
            $"bonus {(amount > 0 ? "+" : "")}{ExamLabels.Points(amount)} puan uygulandı ({(studentNumbers is null ? "tüm girenler" : "seçili öğrenciler")}: {targets.Count} öğrenci)." + (capped > 0 ? $" {CapMessage(capped, exam.MaxScore)}" : ""), reason));
        return new AdjustmentResult { Status = ExamFileStatus.Ok, AffectedCount = targets.Count, Info = capped > 0 ? CapMessage(capped, exam.MaxScore) : null };
    }

    public async Task<AdjustmentResult> RemoveBonusAsync(int examId, IReadOnlyCollection<string>? studentNumbers, int userId, UserRole role, string? reason = null)
    {
        var (status, _) = await AccessAsync(examId, userId, role);
        if (status != ExamFileStatus.Ok)
            return Fail(status);

        var scope = await _history.BeginAsync(examId, reason, manual: true);
        if (scope.Error is not null)
            return Fail(ExamFileStatus.Invalid, scope.Error);

        var query = db.ScoreAdjustments.Where(a => a.ExamId == examId && a.Bonus != 0);
        if (studentNumbers is not null)
            query = query.Where(a => studentNumbers.Contains(a.StudentNumber));
        var adjustments = await query.ToListAsync();
        foreach (var a in adjustments)
            a.Bonus = 0;
        await db.SaveChangesAsync();
        await _history.CompleteAsync(scope, GradeChangeKind.Bonus, userId);
        await _audit.LogExamAsync(AuditAction.BonusChanged, userId, examId, ExamAudit.WithReason($"bonus kaldırıldı ({adjustments.Count} öğrenci).", reason));
        return Done(adjustments.Count);
    }

    public async Task<AdjustmentResult> SetManualScoreAsync(int examId, string studentNumber, decimal score, string? note, int userId, UserRole role, string? reason = null)
    {
        var (status, exam) = await AccessAsync(examId, userId, role);
        if (status != ExamFileStatus.Ok)
            return Fail(status);

        score = Math.Round(score, 2, MidpointRounding.AwayFromZero);
        var maxScore = exam!.MaxScore;
        if (score < 0 || score > maxScore)
            return Fail(ExamFileStatus.Invalid, $"Puan 0 ile {ExamLabels.Points(maxScore)} arasında olmalıdır.");
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (note?.Length > ManualNoteMaxLength)
            return Fail(ExamFileStatus.Invalid, $"Açıklama en fazla {ManualNoteMaxLength} karakter olabilir.");

        var targets = await AttendedTargetsAsync(examId, [studentNumber]);
        if (targets.Count == 0)
            return Fail(ExamFileStatus.Invalid, "Sınava girmeyen öğrencinin puanı düzeltilemez.");

        var scope = await _history.BeginAsync(examId, reason, manual: true);
        if (scope.Error is not null)
            return Fail(ExamFileStatus.Invalid, scope.Error);

        var adjustment = (await GetOrCreateAsync(examId, targets)).Single();
        adjustment.ManualScore = score;
        adjustment.ManualNote = note;
        await db.SaveChangesAsync();
        await _history.CompleteAsync(scope, GradeChangeKind.ManualScore, userId);
        await _audit.LogExamAsync(AuditAction.ManualScoreChanged, userId, examId, ExamAudit.WithReason(
            $"{studentNumber} öğrencisinin puanı elle {ExamLabels.Points(score)} yapıldı" + (note is null ? "." : $" (açıklama: {note})."), reason));
        return Done(1);
    }

    public async Task<AdjustmentResult> ResetManualScoreAsync(int examId, string studentNumber, int userId, UserRole role, string? reason = null)
    {
        var (status, _) = await AccessAsync(examId, userId, role);
        if (status != ExamFileStatus.Ok)
            return Fail(status);

        var adjustment = await db.ScoreAdjustments
            .FirstOrDefaultAsync(a => a.ExamId == examId && a.StudentNumber == studentNumber && a.ManualScore != null);
        if (adjustment is null)
            return Done(0);

        var scope = await _history.BeginAsync(examId, reason, manual: true);
        if (scope.Error is not null)
            return Fail(ExamFileStatus.Invalid, scope.Error);

        adjustment.ManualScore = null;
        adjustment.ManualNote = null;
        await db.SaveChangesAsync();
        await _history.CompleteAsync(scope, GradeChangeKind.ManualScore, userId);
        await _audit.LogExamAsync(AuditAction.ManualScoreChanged, userId, examId, ExamAudit.WithReason($"{studentNumber} öğrencisinin elle verilen puanı kaldırıldı.", reason));
        return Done(1);
    }

    public async Task<ProjectImportResult> ImportProjectScoresAsync(int examId, ExamUploadFile file, int examPercent, int projectPercent, int userId, UserRole role, string? reason = null)
    {
        var (status, _) = await AccessAsync(examId, userId, role);
        if (status != ExamFileStatus.Ok)
            return new ProjectImportResult { Status = status };

        var errors = new List<string>();
        if (ValidateWeights(examPercent, projectPercent) is string weightError)
            errors.Add(weightError);
        if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            errors.Add($"{file.FileName}: Proje notu dosyası .xlsx olmalıdır.");
        if (errors.Count > 0)
            return new ProjectImportResult { Status = ExamFileStatus.Invalid, Errors = errors };

        using var buffer = await ExamFileService.ReadLimitedAsync(file, errors);
        if (buffer is null)
            return new ProjectImportResult { Status = ExamFileStatus.Invalid, Errors = errors };

        // Okuma kuralları sınıf listesiyle aynı (ClassListReader)
        var list = reader.ReadScoreList(buffer);
        if (list.Errors.Count > 0)
            return new ProjectImportResult { Status = ExamFileStatus.Invalid, Errors = list.Errors, Warnings = list.Warnings };

        var classList = (await db.ClassListEntries.AsNoTracking()
                .Where(c => c.ExamId == examId)
                .Select(c => c.StudentNumber)
                .ToListAsync())
            .ToHashSet();
        var matched = list.Entries.Where(e => classList.Contains(e.StudentNumber)).ToList();
        var unmatched = list.Entries.Where(e => !classList.Contains(e.StudentNumber)).ToList();
        if (matched.Count == 0)
            return new ProjectImportResult
            {
                Status = ExamFileStatus.Invalid,
                Errors = ["Dosyadaki hiçbir öğrenci numarası sınıf listesiyle eşleşmedi."],
                Warnings = list.Warnings,
                Unmatched = unmatched
            };

        // Proje dosyası toplu işlemdir: tek gerekçe, nihai puanı değişen her öğrenci için satır
        var scope = await _history.BeginAsync(examId, reason, manual: true);
        if (scope.Error is not null)
            return new ProjectImportResult { Status = ExamFileStatus.Invalid, Errors = [scope.Error] };

        // Yeni dosya öncekinin yerine geçer (tek SaveChanges = tek işlem)
        foreach (var old in await db.ScoreAdjustments.Where(a => a.ExamId == examId && a.ProjectScore != null).ToListAsync())
            old.ProjectScore = null;
        var adjustments = (await GetOrCreateAsync(examId, matched.Select(e => e.StudentNumber).ToList()))
            .ToDictionary(a => a.StudentNumber);
        foreach (var entry in matched)
            adjustments[entry.StudentNumber].ProjectScore = entry.Score;

        var exam = await db.Exams.FirstAsync(e => e.Id == examId);
        exam.ExamWeightPercent = examPercent;
        exam.ProjectWeightPercent = projectPercent;
        await db.SaveChangesAsync();
        await _history.CompleteAsync(scope, GradeChangeKind.ProjectScores, userId);
        await _audit.LogExamAsync(AuditAction.GradeFileImported, userId, examId, ExamAudit.WithReason(
            $"proje notu Excel'i yüklendi ({file.FileName}; {matched.Count} öğrenci; sınav %{examPercent} – proje %{projectPercent}).", reason));

        var withProject = matched.Select(e => e.StudentNumber).ToHashSet();
        var missing = (await AttendedTargetsAsync(examId, null)).Where(n => !withProject.Contains(n)).ToList();

        return new ProjectImportResult
        {
            Status = ExamFileStatus.Ok,
            ImportedCount = matched.Count,
            Warnings = list.Warnings,
            Unmatched = unmatched,
            MissingStudents = missing
        };
    }

    public async Task<AdjustmentResult> RemoveProjectScoresAsync(int examId, int userId, UserRole role, string? reason = null)
    {
        var (status, _) = await AccessAsync(examId, userId, role);
        if (status != ExamFileStatus.Ok)
            return Fail(status);

        var scope = await _history.BeginAsync(examId, reason, manual: true);
        if (scope.Error is not null)
            return Fail(ExamFileStatus.Invalid, scope.Error);

        var adjustments = await db.ScoreAdjustments.Where(a => a.ExamId == examId && a.ProjectScore != null).ToListAsync();
        foreach (var a in adjustments)
            a.ProjectScore = null;
        var exam = await db.Exams.FirstAsync(e => e.Id == examId);
        exam.ExamWeightPercent = null;
        exam.ProjectWeightPercent = null;
        await db.SaveChangesAsync();
        await _history.CompleteAsync(scope, GradeChangeKind.ProjectScores, userId);
        return Done(adjustments.Count);
    }

    // Yetki kontrolü: kullanıcı dersin eğitmeni (veya yetkili rol) değilse işlem yapılmaz
    private async Task<(ExamFileStatus Status, Exam? Exam)> AccessAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return (ExamFileService.MapStatus(access.Status), null);
        return (ExamFileStatus.Ok, await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId));
    }

    // Sınava giren öğrencilerden hedeflenenler (null = hepsi)
    private async Task<List<string>> AttendedTargetsAsync(int examId, IReadOnlyCollection<string>? studentNumbers)
    {
        var query = db.ExamScores.AsNoTracking().Where(s => s.ExamId == examId && s.Attended);
        if (studentNumbers is not null)
            query = query.Where(s => studentNumbers.Contains(s.StudentNumber));
        return await query.Select(s => s.StudentNumber).ToListAsync();
    }

    // Öğrencilerin ayarlama kayıtları; olmayanlar oluşturulur (kaydetmeden)
    private async Task<List<ScoreAdjustment>> GetOrCreateAsync(int examId, IReadOnlyCollection<string> studentNumbers)
    {
        var existing = await db.ScoreAdjustments
            .Where(a => a.ExamId == examId && studentNumbers.Contains(a.StudentNumber))
            .ToDictionaryAsync(a => a.StudentNumber);
        foreach (var number in studentNumbers.Where(n => !existing.ContainsKey(n)))
        {
            var created = new ScoreAdjustment { ExamId = examId, StudentNumber = number };
            db.ScoreAdjustments.Add(created);
            existing[number] = created;
        }
        return [.. existing.Values];
    }

    private static AdjustmentResult Fail(ExamFileStatus status, params string[] errors) =>
        new() { Status = status, Errors = [.. errors] };

    /// <summary>Görev 41-C: "3 öğrencinin notu 100'ü aşacağı için 100 ile sınırlandı (bonus nihai notu 100'ün üstüne çıkaramaz)."</summary>
    public static string CapMessage(int count, decimal maxScore) =>
        $"{count} öğrencinin notu {ExamLabels.Points(maxScore)}'ü aşacağı için {ExamLabels.Points(maxScore)} ile sınırlandı (bonus nihai notu {ExamLabels.Points(maxScore)}'ün üstüne çıkaramaz).";

    private static AdjustmentResult Done(int count) => new() { Status = ExamFileStatus.Ok, AffectedCount = count };
}
