using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class ExamEvaluationInfo
{
    public ExamFileStatus Status { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
    /// <summary>Kaydedilmiş metin (yoksa null).</summary>
    public string? Text { get; init; }
    public string? UpdatedByName { get; init; }
    public DateTime? UpdatedAt { get; init; }
    /// <summary>Dersin eğitmeni + açık dönem.</summary>
    public bool CanEdit { get; init; }
    public string? ReadOnlyReason { get; init; }
    /// <summary>Görev 43-C: kaydedilen metnin kaynağı ve taslağı üreten model (yapay zekâ kaynaklıysa).</summary>
    public ExamEvaluationSource Source { get; init; }
    public string? AiModel { get; init; }
    /// <summary>Raporda ve ekranda "Kaynak" satırı ("Yapay zekâ taslağı, öğretim elemanı tarafından düzenlendi").</summary>
    public string SourceLabel => ExamEvaluationService.SourceLabel(Source);
    public bool HasText => !string.IsNullOrWhiteSpace(Text);
}

public class ExamEvaluationResult
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    /// <summary>Taslak (BuildDraftAsync / DraftWithAiAsync).</summary>
    public string? Text { get; init; }
    /// <summary>Yapay zekâ taslağında model ve sürüm.</summary>
    public string? Model { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>
/// Sınavın Değerlendirmesi (Görev 28-B; Görev 43-C ile genel değerlendirme). Görüntüleme: rapor yetkisi (eğitmen + kendi bölümünün başkanı).
/// Kaydetme ve taslak: <see cref="IExamService.GetExamForEditAsync"/> (dersin eğitmeni + açık dönem; kapalı dönemde salt okunur).
/// Taslaklar (kabul edilen önerilerden veya yapay zekâdan) KAYDEDİLMEZ; öğretim elemanı düzenleyip kaydeder. Kaynak satırı kayıt anında
/// sunucuda belirlenir (<see cref="DetermineSource"/>).
/// </summary>
public class ExamEvaluationService(
    AppDbContext db,
    IExamService examService,
    IExamReportService reports,
    IAuditService? audit = null,
    IAiService? ai = null,
    AnonymizationService? anonymization = null,
    AiRequestLogService? aiLogs = null,
    QuestionBankService? bank = null)
{
    private readonly IAuditService _audit = audit ?? new AuditService(db);
    public const int MaxLength = 8000;
    public const string NoAcceptedMessage = "Kabul edilmiş iyileştirme önerisi yok; önce önerileri kabul edin veya değerlendirmeyi kendiniz yazın.";
    public const string NoAiMessage = "Yapay zekâ servisi kullanılamıyor; değerlendirmeyi kendiniz yazabilirsiniz.";
    /// <summary>Taslaktaki bir satır kaydedilen metinde AYNEN geçiyorsa taslak kullanılmış sayılır (başlık gibi kısa satırlar sayılmaz).</summary>
    public const int MinDraftLineLength = 25;
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    // ---------- Saf yardımcılar ----------

    /// <summary>Taslak metni (saf): sınav özeti + kabul edilen önerilerin geçerli metinleri (madde madde).</summary>
    public static string BuildDraft(ExamReport report, IEnumerable<string> acceptedTexts)
    {
        var text = new StringBuilder();
        text.Append($"{report.ExamName} ({report.TermName}) değerlendirmesi: {report.Statistics.Count} öğrenci sınava girdi; ortalama ")
            .Append(report.Statistics.Mean.ToString("0.##", Tr))
            .Append($", başarı oranı (≥ 50) {ImprovementRules.Percent(report.PassRate)}.");
        var measured = report.Outcomes.Where(o => o.Rate is not null).ToList();
        if (measured.Count > 0)
            text.Append(" Öğrenme çıktıları: ").Append(string.Join(", ", measured.Select(o => $"{o.Label} {ImprovementRules.Percent(o.Rate!.Value)}"))).Append('.');
        text.Append("\n\nKararlaştırılan iyileştirmeler:\n");
        foreach (var item in acceptedTexts)
            text.Append("- ").Append(item.Trim()).Append('\n');
        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// Yapay zekâ sonucunu düzenlenebilir metne çevirir: numaralı başlıklar (<see cref="EvaluationHeadings"/>) + "Soru bazlı kısa değerlendirme"
    /// (her soru bir satır "S7: …"). Uzunluk sınırı aşılırsa soru satırları sondan kısaltılır.
    /// </summary>
    public static string FormatDraft(AiEvaluationResult result)
    {
        var parts = result.Sections.Select((s, i) => EvaluationHeadings.Line(i + 1, s.Heading) + "\n" + s.Text.Trim()).ToList();
        if (result.QuestionNotes.Count > 0)
        {
            var heading = EvaluationHeadings.Line(parts.Count + 1, EvaluationHeadings.Questions);
            var lines = result.QuestionNotes.Select(q => $"{q.Heading}: {q.Text.Trim()}").ToList();
            string Join(IEnumerable<string> qs) => string.Join("\n\n", parts.Append(heading + "\n" + string.Join("\n", qs)));
            var text = Join(lines);
            var keep = lines.Count;
            while (text.Length > MaxLength && keep > 0)
                text = Join(lines.Take(--keep).Append($"(… diğer {lines.Count - keep} soru için raporun Soru Bazlı Başarı tablosuna bakın.)"));
            return text.Length > MaxLength ? text[..MaxLength] : text;
        }
        var plain = string.Join("\n\n", parts);
        return plain.Length > MaxLength ? plain[..MaxLength] : plain;
    }

    private static string NormalizeLine(string line) => string.Join(' ', line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string NormalizeText(string text) =>
        string.Join('\n', text.Replace("\r\n", "\n").Split('\n').Select(NormalizeLine)).Trim();

    /// <summary>
    /// Kaynak (saf, sunucuda): taslak yoksa → Öğretim elemanı; metin taslakla aynıysa (boşluk farkı yok sayılır) → Yapay zekâ;
    /// taslağın en az bir içerik satırı (başlık satırları hariç; ≥ <see cref="MinDraftLineLength"/> karakter) metinde aynen geçiyorsa → Yapay zekâ, düzenlendi;
    /// hiçbiri geçmiyorsa öğretim elemanı metni tamamen kendisi yazmıştır → Öğretim elemanı.
    /// </summary>
    public static ExamEvaluationSource DetermineSource(string text, string? aiDraft)
    {
        if (string.IsNullOrWhiteSpace(aiDraft))
            return ExamEvaluationSource.OgretimElemani;
        var saved = NormalizeText(text);
        var draft = NormalizeText(aiDraft);
        if (saved == draft)
            return ExamEvaluationSource.YapayZeka;
        var savedLines = saved.Split('\n').ToHashSet();
        return draft.Split('\n').Any(l => l.Length >= MinDraftLineLength && !EvaluationHeadings.IsHeadingLine(l) && savedLines.Contains(l))
            ? ExamEvaluationSource.YapayZekaDuzenlendi
            : ExamEvaluationSource.OgretimElemani;
    }

    public static string SourceLabel(ExamEvaluationSource source) => source switch
    {
        ExamEvaluationSource.YapayZeka => "Yapay zekâ taslağı, öğretim elemanı tarafından değiştirilmeden onaylandı",
        ExamEvaluationSource.YapayZekaDuzenlendi => "Yapay zekâ taslağı, öğretim elemanı tarafından düzenlendi",
        _ => "Öğretim elemanı tarafından yazıldı"
    };

    // ---------- Okuma ----------

    public async Task<ExamEvaluationInfo> GetAsync(int examId, int userId, UserRole role)
    {
        var view = await examService.GetExamForUserAsync(examId, userId, role);
        if (view.Status != CourseAccessStatus.Allowed)
            return new ExamEvaluationInfo { Status = ExamFileService.MapStatus(view.Status) };
        var edit = await examService.GetExamForEditAsync(examId, userId, role);
        var saved = await db.ExamEvaluations.AsNoTracking().FirstOrDefaultAsync(e => e.ExamId == examId);
        var hasText = !string.IsNullOrWhiteSpace(saved?.Text);
        return new ExamEvaluationInfo
        {
            Status = ExamFileStatus.Ok,
            Text = hasText ? saved!.Text : null,
            UpdatedByName = hasText ? saved!.UpdatedByName : null,
            UpdatedAt = hasText ? saved!.UpdatedAt : null,
            Source = hasText ? saved!.Source : ExamEvaluationSource.OgretimElemani,
            AiModel = hasText && saved!.Source != ExamEvaluationSource.OgretimElemani ? saved.AiModel : null,
            CanEdit = edit.Status == CourseAccessStatus.Allowed && view.Exam!.Status == ExamStatus.Tamamlandi,
            ReadOnlyReason = edit.Status switch
            {
                CourseAccessStatus.Allowed => null,
                CourseAccessStatus.TermClosed => TermClosedText.Message,
                _ => ViewOnlyText.Message
            }
        };
    }

    private async Task<List<string>> AcceptedImprovementsAsync(int examId) =>
        (await db.ImprovementSuggestions.AsNoTracking()
            .Where(s => s.ExamId == examId && (s.Status == ImprovementSuggestionStatus.Kabul || s.Status == ImprovementSuggestionStatus.Duzenlendi))
            .OrderBy(s => s.OrderNo)
            .ToListAsync())
        .Select(s => s.FinalText)
        .ToList();

    /// <summary>Kabul edilen önerilerden taslak (kaydetmez). Kabul edilen öneri yoksa hata.</summary>
    public async Task<ExamEvaluationResult> BuildDraftAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new ExamEvaluationResult { Status = ExamFileService.MapStatus(access.Status) };
        var report = await reports.GetReportAsync(examId, userId, role);
        if (!report.Ok)
            return Invalid("Taslak sadece tamamlanmış sınav için oluşturulabilir.");
        var accepted = await AcceptedImprovementsAsync(examId);
        if (accepted.Count == 0)
            return Invalid(NoAcceptedMessage);
        return new ExamEvaluationResult { Status = ExamFileStatus.Ok, Text = BuildDraft(report, accepted) };
    }

    // ---------- Yapay zekâ taslağı (Görev 43-C) ----------

    private async Task<(ExamEvaluationResult? Error, ExamReport? Report)> CheckAiAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return (new ExamEvaluationResult
            {
                Status = ExamFileService.MapStatus(access.Status),
                Errors = access.Status == CourseAccessStatus.TermClosed ? [TermClosedText.Message] : []
            }, null);
        if (ai is null || anonymization is null || aiLogs is null)
            return (Invalid(NoAiMessage), null);
        var report = await reports.GetReportAsync(examId, userId, role);
        if (!report.Ok)
            return (Invalid("Taslak sadece tamamlanmış sınav için oluşturulabilir."), null);
        if (report.Statistics.Count == 0)
            return (Invalid("Sınava giren öğrenci yok; taslak oluşturulamaz."), null);
        return (null, report);
    }

    private async Task<(AiEvaluationRequest Request, AnonymizedText Masking, string Text)> MaskedRequestAsync(int examId, ExamReport report, int userId, UserRole role)
    {
        var mask = await anonymization!.CreateMaskerAsync();
        int emails = 0, numbers = 0, names = 0;
        AnonymizedText Count(string value)
        {
            var masked = mask(value);
            emails += masked.EmailCount;
            numbers += masked.NumberCount;
            names += masked.NameCount;
            return masked;
        }
        var trends = bank is null ? ExamRepeatTrends.Empty : await bank.GetExamTrendsAsync(examId, userId, role);
        var data = ImprovementService.BuildRequest(report, Count, trends);
        var accepted = (await AcceptedImprovementsAsync(examId)).Select(t => Count(t).Text).ToList();
        var text = ImprovementRules.Describe(data);
        if (accepted.Count > 0)
            text += "\n\nKabul edilen iyileştirme önerileri:\n" + string.Join("\n", accepted.Select(a => "- " + a));
        return (new AiEvaluationRequest(data, accepted), new AnonymizedText(string.Empty, emails, numbers, names), text);
    }

    /// <summary>Gönderilecek (kimliksizleştirilmiş, sadece toplu sayılar) metin; kullanıcı görüp onaylar.</summary>
    public async Task<AiSendPreview> PreviewAiAsync(int examId, int userId, UserRole role)
    {
        var (error, report) = await CheckAiAsync(examId, userId, role);
        if (error is not null)
            return new AiSendPreview { Status = error.Status, Errors = error.Errors };
        var (_, masking, text) = await MaskedRequestAsync(examId, report!, userId, role);
        return new AiSendPreview { Status = ExamFileStatus.Ok, MaskedText = text, Masking = masking, Provider = ai!.ProviderName };
    }

    /// <summary>
    /// Yapay zekâ taslağı: istek sunucuda yeniden kurulur ve kimliksizleştirilir; AiRequestLog + işlem kaydı. Taslak ayrıca saklanır
    /// (kaynak satırı için) ama kaydedilmiş değerlendirme METNİ DEĞİŞMEZ; öğretim elemanı düzenleyip "Kaydet" ile onaylar.
    /// </summary>
    public async Task<ExamEvaluationResult> DraftWithAiAsync(int examId, int userId, UserRole role, CancellationToken cancellationToken = default)
    {
        var (error, report) = await CheckAiAsync(examId, userId, role);
        if (error is not null)
            return error;
        var (request, masking, text) = await MaskedRequestAsync(examId, report!, userId, role);
        var (examLabel, department) = await _audit.DescribeExamAsync(examId);
        var log = new AiRequestLog
        {
            UserId = userId, ExamId = examId, ExamLabel = examLabel, DepartmentId = department,
            Purpose = AiPurposes.ExamEvaluation, Provider = ai!.ProviderName, Anonymized = true,
            MaskedCount = masking.Total, MaskedSummary = masking.Summary, InputLength = text.Length
        };
        var watch = Stopwatch.StartNew();
        AiEvaluationResult result;
        try
        {
            result = await ai.DraftExamEvaluationAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.DurationMs = watch.ElapsedMilliseconds;
            log.Status = AiRequestStatus.Hata;
            log.ErrorMessage = ex is AiException ? ex.Message : "Yapay zekâ sağlayıcısı beklenmeyen bir hata verdi.";
            await aiLogs!.AddAsync(log);
            await _audit.LogAsync(AuditAction.AiRequestSent, userId,
                $"Yapay zekâ isteği başarısız ({AiPurposes.ExamEvaluation}): {examLabel} ({ai.ProviderName}). {log.ErrorMessage}",
                AuditTargets.Exam, examId, department);
            return Invalid($"Yapay zekâ taslağı alınamadı: {log.ErrorMessage} Değerlendirmeyi kendiniz yazabilirsiniz.");
        }

        var draft = FormatDraft(result);
        var model = $"{result.ModelName} {result.ModelVersion}";
        log.DurationMs = watch.ElapsedMilliseconds;
        log.ModelName = result.ModelName;
        log.ModelVersion = result.ModelVersion;
        log.ItemCount = result.Sections.Count + result.QuestionNotes.Count;
        log.Status = AiRequestStatus.Basarili;
        await aiLogs!.AddAsync(log);

        var evaluation = await db.ExamEvaluations.FirstOrDefaultAsync(e => e.ExamId == examId, cancellationToken)
                         ?? db.ExamEvaluations.Add(new ExamEvaluation { ExamId = examId, UpdatedAt = DateTime.UtcNow }).Entity;
        evaluation.AiDraftText = draft;
        evaluation.AiModel = model;
        evaluation.AiDraftAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync(AuditAction.AiRequestSent, userId,
            $"Yapay zekâ isteği ({AiPurposes.ExamEvaluation}): {examLabel} ({ai.ProviderName}, {model}); {result.Sections.Count} başlık, " +
            $"{result.QuestionNotes.Count} soru notu. Taslak kaydedilmedi; öğretim elemanının onayı bekleniyor.",
            AuditTargets.Exam, examId, department);
        return new ExamEvaluationResult { Status = ExamFileStatus.Ok, Text = draft, Model = model };
    }

    // ---------- Kaydet ----------

    public async Task<ExamEvaluationResult> SaveAsync(int examId, string? text, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new ExamEvaluationResult
            {
                Status = ExamFileService.MapStatus(access.Status),
                Errors = access.Status == CourseAccessStatus.TermClosed ? [TermClosedText.Message] : []
            };
        if (access.Exam!.Status != ExamStatus.Tamamlandi)
            return Invalid("Değerlendirme sadece tamamlanmış sınav için yazılır.");
        var value = (text ?? string.Empty).Replace("\r\n", "\n").Trim();
        if (value.Length == 0)
            return Invalid("Değerlendirme metni boş olamaz.");
        if (value.Length > MaxLength)
            return Invalid($"Değerlendirme en fazla {MaxLength} karakter olabilir.");

        var evaluation = await db.ExamEvaluations.FirstOrDefaultAsync(e => e.ExamId == examId);
        var isNew = evaluation is null || string.IsNullOrWhiteSpace(evaluation.Text);
        evaluation ??= db.ExamEvaluations.Add(new ExamEvaluation { ExamId = examId }).Entity;
        var source = DetermineSource(value, evaluation.AiDraftText);
        if (!isNew && evaluation.Text == value && evaluation.Source == source)
            return new ExamEvaluationResult { Status = ExamFileStatus.Ok };
        evaluation.Text = value;
        evaluation.Source = source;
        evaluation.UpdatedAt = DateTime.UtcNow;
        evaluation.UpdatedByUserId = userId;
        evaluation.UpdatedByName = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync() ?? string.Empty;
        await db.SaveChangesAsync();

        var (label, department) = await _audit.DescribeExamAsync(examId);
        await _audit.LogAsync(AuditAction.ExamEvaluationSaved, userId,
            $"Sınavın değerlendirmesi {(isNew ? "yazıldı" : "güncellendi")}: {label} ({value.Length} karakter; kaynak: {SourceLabel(source)}" +
            $"{(source == ExamEvaluationSource.OgretimElemani ? "" : $", {evaluation.AiModel}")}): \"{(value.Length > 300 ? value[..300] + "…" : value)}\"",
            AuditTargets.Exam, examId, department);
        return new ExamEvaluationResult { Status = ExamFileStatus.Ok };
    }

    private static ExamEvaluationResult Invalid(string error) => new() { Status = ExamFileStatus.Invalid, Errors = [error] };
}
