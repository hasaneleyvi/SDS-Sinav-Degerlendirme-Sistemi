using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class ExamFileService(
    AppDbContext db,
    IExamService examService,
    IOptikParser optikParser,
    IClassListReader classListReader,
    IAuditService? audit = null,
    IErrorLogService? errorLog = null) : IExamFileService
{
    // Görev 31 (Not 19): yükleme işlem kaydına yazılır (testlerde verilmezse aynı veritabanıyla)
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    /// <summary>Görev 37 (Madde 12): bozuk optik dosyasında kullanıcıya gösterilen mesaj.</summary>
    public const string CorruptOptikMessage =
        "Optik dosyasında okunabilir öğrenci satırı bulunamadı. Dosya bozuk veya seçilen optik şablonuna uygun değil olabilir; " +
        "optik okuyucunun ürettiği .txt dosyasını yeniden seçin.";

    /// <summary>
    /// Görev 37 (Madde 12): bozuk dosya Hata Kayıtları'na "Uyarı" düzeyinde yazılır (kullanıcının fakültesiyle görünür; Dekanlık görür).
    /// Kullanıcı sadece Türkçe mesajı görür; ayrıntı (dosya adı, asıl hata) kayıtta.
    /// </summary>
    private async Task LogCorruptFileAsync(int examId, int userId, string fileName, string userMessage, Exception? inner = null)
    {
        if (errorLog is null)
            return;
        var error = new InvalidDataException($"Bozuk dosya yüklendi (Adım 1): {fileName} — {userMessage}", inner);
        await errorLog.LogAsync(error, $"/sinav/{examId} (Adım 1: Dosya Yükleme)", userId, "Uyarı");
    }

    public const long MaxFileSize = 5 * 1024 * 1024;

    public const int StepPreviewRowCount = 5;

    public async Task<OptikPreviewResult> PreviewOptikAsync(int examId, Stream optik, int? optikTemplateId, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new OptikPreviewResult { Status = OptikSettingsStatus.Forbidden };
        // Görev 36: sadece dersin fakültesinin şablonları seçilebilir (başka fakültenin şablonu "bulunamadı")
        var setting = await OptikTemplateStore.ResolveForUploadAsync(db, optikTemplateId, await FacultyScope.OfCourseAsync(db, access.Exam!.CourseId));
        if (setting is null)
            return new OptikPreviewResult { Status = OptikSettingsStatus.Invalid, Errors = [TemplateMissing] };

        var errors = new List<string>();
        var buffer = await ReadLimitedAsync(new ExamUploadFile("optik", optik), errors);
        if (buffer is null)
            return new OptikPreviewResult { Status = OptikSettingsStatus.Invalid, Errors = errors };
        return OptikSettingsService.BuildPreview(optikParser, buffer, setting, StepPreviewRowCount);
    }

    public const string TemplateMissing = "Seçilen optik şablonu bulunamadı veya pasif; başka bir şablon seçin.";

    public async Task<ExamFileUploadResult> UploadAsync(
        int examId, ExamUploadFile optik, IReadOnlyList<ExamUploadFile> classLists, int userId, UserRole role,
        int? optikTemplateId = null)
    {
        // Yetki kontrolü sunucuda: sınavın dersine erişimi olmayan kullanıcı işlem yapamaz
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return Fail(MapStatus(access.Status));
        if (!MixedExam.HasMultipleChoice(access.Exam!.Format))
            return Fail(ExamFileStatus.Invalid, "Dosya yükleme sadece çoktan seçmeli sınavlar içindir.");
        // Düzenleme modu: tamamlanmış sınavın dosyaları değiştirilemez (puanlar ve eşleşmeler silinirdi)
        if (access.Exam.Status == ExamStatus.Tamamlandi)
            return Fail(ExamFileStatus.Invalid, ExamService.LockedMessage);

        var errors = new List<string>();
        if (!HasExtension(optik.FileName, ".txt"))
            errors.Add($"{optik.FileName}: Optik dosyası .txt olmalıdır.");
        if (classLists.Count == 0)
            errors.Add("En az bir sınıf listesi dosyası seçilmelidir.");
        foreach (var file in classLists.Where(f => !HasExtension(f.FileName, ".xlsx")))
            errors.Add($"{file.FileName}: Sınıf listesi .xlsx olmalıdır.");

        var optikBuffer = await ReadLimitedAsync(optik, errors);
        var listBuffers = new List<MemoryStream>();
        foreach (var file in classLists)
        {
            var buffer = await ReadLimitedAsync(file, errors);
            if (buffer != null) listBuffers.Add(buffer);
        }
        if (errors.Count > 0 || optikBuffer is null)
            return Fail(ExamFileStatus.Invalid, errors.ToArray());

        // Seçilen şablonun güncel sürümü (seçilmediyse varsayılan şablon)
        // Görev 36: sadece dersin fakültesinin şablonları seçilebilir (başka fakültenin şablonu "bulunamadı")
        var setting = await OptikTemplateStore.ResolveForUploadAsync(db, optikTemplateId, await FacultyScope.OfCourseAsync(db, access.Exam!.CourseId));
        if (setting is null)
            return Fail(ExamFileStatus.Invalid, optikTemplateId is null
                ? "Optik form ayarı bulunamadı; yönetici ayarlarını kontrol edin."
                : TemplateMissing);

        OptikParseResult optikResult;
        try
        {
            optikResult = optikParser.Parse(optikBuffer, setting);
        }
        catch (Exception ex)
        {
            // Görev 37 (Madde 12): okuma sırasında beklenmeyen hata — kullanıcıya Türkçe mesaj, ayrıntı Hata Kayıtları'na
            await LogCorruptFileAsync(examId, userId, optik.FileName, CorruptOptikMessage, ex);
            return Fail(ExamFileStatus.Invalid, $"{optik.FileName}: {CorruptOptikMessage}");
        }
        var listResult = classListReader.Read(listBuffers);

        if (optikResult.Records.Count == 0)
        {
            errors.Add($"{optik.FileName}: {CorruptOptikMessage}");
            await LogCorruptFileAsync(examId, userId, optik.FileName, CorruptOptikMessage);
        }
        errors.AddRange(listResult.Errors);
        // Sınıf listesi: "Dosya 2: …" → kayıtta dosyanın adı
        foreach (var (message, failure) in listResult.ReadFailures)
        {
            var index = int.TryParse(message.Split(':')[0].Replace("Dosya ", ""), out var n) ? n - 1 : -1;
            var name = index >= 0 && index < classLists.Count ? classLists[index].FileName : "sınıf listesi";
            await LogCorruptFileAsync(examId, userId, name, message, failure);
        }
        if (listResult.Students.Count == 0 && listResult.Errors.Count == 0)
            errors.Add("Sınıf listesinde öğrenci bulunamadı.");
        if (errors.Count > 0)
            return Fail(ExamFileStatus.Invalid, errors.ToArray());

        var answerLength = AnswerLength(setting);

        // Önceki yükleme ve anahtar silinir, yenisi tek işlemde yazılır
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.ExamScores.Where(s => s.ExamId == examId).ExecuteDeleteAsync();
        await db.StudentMatches.Where(m => m.ExamId == examId).ExecuteDeleteAsync();
        await db.OptikRecords.Where(r => r.ExamId == examId).ExecuteDeleteAsync();
        await db.ClassListEntries.Where(c => c.ExamId == examId).ExecuteDeleteAsync();
        await db.AnswerKeyItems.Where(k => k.ExamId == examId).ExecuteDeleteAsync();
        // Görev 26: yapay zekâ önerisinden onaylanan satırlar taslağa döner (soru metinleri kalır)
        await AiAnswerKeyService.ClearApprovalsAsync(db, examId);

        foreach (var key in optikResult.KeyLines)
        {
            db.OptikRecords.Add(new OptikRecord
            {
                ExamId = examId,
                LineNumber = key.LineNumber,
                Booklet = key.Booklet ?? string.Empty,
                Answers = key.Answers.PadRight(answerLength),
                IsKeyLine = true
            });
        }
        foreach (var record in optikResult.Records)
        {
            db.OptikRecords.Add(new OptikRecord
            {
                ExamId = examId,
                LineNumber = record.LineNumber,
                StudentNoRaw = record.StudentNoRaw.Trim(),
                Name = record.Name,
                Booklet = record.Booklet ?? string.Empty,
                Answers = new string(record.Answers.Select(a => a ?? ' ').ToArray())
            });
        }
        foreach (var student in listResult.Students)
        {
            db.ClassListEntries.Add(new ClassListEntry
            {
                ExamId = examId,
                StudentNumber = student.StudentNumber,
                FullName = student.FullName
            });
        }

        // Dosyalar değişti: eski cevap anahtarı geçersiz, sihirbaz 1. adımda kalır
        var exam = await db.Exams.FirstAsync(e => e.Id == examId);
        // Görev 37 (Madde 17): soru sayısı varsayılanı = anahtar satırındaki son dolu cevaba kadar (Adım 2'de değiştirilebilir;
        // en fazla şablonun cevap alanı). Anahtar satırı yoksa cevap alanının tamamı (eski davranış).
        var questionCount = AnswerKeyService.DefaultQuestionCount(optikResult.KeyLines.Select(k => k.Answers), answerLength);
        if (MixedExam.IsMixed(exam.Format))
        {
            // Karma: açık uçlu sorular N+1'den devam eder; ÇS soru sayısı değiştiyse numaralar kaydırılır.
            // Listeden çıkan öğrencilerin açık uçlu puanları silinir (açık uçlu sınıf listesi kuralıyla aynı).
            await MixedExam.RenumberOpenQuestionsAsync(db, examId, exam.QuestionCount, questionCount);
            var numbers = listResult.Students.Select(s => s.StudentNumber).ToList();
            await db.QuestionScores.Where(s => s.ExamId == examId && !numbers.Contains(s.StudentNumber)).ExecuteDeleteAsync();
        }
        exam.KeyBookletsSaved = string.Empty;
        // Görev 31-B: optik dosyasında birden fazla cevap anahtarı satırı (örn. A ve B) varsa "Kitapçık Sayısı" varsayılanı
        // satır sayısı olur (2 satır → "2 kitapçık (A, B)"); Adım 2'de her kitapçıkta kendi satırı seçili gelir, kullanıcı değiştirebilir.
        if (BookletCountFromKeyLines(optikResult.KeyLines.Count) is int bookletCount)
            exam.BookletCount = bookletCount;
        exam.QuestionCount = questionCount;
        exam.OptikFileName = optik.FileName;
        exam.OptikFormSettingId = setting.Id;
        exam.ClassListFileNames = JoinFileNames(classLists);
        SetClassListLayout(exam, listResult);
        if (exam.CurrentStep > 1) exam.CurrentStep = 1;

        await db.SaveChangesAsync();
        await tx.CommitAsync();

        await _audit.LogExamAsync(AuditAction.OptikFileUploaded, userId, examId,
            $"optik dosyası ({optik.FileName}, {optikResult.Records.Count} kayıt) ve öğrenci listesi ({exam.ClassListFileNames}, {listResult.Students.Count} öğrenci) yüklendi.");

        return new ExamFileUploadResult
        {
            Status = ExamFileStatus.Ok,
            OptikRecordCount = optikResult.Records.Count,
            KeyLineCount = optikResult.KeyLines.Count,
            StudentCount = listResult.Students.Count,
            Warnings = [.. optikResult.Warnings, .. listResult.Warnings]
        };
    }

    public async Task<ExamFileSummary> GetSummaryAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new ExamFileSummary(MapStatus(access.Status), 0, 0, 0);

        var keyLines = await db.OptikRecords.CountAsync(r => r.ExamId == examId && r.IsKeyLine);
        var records = await db.OptikRecords.CountAsync(r => r.ExamId == examId && !r.IsKeyLine);
        var students = await db.ClassListEntries.CountAsync(c => c.ExamId == examId);
        var exam = await db.Exams.AsNoTracking()
            .Include(e => e.OptikFormSetting).ThenInclude(s => s!.OptikTemplate)
            .FirstAsync(e => e.Id == examId);
        return new ExamFileSummary(ExamFileStatus.Ok, records, keyLines, students)
        {
            OptikFileName = exam.OptikFileName,
            ClassListFileNames = exam.ClassListFileNames,
            OptikTemplateLabel = exam.OptikFormSetting is { } s ? OptikTemplateStore.Label(s.OptikTemplate?.Name, s.Version) : null,
            OptikTemplateId = exam.OptikFormSetting?.OptikTemplateId,
            CourseId = exam.CourseId
        };
    }

    /// <summary>Görev 34: OBİS Excel için yüklenen listenin sayfa adı ve başlık sırası (ilk dosya).</summary>
    internal static void SetClassListLayout(Exam exam, ClassListResult list)
    {
        exam.ClassListSheetName = string.IsNullOrWhiteSpace(list.SheetName) ? null : list.SheetName.Length <= 31 ? list.SheetName : list.SheetName[..31];
        var headers = string.Join(";", list.Headers);
        exam.ClassListHeaders = headers.Length is > 0 and <= 500 ? headers : null;
    }

    /// <summary>
    /// Görev 31-B: optikteki cevap anahtarı satırı sayısından varsayılan kitapçık sayısı (2–4 satır → o sayı);
    /// 0 veya 1 satırda null (mevcut ayar korunur), 4'ten fazlası 4.
    /// </summary>
    public static int? BookletCountFromKeyLines(int keyLineCount) =>
        keyLineCount >= 2 ? Math.Min(keyLineCount, AnswerKeyService.MaxBooklets) : null;

    /// <summary>Dosya adlarını virgülle birleştirir (sütun sınırı 2000 karakter).</summary>
    internal static string JoinFileNames(IEnumerable<ExamUploadFile> files)
    {
        var joined = string.Join(", ", files.Select(f => Path.GetFileName(f.FileName)));
        return joined.Length <= 2000 ? joined : joined[..2000];
    }

    /// <summary>Optik form ayarından soru sayısı (cevap alanı - varsa kitapçık karakteri).</summary>
    public static int AnswerLength(OptikFormSetting s) =>
        s.AnswersLength - (s.BookletInFirstChar ? 1 : 0);

    internal static ExamFileStatus MapStatus(CourseAccessStatus status) => status switch
    {
        CourseAccessStatus.NotFound => ExamFileStatus.NotFound,
        CourseAccessStatus.Forbidden => ExamFileStatus.Forbidden,
        // Kapalı dönem: değişiklik yetkisi yok
        CourseAccessStatus.TermClosed => ExamFileStatus.Forbidden,
        _ => ExamFileStatus.Ok
    };

    private static ExamFileUploadResult Fail(ExamFileStatus status, params string[] errors) =>
        new() { Status = status, Errors = [.. errors] };

    private static bool HasExtension(string fileName, string extension) =>
        fileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

    // En fazla MaxFileSize bayt okur; fazlası hata
    internal static async Task<MemoryStream?> ReadLimitedAsync(ExamUploadFile file, List<string> errors)
    {
        var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await file.Content.ReadAsync(chunk)) > 0)
        {
            if (buffer.Length + read > MaxFileSize)
            {
                errors.Add($"{file.FileName}: Dosya en fazla 5 MB olabilir.");
                return null;
            }
            buffer.Write(chunk, 0, read);
        }
        buffer.Position = 0;
        return buffer;
    }
}
