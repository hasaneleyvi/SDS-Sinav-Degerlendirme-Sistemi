using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Bir sınavın puanları (öğrenci no → puan). Listede olup sınava girmeyen öğrencinin puanı null ("G").
/// Listede hiç olmayan öğrenci sözlükte yoktur ("—").
/// </summary>
public record TermExamScores(IReadOnlyDictionary<string, decimal?> Scores);

/// <summary>Tablodaki bir sınav hücresi. Listed = öğrenci bu sınavın listesinde; Score null ise Girmedi.</summary>
public record TermExamCell(bool Listed, decimal? Score)
{
    public static readonly TermExamCell NotListed = new(false, null);
    public bool Absent => Listed && Score is null;
    /// <summary>Hesapta kullanılan değer: Girmedi ve listede olmayan = 0.</summary>
    public decimal Value => Score ?? 0;
}

public record TermStudent(string StudentNumber, string FullName);

/// <param name="EffectiveExam">Hesapta kullanılan sınav: Final veya (puanı varsa) Bütünleme.</param>
public record TermGradeRow(
    int RowNo, string StudentNumber, string FullName,
    TermExamCell Midterm, TermExamCell Final, TermExamCell Makeup,
    ExamType EffectiveExam,
    TermExamCell Effective,
    decimal Average, string Letter)
{
    public bool Passed => GradeRules.IsPassing(Letter);
}

public enum TermEvaluationStatus
{
    Ok,
    NotFound,
    Forbidden,
    /// <summary>Vize ve (Final veya Bütünleme) henüz tamamlanmadı.</summary>
    NotAvailable
}

public class TermEvaluationResult
{
    public TermEvaluationStatus Status { get; init; }
    public CourseSummary? Course { get; init; }
    public GradingRuleData Rule { get; init; } = GradeRules.Default;
    public List<TermGradeRow> Rows { get; init; } = [];
    /// <summary>Hesaba katılan (tamamlanmış) sınav türleri.</summary>
    public List<ExamType> IncludedExams { get; init; } = [];
    public int StudentCount => Rows.Count;
    /// <summary>Tüm öğrencilerin ağırlıklı ortalamalarının ortalaması (2 ondalık); öğrenci yoksa null.</summary>
    public decimal? ClassAverage { get; init; }
    /// <summary>FF olmayan / toplam öğrenci (%, 1 ondalık); öğrenci yoksa null.</summary>
    public decimal? SuccessRate { get; init; }
    public bool Ok => Status == TermEvaluationStatus.Ok;
}

/// <summary>
/// Dönem Değerlendirmesi: dersin tamamlanmış Vize, Final ve Bütünleme puanlarından ağırlıklı ortalama ve harf notu.
/// Puanlar Adım 4'teki son puandır (ScoreRow.DisplayScore: bonus, manuel düzeltme ve proje dahil).
/// Hesaplama <see cref="Calculate"/> içinde (saf, veritabanı yok); kurallar <see cref="GradeRules"/> içinde.
/// </summary>
public class TermEvaluationService(CourseService courses, IExamService exams, IScoringService scoring, GradingRuleService rules)
{
    /// <summary>Kart/sayfa açılma koşulu: Vize tamamlandı VE (Final veya Bütünleme tamamlandı).</summary>
    public static bool IsAvailable(IEnumerable<ExamInfo> courseExams)
    {
        var completed = courseExams.Where(e => e.Status == ExamStatus.Tamamlandi).Select(e => e.ExamType).ToHashSet();
        return completed.Contains(ExamType.Vize) && (completed.Contains(ExamType.Final) || completed.Contains(ExamType.Butunleme));
    }

    public async Task<TermEvaluationResult> GetEvaluationAsync(int courseId, int userId, UserRole role)
    {
        // Yetki sunucuda: dersin eğitmeni veya bölüm başkanı (kapalı dönemde de görüntülenir)
        var access = await courses.GetCourseForUserAsync(courseId, userId, role);
        if (access.Status == CourseAccessStatus.NotFound)
            return new TermEvaluationResult { Status = TermEvaluationStatus.NotFound };
        if (access.Status != CourseAccessStatus.Allowed)
            return new TermEvaluationResult { Status = TermEvaluationStatus.Forbidden };

        var course = access.Course!;
        var courseExams = await exams.GetExamsAsync(courseId, userId, role);
        if (!IsAvailable(courseExams))
            return new TermEvaluationResult { Status = TermEvaluationStatus.NotAvailable, Course = course };

        // Sadece tamamlanmış sınavlar hesaba katılır (taslak sınavın puanları kesin değildir)
        var names = new Dictionary<string, string>();
        var byType = new Dictionary<ExamType, TermExamScores>();
        foreach (var exam in courseExams.Where(e => e.Status == ExamStatus.Tamamlandi))
        {
            var scores = await scoring.GetScoresAsync(exam.Id, userId, role);
            if (!scores.Ok)
                return new TermEvaluationResult { Status = TermEvaluationStatus.Forbidden };
            foreach (var row in scores.Rows)
                names.TryAdd(row.StudentNumber, row.FullName);
            byType[exam.ExamType] = new TermExamScores(scores.Rows.ToDictionary(r => r.StudentNumber, r => r.DisplayScore));
        }

        var rule = await rules.GetRuleAsync(course.TermId);
        var students = names.Select(n => new TermStudent(n.Key, n.Value)).ToList();
        var rows = Calculate(students, byType.GetValueOrDefault(ExamType.Vize), byType.GetValueOrDefault(ExamType.Final),
            byType.GetValueOrDefault(ExamType.Butunleme), rule);

        return new TermEvaluationResult
        {
            Status = TermEvaluationStatus.Ok,
            Course = course,
            Rule = rule,
            Rows = rows,
            IncludedExams = byType.Keys.Order().ToList(),
            ClassAverage = ClassAverage(rows),
            SuccessRate = SuccessRate(rows)
        };
    }

    /// <summary>
    /// Saf hesaplama. Öğrenci listesi öğrenci numarasına göre sıralanır.
    /// Etkin sınav: Bütünleme puanı varsa (düşük olsa bile) Bütünleme, yoksa Final.
    /// Girmedi ve listede olmayan = 0. Ortalama ve harf <see cref="GradeRules"/> ile hesaplanır.
    /// </summary>
    public static List<TermGradeRow> Calculate(
        IReadOnlyCollection<TermStudent> students,
        TermExamScores? midterm, TermExamScores? final, TermExamScores? makeup,
        GradingRuleData rule)
    {
        return students
            .GroupBy(s => s.StudentNumber)
            .Select(g => g.First())
            .OrderBy(s => s.StudentNumber, StringComparer.Ordinal)
            .Select((student, index) =>
            {
                var midtermCell = Cell(midterm, student.StudentNumber);
                var finalCell = Cell(final, student.StudentNumber);
                var makeupCell = Cell(makeup, student.StudentNumber);

                var useMakeup = makeupCell.Score is not null;
                var effective = useMakeup ? makeupCell : finalCell;
                var average = GradeRules.WeightedAverage(midtermCell.Value, effective.Value, rule.MidtermPercent, rule.FinalPercent);
                var letter = GradeRules.LetterFor(average, rule.Letters);

                return new TermGradeRow(index + 1, student.StudentNumber, student.FullName,
                    midtermCell, finalCell, makeupCell,
                    useMakeup ? ExamType.Butunleme : ExamType.Final, effective,
                    average, letter);
            })
            .ToList();
    }

    /// <summary>Dönemin ağırlıklı ortalaması: tüm öğrencilerin ortalamalarının ortalaması (2 ondalık).</summary>
    public static decimal? ClassAverage(IReadOnlyCollection<TermGradeRow> rows) =>
        rows.Count == 0 ? null : Math.Round(rows.Average(r => r.Average), 2, MidpointRounding.AwayFromZero);

    /// <summary>Başarı oranı: FF olmayan / toplam öğrenci (%, 1 ondalık).</summary>
    public static decimal? SuccessRate(IReadOnlyCollection<TermGradeRow> rows) =>
        rows.Count == 0 ? null : Math.Round(rows.Count(r => r.Passed) * 100m / rows.Count, 1, MidpointRounding.AwayFromZero);

    private static TermExamCell Cell(TermExamScores? exam, string studentNumber) =>
        exam is not null && exam.Scores.TryGetValue(studentNumber, out var score)
            ? new TermExamCell(true, score)
            : TermExamCell.NotListed;
}
