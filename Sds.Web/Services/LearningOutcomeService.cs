using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Adım 5: kitapçık soru eşleştirme, dersin öğrenme çıktıları, çıktı ↔ soru ilişkisi ve
/// çıktı başarı oranı. Her işlemde sunucuda ders eğitmeni kontrolü yapılır.
/// </summary>
public class LearningOutcomeService(AppDbContext db, IExamService examService, CourseService courseService, IAuditService? audit = null) : ILearningOutcomeService
{
    // İşlem kaydı (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    public const int MaxTextLength = 500;

    /// <summary>A dışındaki kitapçık harfleri: 3 kitapçık → B, C.</summary>
    public static IEnumerable<string> OtherBooklets(int bookletCount) =>
        "BCD".Take(Math.Max(bookletCount - 1, 0)).Select(c => c.ToString());

    // ---------- Veritabanısız yardımcılar (testlerde doğrudan kullanılır) ----------

    /// <summary>
    /// Ekrandaki eşleştirme satırlarını doğrular: her kitapçık satırı var, tüm hücreler dolu,
    /// numaralar 1..N aralığında ve satırda tekrar yok.
    /// </summary>
    public static List<string> ValidateBookletMap(int bookletCount, int questionCount, IReadOnlyDictionary<string, int?[]> rows)
    {
        var errors = new List<string>();
        foreach (var booklet in OtherBooklets(bookletCount))
        {
            if (!rows.TryGetValue(booklet, out var row) || row.Length != questionCount)
            {
                errors.Add($"{booklet} kitapçığı satırı eksik.");
                continue;
            }
            if (row.Any(v => v is null))
                errors.Add($"{booklet} kitapçığında boş hücre var. Tüm hücreleri doldurun.");
            if (row.Any(v => v is < 1 || v > questionCount))
                errors.Add($"{booklet} kitapçığında geçersiz soru numarası var.");
            var duplicates = row.Where(v => v is not null).GroupBy(v => v).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (duplicates.Count > 0)
                errors.Add($"{booklet} kitapçığında tekrar eden numara: {string.Join(", ", duplicates)}.");
        }
        return errors;
    }

    /// <summary>
    /// Herhangi bir kitapçıktaki soru numarasını A kitapçığındaki karşılığına çevirir.
    /// map: kitapçık → (o kitapçıktaki soru no → A soru no). A için numara aynen döner;
    /// eşleştirmesi olmayan kitapçık/soru için null.
    /// </summary>
    public static int? ToAQuestionNo(IReadOnlyDictionary<string, Dictionary<int, int>> map, string booklet, int questionNo)
    {
        var letter = (booklet ?? string.Empty).Trim().ToUpperInvariant();
        if (letter == "A")
            return questionNo;
        return map.TryGetValue(letter, out var questions) && questions.TryGetValue(questionNo, out var a) ? a : null;
    }

    /// <summary>A soru no → verilen kitapçıktaki soru no (ToAQuestionNo'nun tersi).</summary>
    public static int? FromAQuestionNo(IReadOnlyDictionary<string, Dictionary<int, int>> map, string booklet, int aQuestionNo)
    {
        var letter = (booklet ?? string.Empty).Trim().ToUpperInvariant();
        if (letter == "A")
            return aQuestionNo;
        if (!map.TryGetValue(letter, out var questions))
            return null;
        foreach (var (questionNo, a) in questions)
            if (a == aQuestionNo)
                return questionNo;
        return null;
    }

    /// <summary>
    /// Öğrencinin bir A sorusundaki sonucu (TEK KURAL): A sorusunun öğrencinin kendi kitapçığındaki
    /// karşılığı bulunur ve öğrencinin KENDİ kitapçığının cevap anahtarıyla kontrol edilir
    /// (doğru/boş kuralı ScoringService.Score ile aynı). Çıktı başarısı ve analiz raporundaki soru
    /// başarısı bunu kullanır; böylece ikisi asla çelişmez. Kitapçık/karşılık bulunamazsa null.
    /// </summary>
    public static AQuestionResult? ResultForAQuestion(
        StudentAnswers student, int aQuestionNo,
        IReadOnlyDictionary<string, List<AnswerKeyQuestion>> keys,
        IReadOnlyDictionary<string, Dictionary<int, int>> map)
    {
        var booklet = (student.Booklet ?? string.Empty).Trim().ToUpperInvariant();
        if (!keys.TryGetValue(booklet, out var key) || FromAQuestionNo(map, booklet, aQuestionNo) is not int questionNo)
            return null;
        var question = key.FirstOrDefault(q => q.QuestionNo == questionNo);
        if (question is null)
            return null;

        var mark = ScoringService.AnswerAt(student.Answers, questionNo);
        return new AQuestionResult(question, mark, StatusOf(question, student.Answers));
    }

    /// <summary>
    /// Bir sorunun durumu (iptal / boş / çift / geçersiz / doğru / yanlış) — puanlama (ScoringService.Score) ile aynı kural.
    /// Sadece Doğru başarılı sayılır; çift ve geçersiz 0 puandır.
    /// </summary>
    public static AnswerStatus StatusOf(AnswerKeyQuestion question, string answers)
    {
        if (question.IsCancelled)
            return AnswerStatus.Cancelled;
        return ScoringService.MarkAt(answers, question.QuestionNo) switch
        {
            MarkKind.Blank => AnswerStatus.Blank,
            MarkKind.Double => AnswerStatus.Double,
            MarkKind.Invalid => AnswerStatus.Invalid,
            _ => question.CorrectAnswers.Contains(ScoringService.AnswerAt(answers, question.QuestionNo)!.Value)
                ? AnswerStatus.Correct
                : AnswerStatus.Wrong
        };
    }

    /// <summary>
    /// Kayıtlı kitapçık eşleştirmesi cevap anahtarıyla uyuşuyor mu? A sorusu ile karşılığının doğru
    /// cevabı farklıysa eşleştirme büyük ihtimalle yanlış girilmiştir (örn. "A1 (A) ↔ B8 (E)").
    /// Şıklar da karıştırılmış olabileceği için kayıt engellenmez, sadece uyarı verilir. Görev 43-A: şık eşlemesi verilirse
    /// diğer kitapçığın doğru cevabı önce ana kitapçığın şıklarına çevrilir (şık eşlemesi doğruysa uyarı kalkar).
    /// </summary>
    public static List<string> FindKeyConflicts(
        IReadOnlyDictionary<string, List<AnswerKeyQuestion>> keys,
        IReadOnlyDictionary<string, Dictionary<int, int>> map,
        IReadOnlyDictionary<string, Dictionary<int, string>>? options = null)
    {
        var conflicts = new List<string>();
        if (!keys.TryGetValue("A", out var keyA))
            return conflicts;
        var aByNo = keyA.ToDictionary(q => q.QuestionNo);
        foreach (var (booklet, questions) in map.OrderBy(m => m.Key))
        {
            if (!keys.TryGetValue(booklet, out var key))
                continue;
            var byNo = key.ToDictionary(q => q.QuestionNo);
            foreach (var (questionNo, a) in questions.OrderBy(q => q.Value))
            {
                if (!aByNo.TryGetValue(a, out var qa) || !byNo.TryGetValue(questionNo, out var qb))
                    continue;
                var optionMap = BookletOptions.MapFor(options, booklet, questionNo);
                if (!string.Concat(qa.CorrectAnswers.Order()).Equals(BookletOptions.AnswersToA(qb.CorrectAnswers, optionMap), StringComparison.Ordinal))
                    conflicts.Add(optionMap is null
                        ? $"A{a} ({qa.CorrectAnswers}) ↔ {booklet}{questionNo} ({qb.CorrectAnswers})"
                        : $"A{a} ({qa.CorrectAnswers}) ↔ {booklet}{questionNo} ({qb.CorrectAnswers} → A'da {BookletOptions.AnswersToA(qb.CorrectAnswers, optionMap)})");
            }
        }
        return conflicts;
    }

    /// <summary>
    /// Bir çıktının başarısı (veritabanı yok). aQuestions: çıktıya bağlı A soru numaraları (her biri ağırlık %100 sayılır).
    /// Her öğrenci için bu soruların kendi kitapçığındaki karşılıkları ResultForAQuestion ile
    /// değerlendirilir; bu soruların toplam puanının en az %50'sini alan öğrenci başarılıdır.
    /// İptal edilen sorular hesaba girmez; kitapçığı çevrilemeyen öğrenci sayılmaz. Hesap: <see cref="OutcomeAnalysis.Calculate"/>.
    /// </summary>
    public static (int Successful, int Total) CalculateOutcomeSuccess(
        IReadOnlyCollection<int> aQuestions,
        IReadOnlyDictionary<string, List<AnswerKeyQuestion>> keys,
        IReadOnlyDictionary<string, Dictionary<int, int>> map,
        IEnumerable<StudentAnswers> students)
    {
        var max = aQuestions.Count == 0 ? 0 : aQuestions.Max();
        var result = OutcomeAnalysis.Calculate(FullWeight(aQuestions), OutcomeAnalysis.MultipleChoicePoints(keys, map, students, max),
            new Dictionary<int, decimal>(), OutcomeAnalysis.DefaultThresholdPercent);
        return (result.Successful, result.Total);
    }

    /// <summary>
    /// Açık uçlu sınavda bir çıktının başarısı (veritabanı yok). questions: çıktıya bağlı soru no'lar;
    /// maxPoints: soru no → soru puanı; students: sınava girenlerin soru no → aldığı puan (boş = 0).
    /// Bağlı soruların toplam puanının en az %50'sini alan öğrenci başarılıdır.
    /// </summary>
    public static (int Successful, int Total) CalculateOpenEndedOutcomeSuccess(
        IReadOnlyCollection<int> questions,
        IReadOnlyDictionary<int, decimal> maxPoints,
        IEnumerable<IReadOnlyDictionary<int, decimal>> students)
    {
        var result = OutcomeAnalysis.Calculate(FullWeight(questions), OutcomeAnalysis.OpenEndedPoints(maxPoints, students),
            maxPoints, OutcomeAnalysis.DefaultThresholdPercent);
        return (result.Successful, result.Total);
    }

    /// <summary>
    /// Karma sınavda bir çıktının başarısı (veritabanı yok). Çıktıya bağlı ÇS soruları (1..mcCount, A numarası)
    /// ResultForAQuestion ile, açık uçlu sorular (mcCount+1..) girilen puanla değerlendirilir; öğrenci bu soruların
    /// toplam puanının en az %50'sini aldıysa başarılıdır. Optik kaydı olmayan girenin ÇS soruları 0 sayılır
    /// (puanı A anahtarındaki puan); kitapçığı çevrilemeyen soru ve iptal edilen soru hesaba girmez.
    /// </summary>
    public static (int Successful, int Total) CalculateMixedOutcomeSuccess(
        IReadOnlyCollection<int> questions, int mcCount,
        IReadOnlyDictionary<string, List<AnswerKeyQuestion>> keys,
        IReadOnlyDictionary<string, Dictionary<int, int>> map,
        IReadOnlyDictionary<int, decimal> openMaxPoints,
        IEnumerable<MixedStudentResult> students)
    {
        var result = OutcomeAnalysis.Calculate(FullWeight(questions),
            OutcomeAnalysis.MixedPoints(mcCount, keys, map, openMaxPoints, students),
            openMaxPoints, OutcomeAnalysis.DefaultThresholdPercent);
        return (result.Successful, result.Total);
    }

    // Eski çağrılar: her soru tek çıktılı (ağırlık %100)
    private static List<OutcomeLink> FullWeight(IEnumerable<int> questions) =>
        questions.Distinct().Select(q => new OutcomeLink(0, q)).ToList();

    // ---------- Bölüm A ----------

    public async Task<BookletMapState> GetBookletMapAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new BookletMapState { Status = ExamFileService.MapStatus(access.Status) };

        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        var n = exam.QuestionCount;
        var items = await db.BookletQuestionMaps.AsNoTracking().Where(m => m.ExamId == examId).ToListAsync();

        var rows = new Dictionary<string, int?[]>();
        var optionRows = new Dictionary<string, string?[]>();
        foreach (var booklet in OtherBooklets(exam.BookletCount))
        {
            var row = new int?[n];
            var optionRow = new string?[n];
            foreach (var item in items.Where(i => i.Booklet == booklet && i.AQuestionNo >= 1 && i.AQuestionNo <= n))
            {
                row[item.AQuestionNo - 1] = item.QuestionNo;
                optionRow[item.AQuestionNo - 1] = item.OptionMap;
            }
            rows[booklet] = row;
            optionRows[booklet] = optionRow;
        }

        // Soru sayısı değişmişse eski kayıt eksik/geçersiz kalır ve "kaydedilmemiş" sayılır
        var saved = exam.BookletCount > 1 && n > 0 && ValidateBookletMap(exam.BookletCount, n, rows).Count == 0;

        // Kayıtlı eşleştirme, Adım 2'deki iptallerle çelişiyorsa uyarı (A3 iptal ama karşılığı B5 değil)
        var savedMap = saved ? await LoadMapAsync(db, examId) : [];
        var conflicts = saved
            ? CancelledQuestionService.FindMapConflicts(await CancelledQuestionService.LoadCancelledAsync(db, examId), savedMap)
            : [];
        var keyConflicts = saved
            ? FindKeyConflicts(AnswerKeyService.ToKeys(await db.AnswerKeyItems.AsNoTracking().Where(k => k.ExamId == examId).ToListAsync()), savedMap,
                await LoadOptionMapAsync(db, examId))
            : [];
        return new BookletMapState
        {
            Status = ExamFileStatus.Ok,
            BookletCount = exam.BookletCount,
            QuestionCount = n,
            Saved = saved,
            Rows = rows,
            OptionRows = optionRows,
            CancelConflicts = conflicts,
            KeyConflicts = keyConflicts
        };
    }

    public Task<OutcomeOperationResult> SaveBookletMapAsync(int examId, Dictionary<string, int?[]> rows, int userId, UserRole role) =>
        SaveBookletMapAsync(examId, rows, null, userId, role);

    /// <summary>
    /// Görev 43-A: soru + şık eşleştirmesini kaydeder (= öğretim elemanının ONAYI; yapay zekâ önerisi bundan önce sadece ekrandadır).
    /// options: kitapçık → A soru sırasıyla şık eşlemesi (boş/null = şıklar aynı); null → tüm şıklar aynı (eski çağrılar).
    /// aiNote: eşleştirme yapay zekâ önerisinden geldiyse işlem kaydına eklenen not (örn. "yapay zekâ önerisi: 2 hücre düzeltildi").
    /// </summary>
    public async Task<OutcomeOperationResult> SaveBookletMapAsync(int examId, Dictionary<string, int?[]> rows,
        Dictionary<string, string?[]>? options, int userId, UserRole role, string? aiNote = null)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return Fail(ExamFileService.MapStatus(access.Status));

        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        if (exam.BookletCount < 2)
            return Fail(ExamFileStatus.Invalid, "Tek kitapçıklı sınavda eşleştirme gerekmez.");

        var errors = ValidateBookletMap(exam.BookletCount, exam.QuestionCount, rows);
        // Şık eşlemeleri (tek kural: BookletOptions.Normalize)
        var normalized = new Dictionary<string, string?[]>();
        foreach (var booklet in OtherBooklets(exam.BookletCount))
        {
            var row = new string?[exam.QuestionCount];
            if (options is not null && options.TryGetValue(booklet, out var given))
            {
                for (var i = 0; i < Math.Min(given.Length, row.Length); i++)
                {
                    var (value, error) = BookletOptions.Normalize(given[i]);
                    if (error is not null)
                        errors.Add($"{booklet} kitapçığı (A{i + 1}): {error}");
                    row[i] = value;
                }
            }
            normalized[booklet] = row;
        }
        if (errors.Count > 0)
            return Fail(ExamFileStatus.Invalid, [.. errors]);

        var items = OtherBooklets(exam.BookletCount)
            .SelectMany(b => rows[b].Select((q, i) => new BookletQuestionMap
            {
                ExamId = examId, Booklet = b, QuestionNo = q!.Value, AQuestionNo = i + 1, OptionMap = normalized[b][i]
            }))
            .ToList();

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.BookletQuestionMaps.Where(m => m.ExamId == examId).ExecuteDeleteAsync();
        db.BookletQuestionMaps.AddRange(items);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        var shuffled = items.Count(i => i.OptionMap is not null);
        var what = "kitapçık soru eşleştirmesi kaydedildi" + (shuffled > 0 ? $" (şık sırası değişen {shuffled} soru)" : string.Empty)
                   + (string.IsNullOrWhiteSpace(aiNote) ? string.Empty : $"; {aiNote}");
        await LogEditAsync(examId, exam.Status, userId, what);
        return Success();
    }

    /// <summary>Kayıtlı eşleştirme: kitapçık → (soru no → A soru no).</summary>
    internal static async Task<Dictionary<string, Dictionary<int, int>>> LoadMapAsync(AppDbContext db, int examId) =>
        (await db.BookletQuestionMaps.AsNoTracking().Where(m => m.ExamId == examId).ToListAsync())
            .GroupBy(m => m.Booklet)
            .ToDictionary(g => g.Key, g => g.ToDictionary(m => m.QuestionNo, m => m.AQuestionNo));

    /// <summary>Görev 43-A: kayıtlı şık eşlemeleri: kitapçık → (bu kitapçıktaki soru no → şık eşlemesi). Sadece şıkları değişen sorular.</summary>
    internal static async Task<Dictionary<string, Dictionary<int, string>>> LoadOptionMapAsync(AppDbContext db, int examId) =>
        (await db.BookletQuestionMaps.AsNoTracking().Where(m => m.ExamId == examId && m.OptionMap != null).ToListAsync())
            .GroupBy(m => m.Booklet)
            .ToDictionary(g => g.Key, g => g.ToDictionary(m => m.QuestionNo, m => m.OptionMap!));

    // ---------- Bölüm B ----------

    public async Task<OutcomeListResult> GetOutcomesAsync(int courseId, int userId, UserRole role)
    {
        var access = await courseService.GetCourseForUserAsync(courseId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new OutcomeListResult { Status = ExamFileService.MapStatus(access.Status) };
        return new OutcomeListResult { Status = ExamFileStatus.Ok, Outcomes = await LoadOutcomesAsync(courseId) };
    }

    public async Task<OutcomeOperationResult> AddOutcomeAsync(int courseId, string text, int userId, UserRole role)
    {
        var access = await courseService.GetCourseForEditAsync(courseId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return Fail(ExamFileService.MapStatus(access.Status));
        if (ValidateText(text) is { } error)
            return Fail(ExamFileStatus.Invalid, error);

        var maxOrder = await db.LearningOutcomes.Where(o => o.CourseId == courseId).MaxAsync(o => (int?)o.OrderNo) ?? 0;
        var codes = await db.LearningOutcomes.Where(o => o.CourseId == courseId).Select(o => o.Code).ToListAsync();
        db.LearningOutcomes.Add(new LearningOutcome
        {
            CourseId = courseId, OrderNo = maxOrder + 1, Code = OutcomeCodes.Next(codes), Text = text.Trim(), Source = OutcomeSource.Manuel
        });
        await db.SaveChangesAsync();
        return Success();
    }

    public async Task<OutcomeOperationResult> UpdateOutcomeAsync(int outcomeId, string text, int userId, UserRole role)
    {
        var (status, outcome) = await FindOutcomeAsync(outcomeId, userId, role);
        if (outcome is null)
            return FailFind(status);
        if (ValidateText(text) is { } error)
            return Fail(ExamFileStatus.Invalid, error);

        // Kural tek yerde: OutcomeStore (Bologna aktarımı ile aynı). Metin aynıysa (boşluk farkı) değişiklik yok.
        if (OutcomeCodes.SameText(outcome.Text, text))
            return Success();
        var (current, notes) = await OutcomeStore.ChangeTextAsync(db, outcome, text, OutcomeSource.Manuel);
        return new OutcomeOperationResult { Status = ExamFileStatus.Ok, NewOutcomeId = current.Id, Notes = notes };
    }

    public async Task<List<string>> GetOtherExamUsagesAsync(int outcomeId, int exceptExamId, int userId, UserRole role)
    {
        var (_, outcome) = await FindOutcomeAsync(outcomeId, userId, role, forEdit: false);
        if (outcome is null)
            return [];

        var slots = await db.OutcomeQuestions.AsNoTracking()
            .Where(q => q.LearningOutcomeId == outcomeId && q.ExamId != exceptExamId)
            .Select(q => new { q.Exam.ExamType, q.Exam.Sequence })
            .Distinct()
            .ToListAsync();
        return slots.OrderBy(s => s.ExamType).ThenBy(s => s.Sequence).Select(s => ExamLabels.ExamName(s.ExamType, s.Sequence)).ToList();
    }

    public async Task<OutcomeOperationResult> DeleteOutcomeAsync(int outcomeId, int userId, UserRole role)
    {
        var (status, outcome) = await FindOutcomeAsync(outcomeId, userId, role);
        if (outcome is null)
            return FailFind(status);

        var notes = await OutcomeStore.RemoveAsync(db, outcome);
        return new OutcomeOperationResult { Status = ExamFileStatus.Ok, Notes = notes };
    }

    private async Task<(ExamFileStatus Status, LearningOutcome? Outcome)> FindOutcomeAsync(int outcomeId, int userId, UserRole role, bool forEdit = true)
    {
        var outcome = await db.LearningOutcomes.FirstOrDefaultAsync(o => o.Id == outcomeId);
        if (outcome is null)
            return (ExamFileStatus.NotFound, null);
        // Eski (emekli) sürüm değiştirilemez/silinemez: tamamlanmış sınavların analizi ona bağlıdır
        if (forEdit && !outcome.IsCurrent)
            return (ExamFileStatus.Invalid, null);
        var access = forEdit
            ? await courseService.GetCourseForEditAsync(outcome.CourseId, userId, role)
            : await courseService.GetCourseForUserAsync(outcome.CourseId, userId, role);
        return access.Status == CourseAccessStatus.Allowed
            ? (ExamFileStatus.Ok, outcome)
            : (ExamFileService.MapStatus(access.Status), null);
    }

    // Dersin GÜNCEL (yürürlükteki) çıktıları
    private async Task<List<OutcomeItem>> LoadOutcomesAsync(int courseId) =>
        ToItems(await OutcomeStore.Current(db.LearningOutcomes.AsNoTracking()).Where(o => o.CourseId == courseId).ToListAsync());

    /// <summary>
    /// Bir sınavın matrisinde ve başarı hesabında kullanılan çıktılar (Görev 24-B): dersin güncel çıktıları + bu sınavın
    /// bağlı olduğu ESKİ sürümler. Tamamlanmış sınav eski sürümde kaldığı için sonuçları değişmez; yeni sürüm/yeni ÖÇ
    /// bu sınavda "ölçülmedi" görünür. Taslak sınavın eski sürüme bağlantısı olmaz (OutcomeStore yeni sürüme taşır).
    /// </summary>
    internal static async Task<List<OutcomeItem>> OutcomesForExamAsync(AppDbContext db, int courseId, int examId)
    {
        var linked = db.OutcomeQuestions.Where(q => q.ExamId == examId).Select(q => q.LearningOutcomeId);
        return ToItems(await db.LearningOutcomes.AsNoTracking()
            .Where(o => o.CourseId == courseId && (o.RetiredAt == null || linked.Contains(o.Id)))
            .ToListAsync());
    }

    /// <summary>Sıra: Bologna/ekleme sırası, kod numarası, sürüm (eski sürüm yenisinin hemen önünde).</summary>
    internal static List<OutcomeItem> ToItems(IEnumerable<LearningOutcome> outcomes) =>
        outcomes.OrderBy(o => o.OrderNo).ThenBy(o => OutcomeCodes.NumberOf(o.Code) ?? int.MaxValue).ThenBy(o => o.Code)
            .ThenBy(o => o.Version).ThenBy(o => o.Id)
            .Select(o => new OutcomeItem(o.Id, o.Code, o.Text, o.Source, o.Version, !o.IsCurrent))
            .ToList();

    private static string? ValidateText(string? text)
    {
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            return "Öğrenme çıktısı metni boş olamaz.";
        if (trimmed.Length > MaxTextLength)
            return $"Öğrenme çıktısı en fazla {MaxTextLength} karakter olabilir.";
        return null;
    }

    // ---------- Bölüm C ----------

    public async Task<OutcomeMatrixState> GetMatrixAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new OutcomeMatrixState { Status = ExamFileService.MapStatus(access.Status) };

        var map = await GetBookletMapAsync(examId, userId, role);
        var links = await LoadLinksAsync(db, examId);

        var (questionCount, openFrom) = await MatrixQuestionsAsync(examId, map.QuestionCount);
        return new OutcomeMatrixState
        {
            Status = ExamFileStatus.Ok,
            QuestionCount = questionCount,
            OpenFrom = openFrom,
            Outcomes = await OutcomesForExamAsync(db, access.Exam!.CourseId, examId),
            Links = links.Select(l => (l.OutcomeId, l.QuestionNo)).ToHashSet(),
            Details = links.ToDictionary(l => (l.OutcomeId, l.QuestionNo)),
            BookletMapMissing = map.Required && !map.Saved
        };
    }

    /// <summary>Sınavın kayıtlı ilişkileri (rol, ağırlık, gerekçe, kaynak ile).</summary>
    internal static Task<List<OutcomeLink>> LoadLinksAsync(AppDbContext db, int examId) =>
        db.OutcomeQuestions.AsNoTracking()
            .Where(q => q.ExamId == examId)
            .OrderBy(q => q.QuestionNo).ThenBy(q => q.Id)
            .Select(q => new OutcomeLink(q.LearningOutcomeId, q.QuestionNo, q.Role, q.WeightPercent, q.Rationale, q.Source))
            .ToListAsync();

    /// <summary>
    /// Sadece işaretler (rol/ağırlık verilmeden; eski çağrılar ve demo verisi): ilişki kümesi değişmeyen soruda kayıtlı rol, ağırlık,
    /// gerekçe ve kaynak korunur; değişen soruda varsayılan dağılım (<see cref="OutcomeWeights.Rebalance"/>) uygulanır.
    /// </summary>
    public async Task<OutcomeOperationResult> SaveMatrixAsync(int examId, IEnumerable<(int OutcomeId, int QuestionNo)> links, int userId, UserRole role)
    {
        var existing = (await LoadLinksAsync(db, examId)).ToDictionary(l => (l.OutcomeId, l.QuestionNo));
        var full = new List<OutcomeLink>();
        foreach (var group in links.Distinct().GroupBy(l => l.QuestionNo))
        {
            var pairs = group.OrderBy(l => l.OutcomeId).ToList();
            var kept = pairs.Select(p => existing.GetValueOrDefault(p) ?? new OutcomeLink(p.OutcomeId, p.QuestionNo, OutcomeLinkRole.Ikincil)).ToList();
            var unchanged = existing.Keys.Count(k => k.QuestionNo == group.Key) == pairs.Count && pairs.All(existing.ContainsKey);
            full.AddRange(unchanged ? kept : OutcomeWeights.Rebalance(
                kept.OrderBy(l => l.Role).ToList()).Select(l => l with { Source = OutcomeLinkSource.OgretimElemani }));
        }
        return await SaveLinksAsync(examId, full, userId, role);
    }

    /// <summary>
    /// Sınavın tüm ilişkilerini verilenlerle değiştirir (rol, ağırlık, gerekçe ile). Kurallar <see cref="OutcomeWeights"/>: soru başına
    /// ağırlık toplamı 100, en fazla bir birincil, tek çıktı → Birincil %100. Kaynak sunucuda belirlenir: kayıtlı bir yapay zekâ
    /// ilişkisi rolü/ağırlığı/gerekçesi aynen gelirse "Yapay zekâ" kalır, diğer her şey "Öğretim elemanı" olur.
    /// </summary>
    public async Task<OutcomeOperationResult> SaveLinksAsync(int examId, IReadOnlyList<OutcomeLink> links, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return Fail(ExamFileService.MapStatus(access.Status));

        var map = await GetBookletMapAsync(examId, userId, role);
        if (map.Required && !map.Saved)
            return Fail(ExamFileStatus.Invalid, "Önce kitapçık soru eşleştirmesini kaydedin.");

        // Seçilebilenler: güncel çıktılar + bu sınavın zaten bağlı olduğu eski sürümler (başka eski sürüm bağlanamaz)
        var courseOutcomes = (await OutcomesForExamAsync(db, access.Exam!.CourseId, examId)).Select(o => o.Id).ToHashSet();
        var list = OutcomeWeights.Normalize(links);
        if (list.Any(l => !courseOutcomes.Contains(l.OutcomeId)))
            return Fail(ExamFileStatus.Invalid, "Bu derse ait olmayan öğrenme çıktısı seçildi.");
        var (questionCount, openFrom) = await MatrixQuestionsAsync(examId, map.QuestionCount);
        if (list.Any(l => l.QuestionNo < 1 || l.QuestionNo > questionCount))
            return Fail(ExamFileStatus.Invalid, "Geçersiz soru numarası.");
        var errors = OutcomeWeights.Validate(list, q => ExamLabels.QuestionLabel(q, openFrom is > 1 ? openFrom : null));
        if (errors.Count > 0)
            return Fail(ExamFileStatus.Invalid, [.. errors]);

        var existing = (await LoadLinksAsync(db, examId)).ToDictionary(l => (l.OutcomeId, l.QuestionNo));
        list = list.Select(l => l with
        {
            Source = existing.TryGetValue((l.OutcomeId, l.QuestionNo), out var old) && old.Source == OutcomeLinkSource.YapayZeka
                     && old.Role == l.Role && old.WeightPercent == l.WeightPercent && old.Rationale == l.Rationale
                ? OutcomeLinkSource.YapayZeka
                : OutcomeLinkSource.OgretimElemani
        }).ToList();

        await ReplaceLinksAsync(db, examId, list, questions: null);
        await LogEditAsync(examId, access.Exam!.Status, userId, "öğrenme çıktısı ↔ soru ilişkileri kaydedildi");
        return Success();
    }

    /// <summary>
    /// İlişkileri yazar (doğrulama ve yetki ÇAĞIRANDA). questions null: sınavın tüm ilişkileri; dolu: sadece bu soruların ilişkileri
    /// değiştirilir (yapay zekâ önerisi uygulama, AiOutcomeService).
    /// </summary>
    internal static async Task ReplaceLinksAsync(AppDbContext db, int examId, IReadOnlyCollection<OutcomeLink> links, IReadOnlyCollection<int>? questions)
    {
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        var old = db.OutcomeQuestions.Where(q => q.ExamId == examId);
        if (questions is not null)
            old = old.Where(q => questions.Contains(q.QuestionNo));
        await old.ExecuteDeleteAsync();
        db.OutcomeQuestions.AddRange(links.Select(l => new OutcomeQuestion
        {
            ExamId = examId, LearningOutcomeId = l.OutcomeId, QuestionNo = l.QuestionNo,
            Role = l.Role, WeightPercent = l.WeightPercent, Rationale = l.Rationale, Source = l.Source
        }));
        await db.SaveChangesAsync();
        if (tx is not null)
            await tx.CommitAsync();
    }

    // Matristeki sorular: karmada ÇS 1..N + açık uçlu N+1..N+M (openFrom = N+1); diğerlerinde sınavın soru sayısı
    private async Task<(int QuestionCount, int? OpenFrom)> MatrixQuestionsAsync(int examId, int examQuestionCount)
    {
        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        if (!MixedExam.IsMixed(exam.Format))
            return (examQuestionCount, exam.Format == ExamFormat.AcikUcLu ? 1 : null);
        var openCount = await db.ExamQuestions.CountAsync(q => q.ExamId == examId);
        return (exam.QuestionCount + openCount, exam.QuestionCount + 1);
    }

    public async Task<OutcomeOperationResult> CompleteExamAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return Fail(ExamFileService.MapStatus(access.Status));

        // Görev 43-E: anahtarı onaylanmamış kitapçık varken sınav tamamlanmaz (sunucuda)
        if (await AnswerKeyService.MissingBookletsAsync(db, examId) is { Count: > 0 } missingKeys)
            return Fail(ExamFileStatus.Invalid, AnswerKeyService.NotApprovedMessage(missingKeys));

        var map = await GetBookletMapAsync(examId, userId, role);
        if (map.Required && !map.Saved)
            return Fail(ExamFileStatus.Invalid, "Önce kitapçık soru eşleştirmesini kaydedin.");
        if (!await db.ExamScores.AnyAsync(s => s.ExamId == examId))
            return Fail(ExamFileStatus.Invalid, "Sınav puanları hesaplanmamış.");

        var exam = await db.Exams.FirstAsync(e => e.Id == examId);
        var firstCompletion = exam.Status != ExamStatus.Tamamlandi;
        exam.Status = ExamStatus.Tamamlandi;
        exam.CompletedAt ??= DateTime.UtcNow;
        exam.CurrentStep = MixedExam.StepCount(exam.Format);
        await db.SaveChangesAsync();
        // Düzenleme modunda tekrar "Tamamla": değişiklikler zaten kendi kayıtlarıyla yazıldı
        if (firstCompletion)
        {
            var (label, department) = await _audit.DescribeExamAsync(examId);
            await _audit.LogAsync(AuditAction.ExamCompleted, userId, $"Sınav tamamlandı: {label}.", AuditTargets.Exam, examId, department);
        }
        return Success();
    }

    // Tamamlanmış sınavda (Sınavı Düzenle) yapılan değişiklik "Sınav düzenleme" olarak kaydedilir; taslakta kayıt yok
    // Görev 31 (Not 19): taslak sınavda da "ÖÇ / soru eşleştirme kaydı" olarak yazılır (önce taslakta kayıt yoktu)
    private async Task LogEditAsync(int examId, ExamStatus status, int userId, string what)
    {
        if (status != ExamStatus.Tamamlandi)
        {
            await _audit.LogExamAsync(AuditAction.OutcomeMappingSaved, userId, examId, what + ".");
            return;
        }
        var (label, department) = await _audit.DescribeExamAsync(examId);
        await _audit.LogAsync(AuditAction.ExamEdited, userId, $"Sınav düzenlendi: {label} — {what}.", AuditTargets.Exam, examId, department);
    }

    // ---------- Çıktı başarı oranı ----------

    public async Task<List<OutcomeSuccess>?> GetOutcomeSuccessAsync(int examId, int userId, UserRole role, int? thresholdPercent = null)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return null;
        return await CalculateOutcomeSuccessAsync(db, examId, thresholdPercent);
    }

    /// <summary>
    /// Çıktı başarısı hesabı — YETKİ KONTROLÜ YOK (çağıran kontrol eder). Görev 28: Sürekli İyileştirme etkisi (Dekanlık görünümü
    /// dahil) aynı hesabı kullanır. thresholdPercent: geçici eşik; null → sınavın döneminin Notlandırma Kuralları eşiği.
    /// </summary>
    internal static async Task<List<OutcomeSuccess>> CalculateOutcomeSuccessAsync(AppDbContext db, int examId, int? thresholdPercent = null)
    {
        var exam = await db.Exams.AsNoTracking().Include(e => e.Course).FirstAsync(e => e.Id == examId);
        // Eşik: geçici değer (sınav analiz sayfası) veya sınavın döneminin Notlandırma Kuralları eşiği
        var threshold = thresholdPercent is int t and >= 1 and <= 100
            ? t
            : await OutcomeAnalysis.ThresholdForCourseAsync(db, exam.CourseId);
        var links = await LoadLinksAsync(db, examId);
        var items = await OutcomesForExamAsync(db, exam.CourseId, examId);

        // Öğrenci × soru puanları ve soru tam puanları (sınav türüne göre); hesap tek yerde: OutcomeAnalysis.Calculate
        var (students, questionMax, cancelled) = await LoadStudentPointsAsync(db, exam);

        return items.Select(o =>
        {
            var own = links.Where(l => l.OutcomeId == o.Id).OrderBy(l => l.QuestionNo).ToList();
            var questions = own.Select(l => l.QuestionNo).ToList();
            if (own.Count == 0)
                return new OutcomeSuccess(o.Id, o.Label, questions, 0, 0, null, o.Text) { ThresholdPercent = threshold };
            var result = OutcomeAnalysis.Calculate(own, students, questionMax, threshold, cancelled);
            return new OutcomeSuccess(o.Id, o.Label, questions, result.Successful, result.Total, result.Rate, o.Text)
            {
                WeightedTotal = result.WeightedTotal,
                Status = OutcomeAnalysis.StatusOf(questions.Count, result.Total),
                ThresholdPercent = threshold,
                Details = result.Details
            };
        }).ToList();
    }

    /// <summary>
    /// Tek öğrencinin çıktı sonuçları (Görev 29, öğrenci performans raporu) — YETKİ KONTROLÜ YOK (çağıran kontrol eder).
    /// Öğrencinin soru puanları sınıf hesabıyla AYNI fonksiyonlardan (<see cref="OutcomeAnalysis.MultipleChoicePoints"/>,
    /// <see cref="OutcomeAnalysis.OpenEndedPoints"/>, <see cref="OutcomeAnalysis.MixedPoints"/>), ÖÇ puanı <see cref="OutcomeAnalysis.StudentResult"/>.
    /// Sadece sorusu olan çıktılar; öğrencide değerlendirilen sorusu yoksa Percent null.
    /// </summary>
    internal static async Task<List<StudentOutcomeResult>> CalculateStudentOutcomesAsync(
        AppDbContext db, int examId, string studentNumber, int? thresholdPercent = null)
    {
        var exam = await db.Exams.AsNoTracking().Include(e => e.Course).FirstAsync(e => e.Id == examId);
        var threshold = thresholdPercent is int t and >= 1 and <= 100
            ? t
            : await OutcomeAnalysis.ThresholdForCourseAsync(db, exam.CourseId);
        var links = await LoadLinksAsync(db, examId);
        var items = await OutcomesForExamAsync(db, exam.CourseId, examId);
        var keys = AnswerKeyService.ToKeys(await db.AnswerKeyItems.AsNoTracking().Where(k => k.ExamId == examId).ToListAsync());

        IReadOnlyDictionary<int, QuestionPoints>? points = null;
        if (MixedExam.HasOpenEnded(exam.Format))
        {
            var openMax = await db.ExamQuestions.AsNoTracking().Where(q => q.ExamId == examId).ToDictionaryAsync(q => q.QuestionNo, q => q.MaxPoints);
            if (exam.Format == ExamFormat.AcikUcLu)
            {
                var attended = await db.ExamScores.AsNoTracking().AnyAsync(s => s.ExamId == examId && s.StudentNumber == studentNumber && s.Attended);
                var scores = await db.QuestionScores.AsNoTracking()
                    .Where(s => s.ExamId == examId && s.StudentNumber == studentNumber)
                    .ToDictionaryAsync(s => s.QuestionNo, s => s.Points);
                points = attended ? OutcomeAnalysis.OpenEndedPoints(openMax, [scores])[0] : null;
            }
            else
            {
                var mixed = await LoadMixedStudentsAsync(db, examId, studentNumber);
                points = mixed.Count == 0 ? null
                    : OutcomeAnalysis.MixedPoints(exam.QuestionCount, keys, await LoadMapAsync(db, examId), openMax, mixed)[0];
            }
        }
        else
        {
            var answers = await db.ExamScores.AsNoTracking()
                .Where(s => s.ExamId == examId && s.StudentNumber == studentNumber && s.Attended && s.OptikRecordId != null && s.Booklet != null)
                .Join(db.OptikRecords, s => s.OptikRecordId, r => r.Id, (s, r) => new StudentAnswers(s.Booklet!, r.Answers))
                .FirstOrDefaultAsync();
            points = answers is null ? null
                : OutcomeAnalysis.MultipleChoicePoints(keys, await LoadMapAsync(db, examId), [answers], exam.QuestionCount)[0];
        }

        return items
            .Select(o => (Outcome: o, Links: links.Where(l => l.OutcomeId == o.Id).OrderBy(l => l.QuestionNo).ToList()))
            .Where(x => x.Links.Count > 0)
            .Select(x =>
            {
                var result = points is null ? null : OutcomeAnalysis.StudentResult(x.Links, points, threshold);
                return new StudentOutcomeResult(x.Outcome.Label, x.Outcome.Text, x.Links.Select(l => l.QuestionNo).Distinct().ToList(),
                    result?.Percent, result?.Successful, threshold);
            })
            .ToList();
    }

    /// <summary>
    /// Öğrenci × soru puanları (sınav türüne göre), soru tam puanları ve iptal edilen sorular. Çıktı başarısı ve madde ayırt edicilik
    /// (Görev 28) aynı veriyi kullanır. Öğrenciler numara sırasıyla gelir (sonuçlar sıradan bağımsız; ayırt edicilikte eşitlik sırası).
    /// </summary>
    internal static async Task<(List<IReadOnlyDictionary<int, QuestionPoints>> Students, Dictionary<int, decimal> QuestionMax, HashSet<int> Cancelled)>
        LoadStudentPointsAsync(AppDbContext db, Exam exam)
    {
        var examId = exam.Id;
        var keys = AnswerKeyService.ToKeys(await db.AnswerKeyItems.AsNoTracking().Where(k => k.ExamId == examId).ToListAsync());
        var keyA = keys.TryGetValue("A", out var a) ? a : [];
        var questionMax = keyA.Where(q => !q.IsCancelled).ToDictionary(q => q.QuestionNo, q => q.Points);
        var cancelled = keyA.Where(q => q.IsCancelled).Select(q => q.QuestionNo).ToHashSet();
        List<IReadOnlyDictionary<int, QuestionPoints>> students;
        if (MixedExam.HasOpenEnded(exam.Format))
        {
            var openMax = await db.ExamQuestions.AsNoTracking()
                .Where(q => q.ExamId == examId)
                .ToDictionaryAsync(q => q.QuestionNo, q => q.MaxPoints);
            foreach (var (q, max) in openMax)
                questionMax[q] = max;
            // Açık uçlu: öğretim üyesinin girdiği soru puanları; karma: ÇS optikten + açık uçlu girilen puan (tüm girenler)
            students = exam.Format == ExamFormat.AcikUcLu
                ? OutcomeAnalysis.OpenEndedPoints(openMax, await QuestionAnalysisService.LoadOpenEndedScoresAsync(db, examId))
                : OutcomeAnalysis.MixedPoints(exam.QuestionCount, keys, await LoadMapAsync(db, examId), openMax,
                    await LoadMixedStudentsAsync(db, examId));
        }
        else
        {
            students = OutcomeAnalysis.MultipleChoicePoints(keys, await LoadMapAsync(db, examId),
                await LoadStudentAnswersAsync(db, examId), exam.QuestionCount);
        }
        return (students, questionMax, cancelled);
    }

    /// <summary>
    /// Soru analiziyle aynı öğrenciler: sınava giren, eşleşmesi onaylı, kitapçığı okunabilen.
    /// Analiz raporu (ExamReportService) da bunu kullanır.
    /// </summary>
    internal static Task<List<StudentAnswers>> LoadStudentAnswersAsync(AppDbContext db, int examId) =>
        db.ExamScores.AsNoTracking()
            .Where(s => s.ExamId == examId && s.Attended && s.OptikRecordId != null && s.Booklet != null)
            .OrderBy(s => s.StudentNumber)
            .Join(db.OptikRecords, s => s.OptikRecordId, r => r.Id, (s, r) => new StudentAnswers(s.Booklet!, r.Answers))
            .ToListAsync();

    /// <summary>
    /// Karma: sınava giren her öğrenci — optik cevapları (eşleşmesi onaylı ve kitapçığı okunabiliyorsa; yoksa null)
    /// ve açık uçlu soru puanları (soru no → puan). onlyStudent: sadece bu öğrenci (öğrenci performans raporu, Görev 29).
    /// </summary>
    internal static async Task<List<MixedStudentResult>> LoadMixedStudentsAsync(AppDbContext db, int examId, string? onlyStudent = null)
    {
        var attended = await db.ExamScores.AsNoTracking()
            .Where(s => s.ExamId == examId && s.Attended && (onlyStudent == null || s.StudentNumber == onlyStudent))
            .OrderBy(s => s.StudentNumber)
            .Select(s => new { s.StudentNumber, s.Booklet, s.OptikRecordId })
            .ToListAsync();
        var answers = await db.OptikRecords.AsNoTracking()
            .Where(r => r.ExamId == examId && !r.IsKeyLine)
            .ToDictionaryAsync(r => r.Id, r => r.Answers);
        var open = (await db.QuestionScores.AsNoTracking().Where(s => s.ExamId == examId).ToListAsync())
            .GroupBy(s => s.StudentNumber)
            .ToDictionary(g => g.Key, g => g.ToDictionary(s => s.QuestionNo, s => s.Points));
        return attended
            .Select(s => new MixedStudentResult(
                s.OptikRecordId is int id && s.Booklet is not null && answers.TryGetValue(id, out var a) ? new StudentAnswers(s.Booklet, a) : null,
                open.TryGetValue(s.StudentNumber, out var scores) ? scores : new Dictionary<int, decimal>()))
            .ToList();
    }

    public const string RetiredMessage = "Bu, öğrenme çıktısının eski bir sürümü; değiştirilemez (tamamlanmış sınavların analizi bu sürüme bağlı).";

    private static OutcomeOperationResult FailFind(ExamFileStatus status) =>
        status == ExamFileStatus.Invalid ? Fail(status, RetiredMessage) : Fail(status);

    private static OutcomeOperationResult Success() => new() { Status = ExamFileStatus.Ok };

    private static OutcomeOperationResult Fail(ExamFileStatus status, params string[] errors) =>
        new() { Status = status, Errors = [.. errors] };
}
