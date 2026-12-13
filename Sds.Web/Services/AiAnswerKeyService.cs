using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Ekrandaki bir satır: yapay zekâ önerisi + (onaylandıysa) onaylanan değer.</summary>
public record AiKeyRow(
    int QuestionNo, string Text, IReadOnlyList<string?> Options, string AiAnswer, decimal? AiPoints, AiParseStatus Status,
    string? Note, string? ApprovedAnswer, decimal? ApprovedPoints);

public class AiKeyState
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public string Booklet { get; init; } = "A";
    /// <summary>Kitapçığın soru dosyası; yoksa null.</summary>
    public QuestionFileInfo? File { get; init; }
    /// <summary>Sınavın (çoktan seçmeli bölümün) soru sayısı.</summary>
    public int QuestionCount { get; init; }
    public List<AiKeyRow> Rows { get; init; } = [];
    /// <summary>Satırlar onaylandı (cevap anahtarı kaydedildi).</summary>
    public bool Approved { get; init; }
    /// <summary>"demo-ayristirici 1.0".</summary>
    public string? Model { get; init; }
    /// <summary>Ayrıştırmada maskelenen öğe özeti, örn. "1 e-posta, 0 numara, 1 ad soyad".</summary>
    public string? MaskedSummary { get; init; }
    public int MaskedCount { get; init; }
    /// <summary>appsettings "Ai:Provider".</summary>
    public string Provider { get; init; } = string.Empty;
    public bool Ok => Status == ExamFileStatus.Ok;
    public bool HasDraft => Rows.Count > 0;
    /// <summary>Taslak, sınavın şu anki soru sayısıyla uyuşmuyor (optik değişti): yeniden ayrıştırılmalı.</summary>
    public bool CountMismatch => Rows.Count > 0 && Rows.Count != QuestionCount;
}

/// <summary>Yapay zekâya gönderilmeden önce kullanıcıya gösterilen kimliksizleştirilmiş metin (onay için).</summary>
public class AiSendPreview
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public string MaskedText { get; init; } = string.Empty;
    public AnonymizedText? Masking { get; init; }
    public string Provider { get; init; } = string.Empty;
    public bool Ok => Status == ExamFileStatus.Ok;
}

public class AiParseResult
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    /// <summary>Örn. "Dosyada 28 soru bulundu; çoktan seçmeli bölüm 25 soru, fazlası alınmadı."</summary>
    public List<string> Warnings { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>Onay ekranından gelen satır: öğretim elemanının son cevabı ve (dinamik puan kapalıysa) puanı.</summary>
public record AiApprovalRow(int QuestionNo, string Answer, decimal? Points);

public class AiApproveResult : SaveBookletResult
{
    /// <summary>Öğretim elemanının değiştirdiği satırlar, örn. "S14 AI: D → Öğretim elemanı: C".</summary>
    public List<string> Corrections { get; init; } = [];
}

/// <summary>
/// Yapay zekâ ile cevap anahtarı ayrıştırma — Yönerge §3 adım 1–2, §4, Kabul Kriteri 5 (Görev 26). Akış:
/// 1) <see cref="PreviewAsync"/>: dosya metni KİMLİKSİZLEŞTİRİLİR ve kullanıcıya gösterilir (gönderilmez).
/// 2) <see cref="ParseAsync"/>: kullanıcı onaylayınca kimliksizleştirilmiş metin (sunucuda yeniden üretilir) sağlayıcıya gider;
///    sonuç <see cref="BookletQuestion"/> TASLAĞI olarak saklanır; her istek AiRequestLog + AuditLog'a yazılır.
///    Okunamayan soru/cevap uydurulmaz: cevap boş + "Okunamadı" (sağlayıcı ne döndürürse döndürsün burada zorlanır).
/// 3) <see cref="ApproveAsync"/>: öğretim elemanı düzeltip onaylar → mevcut "Kitapçığı Kaydet" mantığı (AnswerKeyService)
///    ile kaydedilir. Okunamayan satır doldurulmadan onaylanamaz. Onaysız anahtar kesinleşmez (AnswerKeyItem yazılmaz).
/// Karma sınavda sadece çoktan seçmeli bölüm (1..QuestionCount). Yetki: görüntüleme GetExamForUserAsync, işlem GetExamForEditAsync.
/// </summary>
public interface IAiAnswerKeyService
{
    Task<AiKeyState> GetStateAsync(int examId, string booklet, int userId, UserRole role);

    Task<AiSendPreview> PreviewAsync(int examId, string booklet, int userId, UserRole role);

    Task<AiParseResult> ParseAsync(int examId, string booklet, int userId, UserRole role, CancellationToken cancellationToken = default);

    Task<AiApproveResult> ApproveAsync(int examId, AnswerKeySettings settings, string booklet, IReadOnlyList<AiApprovalRow> rows,
        int userId, UserRole role, string? reason = null);
}

public class AiAnswerKeyService(
    AppDbContext db,
    IExamService examService,
    IAnswerKeyService answerKeys,
    IAiService ai,
    AnonymizationService anonymization,
    AiRequestLogService aiLogs,
    IAuditService? audit = null) : IAiAnswerKeyService
{
    private readonly IAuditService _audit = audit ?? new AuditService(db);
    private const string Choices = "ABCDE";

    // ---------- Durum ----------

    public async Task<AiKeyState> GetStateAsync(int examId, string booklet, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new AiKeyState { Status = ExamFileService.MapStatus(access.Status) };

        var file = await db.ExamQuestionFiles.AsNoTracking()
            .Where(f => f.ExamId == examId && f.Booklet == booklet)
            .Select(f => new QuestionFileInfo(f.Booklet, f.FileName, f.SizeBytes, f.UploadedAt, null))
            .FirstOrDefaultAsync();
        var questions = await db.BookletQuestions.AsNoTracking()
            .Where(q => q.ExamId == examId && q.Booklet == booklet)
            .OrderBy(q => q.QuestionNo)
            .ToListAsync();
        var logId = questions.Select(q => q.AiRequestLogId).FirstOrDefault(id => id != null);
        var log = logId is null ? null : await db.AiRequestLogs.AsNoTracking().FirstOrDefaultAsync(l => l.Id == logId);

        return new AiKeyState
        {
            Status = ExamFileStatus.Ok,
            Booklet = booklet,
            File = file,
            QuestionCount = await db.Exams.Where(e => e.Id == examId).Select(e => e.QuestionCount).FirstAsync(),
            Rows = questions.Select(ToRow).ToList(),
            Approved = questions.Count > 0 && questions.All(q => q.ApprovedAt != null),
            Model = questions.FirstOrDefault()?.AiModel,
            MaskedCount = log?.MaskedCount ?? 0,
            MaskedSummary = log?.MaskedSummary,
            Provider = log?.Provider ?? ai.ProviderName
        };
    }

    private static AiKeyRow ToRow(BookletQuestion q) =>
        new(q.QuestionNo, q.Text, q.Options, q.AiAnswer, q.AiPoints, q.AiStatus, q.AiNote, q.ApprovedAnswer, q.ApprovedPoints);

    // ---------- 1) Kimliksizleştirilmiş önizleme (gönderim yok) ----------

    public async Task<AiSendPreview> PreviewAsync(int examId, string booklet, int userId, UserRole role)
    {
        var (error, file, _) = await CheckAsync(examId, booklet, userId, role);
        if (error is not null)
            return new AiSendPreview { Status = error.Value.Status, Errors = error.Value.Errors };
        var masked = await anonymization.AnonymizeAsync(file!.ExtractedText);
        return new AiSendPreview { Status = ExamFileStatus.Ok, MaskedText = masked.Text, Masking = masked, Provider = ai.ProviderName };
    }

    // ---------- 2) Ayrıştırma ----------

    public async Task<AiParseResult> ParseAsync(int examId, string booklet, int userId, UserRole role, CancellationToken cancellationToken = default)
    {
        var (error, file, exam) = await CheckAsync(examId, booklet, userId, role);
        if (error is not null)
            return new AiParseResult { Status = error.Value.Status, Errors = error.Value.Errors };

        // Kişisel veri onaysız gönderilmez: metin HER ZAMAN burada (sunucuda) kimliksizleştirilir; istemciden metin alınmaz
        var masked = await anonymization.AnonymizeAsync(file!.ExtractedText);
        var (examLabel, department) = await _audit.DescribeExamAsync(examId);
        var label = $"{examLabel} · Kitapçık {booklet}";
        var log = new AiRequestLog
        {
            UserId = userId,
            ExamId = examId,
            ExamLabel = label,
            DepartmentId = department,
            Purpose = AiPurposes.AnswerKeyParsing,
            Provider = ai.ProviderName,
            Anonymized = true,
            MaskedCount = masked.Total,
            MaskedSummary = masked.Summary,
            InputLength = masked.Text.Length
        };

        var watch = Stopwatch.StartNew();
        AiAnswerKeyResult result;
        try
        {
            result = await ai.ParseAnswerKeyAsync(new AiAnswerKeyRequest(masked.Text, exam!.QuestionCount, exam.AllowMultipleCorrect), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.DurationMs = watch.ElapsedMilliseconds;
            log.Status = AiRequestStatus.Hata;
            log.ErrorMessage = ex is AiException ? ex.Message : "Yapay zekâ sağlayıcısı beklenmeyen bir hata verdi.";
            await aiLogs.AddAsync(log);
            await _audit.LogAsync(AuditAction.AiRequestSent, userId,
                $"Yapay zekâ isteği başarısız ({AiPurposes.AnswerKeyParsing}): {label} ({ai.ProviderName}). {log.ErrorMessage}",
                AuditTargets.Exam, examId, department);
            return new AiParseResult { Status = ExamFileStatus.Invalid, Errors = [$"Yapay zekâ ayrıştırması yapılamadı: {log.ErrorMessage}"] };
        }
        log.DurationMs = watch.ElapsedMilliseconds;
        log.ModelName = result.ModelName;
        log.ModelVersion = result.ModelVersion;
        log.ItemCount = result.Questions.Count;
        log.Status = AiRequestStatus.Basarili;
        await aiLogs.AddAsync(log);

        var (rows, warnings) = Normalize(result.Questions, exam.QuestionCount, exam.AllowMultipleCorrect);
        var model = $"{result.ModelName} {result.ModelVersion}";

        // Önceki taslak/onay bu kitapçık için yenisiyle değişir (kayıtlı cevap anahtarı onaylanana kadar aynı kalır)
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BookletQuestions.Where(q => q.ExamId == examId && q.Booklet == booklet).ExecuteDeleteAsync(cancellationToken);
        foreach (var row in rows)
        {
            db.BookletQuestions.Add(new BookletQuestion
            {
                ExamId = examId,
                Booklet = booklet,
                QuestionNo = row.QuestionNo,
                Text = Truncate(row.Text, 4000) ?? string.Empty,
                OptionA = Truncate(row.Options[0], 1000),
                OptionB = Truncate(row.Options[1], 1000),
                OptionC = Truncate(row.Options[2], 1000),
                OptionD = Truncate(row.Options[3], 1000),
                OptionE = Truncate(row.Options[4], 1000),
                AiAnswer = row.SuggestedAnswer ?? string.Empty,
                AiPoints = row.Points,
                AiStatus = row.Status,
                AiNote = Truncate(row.Note, 500),
                AiRequestLogId = log.Id,
                AiModel = model
            });
        }
        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        await _audit.LogAsync(AuditAction.AiRequestSent, userId,
            $"Yapay zekâ ile cevap anahtarı ayrıştırıldı (onay bekliyor): {label} ({ai.ProviderName} · {model}; {Counts(rows)}; " +
            $"kimliksizleştirildi: {masked.Total} öğe maskelendi).", AuditTargets.Exam, examId, department);
        return new AiParseResult { Status = ExamFileStatus.Ok, Warnings = warnings };
    }

    /// <summary>
    /// Sağlayıcı sonucunu sınava uydurur (sağlayıcıdan BAĞIMSIZ kurallar): 1..questionCount her soru tam bir satır; dosyada olmayan
    /// soru → Okunamadı; aynı numara iki kez → ilki; fazla soru (karmada açık uçlu kısım) alınmaz; A–E dışı / izin verilmeyen çoklu
    /// cevap → öneri silinir veya Düşük güven; Okunamadı satırın cevabı her zaman boş (uydurulmaz).
    /// </summary>
    public static (List<AiParsedQuestion> Rows, List<string> Warnings) Normalize(
        IReadOnlyList<AiParsedQuestion> questions, int questionCount, bool allowMultiple)
    {
        var warnings = new List<string>();
        var byNo = questions.GroupBy(q => q.QuestionNo).ToDictionary(g => g.Key, g => g.First());
        var extra = byNo.Keys.Count(no => no < 1 || no > questionCount);
        if (extra > 0)
            warnings.Add($"Dosyada çoktan seçmeli bölümün dışında {extra} soru bulundu (soru sayısı {questionCount}); bunlar alınmadı.");

        var rows = new List<AiParsedQuestion>();
        for (var no = 1; no <= questionCount; no++)
        {
            if (!byNo.TryGetValue(no, out var q))
            {
                rows.Add(new AiParsedQuestion(no, string.Empty, new string?[5], null, null, AiParseStatus.Okunamadi,
                    "Dosyada bu soru bulunamadı."));
                continue;
            }
            var options = Enumerable.Range(0, 5).Select(i => i < q.Options.Count ? q.Options[i] : null).ToList();
            var answer = new string((q.SuggestedAnswer ?? string.Empty).ToUpperInvariant().Where(Choices.Contains).Distinct().OrderBy(c => c).ToArray());
            var status = q.Status;
            var note = q.Note;
            if (status == AiParseStatus.Okunamadi || answer.Length == 0)
            {
                answer = string.Empty;
                if (status != AiParseStatus.Okunamadi)
                    note = "Önerilen cevap okunamadı.";
                status = AiParseStatus.Okunamadi;
            }
            else if (answer.Length > 1 && !allowMultiple)
            {
                note = $"Birden fazla cevap önerildi ({answer}); ilk şık önerildi, kontrol edin.";
                answer = answer[..1];
                status = AiParseStatus.DusukGuven;
            }
            var points = q.Points is > 0 ? q.Points : null;
            rows.Add(q with { QuestionNo = no, Options = options, SuggestedAnswer = answer.Length == 0 ? null : answer, Points = points, Status = status, Note = note });
        }
        return (rows, warnings);
    }

    // ---------- 3) Onay ----------

    public async Task<AiApproveResult> ApproveAsync(int examId, AnswerKeySettings settings, string booklet, IReadOnlyList<AiApprovalRow> rows,
        int userId, UserRole role, string? reason = null)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new AiApproveResult { Status = ExamFileService.MapStatus(access.Status) };

        var drafts = await db.BookletQuestions
            .Where(q => q.ExamId == examId && q.Booklet == booklet)
            .OrderBy(q => q.QuestionNo)
            .ToListAsync();
        var questionCount = await db.Exams.Where(e => e.Id == examId).Select(e => e.QuestionCount).FirstAsync();
        if (drafts.Count == 0)
            return Invalid("Bu kitapçık için yapay zekâ önerisi yok; önce soru dosyasını ayrıştırın.");
        if (drafts.Count != questionCount)
            return Invalid($"Öneri {drafts.Count} soru, sınav {questionCount} soru: soru sayısı değişmiş. Soru dosyasını yeniden ayrıştırın.");

        var byNo = rows.GroupBy(r => r.QuestionNo).ToDictionary(g => g.Key, g => g.First());
        var errors = new List<string>();
        foreach (var draft in drafts)
        {
            var answer = byNo.TryGetValue(draft.QuestionNo, out var row) ? row.Answer?.Trim() ?? string.Empty : string.Empty;
            // Okunamayan kısım uydurulmaz: öğretim elemanı doldurmadan onaylanamaz
            if (draft.AiStatus == AiParseStatus.Okunamadi && answer.Length == 0)
                errors.Add($"Soru {draft.QuestionNo}: yapay zekâ bu soruyu okuyamadı; cevabı siz girin.");
        }
        if (errors.Count > 0)
            return Invalid([.. errors]);

        var answers = drafts.Select(d => byNo.TryGetValue(d.QuestionNo, out var r) ? r.Answer ?? string.Empty : string.Empty).ToList();
        var points = settings.DynamicScoring
            ? null
            : drafts.Select(d => byNo.TryGetValue(d.QuestionNo, out var r) ? r.Points ?? 0 : 0).ToList();

        // Mevcut "Kitapçığı Kaydet" mantığı: doğrulama, yeniden puanlama (tamamlanmış sınavda gerekçeyle), not geçmişi
        var saved = await answerKeys.SaveBookletAsync(examId, settings, booklet, answers, points, userId, role, reason, AnswerKeyService.Methods.Ai);
        if (!saved.Ok)
            return new AiApproveResult { Status = saved.Status, Errors = saved.Errors };

        // Onaylanan değerler kayıtlı anahtardan okunur (dinamik puan, cevap biçimi aynı olsun)
        var keyItems = await db.AnswerKeyItems.AsNoTracking()
            .Where(k => k.ExamId == examId && k.Booklet == booklet)
            .ToDictionaryAsync(k => k.QuestionNo);
        var now = DateTime.UtcNow;
        foreach (var draft in drafts)
        {
            if (!keyItems.TryGetValue(draft.QuestionNo, out var item)) continue;
            draft.ApprovedAnswer = item.CorrectAnswers;
            draft.ApprovedPoints = item.Points;
            draft.ApprovedAt = now;
            draft.ApprovedByUserId = userId;
        }
        await db.SaveChangesAsync();

        var corrections = drafts.SelectMany(CorrectionLabels).ToList();
        var (label, department) = await _audit.DescribeExamAsync(examId);
        await _audit.LogAsync(AuditAction.AnswerKeyApprovedFromAi, userId,
            $"Cevap anahtarı yapay zekâ önerisinden onaylandı: {label} · Kitapçık {booklet} ({drafts[0].AiModel}). " +
            (corrections.Count == 0 ? "Düzeltme yok." : $"Düzeltilen {corrections.Count} satır: {string.Join("; ", corrections)}."),
            AuditTargets.Exam, examId, department);

        return new AiApproveResult
        {
            Status = ExamFileStatus.Ok, Rescored = saved.Rescored, ChangedStudents = saved.ChangedStudents, Corrections = corrections
        };
    }

    /// <summary>"S14 AI: D → Öğretim elemanı: C", "S7 AI: (okunamadı) → Öğretim elemanı: D", "S3 AI puan: 4 → Öğretim elemanı: 5".</summary>
    public static IEnumerable<string> CorrectionLabels(BookletQuestion q)
    {
        if (q.AnswerCorrected)
            yield return $"S{q.QuestionNo} {AnswerCorrection(q.AiAnswer, q.ApprovedAnswer)}";
        if (q.PointsCorrected)
            yield return $"S{q.QuestionNo} AI puan: {ExamLabels.Points(q.AiPoints!.Value)} → Öğretim elemanı: {ExamLabels.Points(q.ApprovedPoints ?? 0)}";
    }

    /// <summary>"AI: B → Öğretim elemanı: C" (ekranda ve kayıtta aynı metin).</summary>
    public static string AnswerCorrection(string aiAnswer, string? instructorAnswer) =>
        $"AI: {(string.IsNullOrEmpty(aiAnswer) ? "(okunamadı)" : aiAnswer)} → Öğretim elemanı: {(string.IsNullOrEmpty(instructorAnswer) ? "(boş)" : instructorAnswer)}";

    /// <summary>
    /// Cevap anahtarı silindi (Sıfırla veya optik dosyası değişti): onaylar kalkar, satırlar taslağa döner (soru metinleri kalır).
    /// </summary>
    public static Task ClearApprovalsAsync(AppDbContext db, int examId) =>
        db.BookletQuestions.Where(q => q.ExamId == examId && q.ApprovedAt != null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(q => q.ApprovedAt, (DateTime?)null)
                .SetProperty(q => q.ApprovedAnswer, (string?)null)
                .SetProperty(q => q.ApprovedPoints, (decimal?)null)
                .SetProperty(q => q.ApprovedByUserId, (int?)null));

    // ---------- Yardımcılar ----------

    // Yetki, sınav türü, kitapçık, soru sayısı ve dosya; sorun yoksa (null, dosya, sınav)
    private async Task<((ExamFileStatus Status, List<string> Errors)? Error, ExamQuestionFile? File, Exam? Exam)> CheckAsync(
        int examId, string booklet, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return ((ExamFileService.MapStatus(access.Status), []), null, null);
        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        if (!MixedExam.HasMultipleChoice(exam.Format))
            return ((ExamFileStatus.Invalid, ["Yapay zekâ ile cevap anahtarı sadece çoktan seçmeli (veya karma) sınavlar içindir."]), null, null);
        if (booklet is not { Length: 1 } || booklet[0] < 'A' || booklet[0] >= 'A' + exam.BookletCount)
            return ((ExamFileStatus.Invalid, [$"Geçersiz kitapçık: {booklet}."]), null, null);
        if (exam.QuestionCount <= 0)
            return ((ExamFileStatus.Invalid, ["Soru sayısı belirlenemedi: önce optik dosyasını yükleyin."]), null, null);
        var file = await db.ExamQuestionFiles.AsNoTracking().FirstOrDefaultAsync(f => f.ExamId == examId && f.Booklet == booklet);
        if (file is null)
            return ((ExamFileStatus.Invalid, [$"Kitapçık {booklet} için soru dosyası yüklenmedi (Adım 1 › Soru dosyaları)."]), null, null);
        return (null, file, exam);
    }

    private static string Counts(IEnumerable<AiParsedQuestion> rows)
    {
        var list = rows.ToList();
        return $"{list.Count} soru: {list.Count(r => r.Status == AiParseStatus.Okundu)} okundu, " +
               $"{list.Count(r => r.Status == AiParseStatus.DusukGuven)} düşük güven, {list.Count(r => r.Status == AiParseStatus.Okunamadi)} okunamadı";
    }

    private static string? Truncate(string? value, int max) => value is { Length: > 0 } v && v.Length > max ? v[..max] : value;

    private static AiApproveResult Invalid(params string[] errors) =>
        new() { Status = ExamFileStatus.Invalid, Errors = [.. errors] };
}
