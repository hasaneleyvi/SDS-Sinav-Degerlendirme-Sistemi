using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Ekrandaki bir iyileştirme önerisi.</summary>
public record ImprovementRow(
    int Id, ImprovementKind Kind, ImprovementPriority Priority, string AiText, string Rationale, ImprovementEvidence Evidence,
    ImprovementSuggestionStatus Status, string? EditedText, string? DecidedByName, DateTime? DecidedAt, string? Model)
{
    public bool Pending => Status == ImprovementSuggestionStatus.Bekliyor;
    public bool Accepted => Status is ImprovementSuggestionStatus.Kabul or ImprovementSuggestionStatus.Duzenlendi;
    /// <summary>Geçerli metin (düzenlendiyse öğretim elemanınınki).</summary>
    public string FinalText => Status == ImprovementSuggestionStatus.Duzenlendi && !string.IsNullOrWhiteSpace(EditedText) ? EditedText! : AiText;
    /// <summary>"AI → Öğretim elemanı" kaydı: kaynak etiketi.</summary>
    public string SourceLabel => Status == ImprovementSuggestionStatus.Duzenlendi ? "Yapay zekâ → Öğretim elemanı (düzenlendi)" : "Yapay zekâ";
    public string EvidenceText => ImprovementRules.EvidenceSummary(Evidence);
}

public class ImprovementState
{
    public ExamFileStatus Status { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
    /// <summary>Kullanıcı öneri üretebilir / karar verebilir mi (dersin eğitmeni + açık dönem).</summary>
    public bool CanEdit { get; init; }
    /// <summary>CanEdit false ise nedeni (kapalı dönem / sadece görüntüleme).</summary>
    public string? ReadOnlyReason { get; init; }
    public List<ImprovementRow> Rows { get; init; } = [];
    /// <summary>Öneriler üretildikten sonra analiz verisi değişti (not düzeltmesi vb.) → "Güncel değil — veriler değişti".</summary>
    public bool IsStale { get; init; }
    public DateTime? GeneratedAt { get; init; }
    public string? Model { get; init; }
    public string Provider { get; init; } = string.Empty;
    public int MaskedCount { get; init; }
}

public enum ImprovementDecisionKind { Accept, Edit, Reject }

public class ImprovementResult
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public List<string> Warnings { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>
/// Yapay zekâ ile iyileştirme önerileri — Yönerge §4 "İyileştirme önerileri", §3 adım 6, Kabul Kriteri 8 (Görev 28). Görev 26/27 ile aynı akış:
/// 1) <see cref="PreviewAsync"/>: Sınav Başarı Analiz Raporu'nun (AYNI analiz servisi: <see cref="IExamReportService"/>) TOPLU istatistikleri
///    metne dökülür ve kullanıcıya gösterilir; öğrenci adı/numarası/cevabı yoktur, çıktı metinleri kimliksizleştirilir.
/// 2) <see cref="GenerateAsync"/>: onaylanınca sağlayıcıya gider (AiRequestLog amaç "İyileştirme önerisi"); dönen her öneri SUNUCUDA aynı
///    analizle doğrulanır (<see cref="ImprovementVerifier"/>); tutmayan öneri KAYDEDİLMEZ ve işlem kaydına yazılır.
/// 3) <see cref="DecideAsync"/>: öğretim elemanı Kabul / Düzenle / Reddet. Veri değiştiyse (özet farklı) öneri "Güncel değil": karar
///    verilemez, yeniden üretilir. Yapay zekâ hiçbir notu değiştirmez (bu servis not tablolarına yazmaz).
/// Yetki: görüntüleme = rapor yetkisi (eğitmen + kendi bölümünün başkanı); işlem = <see cref="IExamService.GetExamForEditAsync"/>.
/// </summary>
public interface IImprovementService
{
    Task<ImprovementState> GetStateAsync(int examId, int userId, UserRole role);
    Task<AiSendPreview> PreviewAsync(int examId, int userId, UserRole role);
    Task<AiParseResult> GenerateAsync(int examId, int userId, UserRole role, CancellationToken cancellationToken = default);
    Task<ImprovementResult> DecideAsync(int examId, int suggestionId, ImprovementDecisionKind decision, string? editedText, int userId, UserRole role);
}

public class ImprovementService(
    AppDbContext db,
    IExamService examService,
    IExamReportService reports,
    IAiService ai,
    AnonymizationService anonymization,
    AiRequestLogService aiLogs,
    IAuditService? audit = null,
    QuestionBankService? bank = null) : IImprovementService
{
    private readonly IAuditService _audit = audit ?? new AuditService(db);
    public const int MaxTextLength = 1000;
    public const string StaleMessage = "Güncel değil — veriler değişti. Önerileri yeniden üretin.";

    // ---------- İstek (analiz → toplu istatistik) ----------

    /// <summary>
    /// Sağlayıcıya gidecek istek. Sayılar Sınav Başarı Analiz Raporu'nun kendisinden (ekrandaki Soru Bazlı Başarı, Şık Dağılımı,
    /// Madde Güçlük ve Ayırt Edicilik, Öğrenme Çıktıları; dönemin eşiği) alınır. masker null → metinler maskelenmez (özet için).
    /// </summary>
    /// Görev 32: trends = soru bankasındaki önceki başarı (analiz sayfasının "Soru Bankası" sütunuyla aynı <see cref="QuestionBankService.GetExamTrendsAsync"/>).
    public static AiImprovementRequest BuildRequest(ExamReport report, Func<string, AnonymizedText>? masker = null, ExamRepeatTrends? trends = null)
    {
        string Text(string value) => masker is null ? value : masker(value).Text;
        var options = report.Options.ToDictionary(o => o.QuestionNo);
        var questions = report.Questions.Select(q =>
        {
            options.TryGetValue(q.QuestionNo, out var row);
            var mc = !q.IsOpen && row is not null;
            return new AiImprovementQuestion(
                q.QuestionNo, $"S{q.QuestionNo}", q.IsOpen, q.IsCancelled, q.Rate,
                q.Difficulty is int d ? QuestionAnalysisService.DifficultyLabel(d) : null,
                q.Discrimination,
                mc ? row!.CorrectAnswers : null,
                mc && !q.IsCancelled ? row!.Options.Select(o => new AiOptionShare(o.Option, o.Percent, o.IsCorrect)).ToList() : [],
                mc && !q.IsCancelled ? row!.BlankPercent : null,
                report.Outcomes.Where(o => o.QuestionNos.Contains(q.QuestionNo)).Select(o => o.Label).ToList(),
                trends?.For(q.QuestionNo)?.PreviousRate, trends?.For(q.QuestionNo)?.Previous.Count ?? 0);
        }).ToList();
        var outcomes = report.Outcomes.Select(o => new AiImprovementOutcome(
            o.Label, Text(o.Text), OutcomeAnalysis.StatusName(o.Status), o.Rate, o.SuccessfulCount, o.StudentCount, o.QuestionNos)).ToList();
        return new AiImprovementRequest(
            $"{report.CourseCode} {report.CourseName} ({report.TermName}) · {report.ExamName}", ExamLabels.FormatName(report.Format),
            report.Statistics.Count, report.Statistics.Mean, report.Statistics.Median, report.Statistics.StdDev, report.PassRate,
            report.OutcomeThresholdPercent, questions, outcomes, trends?.ThresholdPoints ?? RepeatTrends.DefaultDropThresholdPoints);
    }

    // Görev 32: tekrarlanan sorularda önceki başarı (soru bankası; yetki ve kapsam bankayla aynı). Banka servisi yoksa boş.
    private async Task<ExamRepeatTrends> TrendsAsync(int examId, int userId, UserRole role) =>
        bank is null ? ExamRepeatTrends.Empty : await bank.GetExamTrendsAsync(examId, userId, role);

    // Raporu dönemin eşiğiyle yükler (geçici eşik kullanılmaz) ve isteği kurar
    private async Task<(ExamFileStatus Status, string? Error, ExamReport? Report)> LoadReportAsync(int examId, int userId, UserRole role)
    {
        var report = await reports.GetReportAsync(examId, userId, role);
        return report.Status switch
        {
            ExamReportStatus.Ok => (ExamFileStatus.Ok, null, report),
            ExamReportStatus.NotFound => (ExamFileStatus.NotFound, null, null),
            ExamReportStatus.Forbidden => (ExamFileStatus.Forbidden, null, null),
            _ => (ExamFileStatus.Invalid, "Öneri sadece tamamlanmış sınav için üretilebilir.", null)
        };
    }

    // ---------- Durum ----------

    public async Task<ImprovementState> GetStateAsync(int examId, int userId, UserRole role)
    {
        var (status, _, report) = await LoadReportAsync(examId, userId, role);
        if (status != ExamFileStatus.Ok)
            return new ImprovementState { Status = status };

        var edit = await examService.GetExamForEditAsync(examId, userId, role);
        var suggestions = await db.ImprovementSuggestions.AsNoTracking().Where(s => s.ExamId == examId).OrderBy(s => s.OrderNo).ToListAsync();
        var fingerprint = ImprovementRules.Fingerprint(BuildRequest(report!, trends: await TrendsAsync(examId, userId, role)));
        var logId = suggestions.Select(s => s.AiRequestLogId).FirstOrDefault(id => id != null);
        var log = logId is null ? null : await db.AiRequestLogs.AsNoTracking().FirstOrDefaultAsync(l => l.Id == logId);
        return new ImprovementState
        {
            Status = ExamFileStatus.Ok,
            CanEdit = edit.Status == CourseAccessStatus.Allowed,
            ReadOnlyReason = edit.Status switch
            {
                CourseAccessStatus.Allowed => null,
                CourseAccessStatus.TermClosed => TermClosedText.Message,
                _ => ViewOnlyText.Message
            },
            Rows = suggestions.Select(ToRow).ToList(),
            IsStale = suggestions.Count > 0 && suggestions[0].DataFingerprint != fingerprint,
            GeneratedAt = suggestions.FirstOrDefault()?.CreatedAt,
            Model = suggestions.FirstOrDefault()?.AiModel,
            Provider = log?.Provider ?? ai.ProviderName,
            MaskedCount = log?.MaskedCount ?? 0
        };
    }

    private static ImprovementRow ToRow(ImprovementSuggestion s) => new(
        s.Id, s.Kind, s.Priority, s.AiText, s.Rationale, ImprovementRules.Deserialize(s.EvidenceJson), s.Status, s.EditedText,
        s.DecidedByName, s.DecidedAt, s.AiModel);

    // ---------- 1) Önizleme ----------

    public async Task<AiSendPreview> PreviewAsync(int examId, int userId, UserRole role)
    {
        var (error, report) = await CheckAsync(examId, userId, role);
        if (error is not null)
            return new AiSendPreview { Status = error.Value.Status, Errors = error.Value.Errors };
        var (_, masking, text) = await MaskedRequestAsync(report!, await TrendsAsync(examId, userId, role));
        return new AiSendPreview { Status = ExamFileStatus.Ok, MaskedText = text, Masking = masking, Provider = ai.ProviderName };
    }

    private async Task<(AiImprovementRequest Request, AnonymizedText Masking, string Text)> MaskedRequestAsync(ExamReport report, ExamRepeatTrends trends)
    {
        var mask = await anonymization.CreateMaskerAsync();
        int emails = 0, numbers = 0, names = 0;
        AnonymizedText Count(string value)
        {
            var masked = mask(value);
            emails += masked.EmailCount;
            numbers += masked.NumberCount;
            names += masked.NameCount;
            return masked;
        }
        var request = BuildRequest(report, Count, trends);
        return (request, new AnonymizedText(string.Empty, emails, numbers, names), ImprovementRules.Describe(request));
    }

    // ---------- 2) Üretim + doğrulama ----------

    public async Task<AiParseResult> GenerateAsync(int examId, int userId, UserRole role, CancellationToken cancellationToken = default)
    {
        var (error, report) = await CheckAsync(examId, userId, role);
        if (error is not null)
            return new AiParseResult { Status = error.Value.Status, Errors = error.Value.Errors };

        // Gönderim HER ZAMAN sunucuda yeniden kurulur ve kimliksizleştirilir (istemciden metin alınmaz)
        var (request, masking, text) = await MaskedRequestAsync(report!, await TrendsAsync(examId, userId, role));
        var (examLabel, department) = await _audit.DescribeExamAsync(examId);
        var log = new AiRequestLog
        {
            UserId = userId, ExamId = examId, ExamLabel = examLabel, DepartmentId = department,
            Purpose = AiPurposes.Improvement, Provider = ai.ProviderName, Anonymized = true,
            MaskedCount = masking.Total, MaskedSummary = masking.Summary, InputLength = text.Length
        };

        var watch = Stopwatch.StartNew();
        AiImprovementResult result;
        try
        {
            result = await ai.SuggestImprovementsAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.DurationMs = watch.ElapsedMilliseconds;
            log.Status = AiRequestStatus.Hata;
            log.ErrorMessage = ex is AiException ? ex.Message : "Yapay zekâ sağlayıcısı beklenmeyen bir hata verdi.";
            await aiLogs.AddAsync(log);
            await _audit.LogAsync(AuditAction.AiRequestSent, userId,
                $"Yapay zekâ isteği başarısız ({AiPurposes.Improvement}): {examLabel} ({ai.ProviderName}). {log.ErrorMessage}",
                AuditTargets.Exam, examId, department);
            return new AiParseResult { Status = ExamFileStatus.Invalid, Errors = [$"Yapay zekâ önerisi alınamadı: {log.ErrorMessage}"] };
        }

        // Kabul Kriteri 8: her öneri aynı analizle doğrulanır (maskesiz istek = aynı sayılar); tutmayan kaydedilmez
        var accepted = new List<AiImprovementItem>();
        var rejected = new List<string>();
        foreach (var item in result.Items)
        {
            var problems = ImprovementVerifier.Verify(item, request);
            if (string.IsNullOrWhiteSpace(item.Text) || item.Text.Length > MaxTextLength || item.Rationale.Length > MaxTextLength)
                problems.Add("Öneri metni boş veya çok uzun.");
            if (problems.Count == 0)
                accepted.Add(item);
            else
                rejected.Add($"{Shorten(item.Text, 80)} → {string.Join(" ", problems)}");
        }

        log.DurationMs = watch.ElapsedMilliseconds;
        log.ModelName = result.ModelName;
        log.ModelVersion = result.ModelVersion;
        log.ItemCount = result.Items.Count;
        log.Status = AiRequestStatus.Basarili;
        log.ErrorMessage = rejected.Count == 0 ? null : $"{rejected.Count} öneri sayısal analizle tutarsız olduğu için kaydedilmedi.";
        await aiLogs.AddAsync(log);

        var model = $"{result.ModelName} {result.ModelVersion}";
        var fingerprint = ImprovementRules.Fingerprint(request);
        await using (var tx = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            // Önceki öneriler yenisiyle değişir (kararlar işlem kaydında; eyleme dönüştürülenler eylemde kopyalı)
            await db.ImprovementSuggestions.Where(s => s.ExamId == examId).ExecuteDeleteAsync(cancellationToken);
            var order = 0;
            foreach (var item in ImprovementRules.Order(accepted, i => i))
            {
                db.ImprovementSuggestions.Add(new ImprovementSuggestion
                {
                    ExamId = examId, OrderNo = ++order, Kind = item.Kind, Priority = item.Priority,
                    AiText = item.Text.Trim(), Rationale = item.Rationale.Trim(), EvidenceJson = ImprovementRules.Serialize(item.Evidence),
                    AiModel = model, AiRequestLogId = log.Id, DataFingerprint = fingerprint
                });
            }
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }

        await _audit.LogAsync(AuditAction.ImprovementSuggested, userId,
            $"Yapay zekâ iyileştirme önerileri üretildi (karar bekliyor): {examLabel} ({ai.ProviderName} · {model}; {accepted.Count} öneri kaydedildi" +
            (rejected.Count == 0 ? "" : $", {rejected.Count} öneri analizle tutarsız olduğu için reddedildi: {string.Join(" | ", rejected)}") +
            $"; sadece toplu istatistik gönderildi, {masking.Total} öğe maskelendi).", AuditTargets.Exam, examId, department);

        return new AiParseResult
        {
            Status = ExamFileStatus.Ok,
            Warnings = rejected.Count == 0 ? [] : [$"{rejected.Count} öneri, analizdeki sayılarla tutarsız olduğu için kaydedilmedi (işlem kaydına yazıldı)."]
        };
    }

    // ---------- 3) Karar ----------

    public async Task<ImprovementResult> DecideAsync(int examId, int suggestionId, ImprovementDecisionKind decision, string? editedText, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new ImprovementResult { Status = ExamFileService.MapStatus(access.Status) };
        var suggestion = await db.ImprovementSuggestions.FirstOrDefaultAsync(s => s.Id == suggestionId && s.ExamId == examId);
        if (suggestion is null)
            return Invalid("Öneri bulunamadı.");
        if (suggestion.Status != ImprovementSuggestionStatus.Bekliyor)
            return Invalid("Bu öneri zaten karara bağlandı.");

        var text = (editedText ?? string.Empty).Trim();
        if (decision == ImprovementDecisionKind.Edit)
        {
            if (text.Length == 0)
                return Invalid("Düzenlenen öneri metni boş olamaz.");
            if (text.Length > MaxTextLength)
                return Invalid($"Öneri metni en fazla {MaxTextLength} karakter olabilir.");
        }

        // Kabul / düzenleme: öneri hâlâ güncel analizle tutarlı olmalı (Kabul Kriteri 8); veri değiştiyse önce yeniden üretilir
        if (decision != ImprovementDecisionKind.Reject)
        {
            var (status, error, report) = await LoadReportAsync(examId, userId, role);
            if (status != ExamFileStatus.Ok)
                return new ImprovementResult { Status = status, Errors = error is null ? [] : [error] };
            var request = BuildRequest(report!, trends: await TrendsAsync(examId, userId, role));
            if (ImprovementRules.Fingerprint(request) != suggestion.DataFingerprint)
                return Invalid(StaleMessage);
            var item = new AiImprovementItem(suggestion.Kind, suggestion.Priority, suggestion.AiText, suggestion.Rationale,
                ImprovementRules.Deserialize(suggestion.EvidenceJson));
            if (ImprovementVerifier.Verify(item, request) is { Count: > 0 } problems)
                return Invalid([$"Öneri analizle tutarsız: {string.Join(" ", problems)}"]);
        }

        var unchanged = decision == ImprovementDecisionKind.Edit && text == suggestion.AiText.Trim();
        suggestion.Status = decision switch
        {
            ImprovementDecisionKind.Reject => ImprovementSuggestionStatus.Reddedildi,
            ImprovementDecisionKind.Edit when !unchanged => ImprovementSuggestionStatus.Duzenlendi,
            _ => ImprovementSuggestionStatus.Kabul
        };
        suggestion.EditedText = suggestion.Status == ImprovementSuggestionStatus.Duzenlendi ? text : null;
        suggestion.DecidedAt = DateTime.UtcNow;
        suggestion.DecidedByUserId = userId;
        suggestion.DecidedByName = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync();
        await db.SaveChangesAsync();

        var (label, department) = await _audit.DescribeExamAsync(examId);
        var what = suggestion.Status switch
        {
            ImprovementSuggestionStatus.Kabul => "kabul edildi",
            ImprovementSuggestionStatus.Duzenlendi => $"düzenlenerek kabul edildi — AI: \"{Shorten(suggestion.AiText, 300)}\" → Öğretim elemanı: \"{Shorten(text, 300)}\"",
            _ => "reddedildi"
        };
        await _audit.LogAsync(AuditAction.ImprovementDecided, userId,
            $"İyileştirme önerisi {what}: {label} ({ImprovementRules.KindName(suggestion.Kind)}; {suggestion.AiModel}).",
            AuditTargets.Exam, examId, department);
        return new ImprovementResult { Status = ExamFileStatus.Ok };
    }

    // ---------- Yardımcılar ----------

    private async Task<((ExamFileStatus Status, List<string> Errors)? Error, ExamReport? Report)> CheckAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return ((ExamFileService.MapStatus(access.Status),
                access.Status == CourseAccessStatus.TermClosed ? [TermClosedText.Message] : []), null);
        var (status, error, report) = await LoadReportAsync(examId, userId, role);
        if (status != ExamFileStatus.Ok)
            return ((status, error is null ? [] : [error]), null);
        if (report!.Statistics.Count == 0)
            return ((ExamFileStatus.Invalid, ["Sınava giren öğrenci yok; öneri üretilemez."]), null);
        return (null, report);
    }

    private static string Shorten(string value, int max) => value.Length > max ? value[..max] + "…" : value;

    private static ImprovementResult Invalid(params string[] errors) => new() { Status = ExamFileStatus.Invalid, Errors = [.. errors] };
}
