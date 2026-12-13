using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Sınav Başarı Analiz Raporu. Yeni hesap yazmaz; StatisticsService, QuestionAnalysisService.Analyze,
/// AnalyzeOpenEnded ve LearningOutcomeService.GetOutcomeSuccessAsync sonuçlarını birleştirir.
/// Tek yeni iş: B/C/D kitapçığı cevaplarını kitapçık eşleştirmesiyle A sırasına çevirmek.
/// </summary>
public class ExamReportService(
    AppDbContext db,
    IExamService examService,
    IScoringService scoring,
    IStatisticsService statistics,
    IQuestionAnalysisService questionAnalysis,
    ILearningOutcomeService outcomes) : IExamReportService
{
    /// <summary>"En Çok Yanlış Yapılan Sorular" listesindeki soru sayısı.</summary>
    public const int MostMissedCount = 5;

    // ---------- Veritabanısız yardımcılar (testlerde doğrudan kullanılır) ----------

    /// <summary>
    /// Öğrencinin cevap dizisini A kitapçığı sırasına çevirir: sonuçtaki (a-1). karakter, öğrencinin
    /// A'daki a. sorunun kendi kitapçığındaki karşılığına verdiği cevaptır (boş = ' ').
    /// A kitapçığı aynen döner; eşleştirmesi olmayan kitapçık için null (öğrenci sayılmaz).
    /// </summary>
    public static string? ToAOrder(string booklet, string answers, IReadOnlyDictionary<string, Dictionary<int, int>> map, int questionCount,
        IReadOnlyDictionary<string, Dictionary<int, string>>? options = null)
    {
        var letter = (booklet ?? string.Empty).Trim().ToUpperInvariant();
        if (letter == "A")
            return answers;
        if (!map.ContainsKey(letter))
            return null;

        // Kayıtlı karakter aynen taşınır: boş / çift / geçersiz ayrımı A sırasında da korunur.
        // Görev 43-A: şık harfi ana kitapçığın şıkkına çevrilir (şık eşlemesi yoksa aynen).
        var result = new char[questionCount];
        for (var a = 1; a <= questionCount; a++)
        {
            result[a - 1] = LearningOutcomeService.FromAQuestionNo(map, letter, a) is int questionNo
                ? BookletOptions.ToA(OptikMarks.StoredAt(answers, questionNo), BookletOptions.MapFor(options, letter, questionNo))
                : OptikMarks.StoredBlank;
        }
        return new string(result);
    }

    /// <summary>
    /// Tüm kitapçıkları A'ya göre birleştirip mevcut soru analizini (QuestionAnalysisService.Analyze)
    /// A anahtarıyla çalıştırır. İptal bilgisi A anahtarından gelir. Görev 43-A: options verilirse şıklar da A'ya çevrilir.
    /// </summary>
    public static BookletAnalysis AnalyzeMerged(
        IReadOnlyDictionary<string, List<AnswerKeyQuestion>> keys,
        IReadOnlyDictionary<string, Dictionary<int, int>> map,
        IEnumerable<StudentAnswers> students,
        IReadOnlyDictionary<string, Dictionary<int, string>>? options = null)
    {
        var keyA = keys.TryGetValue("A", out var k) ? k : [];
        var questionCount = keyA.Count == 0 ? 0 : keyA.Max(q => q.QuestionNo);
        var answers = students
            .Select(s => ToAOrder(s.Booklet, s.Answers, map, questionCount, options))
            .OfType<string>()
            .ToList();
        return QuestionAnalysisService.Analyze("A", keyA, answers);
    }

    /// <summary>
    /// Soru bazlı başarı (çoktan seçmeli, A numarasıyla). Doğru sayısı çıktı başarısıyla AYNI kuraldan
    /// gelir (LearningOutcomeService.ResultForAQuestion: öğrencinin kendi kitapçığı ve kendi anahtarı).
    /// Oran = doğru / değerlendirilen öğrenci. İptal edilen sorunun oranı yok.
    /// En çok seçilen yanlış şık, A'ya göre birleştirilmiş şık dağılımından (merged) alınır.
    /// </summary>
    public static List<QuestionSuccess> CalculateQuestionSuccess(
        IReadOnlyDictionary<string, List<AnswerKeyQuestion>> keys,
        IReadOnlyDictionary<string, Dictionary<int, int>> map,
        IReadOnlyCollection<StudentAnswers> students,
        BookletAnalysis merged)
    {
        var result = new List<QuestionSuccess>();
        foreach (var q in merged.Questions)
        {
            if (q.IsCancelled)
            {
                result.Add(new QuestionSuccess(q.QuestionNo, null, true, null));
                continue;
            }
            var answers = students
                .Select(s => LearningOutcomeService.ResultForAQuestion(s, q.QuestionNo, keys, map))
                .Where(r => r is not null && r.Status != AnswerStatus.Cancelled)
                .ToList();
            var correct = answers.Count(r => r!.Status == AnswerStatus.Correct);
            var rate = answers.Count == 0 ? 0 : Math.Round(correct * 100m / answers.Count, 1, MidpointRounding.AwayFromZero);
            result.Add(new QuestionSuccess(q.QuestionNo, rate, false, q.MostChosenWrong) { CorrectCount = correct });
        }
        return result;
    }

    /// <summary>Şık dağılımı (A'ya göre birleştirilmiş); boş yüzdesi girenlere göre.</summary>
    public static List<OptionDistributionRow> ToOptionRows(BookletAnalysis analysis) =>
        analysis.Questions
            .Select(q => new OptionDistributionRow(q.QuestionNo, q.CorrectAnswers, q.Options,
                analysis.StudentCount == 0 ? 0 : Math.Round(q.BlankCount * 100m / analysis.StudentCount, 1, MidpointRounding.AwayFromZero),
                q.IsCancelled))
            .ToList();

    /// <summary>Başarısı en düşük sorular (iptal hariç); eşitlikte küçük soru no önce.</summary>
    public static List<QuestionSuccess> MostMissed(IEnumerable<QuestionSuccess> questions, int count = MostMissedCount) =>
        questions
            .Where(q => !q.IsCancelled && q.Rate.HasValue)
            .OrderBy(q => q.Rate).ThenBy(q => q.QuestionNo)
            .Take(count)
            .ToList();

    /// <summary>
    /// Bir öğrencinin soru soru sonucu (kendi kitapçığının sırasıyla). Doğru/boş kuralı
    /// ScoringService.Score ile aynı; iptal edilen soru "İptal".
    /// </summary>
    public static List<StudentQuestionRow> BuildStudentRows(
        string booklet, string answers,
        IReadOnlyDictionary<string, List<AnswerKeyQuestion>> keys,
        IReadOnlyDictionary<string, Dictionary<int, int>> map)
    {
        var letter = (booklet ?? string.Empty).Trim().ToUpperInvariant();
        if (!keys.TryGetValue(letter, out var key))
            return [];

        return key
            .OrderBy(q => q.QuestionNo)
            .Select(q =>
            {
                var mark = ScoringService.AnswerAt(answers, q.QuestionNo);
                var status = LearningOutcomeService.StatusOf(q, answers);
                // Çift / geçersizde dosyadaki (kayıtlı) karakter gösterilir
                char? shown = status is AnswerStatus.Double or AnswerStatus.Invalid ? OptikMarks.StoredAt(answers, q.QuestionNo) : mark;
                return new StudentQuestionRow(q.QuestionNo, LearningOutcomeService.ToAQuestionNo(map, letter, q.QuestionNo),
                    shown, q.CorrectAnswers, status);
            })
            .ToList();
    }

    /// <summary>
    /// Karma: bölüm özetleri (sadece girenler; eksik bölüm 0). Ortalama ve başarı = ortalama / bölüm puanı.
    /// Değerler Adım 4'teki "ÇS Puanı" / "Açık Uçlu Puanı" sütunlarıyla aynı kaynaktan (ScoreRow) gelir.
    /// </summary>
    public static MixedPartSummary CalculateParts(IEnumerable<ScoreRow> rows, decimal multipleChoiceMax, decimal maxScore)
    {
        var attended = rows.Where(r => r.Attended).ToList();
        decimal Mean(Func<ScoreRow, decimal> value) =>
            attended.Count == 0 ? 0 : Math.Round(attended.Sum(value) / attended.Count, 2, MidpointRounding.AwayFromZero);
        decimal Rate(decimal mean, decimal max) =>
            max <= 0 ? 0 : Math.Round(mean * 100 / max, 1, MidpointRounding.AwayFromZero);

        var openMax = maxScore - multipleChoiceMax;
        var mcMean = Mean(r => r.MultipleChoiceScore ?? 0);
        var openMean = Mean(r => r.OpenScore ?? 0);
        return new MixedPartSummary(multipleChoiceMax, mcMean, Rate(mcMean, multipleChoiceMax),
            openMax, openMean, Rate(openMean, openMax),
            attended.Count(r => r.MultipleChoiceScore is null), attended.Count(r => r.OpenScore is null));
    }

    // ---------- Rapor ----------

    public async Task<ExamReport> GetReportAsync(int examId, int userId, UserRole role, int? outcomeThresholdPercent = null)
    {
        var (status, access) = await CheckAccessAsync(examId, userId, role);
        if (status != ExamReportStatus.Ok)
            return new ExamReport { Status = status };

        var exam = await db.Exams.AsNoTracking().Include(e => e.Course).FirstAsync(e => e.Id == examId);
        var course = access!.Course!;
        var scores = await scoring.GetScoresAsync(examId, userId, role);
        var optikSetting = exam.OptikFormSettingId is int settingId
            ? await db.OptikFormSettings.AsNoTracking().Include(s => s.OptikTemplate).FirstOrDefaultAsync(s => s.Id == settingId)
            : null;

        List<QuestionSuccess> questions;
        List<OptionDistributionRow> options = [];
        List<QuestionStat> mergedStats = [];
        List<int> cancelled = [];
        List<string> mapWarnings = [];
        int questionCount;

        List<OpenQuestionStat> openQuestions = [];
        if (MixedExam.HasMultipleChoice(exam.Format))
        {
            var keys = AnswerKeyService.ToKeys(await db.AnswerKeyItems.AsNoTracking().Where(k => k.ExamId == examId).ToListAsync());
            var map = await LearningOutcomeService.LoadMapAsync(db, examId);
            var students = await LearningOutcomeService.LoadStudentAnswersAsync(db, examId);
            // Görev 43-A: şık eşlemesi (yoksa boş → eski sonuçlar aynı)
            var optionMap = await LearningOutcomeService.LoadOptionMapAsync(db, examId);
            var merged = AnalyzeMerged(keys, map, students, optionMap);
            questions = CalculateQuestionSuccess(keys, map, students, merged);
            options = ToOptionRows(merged);
            mergedStats = merged.Questions;
            mapWarnings = LearningOutcomeService.FindKeyConflicts(keys, map, optionMap);
            cancelled = questions.Where(q => q.IsCancelled).Select(q => q.QuestionNo).ToList();
            questionCount = exam.QuestionCount;
        }
        else
        {
            questions = [];
            questionCount = 0;
        }
        if (MixedExam.HasOpenEnded(exam.Format))
        {
            // Açık uçlu sorular (karmada ÇS sorularından sonra): başarı = ortalama / soru puanı
            var open = await questionAnalysis.GetOpenEndedAnalysisAsync(examId, userId, role);
            openQuestions = open.Questions;
            questions = [.. questions, .. open.Questions.Select(q => new QuestionSuccess(q.QuestionNo, q.SuccessRate, false, null) { IsOpen = true })];
            questionCount += open.Questions.Count;
        }
        // Görev 28: madde ayırt edicilik (çıktı başarısıyla aynı öğrenci × soru puanlarından)
        var (points, _, _) = await LearningOutcomeService.LoadStudentPointsAsync(db, exam);
        var discrimination = ItemDiscrimination.Calculate(points, questions.Where(q => !q.IsCancelled).Select(q => q.QuestionNo));
        questions = questions.Select(q => discrimination.TryGetValue(q.QuestionNo, out var d) ? q with { Discrimination = d } : q).ToList();
        var mixed = MixedExam.IsMixed(exam.Format);
        var defaultThreshold = await OutcomeAnalysis.ThresholdForCourseAsync(db, exam.CourseId);
        var outcomeRows = await LoadOutcomesAsync(examId, userId, role, outcomeThresholdPercent);

        return new ExamReport
        {
            Status = ExamReportStatus.Ok,
            CourseId = course.Id,
            CourseName = course.Name,
            CourseCode = course.Code,
            TermName = course.TermName,
            ExamType = exam.ExamType,
            ExamSequence = exam.Sequence,
            Format = exam.Format,
            QuestionCount = questionCount,
            MaxScore = exam.MaxScore,
            OpenFrom = exam.Format switch
            {
                ExamFormat.Karma => exam.QuestionCount + 1,
                ExamFormat.AcikUcLu => 1,
                _ => null
            },
            OpenQuestions = openQuestions,
            Parts = mixed ? CalculateParts(scores.Rows, MixedExam.MultipleChoiceMax(exam), exam.MaxScore) : null,
            BookletCount = exam.BookletCount,
            OptikTemplateLabel = optikSetting is null ? null : OptikTemplateStore.Label(optikSetting.OptikTemplate?.Name, optikSetting.Version),
            CancelledQuestions = cancelled,
            MapKeyConflicts = mapWarnings,
            TotalStudents = scores.Rows.Count,
            Statistics = statistics.Calculate(scores.Rows),
            PassRate = statistics.CalculatePassRate(scores.Rows),
            Distribution = statistics.CalculateDistribution(scores.Rows),
            Questions = questions,
            MostMissed = MostMissed(questions),
            DiscriminationStudentCount = points.Count(s => s.Values.Any(p => p.Possible > 0)),
            Options = options,
            MergedQuestions = mergedStats,
            Students = scores.Rows.Where(r => r.Attended).Select(r => new ReportStudent(r.StudentNumber, r.FullName)).ToList(),
            Outcomes = outcomeRows,
            OutcomeThresholdPercent = outcomeRows.FirstOrDefault()?.ThresholdPercent ?? defaultThreshold,
            DefaultOutcomeThresholdPercent = defaultThreshold
        };
    }

    // Görev 27: sınavın tüm çıktıları (sorusu olmayan "Ölçülmedi"), ağırlıklı hesap ve "Nasıl hesaplandı?" ayrıntısı (tek hesap: OutcomeAnalysis)
    private async Task<List<OutcomeReportRow>> LoadOutcomesAsync(int examId, int userId, UserRole role, int? thresholdPercent)
    {
        var success = await outcomes.GetOutcomeSuccessAsync(examId, userId, role, thresholdPercent) ?? [];
        // "Ölçülmedi" satırı: sadece sınav İLK tamamlandığında var olan ve başka sürümü bu sınavda ölçülmemiş çıktılar.
        // Sonradan eklenen çıktı / yeni sürüm eski raporu değiştirmez (Kabul Kriteri 3). Tamamlanma zamanı bilinmeyen eski sınav:
        // sadece ölçülen çıktılar (önceki davranış).
        var completedAt = await db.Exams.Where(e => e.Id == examId).Select(e => e.CompletedAt).FirstAsync();
        var ids = success.Select(o => o.OutcomeId).ToList();
        var info = await db.LearningOutcomes.AsNoTracking().Where(o => ids.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, o => (o.Code, o.CreatedAt));
        var measuredCodes = success.Where(o => o.QuestionNos.Count > 0).Select(o => info[o.OutcomeId].Code).ToHashSet();
        return success
            .Where(o => o.QuestionNos.Count > 0
                        || (completedAt is DateTime done && info[o.OutcomeId].CreatedAt <= done && !measuredCodes.Contains(info[o.OutcomeId].Code)))
            .Select(o => new OutcomeReportRow(o.Label, o.Text, o.QuestionNos, o.SuccessfulCount, o.StudentCount, o.Rate)
            {
                WeightedTotal = o.WeightedTotal, Status = o.Status, ThresholdPercent = o.ThresholdPercent, Details = o.Details
            })
            .ToList();
    }

    public async Task<StudentReport> GetStudentReportAsync(int examId, string studentNumber, int userId, UserRole role, int? outcomeThresholdPercent = null)
    {
        var (status, access) = await CheckAccessAsync(examId, userId, role);
        if (status != ExamReportStatus.Ok)
            return new StudentReport { Status = status };

        var scores = await scoring.GetScoresAsync(examId, userId, role);
        var row = scores.Rows.FirstOrDefault(r => r.StudentNumber == studentNumber && r.Attended);
        if (row is null)
            return new StudentReport { Status = ExamReportStatus.NotFound };

        var format = access!.Exam!.Format;
        // Görev 29: öğrencinin ÖÇ sonuçları (sınıf hesabıyla aynı puanlar ve formül)
        var outcomeResults = await LearningOutcomeService.CalculateStudentOutcomesAsync(db, examId, studentNumber, outcomeThresholdPercent);
        // Açık uçlu sorular (açık uçlu ve karma): aldığı puan / soru puanı
        List<StudentQuestionRow> openRows = [];
        if (MixedExam.HasOpenEnded(format))
        {
            var maxPoints = await db.ExamQuestions.AsNoTracking().Where(q => q.ExamId == examId).OrderBy(q => q.QuestionNo).ToListAsync();
            var points = await db.QuestionScores.AsNoTracking()
                .Where(s => s.ExamId == examId && s.StudentNumber == studentNumber)
                .ToDictionaryAsync(s => s.QuestionNo, s => s.Points);
            openRows = maxPoints
                .Select(q => new StudentQuestionRow(q.QuestionNo, null, null, string.Empty, AnswerStatus.Correct,
                    points.GetValueOrDefault(q.QuestionNo), q.MaxPoints))
                .ToList();
        }
        if (format == ExamFormat.AcikUcLu)
            return new StudentReport { Status = ExamReportStatus.Ok, Score = row, Questions = openRows, Outcomes = outcomeResults };

        var answers = await db.ExamScores.AsNoTracking()
            .Where(s => s.ExamId == examId && s.StudentNumber == studentNumber && s.OptikRecordId != null)
            .Join(db.OptikRecords, s => s.OptikRecordId, r => r.Id, (s, r) => r.Answers)
            .FirstOrDefaultAsync();
        if (answers is null || row.Booklet is null || row.Warning is not null)
        {
            // Karma: optik kaydı yoksa ÇS tablosu yerine uyarı, açık uçlu tablo yine gösterilir
            var warning = row.Warning ?? (answers is null && MixedExam.IsMixed(format) ? MixedExam.NoOptikWarning : ScoringService.BookletWarning);
            return new StudentReport { Status = ExamReportStatus.Ok, Score = row, Warning = warning, OpenQuestions = openRows, Outcomes = outcomeResults };
        }

        var keys = AnswerKeyService.ToKeys(await db.AnswerKeyItems.AsNoTracking().Where(k => k.ExamId == examId).ToListAsync());
        var map = await LearningOutcomeService.LoadMapAsync(db, examId);
        return new StudentReport
        {
            Status = ExamReportStatus.Ok,
            Score = row,
            Questions = BuildStudentRows(row.Booklet, answers, keys, map),
            OpenQuestions = openRows,
            Outcomes = outcomeResults
        };
    }

    /// <summary>Yetki sunucuda: dersin eğitmeni veya bölüm başkanı; ayrıca sınav tamamlanmış olmalı.</summary>
    private async Task<(ExamReportStatus, ExamAccessResult?)> CheckAccessAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        return access.Status switch
        {
            CourseAccessStatus.NotFound => (ExamReportStatus.NotFound, null),
            CourseAccessStatus.Forbidden => (ExamReportStatus.Forbidden, null),
            _ when access.Exam!.Status != ExamStatus.Tamamlandi => (ExamReportStatus.NotCompleted, null),
            _ => (ExamReportStatus.Ok, access)
        };
    }
}
