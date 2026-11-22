using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Eylem formu. DecisionCourseId: karar dönemindeki ders kaydı (aynı ders kodu + bölüm).</summary>
public record ImprovementActionForm(
    string? Text, string? OutcomeCode, string? QuestionNos, int DecisionCourseId, int ApplyTermId,
    ImprovementActionStatus Status, string? Responsible, string? Notes);

/// <summary>
/// Eylemin etkisi: karar dönemindeki ÖÇ başarısı (Before) → uygulama dönemindeki aynı kodlu ÖÇ başarısı (After). Sayılar Dönem Analiz
/// Raporu ile aynı hesaptan. After yoksa Note "Henüz ölçülmedi" (nedeniyle). DefinitionChange: ÖÇ tanımı iki dönem arasında değiştiyse.
/// </summary>
public record ImprovementEffect(
    string? BeforeLabel, decimal? Before, int BeforeSuccessful, int BeforeTotal,
    string? AfterLabel, decimal? After, int AfterSuccessful, int AfterTotal,
    string? Note, string? DefinitionChange)
{
    /// <summary>Fark (yüzde puanı, 1 ondalık).</summary>
    public decimal? Difference => Before is decimal b && After is decimal a ? Math.Round(a - b, 1, MidpointRounding.AwayFromZero) : null;
    public bool Measured => Difference is not null;
}

public record ImprovementActionRow(
    int Id, string Text, string? OutcomeCode, string? QuestionNos, int DecisionCourseId, string DecisionTerm, int ApplyTermId, string ApplyTerm,
    ImprovementActionStatus Status, string? Responsible, string? Notes, string Source, string CreatedByName, DateTime CreatedAt,
    string? UpdatedByName, DateTime? UpdatedAt, ImprovementEffect Effect)
{
    public string CourseCode { get; init; } = string.Empty;
    public string CourseName { get; init; } = string.Empty;
    public string? DepartmentName { get; init; }
}

public record DecisionTermOption(int CourseId, string TermName);
public record OutcomeCodeOption(string Code, string Text);

public class ContinuousImprovementPage
{
    public CourseAccessStatus Status { get; init; }
    public bool Ok => Status == CourseAccessStatus.Allowed;
    public int CourseId { get; init; }
    public string CourseCode { get; init; } = string.Empty;
    public string CourseName { get; init; } = string.Empty;
    public string TermName { get; init; } = string.Empty;
    /// <summary>Eylem ekleyip güncelleyebilir (bu ders kaydının eğitmeni + açık dönem).</summary>
    public bool CanEdit { get; init; }
    public string? ReadOnlyReason { get; init; }
    public List<ImprovementActionRow> Rows { get; init; } = [];
    /// <summary>Karar dönemi seçenekleri: aynı ders kodu + bölümün bu dönem ve önceki dönem kayıtları (yeniden eskiye).</summary>
    public List<DecisionTermOption> DecisionTerms { get; init; } = [];
    public List<TermOption> ApplyTerms { get; init; } = [];
    public List<OutcomeCodeOption> OutcomeCodes { get; init; } = [];
}

public class ImprovementActionResult
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public int? ActionId { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>"Eyleme dönüştür" için önerinin hazır formu (sayfa açılınca doldurulur).</summary>
public record SuggestionActionDraft(int ExamId, int SuggestionId, int CourseId, ImprovementActionForm Form, string SourceLabel);

/// <summary>
/// Sürekli iyileştirme (MÜDEK) — Görev 28-C, Yönerge §5. Ders bazında İyileştirme Eylemleri: elle eklenir veya kabul edilmiş yapay zekâ
/// önerisinden "Eyleme dönüştür". Etki otomatik: karar dönemi ÖÇ başarısı → uygulama dönemi ÖÇ başarısı (TermAnalysisService ile aynı hesap).
/// Yetki: görüntüleme = ders görüntüleme yetkisi (eğitmen, kendi bölümünün başkanı) veya Dekanlık (fakülte geneli, salt okunur);
/// ekleme/güncelleme = bu ders kaydının sorumlu/yardımcı eğitmeni + açık dönem (<see cref="CourseService.GetCourseForEditAsync"/>).
/// </summary>
public partial class ContinuousImprovementService(AppDbContext db, CourseService courses, IExamService exams, IAuditService? audit = null)
{
    private readonly IAuditService _audit = audit ?? new AuditService(db);
    public const int MaxTextLength = 1000;
    public const string NotMeasuredYet = "Henüz ölçülmedi";

    [GeneratedRegex(@"^\s*\d{1,3}(\s*,\s*\d{1,3})*\s*$")]
    private static partial Regex QuestionList();

    /// <summary>"2, 9" → "S2, S9".</summary>
    public static string QuestionLabels(string questionNos) =>
        string.Join(", ", questionNos.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(q => $"S{q}"));

    public static string StatusName(ImprovementActionStatus status) => status switch
    {
        ImprovementActionStatus.Planlandi => "Planlandı",
        ImprovementActionStatus.Uygulandi => "Uygulandı",
        _ => "Etkisi ölçüldü"
    };

    // ---------- Sayfa ----------

    public async Task<ContinuousImprovementPage> GetPageAsync(int courseId, int userId, UserRole role)
    {
        var (status, edit) = await AccessAsync(courseId, userId, role);
        if (status != CourseAccessStatus.Allowed)
            return new ContinuousImprovementPage { Status = status };

        var course = await db.Courses.AsNoTracking().Include(c => c.AcademicTerm).FirstAsync(c => c.Id == courseId);
        var related = await RelatedCoursesAsync(course);
        var decisionTerms = related
            .Where(c => !TermAnalysisService.IsEarlier(course.AcademicTerm.Year, course.AcademicTerm.Semester, c.AcademicTerm.Year, c.AcademicTerm.Semester))
            .OrderByDescending(c => c.AcademicTerm.Year, StringComparer.Ordinal).ThenByDescending(c => c.AcademicTerm.Semester)
            .Select(c => new DecisionTermOption(c.Id, TermLabels.Format(c.AcademicTerm.Year, c.AcademicTerm.Semester)))
            .ToList();
        var applyTerms = (await db.AcademicTerms.AsNoTracking().ToListAsync())
            .OrderByDescending(t => t.Year, StringComparer.Ordinal).ThenByDescending(t => t.Semester)
            .Select(t => new TermOption(t.Id, TermLabels.Format(t.Year, t.Semester), t.IsActive))
            .ToList();
        var relatedIds = related.Select(c => c.Id).ToList();
        var codes = (await OutcomeStore.Current(db.LearningOutcomes.AsNoTracking()).Where(o => relatedIds.Contains(o.CourseId)).ToListAsync())
            .OrderByDescending(o => o.CourseId == courseId)
            .GroupBy(o => OutcomeCodes.Key(o.Code))
            .Select(g => g.First())
            .OrderBy(o => OutcomeCodes.NumberOf(o.Code) ?? int.MaxValue)
            .Select(o => new OutcomeCodeOption(o.Code, o.Text))
            .ToList();

        return new ContinuousImprovementPage
        {
            Status = CourseAccessStatus.Allowed,
            CourseId = course.Id,
            CourseCode = course.Code,
            CourseName = course.Name,
            TermName = TermLabels.Format(course.AcademicTerm.Year, course.AcademicTerm.Semester),
            CanEdit = edit == CourseAccessStatus.Allowed,
            ReadOnlyReason = edit switch
            {
                CourseAccessStatus.Allowed => null,
                CourseAccessStatus.TermClosed => TermClosedText.Message,
                _ when role == UserRole.Admin => "Dekanlık eylemleri sadece görüntüler.",
                _ => ViewOnlyText.Message
            },
            Rows = await RowsAsync(db.ImprovementActions.Where(a => relatedIds.Contains(a.CourseId))),
            DecisionTerms = decisionTerms,
            ApplyTerms = applyTerms,
            OutcomeCodes = codes
        };
    }

    /// <summary>
    /// Dekanlık: fakültedeki tüm eylemler (salt okunur; Görev 36: sadece kendi fakültesinin dersleri). Diğer rollere null.
    /// </summary>
    public async Task<List<ImprovementActionRow>?> GetAllAsync(UserRole role, int? actorUserId = null)
    {
        var scope = await FacultyScope.DeanAsync(db, actorUserId, role);
        if (!scope.Allowed)
            return null;
        var actions = db.ImprovementActions.AsQueryable();
        if (!scope.Unrestricted)
            actions = actions.Where(a => a.Course.Department.FacultyId == scope.FacultyId);
        return await RowsAsync(actions);
    }

    private async Task<List<ImprovementActionRow>> RowsAsync(IQueryable<ImprovementAction> query)
    {
        var actions = await query.AsNoTracking()
            .Include(a => a.Course).ThenInclude(c => c.AcademicTerm)
            .Include(a => a.Course).ThenInclude(c => c.Department)
            .Include(a => a.ApplyTerm)
            .ToListAsync();
        var rows = new List<ImprovementActionRow>();
        foreach (var a in actions
                     .OrderBy(a => a.Course.Code, StringComparer.Ordinal)
                     .ThenByDescending(a => a.Course.AcademicTerm.Year, StringComparer.Ordinal).ThenByDescending(a => a.Course.AcademicTerm.Semester)
                     .ThenByDescending(a => a.Id))
        {
            rows.Add(new ImprovementActionRow(a.Id, a.Text, a.OutcomeCode, a.QuestionNos, a.CourseId,
                TermLabels.Format(a.Course.AcademicTerm.Year, a.Course.AcademicTerm.Semester), a.ApplyTermId,
                TermLabels.Format(a.ApplyTerm.Year, a.ApplyTerm.Semester), a.Status, a.Responsible, a.Notes, a.Source,
                a.CreatedByName, a.CreatedAt, a.UpdatedByName, a.UpdatedAt, await EffectAsync(a))
            {
                CourseCode = a.Course.Code, CourseName = a.Course.Name, DepartmentName = a.Course.Department.Name
            });
        }
        return rows;
    }

    // ---------- Etki ----------

    /// <summary>
    /// Etki (kaydedilmez, her seferinde hesaplanır): karar dönemi ÖÇ başarısı → uygulama dönemindeki aynı ders kodu + bölümün aynı
    /// kodlu ÖÇ başarısı. İkisi de Dönem Analiz Raporu hesabından (<see cref="TermAnalysisService.TermOutcomeRowsAsync"/>).
    /// </summary>
    public async Task<ImprovementEffect> EffectAsync(ImprovementAction action)
    {
        if (string.IsNullOrWhiteSpace(action.OutcomeCode))
            return new ImprovementEffect(null, null, 0, 0, null, null, 0, 0, "Çıktı seçilmedi; etki ÖÇ başarısıyla ölçülür.", null);

        var decision = await db.Courses.AsNoTracking().FirstAsync(c => c.Id == action.CourseId);
        var before = Pick(await TermAnalysisService.TermOutcomeRowsAsync(db, decision.Id), action.OutcomeCode);
        var apply = (await db.Courses.AsNoTracking()
                .Where(c => c.Code == decision.Code && c.DepartmentId == decision.DepartmentId && c.AcademicTermId == action.ApplyTermId)
                .ToListAsync())
            .OrderByDescending(c => c.EducationType == decision.EducationType).ThenBy(c => c.Id)
            .FirstOrDefault();
        var after = apply is null ? null : Pick(await TermAnalysisService.TermOutcomeRowsAsync(db, apply.Id), action.OutcomeCode);

        string? note = null;
        if (apply is null)
            note = $"{NotMeasuredYet} (dersin uygulama döneminde kaydı yok).";
        else if (after is null)
            note = $"{NotMeasuredYet} (uygulama döneminde {action.OutcomeCode} ölçülen tamamlanmış sınav yok).";
        else if (before is null)
            note = $"Karar döneminde {action.OutcomeCode} ölçülmemiş; karşılaştırılamaz.";

        // ÖÇ sürümü / tanımı değiştiyse belirtilir (Görev 24 sürümleme; kod aynı, metin farklı)
        string? change = null;
        if (apply is not null)
        {
            var key = OutcomeCodes.Key(action.OutcomeCode);
            var texts = (await OutcomeStore.Current(db.LearningOutcomes.AsNoTracking())
                    .Where(o => o.CourseId == decision.Id || o.CourseId == apply.Id).ToListAsync())
                .Where(o => OutcomeCodes.Key(o.Code) == key)
                .ToList();
            var old = texts.FirstOrDefault(o => o.CourseId == decision.Id);
            var now = texts.FirstOrDefault(o => o.CourseId == apply.Id);
            if (old is not null && now is not null && !OutcomeCodes.SameText(old.Text, now.Text))
                change = $"{action.OutcomeCode} tanımı değişti: \"{old.Text}\" → \"{now.Text}\"";
            else if (before is not null && after is not null && before.Label != after.Label)
                change = $"Farklı sürümler karşılaştırıldı: {before.Label} → {after.Label}";
        }

        return new ImprovementEffect(
            before?.Label, before?.Rate, before?.Successful ?? 0, before?.Total ?? 0,
            after?.Label, after?.Rate, after?.Successful ?? 0, after?.Total ?? 0, note, change);
    }

    // Aynı kodlu, ölçülmüş satır: güncel sürüm önce, sonra eski sürüm
    private static TermOutcomeRow? Pick(List<TermOutcomeRow> rows, string code)
    {
        var key = OutcomeCodes.Key(code);
        return rows.Where(r => r.Measured && OutcomeCodes.Key(r.Code) == key).OrderBy(r => r.Retired).FirstOrDefault();
    }

    // ---------- Ekleme / güncelleme ----------

    public Task<ImprovementActionResult> AddAsync(int courseId, ImprovementActionForm form, int userId, UserRole role) =>
        SaveAsync(courseId, null, form, userId, role, "Elle", null);

    public Task<ImprovementActionResult> UpdateAsync(int courseId, int actionId, ImprovementActionForm form, int userId, UserRole role) =>
        SaveAsync(courseId, actionId, form, userId, role, null, null);

    /// <summary>Kabul edilmiş (veya düzenlenmiş) öneriden eylem için hazır form. Öneri kabul edilmemişse null.</summary>
    public async Task<SuggestionActionDraft?> GetSuggestionDraftAsync(int examId, int suggestionId, int userId, UserRole role)
    {
        var access = await exams.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return null;
        var suggestion = await db.ImprovementSuggestions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == suggestionId && s.ExamId == examId);
        if (suggestion is null || suggestion.Status is not (ImprovementSuggestionStatus.Kabul or ImprovementSuggestionStatus.Duzenlendi))
            return null;
        var evidence = ImprovementRules.Deserialize(suggestion.EvidenceJson);
        var course = await db.Courses.AsNoTracking().Include(c => c.AcademicTerm).FirstAsync(c => c.Id == access.Exam!.CourseId);
        var nextTerm = (await db.AcademicTerms.AsNoTracking().ToListAsync())
            .Where(t => TermAnalysisService.IsEarlier(course.AcademicTerm.Year, course.AcademicTerm.Semester, t.Year, t.Semester))
            .OrderBy(t => t.Year, StringComparer.Ordinal).ThenBy(t => t.Semester)
            .FirstOrDefault();
        var outcome = evidence.OutcomeCode ?? evidence.RelatedOutcomes.FirstOrDefault();
        var questions = evidence.QuestionNo is int q ? q.ToString(CultureInfo.InvariantCulture)
            : evidence.RelatedQuestions.Count > 0 ? string.Join(", ", evidence.RelatedQuestions) : null;
        var responsible = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync();
        return new SuggestionActionDraft(examId, suggestionId, course.Id,
            new ImprovementActionForm(suggestion.FinalText, outcome is null ? null : OutcomeCodes.Key(outcome), questions, course.Id,
                nextTerm?.Id ?? course.AcademicTermId, ImprovementActionStatus.Planlandi, responsible, null),
            SourceLabel(suggestion, access.Exam!.Name));
    }

    private static string SourceLabel(ImprovementSuggestion s, string examName) =>
        $"Yapay zekâ önerisi ({s.AiModel}; {examName}) → " +
        (s.Status == ImprovementSuggestionStatus.Duzenlendi ? "öğretim elemanı düzenleyerek kabul etti" : "öğretim elemanı kabul etti");

    /// <summary>"Eyleme dönüştür": kabul edilmiş öneriden eylem (karar dönemi = sınavın dönemi; sınav düzenlenebilir olmalı).</summary>
    public async Task<ImprovementActionResult> AddFromSuggestionAsync(int examId, int suggestionId, ImprovementActionForm form, int userId, UserRole role)
    {
        var draft = await GetSuggestionDraftAsync(examId, suggestionId, userId, role);
        if (draft is null)
        {
            var access = await exams.GetExamForEditAsync(examId, userId, role);
            return access.Status != CourseAccessStatus.Allowed
                ? new ImprovementActionResult { Status = ExamFileService.MapStatus(access.Status) }
                : Invalid("Sadece kabul edilmiş öneri eyleme dönüştürülebilir.");
        }
        return await SaveAsync(draft.CourseId, null, form with { DecisionCourseId = draft.CourseId }, userId, role, draft.SourceLabel, examId);
    }

    private async Task<ImprovementActionResult> SaveAsync(int courseId, int? actionId, ImprovementActionForm form, int userId, UserRole role,
        string? source, int? sourceExamId)
    {
        var access = await courses.GetCourseForEditAsync(courseId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new ImprovementActionResult
            {
                Status = access.Status == CourseAccessStatus.NotFound ? ExamFileStatus.NotFound : ExamFileStatus.Forbidden,
                Errors = access.Status == CourseAccessStatus.TermClosed ? [TermClosedText.Message] : []
            };
        var course = await db.Courses.AsNoTracking().Include(c => c.AcademicTerm).FirstAsync(c => c.Id == courseId);
        var related = await RelatedCoursesAsync(course);
        var relatedIds = related.Select(c => c.Id).ToHashSet();

        // Doğrulama (arayüz de aynı kuralları gösterir; sunucu esastır)
        var errors = new List<string>();
        var text = (form.Text ?? string.Empty).Trim();
        if (text.Length == 0)
            errors.Add("Eylem metni boş olamaz.");
        else if (text.Length > MaxTextLength)
            errors.Add($"Eylem metni en fazla {MaxTextLength} karakter olabilir.");
        var decision = related.FirstOrDefault(c => c.Id == form.DecisionCourseId);
        if (decision is null)
            errors.Add("Karar dönemi bu dersin bir dönemi olmalı.");
        else if (TermAnalysisService.IsEarlier(course.AcademicTerm.Year, course.AcademicTerm.Semester, decision.AcademicTerm.Year, decision.AcademicTerm.Semester))
            errors.Add("Karar dönemi bu dönemden sonra olamaz.");
        var applyTerm = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == form.ApplyTermId);
        if (applyTerm is null)
            errors.Add("Uygulanacak dönemi seçin.");
        else if (decision is not null && TermAnalysisService.IsEarlier(applyTerm.Year, applyTerm.Semester, decision.AcademicTerm.Year, decision.AcademicTerm.Semester))
            errors.Add("Uygulanacak dönem karar döneminden önce olamaz.");
        string? outcomeCode = null;
        if (!string.IsNullOrWhiteSpace(form.OutcomeCode))
        {
            var key = OutcomeCodes.Key(form.OutcomeCode);
            var known = await db.LearningOutcomes.AsNoTracking().Where(o => relatedIds.Contains(o.CourseId)).Select(o => o.Code).ToListAsync();
            if (!known.Any(c => OutcomeCodes.Key(c) == key))
                errors.Add($"{form.OutcomeCode.Trim()}: bu dersin öğrenme çıktısı değil.");
            else
                outcomeCode = known.First(c => OutcomeCodes.Key(c) == key);
        }
        var questions = string.IsNullOrWhiteSpace(form.QuestionNos) ? null : form.QuestionNos.Trim();
        if (questions is not null && !QuestionList().IsMatch(questions))
            errors.Add("İlgili sorular virgülle ayrılmış soru numaraları olmalı (örn. 2, 9).");
        var responsible = string.IsNullOrWhiteSpace(form.Responsible) ? null : form.Responsible.Trim();
        var notes = string.IsNullOrWhiteSpace(form.Notes) ? null : form.Notes.Trim();
        if (responsible?.Length > 200 || notes?.Length > 2000)
            errors.Add("Sorumlu en fazla 200, notlar en fazla 2000 karakter olabilir.");
        if (!Enum.IsDefined(form.Status))
            errors.Add("Geçersiz durum.");

        ImprovementAction? action = null;
        if (actionId is int id)
        {
            action = await db.ImprovementActions.FirstOrDefaultAsync(a => a.Id == id);
            if (action is null || !relatedIds.Contains(action.CourseId))
                return new ImprovementActionResult { Status = ExamFileStatus.NotFound };
        }
        if (errors.Count > 0)
            return Invalid([.. errors]);

        var userName = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync() ?? string.Empty;
        var isNew = action is null;
        var before = action is null ? null : Describe(action);
        action ??= db.ImprovementActions.Add(new ImprovementAction
        {
            CreatedByUserId = userId, CreatedByName = userName, Source = source ?? "Elle", SourceExamId = sourceExamId
        }).Entity;
        action.CourseId = decision!.Id;
        action.ApplyTermId = applyTerm!.Id;
        action.Text = text;
        action.OutcomeCode = outcomeCode;
        action.QuestionNos = questions;
        action.Status = form.Status;
        action.Responsible = responsible;
        action.Notes = notes;
        if (!isNew)
        {
            action.UpdatedAt = DateTime.UtcNow;
            action.UpdatedByName = userName;
        }
        await db.SaveChangesAsync();

        var (label, department) = await _audit.DescribeCourseAsync(courseId);
        var after = $"\"{Shorten(text)}\" ({outcomeCode ?? "çıktı yok"}; karar {TermLabels.Format(decision.AcademicTerm.Year, decision.AcademicTerm.Semester)} → " +
                    $"uygulama {TermLabels.Format(applyTerm.Year, applyTerm.Semester)}; {StatusName(form.Status)})";
        await _audit.LogAsync(isNew ? AuditAction.ImprovementActionCreated : AuditAction.ImprovementActionUpdated, userId,
            isNew
                ? $"İyileştirme eylemi eklendi: {label}: {after}. Kaynak: {action.Source}."
                : $"İyileştirme eylemi güncellendi: {label}: {before} → {after}.",
            AuditTargets.Course, courseId, department);
        return new ImprovementActionResult { Status = ExamFileStatus.Ok, ActionId = action.Id };
    }

    private static string Describe(ImprovementAction a) =>
        $"\"{Shorten(a.Text)}\" ({a.OutcomeCode ?? "çıktı yok"}; {StatusName(a.Status)})";

    private static string Shorten(string value) => value.Length > 200 ? value[..200] + "…" : value;

    // ---------- Yardımcılar ----------

    // Görüntüleme: ders görüntüleme yetkisi veya Dekanlık. Düzenleme: bu ders kaydının eğitmeni + açık dönem.
    private async Task<(CourseAccessStatus View, CourseAccessStatus Edit)> AccessAsync(int courseId, int userId, UserRole role)
    {
        if (role == UserRole.Admin)
        {
            // Görev 31 (Not 15): Dekanlık hesabı eğitmeni olduğu derste öğretim elemanı gibidir
            var own = await courses.GetCourseForUserAsync(courseId, userId, role);
            if (own.Status == CourseAccessStatus.Allowed)
                return (own.Status, CourseService.EditAccess(own).Status);
            // Görev 36: Dekanlık sadece kendi fakültesinin derslerini görür
            var facultyId = await FacultyScope.OfCourseAsync(db, courseId);
            if (facultyId is null)
                return (CourseAccessStatus.NotFound, CourseAccessStatus.Forbidden);
            return ((await FacultyScope.DeanAsync(db, userId, role)).Includes(facultyId) ? CourseAccessStatus.Allowed : CourseAccessStatus.Forbidden,
                CourseAccessStatus.Forbidden);
        }
        var view = await courses.GetCourseForUserAsync(courseId, userId, role);
        return (view.Status, CourseService.EditAccess(view).Status);
    }

    // Aynı ders kodu + bölüm: tüm dönem kayıtları (eylemler bunlar üzerinden listelenir)
    private Task<List<Course>> RelatedCoursesAsync(Course course) =>
        db.Courses.AsNoTracking().Include(c => c.AcademicTerm)
            .Where(c => c.Code == course.Code && c.DepartmentId == course.DepartmentId)
            .ToListAsync();

    private static ImprovementActionResult Invalid(params string[] errors) => new() { Status = ExamFileStatus.Invalid, Errors = [.. errors] };
}
