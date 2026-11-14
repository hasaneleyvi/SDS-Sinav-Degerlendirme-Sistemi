using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Rapor üst bilgisi (Yönerge Bölüm 5): yıl, dönem, bölüm, ders, öğretim elemanları, plan, rapor tarihi.</summary>
public record TermAnalysisHeader(
    string AcademicYear, string Semester, string Department, string CourseCode, string CourseName,
    IReadOnlyList<string> Responsible, IReadOnlyList<string> Assistants,
    IReadOnlyList<PlanComponent> Plan, bool IsCustomPlan, DateOnly ReportDate)
{
    public string TermName => $"{AcademicYear} {Semester}";
}

/// <summary>Özet: Dönem Değerlendirme ile aynı sayılar (ortalama, başarı oranı = FF olmayan).</summary>
public record TermAnalysisSummary(
    int StudentCount, int Evaluated, decimal? Mean, decimal? Median, decimal? StdDev, decimal? Min, decimal? Max, decimal? PassRate);

public record LetterCount(string Letter, int Count, decimal Percent);

/// <param name="Weight">Plan ağırlığı (%); Bütünleme satırında null (Final'in yerine geçer).</param>
/// <param name="Format">Sınav türü (ÇS / Açık Uçlu / Karma); sınavı olmayan satırda null.</param>
public record ComponentSummary(
    string Label, int? Weight, ExamFormat? Format, int Listed, int Attended, decimal? Mean, decimal? PassRate);

/// <param name="Rate">Başarı (%); hiç bağlı soru yoksa null → "Ölçülmedi".</param>
/// <param name="Retired">Eski (emekli) ÖÇ sürümü: bu dönemde tamamlanmış bir sınav onunla ölçüldü (Görev 24-B).</param>
public record TermOutcomeRow(string Label, string Text, IReadOnlyList<string> MeasuredIn, int Successful, int Total, decimal? Rate, bool Retired = false)
{
    public bool Measured => Rate is not null;
    /// <summary>Kalıcı çıktı kodu ("ÖÇ3"; sürümden bağımsız). Görev 28: Sürekli İyileştirme etkisi kodla eşleşir.</summary>
    public string Code { get; init; } = string.Empty;
    /// <summary>Görev 27: dönemdeki sınavlarda çıktıyı ölçen soru sayısı (toplam).</summary>
    public int QuestionCount { get; init; }
    /// <summary>Σ (soru puanı × ağırlık / 100), sınavlar toplamı.</summary>
    public decimal WeightedTotal { get; init; }
    public OutcomeMeasureStatus Status { get; init; } = OutcomeMeasureStatus.Olculmedi;
    /// <summary>"Nasıl hesaplandı?": sınav bazında sonuç ve sorular.</summary>
    public IReadOnlyList<TermOutcomePart> Parts { get; init; } = [];
}

/// <summary>Bir çıktının bir sınavdaki sonucu (Dönem Analiz Raporu "Nasıl hesaplandı?"). OpenFrom: soru etiketi için (karma "S26").</summary>
public record TermOutcomePart(string Exam, int Successful, int Total, decimal? Rate, IReadOnlyList<OutcomeQuestionDetail> Details, int? OpenFrom = null);

/// <summary>Karşılaştırma satırı: aynı ders kodunun bir dönemi. Tamamlanmadıysa sayılar boş, Missing dolu.</summary>
public record TermComparisonRow(
    int CourseId, string TermName, bool IsCurrent, bool Completed, IReadOnlyList<string> Missing,
    IReadOnlyList<PlanComponent> Plan, int StudentCount, decimal? Mean, decimal? PassRate,
    IReadOnlyList<LetterCount> Letters)
{
    public string PlanText => AssessmentPlans.Describe(Plan);
    public string LettersText => string.Join(" · ", Letters.Where(l => l.Count > 0).Select(l => $"{l.Letter} {l.Count}"));
}

public enum OutcomeChangeKind { Added, Removed, TextChanged }

/// <summary>ÖÇ tanım değişikliği (önceki dönem → bu dönem). Sürümler: önceki/yeni dönemdeki güncel sürüm no (yoksa null).</summary>
public record OutcomeChange(OutcomeChangeKind Kind, string Code, string? OldText, string? NewText, int? OldVersion = null, int? NewVersion = null)
{
    /// <summary>"ÖÇ3 (s1 → s2)" — sürüm farklıysa sürümler de yazılır.</summary>
    public string Label => OldVersion is int o && NewVersion is int n && o != n ? $"{Code} (s{o} → s{n})" : Code;

    public string KindName => Kind switch
    {
        OutcomeChangeKind.Added => "Eklendi",
        OutcomeChangeKind.Removed => "Çıkarıldı",
        _ => "Metni değişti"
    };
}

public enum TermAnalysisStatus { Ok, NotFound, Forbidden, NotAvailable }

public class TermAnalysis
{
    public TermAnalysisStatus Status { get; init; }
    public bool Ok => Status == TermAnalysisStatus.Ok;
    /// <summary>NotAvailable ise eksik bileşenler.</summary>
    public List<string> Missing { get; init; } = [];
    public TermAnalysisHeader? Header { get; init; }
    public TermAnalysisSummary Summary { get; init; } = new(0, 0, null, null, null, null, null, null);
    public List<LetterCount> Letters { get; init; } = [];
    public List<ComponentSummary> Components { get; init; } = [];
    public List<TermOutcomeRow> Outcomes { get; init; } = [];
    /// <summary>Çıktı başarısında kullanılan eşik (%): dönemin Notlandırma Kuralları eşiği (Görev 27).</summary>
    public int OutcomeThresholdPercent { get; init; } = OutcomeAnalysis.DefaultThresholdPercent;
    /// <summary>Bu dönem + önceki dönemler (yeniden eskiye).</summary>
    public List<TermComparisonRow> Comparison { get; init; } = [];
    /// <summary>Önceki dönemlerden yetkisi olmadığı için gösterilemeyenlerin sayısı.</summary>
    public int HiddenTerms { get; init; }
    /// <summary>Karşılaştırılan önceki dönem (ÖÇ değişikliklerinin kıyaslandığı); yoksa null.</summary>
    public string? OutcomeBaselineTerm { get; init; }
    public List<OutcomeChange> OutcomeChanges { get; init; } = [];
    public string FileName { get; init; } = string.Empty;
}

/// <summary>
/// Dönem Analiz Raporu (Yönerge Bölüm 5: dönem sonu birleşik sonuçlar + önceki dönemlerle karşılaştırma).
/// Yeni hesap yazmaz: sayılar <see cref="TermEvaluationService"/> (ağırlıklı ortalama, harf), <see cref="IStatisticsService"/>
/// (medyan, std, bileşen özeti) ve <see cref="ILearningOutcomeService"/> (çıktı başarısı) sonuçlarından gelir.
/// Yetki: <see cref="CourseService.GetCourseForUserAsync"/> (görüntüleme; eğitmenler + kendi bölümünün başkanı).
/// </summary>
public class TermAnalysisService(
    AppDbContext db, CourseService courses, TermEvaluationService evaluation, IExamService exams,
    IScoringService scoring, IStatisticsService statistics, ILearningOutcomeService outcomes)
{
    // ---------- Saf yardımcılar (veritabanı yok; testlerde doğrudan kullanılır) ----------

    /// <summary>Harf dağılımı: kuraldaki tüm harflerle (AA…FF, boş olanlar 0); yüzde = sayı / öğrenci (1 ondalık).</summary>
    public static List<LetterCount> LetterDistribution(IReadOnlyCollection<TermGradeRow> rows, IEnumerable<LetterBound> letters) =>
        letters.Select(l =>
        {
            var count = rows.Count(r => r.Letter == l.Letter);
            return new LetterCount(l.Letter, count,
                rows.Count == 0 ? 0 : Math.Round(count * 100m / rows.Count, 1, MidpointRounding.AwayFromZero));
        }).ToList();

    /// <summary>Özet: ortalama ve başarı oranı Dönem Değerlendirme ile aynı fonksiyonlardan; medyan/std/min/max için IStatisticsService.</summary>
    public static TermAnalysisSummary Summarize(IReadOnlyCollection<TermGradeRow> rows, IStatisticsService statistics)
    {
        if (rows.Count == 0)
            return new TermAnalysisSummary(0, 0, null, null, null, null, null, null);
        var stats = statistics.Calculate(rows.Select(r => r.Average));
        // Değerlendirmeye giren: planın en az bir sınavına (veya Bütünlemeye) gerçekten girmiş
        var evaluated = rows.Count(r => r.Cells.Any(c => c.Score is not null) || r.Makeup.Score is not null);
        return new TermAnalysisSummary(rows.Count, evaluated, TermEvaluationService.ClassAverage(rows),
            stats.Median, stats.StdDev, stats.Min, stats.Max, TermEvaluationService.SuccessRate(rows));
    }

    /// <summary>
    /// Öğrenme çıktısı tanım değişiklikleri (önceki → bu dönem), Görev 24-B: çıktılar KOD ile eşleşir (ÖÇ3 ↔ ÖÇ3; sıra no değil),
    /// her iki dönemin GÜNCEL sürümü karşılaştırılır. Metin farklıysa "Metni değişti" (sürümler de gösterilir: s1 → s2);
    /// metin aynıysa (boşluk farkı yok sayılır) değişiklik yok. Sadece birinde olan kod: Eklendi / Çıkarıldı.
    /// </summary>
    public static List<OutcomeChange> CompareOutcomes(IReadOnlyList<OutcomeItem> previous, IReadOnlyList<OutcomeItem> current)
    {
        var changes = new List<OutcomeChange>();
        var previousByCode = previous.GroupBy(o => OutcomeCodes.Key(o.Code)).ToDictionary(g => g.Key, g => g.MaxBy(o => o.Version)!);
        var currentKeys = new HashSet<string>();
        foreach (var now in current)
        {
            var key = OutcomeCodes.Key(now.Code);
            if (!currentKeys.Add(key))
                continue;
            if (!previousByCode.TryGetValue(key, out var before))
                changes.Add(new OutcomeChange(OutcomeChangeKind.Added, now.Code, null, now.Text, null, now.Version));
            else if (!OutcomeCodes.SameText(before.Text, now.Text))
                changes.Add(new OutcomeChange(OutcomeChangeKind.TextChanged, now.Code, before.Text, now.Text, before.Version, now.Version));
        }
        foreach (var before in previous.Where(o => !currentKeys.Contains(OutcomeCodes.Key(o.Code))).DistinctBy(o => OutcomeCodes.Key(o.Code)))
            changes.Add(new OutcomeChange(OutcomeChangeKind.Removed, before.Code, before.Text, null, before.Version, null));
        return changes;
    }

    /// <summary>Dönem sırası: öğretim yılı, sonra Güz &lt; Bahar &lt; Yaz.</summary>
    public static bool IsEarlier(string yearA, Semester semesterA, string yearB, Semester semesterB)
    {
        var byYear = string.CompareOrdinal(yearA, yearB);
        return byYear != 0 ? byYear < 0 : semesterA < semesterB;
    }

    /// <summary>Çıktı başarısı: sınavlardaki (başarılı, toplam) değerleri toplanır; hiç ölçüm yoksa Rate null ("Ölçülmedi").</summary>
    public static TermOutcomeRow CombineOutcome(string label, string text, IEnumerable<(string Exam, int Successful, int Total)> perExam)
    {
        var measured = perExam.Where(p => p.Total > 0).ToList();
        if (measured.Count == 0)
            return new TermOutcomeRow(label, text, [], 0, 0, null);
        var successful = measured.Sum(p => p.Successful);
        var total = measured.Sum(p => p.Total);
        return new TermOutcomeRow(label, text, measured.Select(p => p.Exam).ToList(), successful, total,
            Math.Round(successful * 100m / total, 1, MidpointRounding.AwayFromZero));
    }

    private static int PlanIndex(IReadOnlyList<PlanComponent> plan, ExamSlot slot)
    {
        for (var i = 0; i < plan.Count; i++)
            if (plan[i].Slot == slot)
                return i;
        return plan.Count;   // Bütünleme: planın sonunda
    }

    // ---------- Rapor ----------

    public async Task<TermAnalysis> GetAnalysisAsync(int courseId, int userId, UserRole role)
    {
        var current = await evaluation.GetEvaluationAsync(courseId, userId, role);
        if (current.Status == TermEvaluationStatus.NotFound)
            return new TermAnalysis { Status = TermAnalysisStatus.NotFound };
        if (current.Status == TermEvaluationStatus.Forbidden)
            return new TermAnalysis { Status = TermAnalysisStatus.Forbidden };
        if (current.Status == TermEvaluationStatus.NotAvailable)
            return new TermAnalysis { Status = TermAnalysisStatus.NotAvailable, Missing = current.Missing };

        var info = await db.Courses.AsNoTracking()
            .Where(c => c.Id == courseId)
            .Select(c => new
            {
                c.Code, c.Name, c.DepartmentId, c.EducationType, DepartmentName = c.Department.Name,
                c.AcademicTerm.Year, c.AcademicTerm.Semester, c.AcademicTermId
            })
            .FirstAsync();
        var instructors = await courses.GetCourseInstructorsAsync(courseId, userId, role);
        var header = new TermAnalysisHeader(info.Year, TermLabels.SemesterName(info.Semester), info.DepartmentName,
            info.Code, info.Name,
            instructors.Where(i => !i.IsAssistant).Select(i => i.FullName).ToList(),
            instructors.Where(i => i.IsAssistant).Select(i => i.FullName).ToList(),
            current.Plan, current.IsCustomPlan, DateOnly.FromDateTime(DateTime.Now));

        var examList = (await exams.GetExamsAsync(courseId, userId, role))
            .Where(e => e.Status == ExamStatus.Tamamlandi && AssessmentPlans.AllowsSlot(current.Plan, e.Slot))
            .OrderBy(e => PlanIndex(current.Plan, e.Slot))   // raporlarda plan sırası (Ara Sınav, Final, Bütünleme)
            .ToList();
        var components = await BuildComponentsAsync(current, examList, userId, role);
        var outcomeRows = await BuildOutcomesAsync(db, courseId, examList);

        var (comparison, hidden, baseline, changes) = await BuildComparisonAsync(
            courseId, info.Code, info.DepartmentId, info.EducationType, info.Year, info.Semester, current, outcomeRows, userId, role);

        return new TermAnalysis
        {
            Status = TermAnalysisStatus.Ok,
            Header = header,
            Summary = Summarize(current.Rows, statistics),
            Letters = LetterDistribution(current.Rows, current.Rule.Letters),
            Components = components,
            Outcomes = outcomeRows,
            OutcomeThresholdPercent = await OutcomeAnalysis.ThresholdForTermAsync(db, info.AcademicTermId),
            Comparison = comparison,
            HiddenTerms = hidden,
            OutcomeBaselineTerm = baseline,
            OutcomeChanges = changes,
            FileName = $"DonemAnaliz_{info.Code}_{info.Year}_{info.Semester}.xlsx"
        };
    }

    // Plandaki her bileşen: sınavın puanları Adım 4'teki son puandır (ScoreRow.DisplayScore) → Dönem Değerlendirme ile aynı kaynak
    private async Task<List<ComponentSummary>> BuildComponentsAsync(
        TermEvaluationResult current, List<ExamInfo> examList, int userId, UserRole role)
    {
        var result = new List<ComponentSummary>();
        async Task<ComponentSummary> SummaryOfAsync(string label, int? weight, ExamInfo? exam)
        {
            if (exam is null)
                return new ComponentSummary(label, weight, null, 0, 0, null, null);
            var scores = await scoring.GetScoresAsync(exam.Id, userId, role);
            var attended = scores.Rows.Count(r => r.Attended);
            return new ComponentSummary(label, weight, exam.Format, scores.Rows.Count, attended,
                attended == 0 ? null : statistics.Calculate(scores.Rows).Mean,
                attended == 0 ? null : statistics.CalculatePassRate(scores.Rows));
        }

        foreach (var item in current.Plan)
            result.Add(await SummaryOfAsync(item.Label, item.WeightPercent, examList.FirstOrDefault(e => e.Slot == item.Slot)));
        // Bütünleme (Final'in yerine geçer): sınavı varsa kendi satırı
        if (current.HasMakeup && examList.FirstOrDefault(e => e.Slot == AssessmentPlans.MakeupSlot) is { } makeup)
            result.Add(await SummaryOfAsync(makeup.Name, null, makeup));
        return result;
    }

    /// <summary>
    /// Dersin dönem ÖÇ başarısı — Dönem Analiz Raporu ile AYNI hesap (planın izin verdiği tamamlanmış sınavlar, plan sırası).
    /// YETKİ KONTROLÜ YOK (çağıran kontrol eder); Görev 28 Sürekli İyileştirme etkisi (önce/sonra) bunu kullanır.
    /// </summary>
    internal static async Task<List<TermOutcomeRow>> TermOutcomeRowsAsync(AppDbContext db, int courseId)
    {
        var plan = (await AssessmentPlanService.GetEffectivePlanAsync(db, courseId)).Items;
        var examList = (await db.Exams.AsNoTracking().Where(e => e.CourseId == courseId && e.Status == ExamStatus.Tamamlandi).ToListAsync())
            .Select(e => new ExamInfo(e.Id, e.CourseId, e.ExamType, e.Format, e.Status, e.CurrentStep) { Sequence = e.Sequence })
            .Where(e => AssessmentPlans.AllowsSlot(plan, e.Slot))
            .OrderBy(e => PlanIndex(plan, e.Slot)).ThenBy(e => e.Id)
            .ToList();
        return await BuildOutcomesAsync(db, courseId, examList);
    }

    // Dersin çıktıları: dönemdeki tamamlanmış sınavlardaki bağlı sorulardan (LearningOutcomeService hesabı) birleşik başarı
    private static async Task<List<TermOutcomeRow>> BuildOutcomesAsync(AppDbContext db, int courseId, List<ExamInfo> examList)
    {
        var perExam = new List<(ExamInfo Exam, List<OutcomeSuccess> Success)>();
        foreach (var exam in examList)
            perExam.Add((exam, await LearningOutcomeService.CalculateOutcomeSuccessAsync(db, exam.Id)));

        // Satırlar SÜRÜM bazındadır (Görev 24-B): güncel çıktılar + bu dönemde bir sınavda ölçülmüş ESKİ sürümler.
        // Farklı tanımlar (s1, s2) birleştirilmez; tamamlanmış sınavın eski sürüm sonucu aynen kalır.
        var measuredIds = perExam.SelectMany(p => p.Success.Where(s => s.QuestionNos.Count > 0).Select(s => s.OutcomeId)).ToHashSet();
        var items = LearningOutcomeService.ToItems(await db.LearningOutcomes.AsNoTracking()
            .Where(o => o.CourseId == courseId && (o.RetiredAt == null || measuredIds.Contains(o.Id)))
            .ToListAsync());

        // Karma sınavda açık uçlu soru etiketi "S26" (ÇS soru sayısından sonra)
        var ids = examList.Select(e => e.Id).ToList();
        var openFrom = await db.Exams.AsNoTracking().Where(e => ids.Contains(e.Id) && e.Format == ExamFormat.Karma)
            .ToDictionaryAsync(e => e.Id, e => e.QuestionCount + 1);

        return items.Select(o =>
        {
            var parts = perExam
                .Select(p => (p.Exam, Success: p.Success.FirstOrDefault(s => s.OutcomeId == o.Id)))
                .Where(p => p.Success is { QuestionNos.Count: > 0 })
                .ToList();
            var row = CombineOutcome(o.Label, o.Text, parts.Select(p => (p.Exam.Name, p.Success!.SuccessfulCount, p.Success.StudentCount)));
            var questionCount = parts.Sum(p => p.Success!.QuestionNos.Count);
            return row with
            {
                Code = o.Code,
                Retired = o.Retired,
                QuestionCount = questionCount,
                WeightedTotal = parts.Sum(p => p.Success!.WeightedTotal),
                Status = OutcomeAnalysis.StatusOf(questionCount, row.Total),
                Parts = parts.Select(p => new TermOutcomePart(p.Exam.Name, p.Success!.SuccessfulCount, p.Success.StudentCount,
                    p.Success.Rate, p.Success.Details, openFrom.TryGetValue(p.Exam.Id, out var f) ? f : null)).ToList()
            };
        }).ToList();
    }

    // Aynı ders KODU + aynı bölüm, daha eski dönemler (yeniden eskiye). Yetkisi olmayan dönemler gösterilmez (sadece sayısı).
    private async Task<(List<TermComparisonRow>, int, string?, List<OutcomeChange>)> BuildComparisonAsync(
        int courseId, string code, int departmentId, EducationType educationType, string year, Semester semester,
        TermEvaluationResult current, List<TermOutcomeRow> currentOutcomes, int userId, UserRole role)
    {
        var rows = new List<TermComparisonRow> { ToRow(courseId, TermLabels.Format(year, semester), true, current) };

        var candidates = (await db.Courses.AsNoTracking()
                .Where(c => c.Code == code && c.DepartmentId == departmentId && c.Id != courseId)
                .Select(c => new { c.Id, c.EducationType, c.AcademicTerm.Year, c.AcademicTerm.Semester })
                .ToListAsync())
            .Where(c => IsEarlier(c.Year, c.Semester, year, semester))
            .GroupBy(c => (c.Year, c.Semester))
            .Select(g => g.OrderByDescending(c => c.EducationType == educationType).ThenBy(c => c.Id).First())
            .OrderByDescending(c => c.Year, StringComparer.Ordinal).ThenByDescending(c => c.Semester)
            .ToList();

        var hidden = 0;
        string? baseline = null;
        var changes = new List<OutcomeChange>();
        var currentItems = (await outcomes.GetOutcomesAsync(courseId, userId, role)).Outcomes;
        foreach (var previous in candidates)
        {
            var result = await evaluation.GetEvaluationAsync(previous.Id, userId, role);
            if (result.Status is TermEvaluationStatus.Forbidden or TermEvaluationStatus.NotFound)
            {
                hidden++;
                continue;
            }
            var termName = TermLabels.Format(previous.Year, previous.Semester);
            rows.Add(ToRow(previous.Id, termName, false, result));

            // Değişen çıktı tanımları: ÖÇ'si olan en yakın önceki dönemle kıyaslanır
            if (baseline is null)
            {
                var previousItems = (await outcomes.GetOutcomesAsync(previous.Id, userId, role)).Outcomes;
                if (previousItems.Count > 0)
                {
                    baseline = termName;
                    changes = CompareOutcomes(previousItems, currentItems);
                }
            }
        }
        return (rows, hidden, baseline, changes);
    }

    private static TermComparisonRow ToRow(int courseId, string termName, bool isCurrent, TermEvaluationResult result)
    {
        if (!result.Ok)
            return new TermComparisonRow(courseId, termName, isCurrent, false, result.Missing, result.Plan, 0, null, null, []);
        return new TermComparisonRow(courseId, termName, isCurrent, true, [], result.Plan, result.StudentCount,
            result.ClassAverage, result.SuccessRate, LetterDistribution(result.Rows, result.Rule.Letters));
    }
}
