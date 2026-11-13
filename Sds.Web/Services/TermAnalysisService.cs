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
public record TermOutcomeRow(string Label, string Text, IReadOnlyList<string> MeasuredIn, int Successful, int Total, decimal? Rate)
{
    public bool Measured => Rate is not null;
}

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

public record OutcomeChange(OutcomeChangeKind Kind, string Code, string? OldText, string? NewText)
{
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
    /// Öğrenme çıktısı metin değişiklikleri (önceki → bu dönem). Çıktılar sıra numarasıyla eşleşir (ÖÇ1 ↔ ÖÇ1);
    /// çıktı sürümleme (Görev 24) gelince kimlikle eşleşecek. Metin karşılaştırması boşluk farkını yok sayar.
    /// </summary>
    public static List<OutcomeChange> CompareOutcomes(IReadOnlyList<string> previous, IReadOnlyList<string> current)
    {
        static string Norm(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var changes = new List<OutcomeChange>();
        for (var i = 0; i < Math.Max(previous.Count, current.Count); i++)
        {
            if (i >= previous.Count)
                changes.Add(new OutcomeChange(OutcomeChangeKind.Added, $"ÖÇ{i + 1}", null, current[i]));
            else if (i >= current.Count)
                changes.Add(new OutcomeChange(OutcomeChangeKind.Removed, $"ÖÇ{i + 1}", previous[i], null));
            else if (Norm(previous[i]) != Norm(current[i]))
                changes.Add(new OutcomeChange(OutcomeChangeKind.TextChanged, $"ÖÇ{i + 1}", previous[i], current[i]));
        }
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
                c.AcademicTerm.Year, c.AcademicTerm.Semester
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
        var outcomeRows = await BuildOutcomesAsync(courseId, examList, userId, role);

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

    // Dersin çıktıları: dönemdeki tamamlanmış sınavlardaki bağlı sorulardan (LearningOutcomeService hesabı) birleşik başarı
    private async Task<List<TermOutcomeRow>> BuildOutcomesAsync(int courseId, List<ExamInfo> examList, int userId, UserRole role)
    {
        var items = (await outcomes.GetOutcomesAsync(courseId, userId, role)).Outcomes;
        var perExam = new List<(ExamInfo Exam, List<OutcomeSuccess> Success)>();
        foreach (var exam in examList)
            perExam.Add((exam, await outcomes.GetOutcomeSuccessAsync(exam.Id, userId, role) ?? []));

        return items.Select(o => CombineOutcome(o.Label, o.Text,
            perExam.Select(p => (p.Exam.Name, p.Success.FirstOrDefault(s => s.OutcomeId == o.Id)))
                   .Where(p => p.Item2 is not null)
                   .Select(p => (p.Name, p.Item2!.SuccessfulCount, p.Item2.StudentCount)))).ToList();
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
        var currentTexts = currentOutcomes.Select(o => o.Text).ToList();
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
                var texts = (await outcomes.GetOutcomesAsync(previous.Id, userId, role)).Outcomes.Select(o => o.Text).ToList();
                if (texts.Count > 0)
                {
                    baseline = termName;
                    changes = CompareOutcomes(texts, currentTexts);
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
