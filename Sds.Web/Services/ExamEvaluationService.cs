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
}

public class ExamEvaluationResult
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    /// <summary>Taslak (BuildDraftAsync).</summary>
    public string? Text { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>
/// Sınavın Değerlendirmesi (Görev 28-B). Görüntüleme: rapor yetkisi (eğitmen + kendi bölümünün başkanı). Kaydetme:
/// <see cref="IExamService.GetExamForEditAsync"/> (dersin eğitmeni + açık dönem; kapalı dönemde salt okunur). Taslak, kabul edilen
/// (veya düzenlenerek kabul edilen) iyileştirme önerilerinden ve raporun özet sayılarından oluşturulur; KAYDEDİLMEZ, öğretim elemanı düzenleyip kaydeder.
/// </summary>
public class ExamEvaluationService(AppDbContext db, IExamService examService, IExamReportService reports, IAuditService? audit = null)
{
    private readonly IAuditService _audit = audit ?? new AuditService(db);
    public const int MaxLength = 4000;
    public const string NoAcceptedMessage = "Kabul edilmiş iyileştirme önerisi yok; önce önerileri kabul edin veya değerlendirmeyi kendiniz yazın.";
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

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

    public async Task<ExamEvaluationInfo> GetAsync(int examId, int userId, UserRole role)
    {
        var view = await examService.GetExamForUserAsync(examId, userId, role);
        if (view.Status != CourseAccessStatus.Allowed)
            return new ExamEvaluationInfo { Status = ExamFileService.MapStatus(view.Status) };
        var edit = await examService.GetExamForEditAsync(examId, userId, role);
        var saved = await db.ExamEvaluations.AsNoTracking().FirstOrDefaultAsync(e => e.ExamId == examId);
        return new ExamEvaluationInfo
        {
            Status = ExamFileStatus.Ok,
            Text = saved?.Text,
            UpdatedByName = saved?.UpdatedByName,
            UpdatedAt = saved?.UpdatedAt,
            CanEdit = edit.Status == CourseAccessStatus.Allowed && view.Exam!.Status == ExamStatus.Tamamlandi,
            ReadOnlyReason = edit.Status switch
            {
                CourseAccessStatus.Allowed => null,
                CourseAccessStatus.TermClosed => TermClosedText.Message,
                _ => ViewOnlyText.Message
            }
        };
    }

    /// <summary>Kabul edilen önerilerden taslak (kaydetmez). Kabul edilen öneri yoksa hata.</summary>
    public async Task<ExamEvaluationResult> BuildDraftAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new ExamEvaluationResult { Status = ExamFileService.MapStatus(access.Status) };
        var report = await reports.GetReportAsync(examId, userId, role);
        if (!report.Ok)
            return Invalid("Taslak sadece tamamlanmış sınav için oluşturulabilir.");
        var accepted = (await db.ImprovementSuggestions.AsNoTracking()
                .Where(s => s.ExamId == examId && (s.Status == ImprovementSuggestionStatus.Kabul || s.Status == ImprovementSuggestionStatus.Duzenlendi))
                .OrderBy(s => s.OrderNo)
                .ToListAsync())
            .Select(s => s.FinalText)
            .ToList();
        if (accepted.Count == 0)
            return Invalid(NoAcceptedMessage);
        return new ExamEvaluationResult { Status = ExamFileStatus.Ok, Text = BuildDraft(report, accepted) };
    }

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
        var value = (text ?? string.Empty).Trim();
        if (value.Length == 0)
            return Invalid("Değerlendirme metni boş olamaz.");
        if (value.Length > MaxLength)
            return Invalid($"Değerlendirme en fazla {MaxLength} karakter olabilir.");

        var evaluation = await db.ExamEvaluations.FirstOrDefaultAsync(e => e.ExamId == examId);
        var isNew = evaluation is null;
        evaluation ??= db.ExamEvaluations.Add(new ExamEvaluation { ExamId = examId }).Entity;
        if (!isNew && evaluation.Text == value)
            return new ExamEvaluationResult { Status = ExamFileStatus.Ok };
        evaluation.Text = value;
        evaluation.UpdatedAt = DateTime.UtcNow;
        evaluation.UpdatedByUserId = userId;
        evaluation.UpdatedByName = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync() ?? string.Empty;
        await db.SaveChangesAsync();

        var (label, department) = await _audit.DescribeExamAsync(examId);
        await _audit.LogAsync(AuditAction.ExamEvaluationSaved, userId,
            $"Sınavın değerlendirmesi {(isNew ? "yazıldı" : "güncellendi")}: {label} ({value.Length} karakter): \"{(value.Length > 300 ? value[..300] + "…" : value)}\"",
            AuditTargets.Exam, examId, department);
        return new ExamEvaluationResult { Status = ExamFileStatus.Ok };
    }

    private static ExamEvaluationResult Invalid(string error) => new() { Status = ExamFileStatus.Invalid, Errors = [error] };
}
