using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class AnswerKeyService(AppDbContext db, IExamService examService, IScoringService? scoring = null,
    IGradeHistoryService? history = null, IAuditService? audit = null) : IAnswerKeyService
{
    // Görev 31 (Not 19): cevap anahtarı oluşturma / değiştirme / sıfırlama ve "birden fazla doğru şık" ayarı işlem kaydına yazılır
    private readonly IAuditService _audit = audit ?? new AuditService(db);
    // Testlerde verilmezse aynı veritabanıyla oluşturulur
    private readonly IScoringService _scoring = scoring ?? new ScoringService(db, examService);
    private readonly IGradeHistoryService _history = history ?? new GradeHistoryService(db, examService);

    public const int MaxBooklets = 4;
    private const string Choices = "ABCDE";

    /// <summary>
    /// Puanı sorulara eşit dağıtır. Tam bölünmezse (2 ondalığa yuvarlanmış pay)
    /// kalan son soruya eklenir; toplam her zaman tam maxScore olur.
    /// </summary>
    public static List<decimal> DistributePoints(decimal maxScore, int questionCount)
    {
        if (questionCount <= 0) return [];
        var each = Math.Floor(maxScore / questionCount * 100m) / 100m;
        var points = Enumerable.Repeat(each, questionCount).ToList();
        points[^1] = maxScore - each * (questionCount - 1);
        return points;
    }

    /// <summary>
    /// Görev 37 (Madde 17): varsayılan soru sayısı = cevap anahtarı satırlarındaki SON DOLU cevaba kadar olan soru sayısı (birden çok
    /// anahtar satırında en büyüğü). Anahtar satırı yoksa veya hepsi boşsa şablonun cevap alanı uzunluğu. Sonuç 1..answerLength.
    /// </summary>
    public static int DefaultQuestionCount(IEnumerable<string> keyLineAnswers, int answerLength)
    {
        var last = keyLineAnswers
            .Select(a => a.Length > answerLength ? a[..answerLength] : a)
            .Select(a => a.LastIndexOfAny(Choices.ToCharArray()) + 1)
            .DefaultIfEmpty(0).Max();
        return Math.Clamp(last == 0 ? answerLength : last, 1, Math.Max(1, answerLength));
    }

    /// <summary>Görev 37 (Madde 17): şablonun sınırını aşan soru sayısı için mesaj.</summary>
    public static string QuestionCountLimitMessage(int max) =>
        $"Bu optik şablon en fazla {max} soru okuyabilir; Dekanlık daha geniş bir şablon tanımlamalı.";

    /// <summary>Soru sayısı doğrulaması (arayüz ve sunucu aynı). Hata yoksa null.</summary>
    public static string? ValidateQuestionCount(int count, int max) =>
        count < 1 ? "Soru sayısı en az 1 olmalıdır." : count > max ? QuestionCountLimitMessage(max) : null;

    /// <summary>
    /// "Puanları Dinamik Dağıt" yuvarlama açıklaması (tam bölünmüyorsa): "100 / 30 = 3,33 puan; yuvarlama farkı son soruya eklendi
    /// (S30: 3,43), toplam tam 100." Tam bölünüyorsa null.
    /// </summary>
    public static string? DistributionNote(decimal maxScore, int questionCount)
    {
        var points = DistributePoints(maxScore, questionCount);
        if (points.Count < 2 || points[0] == points[^1])
            return null;
        return $"{ExamLabels.Points(maxScore)} / {questionCount} = {ExamLabels.Points(points[0])} puan; yuvarlama farkı son soruya eklendi " +
               $"(S{questionCount}: {ExamLabels.Points(points[^1])}), toplam tam {ExamLabels.Points(points.Sum())}.";
    }

    /// <summary>Sınavın optik şablon sürümünün cevap alanı uzunluğu (optik yüklenmemişse sınavın soru sayısı).</summary>
    private async Task<int> MaxQuestionCountAsync(Exam exam)
    {
        if (exam.OptikFormSettingId is int settingId
            && await db.OptikFormSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == settingId) is { } setting)
            return Math.Max(ExamFileService.AnswerLength(setting), exam.QuestionCount);
        return exam.QuestionCount;
    }

    /// <summary>Kayıtlı anahtar satırlarını kitapçık → sorular (soru no sırasıyla) sözlüğüne çevirir.</summary>
    public static Dictionary<string, List<AnswerKeyQuestion>> ToKeys(IEnumerable<AnswerKeyItem> items) =>
        items
            .GroupBy(k => k.Booklet)
            .OrderBy(g => g.Key)
            .ToDictionary(g => g.Key, g => g.OrderBy(k => k.QuestionNo)
                .Select(k => new AnswerKeyQuestion(k.QuestionNo, k.CorrectAnswers, k.Points, k.IsCancelled)).ToList());

    public async Task<AnswerKeyState> GetStateAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new AnswerKeyState { Status = ExamFileService.MapStatus(access.Status) };

        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        // Soru sayısı optik dosyası yüklenirken sınava yazılır; optik ayarı sonradan değişse de bu sınav etkilenmez
        var questionCount = exam.QuestionCount;

        var items = await db.AnswerKeyItems.AsNoTracking()
            .Where(k => k.ExamId == examId)
            .OrderBy(k => k.Booklet).ThenBy(k => k.QuestionNo)
            .ToListAsync();
        var keys = ToKeys(items);

        var lines = await db.OptikRecords.AsNoTracking()
            .Where(r => r.ExamId == examId)
            .OrderBy(r => r.LineNumber)
            .ToListAsync();

        return new AnswerKeyState
        {
            Status = ExamFileStatus.Ok,
            // Karmada "Maksimum Puan" ayarı ÇS bölüm puanıdır (sınavın toplamı açık uçlu soru ayarında)
            Settings = new AnswerKeySettings(MixedExam.MultipleChoiceMax(exam), exam.BookletCount, exam.DynamicScoring, exam.AllowMultipleCorrect),
            QuestionCount = questionCount,
            MaxQuestionCount = await MaxQuestionCountAsync(exam),
            SavedBooklets = SplitSaved(exam.KeyBookletsSaved),
            CancelMethod = exam.CancelMethod,
            Keys = keys,
            // Görev 34: cevap anahtarı satırları listenin en üstünde ("Cevap anahtarı – Kitapçık A / B"), sonra öğrenciler satır sırasıyla
            OptikLines = lines.OrderByDescending(r => r.IsKeyLine).ThenBy(r => r.LineNumber).Select(ToOption).ToList(),
            AiBooklets = (await db.BookletQuestions.AsNoTracking().Where(q => q.ExamId == examId).ToListAsync())
                .GroupBy(q => q.Booklet)
                .ToDictionary(g => g.Key, g => new AiBookletSummary(
                    g.All(q => q.ApprovedAt != null),
                    g.First().AiModel,
                    g.OrderBy(q => q.QuestionNo).SelectMany(AiAnswerKeyService.CorrectionLabels).ToList()))
        };
    }

    public async Task<SaveBookletResult> SaveBookletAsync(
        int examId, AnswerKeySettings settings, string booklet,
        IReadOnlyList<string> answers, IReadOnlyList<decimal>? points, int userId, UserRole role, string? reason = null, string? method = null)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new SaveBookletResult { Status = ExamFileService.MapStatus(access.Status) };
        if (!MixedExam.HasMultipleChoice(access.Exam!.Format))
            return Invalid("Cevap anahtarı sadece çoktan seçmeli sınavlar içindir.");

        var exam = await db.Exams.FirstAsync(e => e.Id == examId);
        var questionCount = exam.QuestionCount;

        var errors = Validate(settings, booklet, answers, points, questionCount);
        // Görev 31-B (26a): çoktan seçmelide maksimum puan sabit 100 (karmada bu ayar ÇS bölüm puanıdır)
        if (!MixedExam.IsMixed(exam.Format) && ExamMaxScore.Validate(settings.MaxScore, exam.MaxScore) is string maxError)
            errors.Insert(0, maxError);
        var saved = SplitSaved(exam.KeyBookletsSaved);

        // Kitapçık kaydedildikten sonra ayarlar değişirse eski anahtarlar tutarsız olur
        var settingsChanged = MixedExam.MultipleChoiceMax(exam) != settings.MaxScore || exam.BookletCount != settings.BookletCount
            || exam.DynamicScoring != settings.DynamicScoring || exam.AllowMultipleCorrect != settings.AllowMultipleCorrect;
        if (saved.Count > 0 && settingsChanged)
            errors.Add("Kaydedilmiş kitapçık varken ayarlar değiştirilemez; önce Sıfırla'yı kullanın.");
        if (errors.Count > 0)
            return Invalid([.. errors]);

        // Tamamlanmış sınavda cevap anahtarı değişikliği toplu yeniden puanlamadır: tek gerekçe zorunlu
        var scope = await _history.BeginAsync(examId, reason);
        if (scope.Error is not null)
            return Invalid(scope.Error);

        var finalPoints = settings.DynamicScoring
            ? DistributePoints(settings.MaxScore, questionCount)
            : points!.ToList();

        var isChange = saved.Contains(booklet);
        // İptal işaretleri ayrı kaydedilir (CancelledQuestionService); anahtar yeniden kaydedilince korunur
        var cancelled = await db.AnswerKeyItems
            .Where(k => k.ExamId == examId && k.Booklet == booklet && k.IsCancelled)
            .Select(k => k.QuestionNo)
            .ToListAsync();

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.AnswerKeyItems.Where(k => k.ExamId == examId && k.Booklet == booklet).ExecuteDeleteAsync();
        // Anahtar değişti: puanlar geçersiz (eşleşmeler kalır). Tamamlanmış sınavda (düzenleme modu)
        // puanlar silinmez, kayıttan sonra yeniden hesaplanır.
        var completed = exam.Status == ExamStatus.Tamamlandi;
        if (!completed)
            await db.ExamScores.Where(s => s.ExamId == examId).ExecuteDeleteAsync();
        for (var i = 0; i < questionCount; i++)
        {
            db.AnswerKeyItems.Add(new AnswerKeyItem
            {
                ExamId = examId,
                Booklet = booklet,
                QuestionNo = i + 1,
                CorrectAnswers = NormalizeAnswer(answers[i]),
                Points = finalPoints[i],
                IsCancelled = cancelled.Contains(i + 1)
            });
        }

        if (!saved.Contains(booklet)) saved.Add(booklet);
        SetMultipleChoiceMax(exam, settings.MaxScore);
        exam.BookletCount = settings.BookletCount;
        exam.DynamicScoring = settings.DynamicScoring;
        exam.AllowMultipleCorrect = settings.AllowMultipleCorrect;
        exam.KeyBookletsSaved = string.Join(",", saved.OrderBy(b => b));

        // Görev 26: yapay zekâ önerisinden onaylanmış kitapçık sonradan elle değiştirilirse onaylanan değerler de güncellenir
        // (yapay zekâ önerisi aynı kalır → "AI: B → Öğretim elemanı: C" her zaman kayıtlı anahtarla karşılaştırılır)
        var approved = await db.BookletQuestions
            .Where(q => q.ExamId == examId && q.Booklet == booklet && q.ApprovedAt != null)
            .ToListAsync();
        foreach (var question in approved.Where(q => q.QuestionNo <= questionCount))
        {
            question.ApprovedAnswer = NormalizeAnswer(answers[question.QuestionNo - 1]);
            question.ApprovedPoints = finalPoints[question.QuestionNo - 1];
        }

        await db.SaveChangesAsync();
        await tx.CommitAsync();

        // Görev 31 (Not 19): oluşturma / değiştirme (birden fazla doğru şıklı sorular ayrıca belirtilir)
        var multiple = answers.Count(a => NormalizeAnswer(a).Length > 1);
        await _audit.LogExamAsync(AuditAction.AnswerKeySaved, userId, examId, ExamAudit.WithReason(
            $"cevap anahtarı {(isChange ? "değiştirildi" : "oluşturuldu")} — Kitapçık {booklet} ({questionCount} soru" +
            (settings.AllowMultipleCorrect ? $"; birden fazla doğru şık açık, {multiple} soruda birden çok doğru" : "") + (method is null ? "" : $"; yöntem: {method}") + ").", reason));

        // Düzenleme modu: yeni anahtarla yeniden puanla. ScoreAdjustment ayrı tabloda olduğu için
        // bonus, manuel puan ve proje notu korunur (iptal edilen soruyla aynı mantık).
        if (completed && await db.ExamScores.AnyAsync(s => s.ExamId == examId))
        {
            var rescore = await _scoring.ScoreExamAsync(examId, userId, role);
            if (!rescore.Ok)
                return new SaveBookletResult { Status = rescore.Status, Errors = rescore.Errors };
            // Nihai puanı değişen her öğrenci için ayrı satır (aynı işlem grubu)
            var changed = await _history.CompleteAsync(scope, GradeChangeKind.AnswerKey, userId);
            return new SaveBookletResult { Status = ExamFileStatus.Ok, Rescored = true, ChangedStudents = changed };
        }
        await _history.CompleteAsync(scope, GradeChangeKind.AnswerKey, userId);
        return new SaveBookletResult { Status = ExamFileStatus.Ok };
    }

    public async Task<SaveBookletResult> SaveSettingsAsync(int examId, AnswerKeySettings settings, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new SaveBookletResult { Status = ExamFileService.MapStatus(access.Status) };

        if (!MixedExam.HasMultipleChoice(access.Exam!.Format))
            return Invalid("Cevap anahtarı sadece çoktan seçmeli sınavlar içindir.");
        var exam = await db.Exams.FirstAsync(e => e.Id == examId);
        if (exam.Status == ExamStatus.Tamamlandi)
            return Invalid("Sınav tamamlandı; soru sayısı ve kitapçık sayısı değiştirilemez.");
        if (SplitSaved(exam.KeyBookletsSaved).Count > 0)
            return Invalid("Kaydedilmiş kitapçık varken ayarlar değiştirilemez; önce Sıfırla'yı kullanın.");
        if (settings.MaxScore <= 0 || settings.BookletCount is < 1 or > MaxBooklets)
            return Invalid("Geçersiz ayar.");
        // Görev 31-B (26a): çoktan seçmelide maksimum puan sabit 100 (karmada bu ayar ÇS bölüm puanıdır)
        if (!MixedExam.IsMixed(exam.Format) && ExamMaxScore.Validate(settings.MaxScore, exam.MaxScore) is string maxError)
            return Invalid(maxError);

        // Görev 37 (Madde 17): soru sayısı (1 .. şablonun cevap alanı); karmada açık uçlu sorular N+1'den kaydırılır
        var oldCount = exam.QuestionCount;
        if (settings.QuestionCount is int newCount && newCount != oldCount)
        {
            if (ValidateQuestionCount(newCount, await MaxQuestionCountAsync(exam)) is string countError)
                return Invalid(countError);
            if (MixedExam.IsMixed(exam.Format))
                await MixedExam.RenumberOpenQuestionsAsync(db, examId, oldCount, newCount);
            exam.QuestionCount = newCount;
        }

        var multipleChanged = exam.AllowMultipleCorrect != settings.AllowMultipleCorrect;
        SetMultipleChoiceMax(exam, settings.MaxScore);
        exam.BookletCount = settings.BookletCount;
        exam.DynamicScoring = settings.DynamicScoring;
        exam.AllowMultipleCorrect = settings.AllowMultipleCorrect;
        await db.SaveChangesAsync();
        // Görev 31 (Not 19): "Birden fazla şıkkı doğru kabul et" değişikliği kayda yazılır (diğer ayarlar anahtarla birlikte yazılır)
        if (multipleChanged)
            await _audit.LogExamAsync(AuditAction.AnswerKeySettingsChanged, userId, examId,
                $"birden fazla doğru şık {(settings.AllowMultipleCorrect ? "açıldı" : "kapatıldı")}.");
        if (exam.QuestionCount != oldCount)
            await _audit.LogExamAsync(AuditAction.AnswerKeySettingsChanged, userId, examId,
                $"soru sayısı {oldCount} → {exam.QuestionCount}.");
        return new SaveBookletResult { Status = ExamFileStatus.Ok };
    }

    public async Task<SaveBookletResult> ResetAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new SaveBookletResult { Status = ExamFileService.MapStatus(access.Status) };
        // Düzenleme modu: anahtar tamamen silinemez (puanlar kaybolurdu); cevaplar Düzenle ile değiştirilir
        if (access.Exam!.Status == ExamStatus.Tamamlandi)
            return Invalid("Sınav tamamlandı; cevap anahtarı sıfırlanamaz. Cevapları kitapçıktaki Düzenle ile değiştirin.");

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.AnswerKeyItems.Where(k => k.ExamId == examId).ExecuteDeleteAsync();
        await db.ExamScores.Where(s => s.ExamId == examId).ExecuteDeleteAsync();
        var exam = await db.Exams.FirstAsync(e => e.Id == examId);
        exam.KeyBookletsSaved = string.Empty;
        await db.SaveChangesAsync();
        // Yapay zekâ önerisinden onaylanan satırlar taslağa döner (anahtar artık yok)
        await AiAnswerKeyService.ClearApprovalsAsync(db, examId);
        await tx.CommitAsync();
        await _audit.LogExamAsync(AuditAction.AnswerKeyReset, userId, examId, "cevap anahtarı sıfırlandı (tüm kitapçıklar).");
        return new SaveBookletResult { Status = ExamFileStatus.Ok };
    }

    private static List<string> Validate(
        AnswerKeySettings settings, string booklet, IReadOnlyList<string> answers,
        IReadOnlyList<decimal>? points, int questionCount)
    {
        var errors = new List<string>();
        if (settings.MaxScore <= 0)
            errors.Add("Maksimum puan 0'dan büyük olmalıdır.");
        if (settings.BookletCount is < 1 or > MaxBooklets)
            errors.Add($"Kitapçık sayısı 1 ile {MaxBooklets} arasında olmalıdır.");
        else if (booklet.Length != 1 || booklet[0] < 'A' || booklet[0] >= 'A' + settings.BookletCount)
            errors.Add($"Geçersiz kitapçık: {booklet}.");
        if (questionCount <= 0)
            errors.Add("Soru sayısı belirlenemedi.");
        if (answers.Count != questionCount)
            errors.Add($"Cevap sayısı {questionCount} olmalıdır ({answers.Count} girildi).");

        for (var i = 0; i < answers.Count; i++)
        {
            var normalized = NormalizeAnswer(answers[i]);
            if (normalized.Length == 0)
                errors.Add($"Soru {i + 1}: Doğru şık seçilmemiş.");
            else if (normalized.Any(c => !Choices.Contains(c)))
                errors.Add($"Soru {i + 1}: Şıklar A-E arasında olmalıdır.");
            else if (normalized.Length > 1 && !settings.AllowMultipleCorrect)
                errors.Add($"Soru {i + 1}: Birden fazla doğru şık için seçeneği açın.");
        }

        if (!settings.DynamicScoring && errors.Count == 0)
        {
            if (points is null || points.Count != questionCount)
                errors.Add("Her soru için puan girilmelidir.");
            else if (points.Any(p => p < 0))
                errors.Add("Soru puanı negatif olamaz.");
            else if (points.Sum() != settings.MaxScore)
                errors.Add($"Soru puanları toplamı ({points.Sum()}) maksimum puana ({settings.MaxScore}) eşit olmalıdır.");
        }

        return errors;
    }

    // "ca" -> "AC": büyük harf, tekrarsız, sıralı
    private static string NormalizeAnswer(string answer) =>
        new string((answer ?? string.Empty).ToUpperInvariant().Where(c => !char.IsWhiteSpace(c)).Distinct().OrderBy(c => c).ToArray());

    private static List<string> SplitSaved(string saved) =>
        saved.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();

    // ---------- Görev 43-E (madde 3): anahtar onaylanmadan değerlendirme yok ----------

    /// <summary>
    /// Kaydedilmemiş (onaylanmamış) kitapçıklar. Anahtar hangi yolla gelirse gelsin (optik dosyasındaki anahtar satırı, elle giriş, yapay zekâ
    /// önerisi) ekranda gösterilir ve sadece "Kitapçığı Kaydet" / "Anahtarı Onayla" ile kaydedilir; kayıtsız kitapçık varken puanlama ve
    /// tamamlama SUNUCUDA reddedilir (tek kural; <see cref="ScoringService.ScoreExamAsync"/>, <see cref="LearningOutcomeService.CompleteExamAsync"/>).
    /// </summary>
    public static List<string> MissingBooklets(int bookletCount, string? keyBookletsSaved)
    {
        var saved = SplitSaved(keyBookletsSaved ?? string.Empty);
        return "ABCD".Take(Math.Clamp(bookletCount, 1, 4)).Select(c => c.ToString()).Where(b => !saved.Contains(b)).ToList();
    }

    /// <summary>Sınavın onaylanmamış kitapçıkları (açık uçlu sınavda anahtar yok → boş).</summary>
    public static async Task<List<string>> MissingBookletsAsync(AppDbContext db, int examId)
    {
        var exam = await db.Exams.AsNoTracking().Where(e => e.Id == examId)
            .Select(e => new { e.Format, e.BookletCount, e.KeyBookletsSaved }).FirstAsync();
        if (!MixedExam.HasMultipleChoice(exam.Format))
            return [];
        // Anahtar satırları sadece kaydet/onayla yolundan yazılır; eski veride KeyBookletsSaved boş olabilir → kayıtlı anahtar da onay sayılır
        var stored = await db.AnswerKeyItems.AsNoTracking().Where(k => k.ExamId == examId).Select(k => k.Booklet).Distinct().ToListAsync();
        return MissingBooklets(exam.BookletCount, string.Join(",", SplitSaved(exam.KeyBookletsSaved).Concat(stored)));
    }

    public static string NotApprovedMessage(IReadOnlyCollection<string> missing) =>
        $"Cevap anahtarı onaylanmadı: {string.Join(", ", missing.Select(b => $"Kitapçık {b}"))} kaydedilmedi. Anahtarı kontrol edip " +
        "\"Kitapçığı Kaydet\" (yapay zekâda \"Anahtarı Onayla\") ile onaylayın; onaylanmadan değerlendirme başlamaz.";

    /// <summary>İşlem kaydındaki yöntem metni (ekrandaki seçimle aynı adlar).</summary>
    public static class Methods
    {
        public static string Optik(int lineNumber, bool edited) =>
            $"optik dosyasındaki anahtar satırı (satır {lineNumber}){(edited ? ", öğretim elemanınca düzeltildi" : "")}";
        public const string Manual = "elle giriş";
        public const string Ai = "soru dosyasından yapay zekâ önerisi, öğretim elemanınca onaylandı";
    }

    private static OptikLineOption ToOption(OptikRecord r)
    {
        var booklet = string.IsNullOrEmpty(r.Booklet) ? "-" : r.Booklet;
        var label = r.IsKeyLine
            ? $"Cevap anahtarı – Kitapçık {booklet} (satır {r.LineNumber})"
            : $"Satır {r.LineNumber} · {r.StudentNoRaw} {r.Name} ({booklet})";
        return new OptikLineOption(r.LineNumber, r.IsKeyLine, label, r.Booklet, r.Answers);
    }

    // Ayardaki puan: çoktan seçmelide sınavın maksimum puanı, karmada ÇS bölüm puanı (toplam açık uçlu soru ayarında)
    private static void SetMultipleChoiceMax(Exam exam, decimal value)
    {
        if (MixedExam.IsMixed(exam.Format))
            exam.MultipleChoiceMaxScore = value;
        else
            exam.MaxScore = value;
    }

    private static SaveBookletResult Invalid(params string[] errors) =>
        new() { Status = ExamFileStatus.Invalid, Errors = [.. errors] };
}
