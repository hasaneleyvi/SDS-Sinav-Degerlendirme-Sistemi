using System.Diagnostics;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Önerilen ilişkilerin veritabanı biçimi: "çıktıId:Rol:ağırlık;…" (örn. "12:Birincil:70;13:Ikincil:30").</summary>
public static class OutcomeSuggestionCodec
{
    public static string Encode(IEnumerable<OutcomeLink> links) =>
        string.Join(";", links.Select(l => $"{l.OutcomeId}:{l.Role}:{l.WeightPercent}"));

    public static List<OutcomeLink> Decode(string? value, int questionNo, string? rationale = null, OutcomeLinkSource source = OutcomeLinkSource.YapayZeka)
    {
        var result = new List<OutcomeLink>();
        foreach (var part in (value ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = part.Split(':');
            if (fields.Length == 3 && int.TryParse(fields[0], out var id) && Enum.TryParse<OutcomeLinkRole>(fields[1], out var role)
                && int.TryParse(fields[2], out var weight))
                result.Add(new OutcomeLink(id, questionNo, role, weight, rationale, source));
        }
        return result;
    }
}

/// <summary>Ekrandaki öneri satırı. Suggested boşsa öneri yok (Note nedenini yazar). Applied: uygulanan hali (karar verildiyse).</summary>
public record AiOutcomeRow(
    int QuestionNo, string QuestionText, List<OutcomeLink> Suggested, string? Rationale, string? Note,
    OutcomeSuggestionStatus Status, List<OutcomeLink> Applied, string? CorrectionLabel)
{
    public bool HasSuggestion => Suggested.Count > 0;
    public bool Pending => Status == OutcomeSuggestionStatus.Bekliyor;
}

public class AiOutcomeState
{
    public ExamFileStatus Status { get; init; }
    /// <summary>"Yapay Zekâ ile Öner" kullanılabilir mi; değilse UnavailableReason (düğme açıklamayla pasif).</summary>
    public bool Available { get; init; }
    public string? UnavailableReason { get; init; }
    /// <summary>Metni okunmuş soru sayısı (A kitapçığı).</summary>
    public int QuestionsWithText { get; init; }
    public List<OutcomeItem> Outcomes { get; init; } = [];
    public List<AiOutcomeRow> Rows { get; init; } = [];
    public string? Model { get; init; }
    public string? MaskedSummary { get; init; }
    public int MaskedCount { get; init; }
    public string Provider { get; init; } = string.Empty;
    public bool Ok => Status == ExamFileStatus.Ok;
    public bool HasPending => Rows.Any(r => r.Pending && r.HasSuggestion);
}

public enum AiOutcomeAction { Accept, Edit, Reject }

/// <summary>Öğretim elemanının bir öneri için kararı. Edit'te Links = öğretim elemanının düzenlediği ilişkiler.</summary>
public record AiOutcomeDecision(int QuestionNo, AiOutcomeAction Action, IReadOnlyList<OutcomeLink>? Links = null);

public class AiOutcomeApplyResult
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public int Accepted { get; init; }
    public int Edited { get; init; }
    public int Rejected { get; init; }
    /// <summary>"S3 AI: ÖÇ1 Birincil %100 → Öğretim elemanı: ÖÇ1 Birincil %70 + ÖÇ2 İkincil %30".</summary>
    public List<string> Corrections { get; init; } = [];
    /// <summary>Yazılan ilişkiler (soru no → ilişkiler); ekrandaki matris bunlarla güncellenir.</summary>
    public Dictionary<int, List<OutcomeLink>> Applied { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>
/// Yapay zekâ ile soru ↔ öğrenme çıktısı eşleştirme önerisi — Yönerge §3 adım 5, §4 (Görev 27). Görev 26 ile aynı akış:
/// 1) <see cref="PreviewAsync"/>: soru metinleri (Görev 26'da saklanan <see cref="BookletQuestion"/>, A kitapçığı) ve dersin güncel
///    ÖÇ metinleri KİMLİKSİZLEŞTİRİLİP kullanıcıya gösterilir (gönderim yok).
/// 2) <see cref="SuggestAsync"/>: onaylanınca sağlayıcıya gider; sonuç <see cref="OutcomeSuggestion"/> TASLAĞI olarak saklanır
///    (AiRequestLog amaç: "Soru–çıktı eşleştirme" + AuditLog). İlişkiler (OutcomeQuestion) DEĞİŞMEZ.
/// 3) <see cref="ApplyAsync"/>: öğretim elemanı kabul eder / düzenler / siler; sadece kabul edilen ve düzenlenen satırlar yazılır.
///    Değiştirilmeden kabul → kaynak "Yapay zekâ"; düzenlenen → "Öğretim elemanı" + "AI → Öğretim elemanı" kaydı.
/// Soru metni yoksa (soru dosyası yüklenmemiş/ayrıştırılmamış) öneri istenemez; elle eşleştirme her zaman çalışır.
/// Yetki: görüntüleme GetExamForUserAsync, işlem GetExamForEditAsync.
/// </summary>
public interface IAiOutcomeService
{
    Task<AiOutcomeState> GetStateAsync(int examId, int userId, UserRole role);
    Task<AiSendPreview> PreviewAsync(int examId, int userId, UserRole role);
    Task<AiParseResult> SuggestAsync(int examId, int userId, UserRole role, CancellationToken cancellationToken = default);
    Task<AiOutcomeApplyResult> ApplyAsync(int examId, IReadOnlyList<AiOutcomeDecision> decisions, int userId, UserRole role);
}

public class AiOutcomeService(
    AppDbContext db,
    IExamService examService,
    ILearningOutcomeService outcomes,
    IAiService ai,
    AnonymizationService anonymization,
    AiRequestLogService aiLogs,
    IAuditService? audit = null) : IAiOutcomeService
{
    private readonly IAuditService _audit = audit ?? new AuditService(db);
    private const string Booklet = "A";
    private const string Letters = "ABCDE";

    public const string NoTextReason =
        "Soru metni yok: Adım 1'de A kitapçığının soru dosyasını yükleyin ve Adım 2'de \"Soru dosyasından (Yapay Zekâ)\" ile ayrıştırın. " +
        "Elle eşleştirme her zaman kullanılabilir.";
    public const string OpenEndedReason = "Açık uçlu sınavda soru metinleri saklanmıyor; çıktıları elle eşleştirin.";
    public const string NoOutcomeReason = "Önce dersin öğrenme çıktılarını ekleyin.";
    public const string MapReason = "Önce kitapçık soru eşleştirmesini kaydedin.";

    // ---------- Durum ----------

    public async Task<AiOutcomeState> GetStateAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new AiOutcomeState { Status = ExamFileService.MapStatus(access.Status) };

        var (exam, questions, currentOutcomes, reason) = await LoadAsync(examId, userId, role);
        var suggestions = await db.OutcomeSuggestions.AsNoTracking().Where(s => s.ExamId == examId).OrderBy(s => s.QuestionNo).ToListAsync();
        var texts = questions.ToDictionary(q => q.QuestionNo, q => q.Text);
        var logId = suggestions.Select(s => s.AiRequestLogId).FirstOrDefault(id => id != null);
        var log = logId is null ? null : await db.AiRequestLogs.AsNoTracking().FirstOrDefaultAsync(l => l.Id == logId);

        return new AiOutcomeState
        {
            Status = ExamFileStatus.Ok,
            Available = reason is null,
            UnavailableReason = reason,
            QuestionsWithText = questions.Count(q => !string.IsNullOrWhiteSpace(q.Text)),
            Outcomes = currentOutcomes,
            Rows = suggestions.Select(s => new AiOutcomeRow(
                s.QuestionNo, texts.GetValueOrDefault(s.QuestionNo, string.Empty),
                OutcomeSuggestionCodec.Decode(s.SuggestedLinks, s.QuestionNo, s.Rationale),
                s.Rationale, s.Note, s.Status,
                OutcomeSuggestionCodec.Decode(s.AppliedLinks, s.QuestionNo, null, OutcomeLinkSource.OgretimElemani),
                s.CorrectionLabel)).ToList(),
            Model = suggestions.FirstOrDefault()?.AiModel,
            MaskedCount = log?.MaskedCount ?? 0,
            MaskedSummary = log?.MaskedSummary,
            Provider = log?.Provider ?? ai.ProviderName
        };
    }

    // Sınav, metni olan sorular (A, ÇS bölümü), dersin güncel çıktıları ve (varsa) neden öneri istenemeyeceği
    private async Task<(Exam Exam, List<BookletQuestion> Questions, List<OutcomeItem> Outcomes, string? Reason)> LoadAsync(
        int examId, int userId, UserRole role)
    {
        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        var questions = await db.BookletQuestions.AsNoTracking()
            .Where(q => q.ExamId == examId && q.Booklet == Booklet && q.QuestionNo <= exam.QuestionCount)
            .OrderBy(q => q.QuestionNo)
            .ToListAsync();
        var withText = questions.Where(q => !string.IsNullOrWhiteSpace(q.Text)).ToList();
        var current = LearningOutcomeService.ToItems(await OutcomeStore.Current(db.LearningOutcomes.AsNoTracking())
            .Where(o => o.CourseId == exam.CourseId).ToListAsync());

        string? reason = null;
        if (!MixedExam.HasMultipleChoice(exam.Format))
            reason = OpenEndedReason;
        else if (withText.Count == 0)
            reason = NoTextReason;
        else if (current.Count == 0)
            reason = NoOutcomeReason;
        else if ((await outcomes.GetBookletMapAsync(examId, userId, role)) is { Required: true, Saved: false })
            reason = MapReason;
        return (exam, questions, current, reason);
    }

    // ---------- 1) Kimliksizleştirilmiş önizleme ----------

    public async Task<AiSendPreview> PreviewAsync(int examId, int userId, UserRole role)
    {
        var (error, data) = await CheckAsync(examId, userId, role);
        if (error is not null)
            return new AiSendPreview { Status = error.Value.Status, Errors = error.Value.Errors };
        var (_, masking, text) = await BuildRequestAsync(data!.Value.Questions, data.Value.Outcomes);
        return new AiSendPreview { Status = ExamFileStatus.Ok, MaskedText = text, Masking = masking, Provider = ai.ProviderName };
    }

    /// <summary>
    /// Sağlayıcıya gidecek istek: her soru metni, seçenekleri ve çıktı metni AYRI AYRI kimliksizleştirilir (aynı kural, Anonymizer).
    /// Çıktılar veritabanı kimliğiyle değil etiketle ("ÖÇ2") gider. Text: kullanıcıya gösterilen birleşik metin.
    /// </summary>
    private async Task<(AiOutcomeRequest Request, AnonymizedText Masking, string Text)> BuildRequestAsync(
        IReadOnlyList<BookletQuestion> questions, IReadOnlyList<OutcomeItem> outcomeItems)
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

        var definitions = outcomeItems.Select(o => new AiOutcomeDefinition(o.Label, Mask(o.Text))).ToList();
        var items = questions.Select(q => new AiOutcomeQuestion(
            q.QuestionNo, Mask(q.Text), q.Options.Select(o => o is null ? null : Mask(o)).ToList(),
            string.IsNullOrEmpty(q.ApprovedAnswer) ? (string.IsNullOrEmpty(q.AiAnswer) ? null : q.AiAnswer) : q.ApprovedAnswer)).ToList();

        var text = new StringBuilder("ÖĞRENME ÇIKTILARI\n");
        foreach (var d in definitions)
            text.Append(d.Code).Append(": ").Append(d.Text).Append('\n');
        text.Append("\nSORULAR (A kitapçığı)\n");
        foreach (var q in items)
        {
            text.Append(q.QuestionNo).Append(". ").Append(string.IsNullOrWhiteSpace(q.Text) ? "(metin okunamadı)" : q.Text).Append('\n');
            for (var i = 0; i < q.Options.Count; i++)
                if (q.Options[i] is { } option)
                    text.Append("   ").Append(Letters[i]).Append(") ").Append(option).Append('\n');
            if (q.CorrectAnswer is { } answer)
                text.Append("   Cevap: ").Append(answer).Append('\n');
        }
        return (new AiOutcomeRequest(items, definitions), new AnonymizedText(string.Empty, emails, numbers, names), text.ToString());
    }

    // ---------- 2) Öneri ----------

    public async Task<AiParseResult> SuggestAsync(int examId, int userId, UserRole role, CancellationToken cancellationToken = default)
    {
        var (error, data) = await CheckAsync(examId, userId, role);
        if (error is not null)
            return new AiParseResult { Status = error.Value.Status, Errors = error.Value.Errors };
        var (exam, questions, outcomeItems) = data!.Value;

        // Kişisel veri onaysız gönderilmez: metin HER ZAMAN burada (sunucuda) kimliksizleştirilir
        var (request, masking, text) = await BuildRequestAsync(questions, outcomeItems);
        var (examLabel, department) = await _audit.DescribeExamAsync(examId);
        var log = new AiRequestLog
        {
            UserId = userId, ExamId = examId, ExamLabel = $"{examLabel} · Kitapçık {Booklet}", DepartmentId = department,
            Purpose = AiPurposes.OutcomeMatching, Provider = ai.ProviderName, Anonymized = true,
            MaskedCount = masking.Total, MaskedSummary = masking.Summary, InputLength = text.Length
        };

        var watch = Stopwatch.StartNew();
        AiOutcomeResult result;
        try
        {
            result = await ai.SuggestOutcomesAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.DurationMs = watch.ElapsedMilliseconds;
            log.Status = AiRequestStatus.Hata;
            log.ErrorMessage = ex is AiException ? ex.Message : "Yapay zekâ sağlayıcısı beklenmeyen bir hata verdi.";
            await aiLogs.AddAsync(log);
            await _audit.LogAsync(AuditAction.AiRequestSent, userId,
                $"Yapay zekâ isteği başarısız ({AiPurposes.OutcomeMatching}): {log.ExamLabel} ({ai.ProviderName}). {log.ErrorMessage}",
                AuditTargets.Exam, examId, department);
            return new AiParseResult { Status = ExamFileStatus.Invalid, Errors = [$"Yapay zekâ önerisi alınamadı: {log.ErrorMessage}"] };
        }
        log.DurationMs = watch.ElapsedMilliseconds;
        log.ModelName = result.ModelName;
        log.ModelVersion = result.ModelVersion;
        log.ItemCount = result.Suggestions.Count;
        log.Status = AiRequestStatus.Basarili;
        await aiLogs.AddAsync(log);

        var model = $"{result.ModelName} {result.ModelVersion}";
        var rows = Normalize(result.Suggestions, exam.QuestionCount, outcomeItems);
        var labels = outcomeItems.ToDictionary(o => o.Id, o => o.Label);

        // Önceki öneriler yenisiyle değişir (ilişkiler değişmez; önceki kararlar işlem kaydında)
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.OutcomeSuggestions.Where(s => s.ExamId == examId).ExecuteDeleteAsync(cancellationToken);
        foreach (var (no, links, rationale, note) in rows)
        {
            db.OutcomeSuggestions.Add(new OutcomeSuggestion
            {
                ExamId = examId, QuestionNo = no,
                SuggestedLinks = OutcomeSuggestionCodec.Encode(links),
                SuggestedSummary = links.Count == 0 ? null : OutcomeWeights.Describe(links, id => labels[id]),
                Rationale = OutcomeWeights.CleanRationale(rationale), Note = Truncate(note, 500),
                AiRequestLogId = log.Id, AiModel = model
            });
        }
        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        var suggested = rows.Count(r => r.Links.Count > 0);
        var secondary = rows.Count(r => r.Links.Count > 1);
        await _audit.LogAsync(AuditAction.AiRequestSent, userId,
            $"Yapay zekâ ile soru–çıktı eşleştirme önerildi (onay bekliyor): {log.ExamLabel} ({ai.ProviderName} · {model}; " +
            $"{rows.Count} soru: {suggested} öneri ({secondary} ikincil çıktılı), {rows.Count - suggested} öneri yok; " +
            $"kimliksizleştirildi: {masking.Total} öğe maskelendi).", AuditTargets.Exam, examId, department);
        return new AiParseResult { Status = ExamFileStatus.Ok };
    }

    /// <summary>
    /// Sağlayıcı sonucunu sınava uydurur (sağlayıcıdan BAĞIMSIZ): ÇS bölümündeki her soru (1..questionCount) bir satır; bilinmeyen
    /// çıktı kodu atlanır; kurala uymayan öneri (ağırlık toplamı 100 değil, iki birincil) önerilmez ("elle eşleştirin").
    /// </summary>
    public static List<(int QuestionNo, List<OutcomeLink> Links, string? Rationale, string? Note)> Normalize(
        IReadOnlyList<AiOutcomeSuggestion> suggestions, int questionCount, IReadOnlyList<OutcomeItem> outcomeItems)
    {
        var byCode = outcomeItems.GroupBy(o => o.Label).ToDictionary(g => g.Key, g => g.First().Id);
        var byNo = suggestions.GroupBy(s => s.QuestionNo).ToDictionary(g => g.Key, g => g.First());
        var rows = new List<(int, List<OutcomeLink>, string?, string?)>();
        for (var no = 1; no <= questionCount; no++)
        {
            if (!byNo.TryGetValue(no, out var s))
            {
                rows.Add((no, [], null, DemoOutcomeMatcher.NoSuggestion));
                continue;
            }
            var links = s.Matches
                .Where(m => byCode.ContainsKey(m.OutcomeCode))
                .GroupBy(m => m.OutcomeCode).Select(g => g.First())
                .Select(m => new OutcomeLink(byCode[m.OutcomeCode], no, m.Role, m.WeightPercent, s.Rationale, OutcomeLinkSource.YapayZeka))
                .ToList();
            if (links.Count == 1)
                links[0] = links[0] with { Role = OutcomeLinkRole.Birincil, WeightPercent = OutcomeWeights.Total };
            if (links.Count > 0 && OutcomeWeights.Validate(links).Count > 0)
            {
                rows.Add((no, [], s.Rationale, $"Önerilen ağırlıklar kurala uymuyor. {DemoOutcomeMatcher.NoSuggestion}"));
                continue;
            }
            rows.Add((no, links, links.Count == 0 ? null : s.Rationale,
                links.Count == 0 ? s.Note ?? DemoOutcomeMatcher.NoSuggestion : null));
        }
        return rows;
    }

    // ---------- 3) Karar: kabul / düzenle / sil ----------

    public async Task<AiOutcomeApplyResult> ApplyAsync(int examId, IReadOnlyList<AiOutcomeDecision> decisions, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new AiOutcomeApplyResult { Status = ExamFileService.MapStatus(access.Status) };
        if (decisions.Count == 0)
            return Invalid("Uygulanacak öneri seçilmedi.");
        if ((await outcomes.GetBookletMapAsync(examId, userId, role)) is { Required: true, Saved: false })
            return Invalid(MapReason);

        var matrix = await outcomes.GetMatrixAsync(examId, userId, role);
        var allowed = matrix.Outcomes.Select(o => o.Id).ToHashSet();
        var labels = matrix.Outcomes.ToDictionary(o => o.Id, o => o.Label);
        string Label(int id) => labels.GetValueOrDefault(id, "?");
        var suggestions = await db.OutcomeSuggestions.Where(s => s.ExamId == examId).ToDictionaryAsync(s => s.QuestionNo);

        var errors = new List<string>();
        var applied = new Dictionary<int, List<OutcomeLink>>();
        var corrections = new List<string>();
        var (accepted, edited, rejected) = (new List<int>(), new List<int>(), new List<int>());
        foreach (var decision in decisions.GroupBy(d => d.QuestionNo).Select(g => g.First()).OrderBy(d => d.QuestionNo))
        {
            var q = decision.QuestionNo;
            if (!suggestions.TryGetValue(q, out var suggestion))
            {
                errors.Add($"Soru {q}: öneri bulunamadı.");
                continue;
            }
            if (suggestion.Status != OutcomeSuggestionStatus.Bekliyor)
            {
                errors.Add($"Soru {q}: bu öneri zaten karara bağlandı.");
                continue;
            }
            var suggested = OutcomeSuggestionCodec.Decode(suggestion.SuggestedLinks, q, suggestion.Rationale);
            switch (decision.Action)
            {
                case AiOutcomeAction.Reject:
                    rejected.Add(q);
                    continue;
                case AiOutcomeAction.Accept when suggested.Count == 0:
                    errors.Add($"Soru {q}: öneri yok; elle eşleştirin.");
                    continue;
            }

            var links = decision.Action == AiOutcomeAction.Accept
                ? suggested
                : OutcomeWeights.Normalize((decision.Links ?? []).Select(l => l with { QuestionNo = q }));
            if (links.Count == 0)
            {
                errors.Add($"Soru {q}: en az bir çıktı seçin (öneriyi istemiyorsanız Sil'i kullanın).");
                continue;
            }
            if (links.Any(l => !allowed.Contains(l.OutcomeId)))
            {
                errors.Add($"Soru {q}: öneri artık geçerli değil (öğrenme çıktıları değişti); yeniden öneri isteyin.");
                continue;
            }
            var ruleErrors = OutcomeWeights.Validate(links);
            if (ruleErrors.Count > 0)
            {
                errors.AddRange(ruleErrors);
                continue;
            }

            // Değiştirilmeden uygulanan "düzenleme" kabuldür (kaynak yapay zekâ kalır)
            if (decision.Action == AiOutcomeAction.Accept || OutcomeWeights.SameAssignment(links, suggested))
            {
                links = suggested.Select(l => l with { Source = OutcomeLinkSource.YapayZeka, Rationale = suggestion.Rationale }).ToList();
                accepted.Add(q);
            }
            else
            {
                links = links.Select(l => l with { Source = OutcomeLinkSource.OgretimElemani }).ToList();
                edited.Add(q);
                corrections.Add(CorrectionLabel(q, suggested, links, Label));
            }
            applied[q] = links;
        }
        if (errors.Count > 0)
            return Invalid([.. errors]);

        var now = DateTime.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync();
        if (applied.Count > 0)
            await LearningOutcomeService.ReplaceLinksAsync(db, examId, applied.Values.SelectMany(l => l).ToList(), applied.Keys.ToList());
        foreach (var (q, status) in accepted.Select(q => (q, OutcomeSuggestionStatus.Kabul))
                     .Concat(edited.Select(q => (q, OutcomeSuggestionStatus.Duzenlendi)))
                     .Concat(rejected.Select(q => (q, OutcomeSuggestionStatus.Silindi))))
        {
            var suggestion = suggestions[q];
            suggestion.Status = status;
            suggestion.DecidedAt = now;
            suggestion.DecidedByUserId = userId;
            suggestion.AppliedLinks = applied.TryGetValue(q, out var links) ? OutcomeSuggestionCodec.Encode(links) : null;
            suggestion.CorrectionLabel = status == OutcomeSuggestionStatus.Duzenlendi
                ? Truncate(CorrectionLabel(q, OutcomeSuggestionCodec.Decode(suggestion.SuggestedLinks, q), links!, Label), 1000)
                : null;
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        var (label, department) = await _audit.DescribeExamAsync(examId);
        var model = suggestions.Values.FirstOrDefault()?.AiModel;
        await _audit.LogAsync(AuditAction.OutcomeSuggestionsApplied, userId,
            $"Yapay zekâ soru–çıktı önerileri: {label} ({model}). Kabul: {Questions(accepted)}; düzenlenen: " +
            (edited.Count == 0 ? "yok" : string.Join("; ", corrections)) + $"; silinen: {Questions(rejected)}.",
            AuditTargets.Exam, examId, department);

        return new AiOutcomeApplyResult
        {
            Status = ExamFileStatus.Ok, Accepted = accepted.Count, Edited = edited.Count, Rejected = rejected.Count,
            Corrections = corrections, Applied = applied
        };
    }

    /// <summary>"S3 AI: ÖÇ1 Birincil %100 → Öğretim elemanı: ÖÇ1 Birincil %70 + ÖÇ2 İkincil %30".</summary>
    public static string CorrectionLabel(int questionNo, IEnumerable<OutcomeLink> suggested, IEnumerable<OutcomeLink> applied, Func<int, string> label) =>
        $"S{questionNo} AI: {OutcomeWeights.Describe(suggested, label)} → Öğretim elemanı: {OutcomeWeights.Describe(applied, label)}";

    // ---------- Yardımcılar ----------

    private async Task<((ExamFileStatus Status, List<string> Errors)? Error,
        (Exam Exam, List<BookletQuestion> Questions, List<OutcomeItem> Outcomes)? Data)> CheckAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return ((ExamFileService.MapStatus(access.Status), []), null);
        var (exam, questions, current, reason) = await LoadAsync(examId, userId, role);
        if (reason is not null)
            return ((ExamFileStatus.Invalid, [reason]), null);
        return (null, (exam, questions, current));
    }

    private static string Questions(List<int> list) => list.Count == 0 ? "yok" : string.Join(", ", list.Select(q => $"S{q}"));

    private static string? Truncate(string? value, int max) => value is { Length: > 0 } v && v.Length > max ? v[..max] : value;

    private static AiOutcomeApplyResult Invalid(params string[] errors) => new() { Status = ExamFileStatus.Invalid, Errors = [.. errors] };
}
