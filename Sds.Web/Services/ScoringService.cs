using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class ScoringService(AppDbContext db, IExamService examService) : IScoringService
{
    public const string BookletWarning = "Kitapçık türü okunamadı";

    /// <summary>
    /// Bir optik satırını puanlar (veritabanı yok). Kayıtlı (standart) karakterlere göre (kural: OptikMarks):
    /// boşluk = boş, '*' = çift işaret, A–E dışı = geçersiz — üçü de 0 puan ve ayrı sayılır;
    /// doğru şıklardan biri işaretlenmişse doğru (çoklu doğru dahil); diğer şıklar yanlış (ceza yok).
    /// İptal edilen sorular Doğru/Yanlış/Boş sayımına girmez. Puanı yönteme göre:
    /// FullPoints → herkese verilir; Redistribute → kalan soruların puanı oranlı artırılır
    /// (toplam aynı kalır: 25 × 4 = 100, 1 iptal → 24 × 4,1667 = 100).
    /// </summary>
    public static ScoreOutcome Score(
        string? booklet, string answers,
        IReadOnlyDictionary<string, List<AnswerKeyQuestion>> keys, int bookletCount, decimal maxScore,
        CancelMethod cancelMethod = CancelMethod.FullPoints)
    {
        // Tek kitapçıklı sınavda öğrencinin işaretlediği harfe bakılmaz
        var effective = bookletCount == 1 ? "A" : (booklet ?? string.Empty).Trim().ToUpperInvariant();
        if (effective.Length == 0 || !keys.TryGetValue(effective, out var key))
            return new ScoreOutcome(effective.Length == 0 ? null : effective, 0, 0, 0, 0, BookletWarning);

        int correct = 0, wrong = 0, blank = 0, doubles = 0, invalid = 0;
        decimal total = 0, cancelledPoints = 0;
        foreach (var question in key)
        {
            if (question.IsCancelled)
            {
                cancelledPoints += question.Points;
                continue;
            }
            var kind = MarkAt(answers, question.QuestionNo);
            var c = AnswerAt(answers, question.QuestionNo);
            if (kind == MarkKind.Blank)
                blank++;
            else if (kind == MarkKind.Double)
                doubles++;
            else if (kind == MarkKind.Invalid)
                invalid++;
            else if (question.CorrectAnswers.Contains(c!.Value))
            {
                correct++;
                total += question.Points;
            }
            else
                wrong++;
        }

        if (cancelledPoints > 0)
            total = cancelMethod == CancelMethod.FullPoints
                ? total + cancelledPoints
                : ScaleToAllPoints(total, key);

        var raw = Math.Min(Math.Round(total, 2, MidpointRounding.AwayFromZero), maxScore);
        return new ScoreOutcome(effective, correct, wrong, blank, raw, null) { DoubleCount = doubles, InvalidCount = invalid };
    }

    // "Puanı diğer sorulara dağıt": kazanılan × (tüm puan / iptal dışı puan). Yuvarlama en sonda yapılır,
    // böylece kalan soruların hepsini bilen öğrenci tam olarak maksimum puanı alır.
    private static decimal ScaleToAllPoints(decimal earned, IReadOnlyList<AnswerKeyQuestion> key)
    {
        var active = key.Where(q => !q.IsCancelled).Sum(q => q.Points);
        return active <= 0 ? 0 : earned * key.Sum(q => q.Points) / active;
    }

    /// <summary>
    /// Ekranda gösterilecek soru puanları (iptal sonrası). İptal edilen soru: FullPoints'te kendi puanı
    /// (herkese verilir), Redistribute'ta 0. Redistribute'ta diğer sorular oranlı artırılır (4 ondalık).
    /// </summary>
    public static List<decimal> EffectivePoints(IReadOnlyList<AnswerKeyQuestion> key, CancelMethod cancelMethod)
    {
        var all = key.Sum(q => q.Points);
        var active = key.Where(q => !q.IsCancelled).Sum(q => q.Points);
        var redistribute = cancelMethod == CancelMethod.Redistribute && active > 0 && active != all;
        return key
            .Select(q => q.IsCancelled
                ? (cancelMethod == CancelMethod.FullPoints ? q.Points : 0)
                : redistribute ? Math.Round(q.Points * all / active, 4, MidpointRounding.AwayFromZero) : q.Points)
            .ToList();
    }

    /// <summary>
    /// Sorunun işaretlenen geçerli şıkkı (A–E, büyük harf). Boş, çift, geçersiz veya cevap dizisi kısaysa null
    /// (hangisi olduğu için MarkAt). Puanlama ve soru analizi aynı kuralı kullanır.
    /// </summary>
    public static char? AnswerAt(string answers, int questionNo)
    {
        var c = OptikMarks.StoredAt(answers, questionNo);
        return OptikMarks.Classify(c) == MarkKind.Answer ? char.ToUpperInvariant(c) : null;
    }

    /// <summary>Sorudaki işaretin türü: cevap / boş / çift / geçersiz (kural: OptikMarks.Classify).</summary>
    public static MarkKind MarkAt(string answers, int questionNo) =>
        OptikMarks.Classify(OptikMarks.StoredAt(answers, questionNo));

    /// <summary>
    /// Sınav puanı (projeden önce): ManuelPuan ?? min(HamPuan + Bonus, MaxPuan), en az 0; 2 ondalık.
    /// </summary>
    public static decimal CalculateExamScore(decimal rawScore, decimal bonus, decimal? manualScore, decimal maxScore)
    {
        var score = manualScore ?? Math.Min(rawScore + bonus, maxScore);
        return Round(Math.Max(score, 0));
    }

    /// <summary>
    /// Düzeltilmiş Puan — hesaplamanın TEK yeri (veritabanı yok).
    /// Proje varsa: SınavPuanı × Sınav% + ProjeNotu × Proje% (proje notu yoksa 0); yoksa SınavPuanı.
    /// Sınava girmeyen için null (bonus/proje uygulanmaz).
    /// </summary>
    public static decimal? CalculateAdjustedScore(
        bool attended, decimal? rawScore, decimal bonus, decimal? manualScore, decimal maxScore,
        ProjectWeights? project, decimal? projectScore)
    {
        if (!attended || rawScore is null)
            return null;

        var examScore = CalculateExamScore(rawScore.Value, bonus, manualScore, maxScore);
        if (project is null)
            return examScore;

        return Round(examScore * project.ExamPercent / 100m + (projectScore ?? 0) * project.ProjectPercent / 100m);
    }

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public async Task<ScoringResult> ScoreExamAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForEditAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new ScoringResult { Status = ExamFileService.MapStatus(access.Status) };

        if (!await db.AnswerKeyItems.AnyAsync(k => k.ExamId == examId))
            return new ScoringResult { Status = ExamFileStatus.Invalid, Errors = ["Cevap anahtarı kaydedilmemiş."] };
        // Görev 43-E: her kitapçığın anahtarı onaylanmış (kaydedilmiş) olmalı
        if (await AnswerKeyService.MissingBookletsAsync(db, examId) is { Count: > 0 } missing)
            return new ScoringResult { Status = ExamFileStatus.Invalid, Errors = [AnswerKeyService.NotApprovedMessage(missing)] };

        var scores = await RescoreAsync(db, examId);
        return new ScoringResult
        {
            Status = ExamFileStatus.Ok,
            AttendedCount = scores.Count(s => s.Attended),
            AbsentCount = scores.Count(s => !s.Attended),
            WarningCount = scores.Count(s => s.Warning != null)
        };
    }

    /// <summary>
    /// Sınavın ExamScore kayıtlarını yeniden yazar — puan hesabının TEK yeri (yetki kontrolü ÇAĞIRANDA yapılır).
    /// Çoktan seçmeli: onaylı eşleşmesi olan optik satırı puanlanır, diğerleri Girmedi.
    /// Karma: ÇS puanı (tavan: ÇS bölüm puanı) + açık uçlu soru puanları (MixedExam.RawScore); optik VEYA açık uçlu puanı
    /// olan öğrenci girdi sayılır. Bonus/manuel/proje ayrı tabloda (ScoreAdjustment) olduğu için korunur.
    /// </summary>
    public static async Task<List<ExamScore>> RescoreAsync(AppDbContext db, int examId)
    {
        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        var keys = AnswerKeyService.ToKeys(await db.AnswerKeyItems.AsNoTracking()
            .Where(k => k.ExamId == examId)
            .ToListAsync());
        var mixed = MixedExam.IsMixed(exam.Format);

        // Sadece onaylı eşleşmeler; anahtar satırları ve göz ardı edilen satırlar puanlanmaz
        var matched = await db.StudentMatches.AsNoTracking()
            .Where(m => m.ExamId == examId && m.Confirmed && !m.OptikRecord.IsKeyLine && !m.OptikRecord.IsIgnored)
            .Select(m => new { m.StudentNumber, m.OptikRecord })
            .ToDictionaryAsync(m => m.StudentNumber, m => m.OptikRecord);
        var students = await db.ClassListEntries.AsNoTracking()
            .Where(c => c.ExamId == examId)
            .Select(c => c.StudentNumber)
            .ToListAsync();
        // Karma: açık uçlu soru puanları (öğrenci no → puanlar)
        var open = mixed
            ? (await db.QuestionScores.AsNoTracking().Where(s => s.ExamId == examId).ToListAsync())
                .GroupBy(s => s.StudentNumber)
                .ToDictionary(g => g.Key, g => g.Select(s => s.Points).ToList())
            : [];

        var multipleChoiceMax = MixedExam.MultipleChoiceMax(exam);
        var scores = new List<ExamScore>();
        foreach (var number in students)
        {
            var hasOptik = matched.TryGetValue(number, out var record);
            var openPoints = open.GetValueOrDefault(number) ?? [];
            if (!(mixed ? MixedExam.Attended(hasOptik, openPoints.Count > 0) : hasOptik))
            {
                scores.Add(new ExamScore { ExamId = examId, StudentNumber = number, Attended = false });
                continue;
            }

            var outcome = hasOptik
                ? Score(record!.Booklet, record.Answers, keys, exam.BookletCount, multipleChoiceMax, exam.CancelMethod)
                : null;
            scores.Add(new ExamScore
            {
                ExamId = examId,
                StudentNumber = number,
                OptikRecordId = record?.Id,
                Attended = true,
                Booklet = outcome?.Booklet,
                CorrectCount = outcome?.CorrectCount ?? 0,
                WrongCount = outcome?.WrongCount ?? 0,
                BlankCount = outcome?.BlankCount ?? 0,
                DoubleCount = outcome?.DoubleCount ?? 0,
                InvalidCount = outcome?.InvalidCount ?? 0,
                RawScore = mixed ? MixedExam.RawScore(outcome?.RawScore, openPoints, exam.MaxScore) : outcome!.RawScore,
                Warning = outcome?.Warning
            });
        }

        // Tekrar çalıştırılabilir: önce eski puanlar silinir (çağıran işlem açtıysa onun içinde)
        var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        await db.ExamScores.Where(s => s.ExamId == examId).ExecuteDeleteAsync();
        db.ExamScores.AddRange(scores);
        await db.SaveChangesAsync();
        if (tx is not null)
        {
            await tx.CommitAsync();
            await tx.DisposeAsync();
        }
        return scores;
    }

    public async Task<ExamScoresResult> GetScoresAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new ExamScoresResult { Status = ExamFileService.MapStatus(access.Status) };

        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        var mixed = MixedExam.IsMixed(exam.Format);
        return new ExamScoresResult
        {
            Status = ExamFileStatus.Ok,
            CourseCode = access.Course!.Code,
            ExamType = access.Exam!.ExamType,
            ExamSequence = access.Exam.Sequence,
            Format = exam.Format,
            MaxScore = exam.MaxScore,
            MultipleChoiceMaxScore = mixed ? MixedExam.MultipleChoiceMax(exam) : null,
            OpenFrom = mixed ? exam.QuestionCount + 1 : null,
            Project = GetProjectWeights(exam),
            ClassListSheetName = exam.ClassListSheetName,
            ClassListHeaders = exam.ClassListHeaders,
            Rows = await LoadRowsAsync(db, examId)
        };
    }

    /// <summary>
    /// Adım 4 puan satırları (son puan = DisplayScore) — YETKİ KONTROLÜ YOK (çağıran kontrol eder). <see cref="GetScoresAsync"/> ve
    /// Görev 29 bölüm/fakülte raporu (Dekanlık dahil, <see cref="TermEvaluationService.EvaluateAsync"/>) aynı satırları kullanır.
    /// </summary>
    internal static async Task<List<ScoreRow>> LoadRowsAsync(AppDbContext db, int examId)
    {
        var scores = await db.ExamScores.AsNoTracking()
            .Where(s => s.ExamId == examId)
            .ToDictionaryAsync(s => s.StudentNumber);
        // Id sırası = sınıf listesi dosyasındaki sıra
        var students = await db.ClassListEntries.AsNoTracking()
            .Where(c => c.ExamId == examId)
            .OrderBy(c => c.Id)
            .ToListAsync();

        var adjustments = await db.ScoreAdjustments.AsNoTracking()
            .Where(a => a.ExamId == examId)
            .ToDictionaryAsync(a => a.StudentNumber);
        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        var project = GetProjectWeights(exam);
        var mixed = MixedExam.IsMixed(exam.Format);
        // Karma: açık uçlu bölüm puanı (soru puanları toplamı); ÇS bölümü = ham puan − açık uçlu
        var openTotals = mixed
            ? (await db.QuestionScores.AsNoTracking().Where(q => q.ExamId == examId).ToListAsync())
                .GroupBy(q => q.StudentNumber)
                .ToDictionary(g => g.Key, g => g.Sum(q => q.Points))
            : [];

        return students.Select(c =>
            {
                if (!scores.TryGetValue(c.StudentNumber, out var s) || !s.Attended)
                    return new ScoreRow(c.StudentNumber, c.FullName, false, null, 0, 0, 0, null, null, null);

                adjustments.TryGetValue(c.StudentNumber, out var a);
                var adjusted = CalculateAdjustedScore(true, s.RawScore, a?.Bonus ?? 0, a?.ManualScore,
                    exam.MaxScore, project, a?.ProjectScore);
                var hasOpen = openTotals.TryGetValue(c.StudentNumber, out var openScore);
                var hasOptik = s.OptikRecordId is not null;
                return new ScoreRow(c.StudentNumber, c.FullName, true, s.Booklet, s.CorrectCount, s.WrongCount,
                    s.BlankCount, s.RawScore, s.Warning, adjusted)
                {
                    DoubleCount = s.DoubleCount,
                    InvalidCount = s.InvalidCount,
                    Bonus = a?.Bonus ?? 0,
                    ManualScore = a?.ManualScore,
                    ManualNote = a?.ManualNote,
                    ProjectScore = a?.ProjectScore,
                    ProjectMissing = project is not null && a?.ProjectScore is null,
                    OpenScore = mixed && hasOpen ? openScore : null,
                    MultipleChoiceScore = mixed && hasOptik ? (s.RawScore ?? 0) - (hasOpen ? openScore : 0) : null,
                    PartWarning = mixed ? MixedExam.PartWarning(hasOptik, hasOpen) : null
                };
            })
            .ToList();
    }

    /// <summary>Sınavda proje notu oranları kayıtlıysa döner.</summary>
    public static ProjectWeights? GetProjectWeights(Exam exam) =>
        exam.ExamWeightPercent is int e && exam.ProjectWeightPercent is int p ? new ProjectWeights(e, p) : null;

    public async Task<MarkIssuesResult> GetMarkIssuesAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new MarkIssuesResult { Status = ExamFileService.MapStatus(access.Status) };

        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        // Puanlanan öğrenciler: ExamScore'da optik satırı olan girenler (sınıf listesindeki adla)
        var rows = await db.ExamScores.AsNoTracking()
            .Where(s => s.ExamId == examId && s.Attended && s.OptikRecordId != null)
            .Join(db.OptikRecords, s => s.OptikRecordId, r => r.Id, (s, r) => new { s.StudentNumber, r.Booklet, r.Answers })
            .ToListAsync();
        var names = await db.ClassListEntries.AsNoTracking()
            .Where(c => c.ExamId == examId)
            .ToDictionaryAsync(c => c.StudentNumber, c => c.FullName);

        return new MarkIssuesResult
        {
            Status = ExamFileStatus.Ok,
            Issues = FindMarkIssues(rows.Select(r => (r.StudentNumber, names.GetValueOrDefault(r.StudentNumber) ?? string.Empty, r.Booklet, r.Answers)),
                exam.QuestionCount)
        };
    }

    /// <summary>
    /// Çift ve geçersiz işaretler (veritabanı yok): her öğrencinin 1..questionCount soruları, öğrenci no ve soru sırasıyla.
    /// Karakter: kayıtlı karakter (çiftte '*', geçersizde dosyadaki karakter).
    /// </summary>
    public static List<MarkIssue> FindMarkIssues(
        IEnumerable<(string StudentNumber, string FullName, string Booklet, string Answers)> students, int questionCount)
    {
        var issues = new List<MarkIssue>();
        foreach (var s in students.OrderBy(s => s.StudentNumber, StringComparer.Ordinal))
        {
            for (var q = 1; q <= questionCount; q++)
            {
                var stored = OptikMarks.StoredAt(s.Answers, q);
                var kind = OptikMarks.Classify(stored);
                if (kind is MarkKind.Double or MarkKind.Invalid)
                    issues.Add(new MarkIssue(s.StudentNumber, s.FullName, q, s.Booklet, kind, stored.ToString()));
            }
        }
        return issues;
    }

    public async Task<bool> HasScoresAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        return access.Status == CourseAccessStatus.Allowed
            && await db.ExamScores.AnyAsync(s => s.ExamId == examId);
    }
}
