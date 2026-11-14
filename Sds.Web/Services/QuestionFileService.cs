using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Yüklenmiş bir soru dosyası (içerik hariç).</summary>
public record QuestionFileInfo(string Booklet, string FileName, long SizeBytes, DateTime UploadedAt, string? UploadedBy);

public class QuestionFilesState
{
    public ExamFileStatus Status { get; init; }
    public List<QuestionFileInfo> Files { get; init; } = [];
    /// <summary>Sınav tamamlandı: dosyalar değiştirilemez (optik dosyası gibi).</summary>
    public bool Locked { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
}

public class QuestionFileResult
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    /// <summary>Aynı kitapçığın önceki dosyası değiştirildi.</summary>
    public bool Replaced { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>
/// Soru dosyası (PDF/Word) yükleme — Yönerge §3 adım 1 (Görev 26). İsteğe bağlı; kitapçık başına bir dosya; sadece çoktan seçmeli
/// veya karma sınavda (karmada çoktan seçmeli bölüm için). Yetki: sınavı düzenleyebilen (sunucuda). Tamamlanmış sınavda kilitli.
/// Yükleme/değiştirme/silme işlem kaydına yazılır. Dosya değişince/silinince o kitapçığın ONAYLANMAMIŞ yapay zekâ taslağı silinir.
/// </summary>
public interface IQuestionFileService
{
    Task<QuestionFilesState> GetFilesAsync(int examId, int userId, UserRole role);

    Task<QuestionFileResult> UploadAsync(int examId, string booklet, ExamUploadFile file, int userId, UserRole role);

    Task<QuestionFileResult> DeleteAsync(int examId, string booklet, int userId, UserRole role);
}

public class QuestionFileService(AppDbContext db, IExamService examService, IAuditService? audit = null) : IQuestionFileService
{
    public const long MaxFileSize = 10 * 1024 * 1024;
    public const string Booklets = "ABCD";

    private readonly IAuditService _audit = audit ?? new AuditService(db);

    public async Task<QuestionFilesState> GetFilesAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new QuestionFilesState { Status = ExamFileService.MapStatus(access.Status) };

        var files = await db.ExamQuestionFiles.AsNoTracking()
            .Where(f => f.ExamId == examId)
            .OrderBy(f => f.Booklet)
            .Select(f => new { f.Booklet, f.FileName, f.SizeBytes, f.UploadedAt, f.UploadedByUserId })
            .ToListAsync();
        var userIds = files.Where(f => f.UploadedByUserId != null).Select(f => f.UploadedByUserId!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName);

        return new QuestionFilesState
        {
            Status = ExamFileStatus.Ok,
            Locked = access.Exam!.Status == ExamStatus.Tamamlandi,
            Files = files.Select(f => new QuestionFileInfo(f.Booklet, f.FileName, f.SizeBytes, f.UploadedAt,
                f.UploadedByUserId is int id ? names.GetValueOrDefault(id) : null)).ToList()
        };
    }

    public async Task<QuestionFileResult> UploadAsync(int examId, string booklet, ExamUploadFile file, int userId, UserRole role)
    {
        var check = await CheckEditAsync(examId, booklet, userId, role);
        if (check is not null)
            return check;

        if (!QuestionTextExtractor.IsSupported(file.FileName))
            return Invalid($"{file.FileName}: soru dosyası PDF (.pdf) veya Word (.docx) olmalıdır.");
        var content = await ReadLimitedAsync(file.Content);
        if (content is null)
            return Invalid($"{file.FileName}: dosya en fazla {MaxFileSize / 1024 / 1024} MB olabilir.");

        // Metin yüklemede çıkarılır: okunamayan dosya kaydedilmez
        var extracted = QuestionTextExtractor.Extract(content, file.FileName);
        if (!extracted.Ok)
            return Invalid(extracted.Error!);

        var existing = await db.ExamQuestionFiles.FirstOrDefaultAsync(f => f.ExamId == examId && f.Booklet == booklet);
        var oldName = existing?.FileName;
        if (existing is null)
        {
            existing = new ExamQuestionFile { ExamId = examId, Booklet = booklet };
            db.ExamQuestionFiles.Add(existing);
        }
        existing.FileName = Path.GetFileName(file.FileName);
        existing.ContentType = QuestionTextExtractor.ContentType(file.FileName);
        existing.Content = content;
        existing.SizeBytes = content.Length;
        existing.ExtractedText = extracted.Text;
        existing.UploadedAt = DateTime.UtcNow;
        existing.UploadedByUserId = userId;
        await db.SaveChangesAsync();
        await DeleteDraftAsync(db, examId, booklet);

        var (label, department) = await _audit.DescribeExamAsync(examId);
        var size = $"{Math.Max(1, content.Length / 1024)} KB";
        if (oldName is null)
            await _audit.LogAsync(AuditAction.QuestionFileUploaded, userId,
                $"Soru dosyası yüklendi: {label} · Kitapçık {booklet} ({existing.FileName}, {size}).", AuditTargets.Exam, examId, department);
        else
            await _audit.LogAsync(AuditAction.QuestionFileReplaced, userId,
                $"Soru dosyası değiştirildi: {label} · Kitapçık {booklet} ({oldName} → {existing.FileName}, {size}).", AuditTargets.Exam, examId, department);
        return new QuestionFileResult { Status = ExamFileStatus.Ok, Replaced = oldName is not null };
    }

    public async Task<QuestionFileResult> DeleteAsync(int examId, string booklet, int userId, UserRole role)
    {
        var check = await CheckEditAsync(examId, booklet, userId, role);
        if (check is not null)
            return check;

        var existing = await db.ExamQuestionFiles.FirstOrDefaultAsync(f => f.ExamId == examId && f.Booklet == booklet);
        if (existing is null)
            return Invalid($"Kitapçık {booklet} için soru dosyası yok.");
        db.ExamQuestionFiles.Remove(existing);
        await db.SaveChangesAsync();
        await DeleteDraftAsync(db, examId, booklet);

        var (label, department) = await _audit.DescribeExamAsync(examId);
        await _audit.LogAsync(AuditAction.QuestionFileDeleted, userId,
            $"Soru dosyası silindi: {label} · Kitapçık {booklet} ({existing.FileName}).", AuditTargets.Exam, examId, department);
        return new QuestionFileResult { Status = ExamFileStatus.Ok };
    }

    // Yetki + sınav türü + kilit + kitapçık harfi; sorun yoksa null
    private async Task<QuestionFileResult?> CheckEditAsync(int examId, string booklet, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new QuestionFileResult { Status = ExamFileService.MapStatus(access.Status) };
        if (!MixedExam.HasMultipleChoice(access.Exam!.Format))
            return Invalid("Soru dosyası sadece çoktan seçmeli (veya karma) sınavlar içindir.");
        if (access.Exam.Status == ExamStatus.Tamamlandi)
            return Invalid(ExamService.LockedMessage);
        if (booklet is not { Length: 1 } || !Booklets.Contains(booklet[0]))
            return Invalid($"Geçersiz kitapçık: {booklet}.");
        return null;
    }

    /// <summary>
    /// Kitapçığın ONAYLANMAMIŞ yapay zekâ taslağını siler (dosya değişti/silindi: taslak eski dosyadan). Onaylanmış satırlar
    /// (soru metni + yapay zekâ önerisi + onaylanan cevap) kalır: kayıtlı cevap anahtarının kaynağıdır.
    /// </summary>
    public static Task DeleteDraftAsync(AppDbContext db, int examId, string booklet) =>
        db.BookletQuestions.Where(q => q.ExamId == examId && q.Booklet == booklet && q.ApprovedAt == null).ExecuteDeleteAsync();

    private static async Task<byte[]?> ReadLimitedAsync(Stream stream)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk)) > 0)
        {
            if (buffer.Length + read > MaxFileSize)
                return null;
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    private static QuestionFileResult Invalid(params string[] errors) =>
        new() { Status = ExamFileStatus.Invalid, Errors = [.. errors] };
}
