using System.Diagnostics;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>"Yapay Zekâ ile Öner" kullanılabilir mi (kitapçık eşleştirme).</summary>
public class AiBookletMapState
{
    public ExamFileStatus Status { get; init; }
    public bool Available { get; init; }
    public string? UnavailableReason { get; init; }
    public string Provider { get; init; } = string.Empty;
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>
/// Görev 43-A: yapay zekânın önerdiği eşleştirme (KAYDEDİLMEZ; ekrandaki tabloya gelir). Rows / Options BookletMapState ile aynı biçim
/// (kitapçık → A soru sırasıyla soru no / şık eşlemesi). Notes: önerilemeyen veya kontrol edilmesi gereken sorular.
/// </summary>
public class AiBookletMapSuggestion
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public Dictionary<string, int?[]> Rows { get; init; } = [];
    public Dictionary<string, string?[]> Options { get; init; } = [];
    public List<string> Notes { get; init; } = [];
    public string Model { get; init; } = string.Empty;
    public int Suggested { get; init; }
    public int Total { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>
/// Görev 43-A (madde 9): kitapçıklar arası soru + şık eşleştirmesinin yapay zekâ önerisi. Görev 26/27 ile aynı akış:
/// 1) <see cref="PreviewAsync"/>: A ve diğer kitapçıkların soru/seçenek metinleri (Görev 26'da saklanan <see cref="BookletQuestion"/>)
///    KİMLİKSİZLEŞTİRİLİP kullanıcıya gösterilir. 2) <see cref="SuggestAsync"/>: onaylanınca sağlayıcıya gider (AiRequestLog amaç
///    "Kitapçık eşleştirme" + işlem kaydı); sonuç sadece ekrana döner. 3) Öğretim elemanı düzeltir ve "Kaydet" ile ONAYLAR
///    (<see cref="ILearningOutcomeService.SaveBookletMapAsync(int, Dictionary{string, int?[]}, Dictionary{string, string?[]}?, int, UserRole, string?)"/>).
/// Kaydedilmemiş eşleştirmeyle sınav tamamlanamaz (değerlendirme başlamaz): <see cref="LearningOutcomeService.CompleteExamAsync"/>.
/// </summary>
public class AiBookletMapService(
    AppDbContext db,
    IExamService examService,
    IAiService ai,
    AnonymizationService anonymization,
    AiRequestLogService aiLogs,
    IAuditService? audit = null)
{
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    public const string NoTextReason =
        "Soru metinleri yok: Adım 1'de her kitapçığın soru dosyasını yükleyip Adım 2'de \"Soru dosyasından (Yapay Zekâ)\" ile ayrıştırın. " +
        "Elle eşleştirme her zaman kullanılabilir.";

    public async Task<AiBookletMapState> GetStateAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new AiBookletMapState { Status = ExamFileService.MapStatus(access.Status) };
        var (_, _, reason) = await LoadAsync(examId);
        return new AiBookletMapState { Status = ExamFileStatus.Ok, Available = reason is null, UnavailableReason = reason, Provider = ai.ProviderName };
    }

    // Sınav ve kitapçık başına metni olan sorular; kullanılamıyorsa nedeni
    private async Task<(Exam Exam, Dictionary<string, List<BookletQuestion>> Questions, string? Reason)> LoadAsync(int examId)
    {
        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        var questions = (await db.BookletQuestions.AsNoTracking()
                .Where(q => q.ExamId == examId && q.QuestionNo <= exam.QuestionCount)
                .OrderBy(q => q.QuestionNo).ToListAsync())
            .Where(q => !string.IsNullOrWhiteSpace(q.Text))
            .GroupBy(q => q.Booklet)
            .ToDictionary(g => g.Key, g => g.ToList());
        string? reason = null;
        if (exam.BookletCount < 2 || !MixedExam.HasMultipleChoice(exam.Format))
            reason = "Tek kitapçıklı sınavda eşleştirme gerekmez.";
        else if (!questions.ContainsKey("A") || LearningOutcomeService.OtherBooklets(exam.BookletCount).Any(b => !questions.ContainsKey(b)))
            reason = NoTextReason;
        return (exam, questions, reason);
    }

    public async Task<AiSendPreview> PreviewAsync(int examId, int userId, UserRole role)
    {
        var (error, data) = await CheckAsync(examId, userId, role);
        if (error is not null)
            return new AiSendPreview { Status = ExamFileStatus.Invalid, Errors = [error] };
        var (_, masking, text) = await BuildRequestsAsync(data!.Value.Exam, data.Value.Questions);
        return new AiSendPreview { Status = ExamFileStatus.Ok, MaskedText = text, Masking = masking, Provider = ai.ProviderName };
    }

    private async Task<(string? Error, (Exam Exam, Dictionary<string, List<BookletQuestion>> Questions)? Data)> CheckAsync(
        int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return ("Bu sınavı düzenleme yetkiniz yok.", null);
        var (exam, questions, reason) = await LoadAsync(examId);
        return reason is null ? (null, (exam, questions)) : (reason, null);
    }

    // Her metin ve seçenek AYRI kimliksizleştirilir (Anonymizer); kitapçık başına bir istek
    private async Task<(List<AiBookletMapRequest> Requests, AnonymizedText Masking, string Text)> BuildRequestsAsync(
        Exam exam, Dictionary<string, List<BookletQuestion>> questions)
    {
        var mask = await anonymization.CreateMaskerAsync();
        int emails = 0, numbers = 0, names = 0;
        string Mask(string? value)
        {
            if (string.IsNullOrEmpty(value))
                return value ?? string.Empty;
            var masked = mask(value);
            emails += masked.EmailCount;
            numbers += masked.NumberCount;
            names += masked.NameCount;
            return masked.Text;
        }
        List<AiBookletQuestion> Convert(IEnumerable<BookletQuestion> list) =>
            list.Select(q => new AiBookletQuestion(q.QuestionNo, Mask(q.Text), q.Options.Select(o => o is null ? null : Mask(o)).ToList())).ToList();

        var main = Convert(questions["A"]);
        var requests = LearningOutcomeService.OtherBooklets(exam.BookletCount)
            .Select(b => new AiBookletMapRequest(b, main, Convert(questions[b]))).ToList();

        var text = new StringBuilder();
        void Append(string title, IEnumerable<AiBookletQuestion> list)
        {
            text.Append(title).Append('\n');
            foreach (var q in list)
            {
                text.Append(q.QuestionNo).Append(". ").Append(q.Text).Append('\n');
                for (var i = 0; i < q.Options.Count; i++)
                    if (q.Options[i] is { } option)
                        text.Append("   ").Append(BookletOptions.Letters[i]).Append(") ").Append(option).Append('\n');
            }
            text.Append('\n');
        }
        Append("A KİTAPÇIĞI (ana)", main);
        foreach (var r in requests)
            Append($"{r.Booklet} KİTAPÇIĞI", r.Questions);
        return (requests, new AnonymizedText(string.Empty, emails, numbers, names), text.ToString());
    }

    public async Task<AiBookletMapSuggestion> SuggestAsync(int examId, int userId, UserRole role, CancellationToken cancellationToken = default)
    {
        var (error, data) = await CheckAsync(examId, userId, role);
        if (error is not null)
            return new AiBookletMapSuggestion { Status = ExamFileStatus.Invalid, Errors = [error] };
        var (exam, questions) = data!.Value;
        var (requests, masking, text) = await BuildRequestsAsync(exam, questions);
        var (examLabel, department) = await _audit.DescribeExamAsync(examId);
        var log = new AiRequestLog
        {
            UserId = userId, ExamId = examId, ExamLabel = examLabel, DepartmentId = department,
            Purpose = AiPurposes.BookletMatching, Provider = ai.ProviderName, Anonymized = true,
            MaskedCount = masking.Total, MaskedSummary = masking.Summary, InputLength = text.Length
        };

        var watch = Stopwatch.StartNew();
        var results = new List<(string Booklet, AiBookletMapResult Result)>();
        try
        {
            foreach (var request in requests)
                results.Add((request.Booklet, await ai.SuggestBookletMapAsync(request, cancellationToken)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.DurationMs = watch.ElapsedMilliseconds;
            log.Status = AiRequestStatus.Hata;
            log.ErrorMessage = ex is AiException ? ex.Message : "Yapay zekâ sağlayıcısı beklenmeyen bir hata verdi.";
            await aiLogs.AddAsync(log);
            await _audit.LogAsync(AuditAction.AiRequestSent, userId,
                $"Yapay zekâ isteği başarısız ({AiPurposes.BookletMatching}): {examLabel} ({ai.ProviderName}). {log.ErrorMessage}",
                AuditTargets.Exam, examId, department);
            return new AiBookletMapSuggestion { Status = ExamFileStatus.Invalid, Errors = [$"Yapay zekâ önerisi alınamadı: {log.ErrorMessage}"] };
        }

        var suggestion = Normalize(results, exam.QuestionCount);
        log.DurationMs = watch.ElapsedMilliseconds;
        log.ModelName = results.FirstOrDefault().Result?.ModelName ?? string.Empty;
        log.ModelVersion = results.FirstOrDefault().Result?.ModelVersion ?? string.Empty;
        log.ItemCount = suggestion.Suggested;
        log.Status = AiRequestStatus.Basarili;
        await aiLogs.AddAsync(log);
        await _audit.LogAsync(AuditAction.AiRequestSent, userId,
            $"Yapay zekâ ile kitapçık soru + şık eşleştirmesi önerildi (onay bekliyor, kaydedilmedi): {examLabel} ({ai.ProviderName} · {suggestion.Model}; " +
            $"{suggestion.Suggested}/{suggestion.Total} soru önerildi; kimliksizleştirildi: {masking.Total} öğe maskelendi).",
            AuditTargets.Exam, examId, department);
        return suggestion;
    }

    /// <summary>
    /// Sağlayıcı sonucunu sınava uydurur (sağlayıcıdan BAĞIMSIZ): A sırasıyla satır; aralık dışı / tekrarlanan numara önerilmez;
    /// geçersiz şık eşlemesi önerilmez (BookletOptions.Normalize).
    /// </summary>
    public static AiBookletMapSuggestion Normalize(IReadOnlyList<(string Booklet, AiBookletMapResult Result)> results, int questionCount)
    {
        var rows = new Dictionary<string, int?[]>();
        var options = new Dictionary<string, string?[]>();
        var notes = new List<string>();
        var suggested = 0;
        foreach (var (booklet, result) in results)
        {
            var row = new int?[questionCount];
            var optionRow = new string?[questionCount];
            var usedQuestions = new HashSet<int>();
            foreach (var match in result.Matches.OrderBy(m => m.QuestionNo))
            {
                var valid = match.AQuestionNo is int a && a >= 1 && a <= questionCount && match.QuestionNo >= 1 && match.QuestionNo <= questionCount
                            && row[a - 1] is null && usedQuestions.Add(match.QuestionNo);
                if (!valid)
                {
                    notes.Add($"{booklet}{match.QuestionNo}: {match.Note ?? DemoBookletMatcher.NoSuggestion}");
                    continue;
                }
                var aNo = match.AQuestionNo!.Value;
                row[aNo - 1] = match.QuestionNo;
                var (map, error) = BookletOptions.Normalize(match.OptionMap);
                optionRow[aNo - 1] = error is null ? map : null;
                suggested++;
                if (match.Note is not null || error is not null)
                    notes.Add($"A{aNo} → {booklet}{match.QuestionNo}: {match.Note ?? DemoBookletMatcher.OptionsUnmatched}");
            }
            rows[booklet] = row;
            options[booklet] = optionRow;
        }
        var model = results.Count == 0 ? string.Empty : $"{results[0].Result.ModelName} {results[0].Result.ModelVersion}";
        return new AiBookletMapSuggestion
        {
            Status = ExamFileStatus.Ok, Rows = rows, Options = options, Notes = notes, Model = model,
            Suggested = suggested, Total = questionCount * results.Count
        };
    }

    /// <summary>
    /// İşlem kaydı notu (Kaydet = onay): kaç hücre önerildi, kaçını öğretim elemanı değiştirdi. Örn. "yapay zekâ önerisi (demo 1.0): 50/50 soru
    /// önerildi, öğretim elemanı 1 soruyu değiştirdi".
    /// </summary>
    public static string ApprovalNote(AiBookletMapSuggestion suggestion, Dictionary<string, int?[]> rows, Dictionary<string, string?[]> options)
    {
        var changed = 0;
        foreach (var (booklet, row) in suggestion.Rows)
        {
            for (var i = 0; i < row.Length; i++)
            {
                var finalNo = rows.TryGetValue(booklet, out var r) && i < r.Length ? r[i] : null;
                var finalOption = options.TryGetValue(booklet, out var o) && i < o.Length ? BookletOptions.Normalize(o[i]).Value : null;
                if (row[i] != finalNo || (row[i] is not null && suggestion.Options[booklet][i] != finalOption))
                    changed++;
            }
        }
        return $"yapay zekâ önerisi ({suggestion.Model}): {suggestion.Suggested}/{suggestion.Total} soru önerildi, öğretim elemanı {changed} soruyu değiştirdi";
    }
}
