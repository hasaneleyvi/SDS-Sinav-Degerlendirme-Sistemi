using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services.Reports;

/// <summary>Yönerge §5 rapor türleri.</summary>
public enum ReportKind
{
    /// <summary>Sınav Başarı Analiz Raporu (TF-BM-SBA-01).</summary>
    Sinav,
    /// <summary>Tek öğrencinin performansı (kimlik görünür).</summary>
    OgrenciPerformans,
    /// <summary>Yüksek / orta / düşük başarıyı temsil eden örnek kâğıtlar, her gruptan N (Görev 32; toplu, kimlik gizli).</summary>
    OrnekKagitlar,
    /// <summary>Ders öğrenme çıktısı raporu (dönem).</summary>
    OgrenmeCiktilari,
    /// <summary>Dönem Değerlendirme Raporu = Dönem Analiz Raporu (TF-BM-SBA-02).</summary>
    Donem,
    /// <summary>İyileştirme raporu: yapay zekâ önerileri, sınavın değerlendirmesi, sürekli iyileştirme eylemleri.</summary>
    Iyilestirme,
    Bolum,
    Fakulte
}

public static class ReportKinds
{
    public static string Slug(ReportKind kind) => kind switch
    {
        ReportKind.Sinav => "sinav",
        ReportKind.OgrenciPerformans => "ogrenci",
        ReportKind.OrnekKagitlar => "ornek-kagitlar",
        ReportKind.OgrenmeCiktilari => "ogrenme-ciktilari",
        ReportKind.Donem => "donem",
        ReportKind.Iyilestirme => "iyilestirme",
        ReportKind.Bolum => "bolum",
        _ => "fakulte"
    };

    public static ReportKind? Parse(string? slug) =>
        Enum.GetValues<ReportKind>().Cast<ReportKind?>().FirstOrDefault(k => Slug(k!.Value) == slug?.Trim().ToLowerInvariant());

    public static string Name(ReportKind kind) => kind switch
    {
        ReportKind.Sinav => "Sınav Başarı Analiz Raporu",
        ReportKind.OgrenciPerformans => "Öğrenci Performans Raporu",
        ReportKind.OrnekKagitlar => "Örnek Kâğıtlar Raporu (Yüksek / Orta / Düşük)",
        ReportKind.OgrenmeCiktilari => "Ders Öğrenme Çıktısı Raporu",
        ReportKind.Donem => "Dönem Değerlendirme Raporu (Dönem Analiz Raporu)",
        ReportKind.Iyilestirme => "İyileştirme Raporu",
        ReportKind.Bolum => "Bölüm Raporu",
        _ => "Fakülte Raporu"
    };

    /// <summary>Form kodu (sadece resmi formu olan raporlar; düzen bizim tasarımımız — boş form örneği yok).</summary>
    public static string? FormCode(ReportKind kind) => kind switch
    {
        ReportKind.Sinav => "TF-BM-SBA-01",
        ReportKind.Donem => "TF-BM-SBA-02",
        _ => null
    };

    /// <summary>Dosya adındaki rapor kodu.</summary>
    public static string FileCode(ReportKind kind) => kind switch
    {
        ReportKind.Sinav => "SBA01",
        ReportKind.OgrenciPerformans => "OGRENCI",
        ReportKind.OrnekKagitlar => "ORNEKKAGIT",
        ReportKind.OgrenmeCiktilari => "OC",
        ReportKind.Donem => "SBA02",
        ReportKind.Iyilestirme => "IYILESTIRME",
        ReportKind.Bolum => "BOLUM",
        _ => "FAKULTE"
    };

    /// <summary>İndirme adresi: /rapor/{tür}/{biçim}?sinav=…&amp;ders=…&amp;adet=… (adet: örnek kâğıtlarda her gruptan kâğıt sayısı)</summary>
    public static string Url(ReportKind kind, ReportFormat format, int? examId = null, int? courseId = null, int? departmentId = null,
        int? termId = null, string? studentNumber = null, int? threshold = null, int? sampleCount = null, int? facultyId = null)
    {
        var query = new List<string>();
        if (examId is int e) query.Add($"sinav={e}");
        if (courseId is int c) query.Add($"ders={c}");
        if (departmentId is int d) query.Add($"bolum={d}");
        if (termId is int t) query.Add($"donem={t}");
        if (!string.IsNullOrWhiteSpace(studentNumber)) query.Add($"ogrenci={Uri.EscapeDataString(studentNumber)}");
        if (threshold is int th) query.Add($"esik={th}");
        if (sampleCount is int n) query.Add($"adet={n}");
        if (facultyId is int f) query.Add($"fakulte={f}");
        return $"/rapor/{Slug(kind)}/{ReportFormats.Slug(format)}" + (query.Count > 0 ? "?" + string.Join("&", query) : string.Empty);
    }
}

/// <summary>"Rapor İndir" menüsündeki bir rapor: başlık ve biçime göre indirme adresi.</summary>
public record ReportMenuItem(string Title, Func<ReportFormat, string> Url);

/// <summary>Rapor isteği (adresteki tür + sorgu parametreleri).</summary>
public record ReportRequest(ReportKind Kind, int? ExamId = null, int? CourseId = null, int? DepartmentId = null, int? TermId = null,
    string? StudentNumber = null, int? Threshold = null, int? SampleCount = null, int? FacultyId = null);

public class ReportResult
{
    public ReportStatus Status { get; init; }
    public bool Ok => Status == ReportStatus.Ok;
    public ReportDocument? Document { get; init; }
    public string? Message { get; init; }
    /// <summary>İşlem kaydı hedefi (AuditTargets) ve kimliği.</summary>
    public string? AuditTarget { get; init; }
    public int? AuditTargetId { get; init; }
}

/// <summary>
/// Raporlar (Görev 29, Yönerge §5, Kabul Kriteri 9). Her rapor ortak <see cref="ReportDocument"/> modelini BİR KEZ üretir; PDF/Excel/Word
/// aynı nesneden yazılır. Veriler ekrandaki sayfaların AYNI servislerinden gelir (yeni hesap yok): <see cref="IExamReportService"/>,
/// <see cref="TermAnalysisService"/>, <see cref="IImprovementService"/>, <see cref="ExamEvaluationService"/>,
/// <see cref="ContinuousImprovementService"/>, <see cref="DepartmentReportService"/>. Yetki bu servislerin kendi kontrolleriyle (sunucuda).
/// </summary>
public class ReportService(
    AppDbContext db,
    CourseService courses,
    IExamReportService examReports,
    IScoringService scoring,
    TermAnalysisService termAnalysis,
    IImprovementService improvements,
    ExamEvaluationService evaluations,
    ContinuousImprovementService continuous,
    DepartmentReportService departments,
    QuestionBankService? bank = null)
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    // Görev 32: SBA-01 "Önceki başarı" sütunu — analiz sayfasıyla aynı servis (DI'da yoksa aynı bağımlılıklarla kurulur)
    private QuestionBankService Bank => bank ?? new QuestionBankService(db, courses, examReports, new AuditService(db));

    public async Task<ReportResult> BuildAsync(ReportRequest request, int userId, UserRole role)
    {
        try
        {
            // Görev 41-D: ders raporlarında gönderim kapısı (Bölüm Başkanı / Dekanlık sadece Gönderildi; URL ile de) — SUNUCUDA
            if (request.Kind is not (ReportKind.Bolum or ReportKind.Fakulte))
            {
                var courseId = request.Kind is ReportKind.OgrenmeCiktilari or ReportKind.Donem
                    ? request.CourseId
                    : request.ExamId is int examId ? await db.Exams.Where(e => e.Id == examId).Select(e => (int?)e.CourseId).FirstOrDefaultAsync() : null;
                if (courseId is int id)
                {
                    var gate = await ReportSubmissionService.GateAsync(db, id, userId, role);
                    if (!gate.Allowed)
                        return new ReportResult { Status = ReportStatus.Forbidden, Message = gate.Message };
                    (userId, role) = (gate.UserId, gate.Role);
                }
            }
            return request.Kind switch
            {
                ReportKind.Sinav => await ExamAsync(request, userId, role),
                ReportKind.OgrenciPerformans => await StudentAsync(request, userId, role),
                ReportKind.OrnekKagitlar => await SamplePapersAsync(request, userId, role),
                ReportKind.OgrenmeCiktilari => await CourseOutcomesAsync(request, userId, role),
                ReportKind.Donem => await TermAsync(request, userId, role),
                ReportKind.Iyilestirme => await ImprovementAsync(request, userId, role),
                ReportKind.Bolum => await DepartmentAsync(request, userId, role),
                _ => await FacultyAsync(request, userId, role)
            };
        }
        catch (MissingParameterException)
        {
            return new ReportResult { Status = ReportStatus.Invalid, Message = "Rapor için gerekli bilgi eksik." };
        }
    }

    private sealed class MissingParameterException : Exception;

    private static int Required(int? value) => value ?? throw new MissingParameterException();

    // ---------- Üst bilgi ----------

    /// <summary>Ders raporlarının ortak üst bilgisi (fakülte, bölüm, yıl, dönem, ders, öğretim elemanları).</summary>
    private async Task<ReportHeader> CourseHeaderAsync(int courseId, ReportKind kind, string? exam = null)
    {
        var c = await db.Courses.AsNoTracking().Where(x => x.Id == courseId)
            .Select(x => new { x.Code, x.Name, Department = x.Department.Name, Faculty = x.Department.Faculty.Name, x.AcademicTerm.Year, x.AcademicTerm.Semester })
            .FirstAsync();
        var instructors = await db.CourseInstructors.AsNoTracking().Where(ci => ci.CourseId == courseId)
            .Select(ci => new { ci.User.FullName, ci.Role }).ToListAsync();
        return new ReportHeader
        {
            ReportName = ReportKinds.Name(kind),
            FormCode = ReportKinds.FormCode(kind),
            Faculty = c.Faculty,
            Department = c.Department,
            AcademicYear = c.Year,
            Semester = TermLabels.SemesterName(c.Semester),
            Course = $"{c.Code} {c.Name}",
            Instructors = ReportHeader.InstructorText(
                instructors.Where(i => i.Role == InstructorRole.Sorumlu).Select(i => i.FullName).Order().ToList(),
                instructors.Where(i => i.Role == InstructorRole.Yardimci).Select(i => i.FullName).Order().ToList()),
            Exam = exam
        };
    }

    private static string ExamText(ExamReport r) => $"{r.ExamName} · {ExamLabels.FormatName(r.Format)}";

    private static ReportResult FromExamStatus(ExamReportStatus status) => status switch
    {
        ExamReportStatus.NotFound => new ReportResult { Status = ReportStatus.NotFound },
        ExamReportStatus.Forbidden => new ReportResult { Status = ReportStatus.Forbidden },
        _ => new ReportResult { Status = ReportStatus.NotAvailable, Message = "Rapor sadece tamamlanmış sınav için indirilebilir." }
    };

    private static ReportResult FromFileStatus(ExamFileStatus status, string? message = null) => status switch
    {
        ExamFileStatus.NotFound => new ReportResult { Status = ReportStatus.NotFound },
        ExamFileStatus.Forbidden => new ReportResult { Status = ReportStatus.Forbidden },
        _ => new ReportResult { Status = ReportStatus.NotAvailable, Message = message }
    };

    // ---------- a) Sınav raporu (TF-BM-SBA-01) ----------

    private async Task<ReportResult> ExamAsync(ReportRequest request, int userId, UserRole role)
    {
        var examId = Required(request.ExamId);
        var report = await examReports.GetReportAsync(examId, userId, role, request.Threshold);
        if (!report.Ok)
            return FromExamStatus(report.Status);
        var document = new ReportDocument
        {
            Header = await CourseHeaderAsync(report.CourseId, ReportKind.Sinav, ExamText(report)),
            Code = ReportKinds.FileCode(ReportKind.Sinav),
            Subject = report.CourseCode,
            Sections = ExamSections(report, await Bank.GetExamTrendsAsync(examId, userId, role), await evaluations.GetAsync(examId, userId, role))
        };
        return new ReportResult { Status = ReportStatus.Ok, Document = document, AuditTarget = AuditTargets.Exam, AuditTargetId = examId };
    }

    /// <summary>
    /// Sınav raporunun bölümleri (veritabanı yok; ekrandaki <see cref="ExamReport"/> nesnesinden). trends (Görev 32): analiz sayfasının
    /// "Soru Bankası" sütunuyla aynı önceki başarı; yoksa "Önceki başarı" sütunu "-".
    /// </summary>
    public static List<ReportSection> ExamSections(ExamReport r, ExamRepeatTrends? trends = null, ExamEvaluationInfo? evaluation = null)
    {
        trends ??= ExamRepeatTrends.Empty;
        string Q(int no) => ExamLabels.QuestionLabel(no, r.OpenFrom);
        var s = r.Statistics;

        // 1. Sınıf geneli
        var general = new SectionBuilder("Sınıf Geneli")
            .Pairs(
                ("Toplam Öğrenci", ReportCell.Int(r.TotalStudents)),
                ("Giren", ReportCell.Int(s.Count)),
                ("Katılım (giren / toplam)", $"{s.Count} / {r.TotalStudents}"),
                ("Ortalama", ReportCell.Points(s.Mean)),
                ("Medyan", ReportCell.Points(s.Median)),
                ("Std. Sapma (n-1)", ReportCell.Points(s.StdDev)),
                ("En Düşük", ReportCell.Points(s.Min)),
                ("En Yüksek", ReportCell.Points(s.Max)),
                ("Başarı Oranı (≥ 50)", ReportCell.Percent(r.PassRate)));
        var info = new List<(string, ReportCell)>
        {
            ("Sınav Şekli", ExamLabels.FormatName(r.Format)),
            ("Soru Sayısı", ReportCell.Int(r.QuestionCount)),
            ("Maksimum Puan", ReportCell.Points(r.MaxScore))
        };
        if (r.IsMultipleChoice)
        {
            info.Add(("Kitapçık Sayısı", ReportCell.Int(r.BookletCount)));
            if (r.OptikTemplateLabel is { } optik)
                info.Add(("Optik Şablon", optik));
        }
        if (r.CancelledQuestions.Count > 0)
            info.Add(("İptal Edilen Sorular", string.Join(", ", r.CancelledQuestions.Select(q => $"{q}. soru"))));
        general.Heading("Genel Bilgiler").Pairs(info);
        if (r.Parts is { } parts)
        {
            general.Heading("Bölüm Özetleri").Table(
                ["Bölüm", "Bölüm Puanı", "Ortalama", "Başarı (ortalama / bölüm puanı)", "Bölümü eksik giren"],
                [
                    ["Çoktan Seçmeli (ÇS Puanı)", ReportCell.Points(parts.MultipleChoiceMax), ReportCell.Points(parts.MultipleChoiceMean),
                        ReportCell.Percent(parts.MultipleChoiceRate), $"{parts.MissingOptikCount} (optik kaydı yok)"],
                    ["Açık Uçlu (Açık Uçlu Puanı)", ReportCell.Points(parts.OpenMax), ReportCell.Points(parts.OpenMean),
                        ReportCell.Percent(parts.OpenRate), $"{parts.MissingOpenCount} (açık uçlu puanı yok)"]
                ]);
        }
        general.Heading("Başarı Dağılımı (puan aralıkları)")
            .Table(["Puan aralığı", "Öğrenci"], r.Distribution.Select(b => (IReadOnlyList<ReportCell>)[b.Label, ReportCell.Int(b.Count)]));
        if (r.MapKeyConflicts.Count > 0)
            general.Paragraph($"Uyarı: kitapçık eşleştirmesi cevap anahtarıyla uyuşmuyor ({r.MapKeyConflicts.Count} soru): {string.Join(" · ", r.MapKeyConflicts)}.");

        // 2. Soru analizi
        var questions = new SectionBuilder("Soru Analizi");
        questions.Paragraph(r.IsMixed
            ? "Çoktan seçmeli sorular A kitapçığı numarasıyla (başarı = doğru oranı); açık uçlu sorular S ile (başarı = ortalama / soru puanı)."
            : r.IsMultipleChoice ? "Soru numaraları A kitapçığına göredir (tüm kitapçıklar birleştirilmiştir). Başarı = doğru cevaplayanların oranı."
            : "Başarı = ortalama puan / soru puanı.");
        questions.Paragraph(
            $"Güçlük: başarı oranından (≥ %80 Çok Kolay … < %20 Çok Zor). Ayırt edicilik (D): sınav toplam puanına göre üst ve alt %27'lik grupların sorudaki " +
            $"başarı farkı (−1 … +1); D < {ItemDiscrimination.WeakBelow.ToString("0.00", Tr)} zayıf, negatif ters ayırt ediyor." +
            (r.HasDiscrimination ? string.Empty
                : $" Ayırt edicilik için yeterli veri yok ({r.DiscriminationStudentCount} öğrenci; en az {ItemDiscrimination.MinStudents} gerekir)."));
        var hasInvalid = r.MergedQuestions.Any(q => q.InvalidCount > 0);
        var columns = new List<string> { "Soru", "Doğru", "Yanlış", "Boş", "Çift" };
        if (hasInvalid)
            columns.Add("Geçersiz");
        columns.AddRange(["Başarı", "Önceki başarı", "En çok seçilen yanlış şık", "Güçlük", "Ayırt edicilik (D)", "Yorum"]);
        // Görev 32: "Önceki başarı" = soru bankasındaki önceki sınavların ortalaması (yoksa "-")
        ReportCell Previous(int questionNo) => trends.For(questionNo) is { } t ? ReportCell.Percent(t.PreviousRate) : "-";
        questions.Table(columns, r.Questions.Select(q =>
        {
            var stat = q.IsOpen ? null : r.MergedQuestions.FirstOrDefault(m => m.QuestionNo == q.QuestionNo);
            var countColumns = hasInvalid ? 5 : 4;
            var cells = new List<ReportCell> { Q(q.QuestionNo) };
            if (q.IsCancelled)
            {
                // Sayımlar boş, Başarı = "İptal", kalan 4 sütun boş
                cells.AddRange(Enumerable.Repeat(ReportCell.Empty, countColumns));
                cells.Add("İptal");
                cells.Add(Previous(q.QuestionNo));
                cells.AddRange(Enumerable.Repeat(ReportCell.Empty, 4));
                return (IReadOnlyList<ReportCell>)cells;
            }
            if (stat is null)
                cells.AddRange(Enumerable.Repeat(ReportCell.Empty, countColumns));
            else
            {
                cells.AddRange([ReportCell.Int(q.CorrectCount), ReportCell.Int(stat.WrongCount), ReportCell.Int(stat.BlankCount), ReportCell.Int(stat.DoubleCount)]);
                if (hasInvalid)
                    cells.Add(ReportCell.Int(stat.InvalidCount));
            }
            cells.Add(ReportCell.Percent(q.Rate));
            cells.Add(Previous(q.QuestionNo));
            cells.Add(q.MostChosenWrong?.ToString() ?? "—");
            cells.Add(q.Difficulty is int d ? QuestionAnalysisService.DifficultyLabel(d) : "—");
            cells.Add(q.Discrimination is decimal disc ? ReportCell.Two(disc) : ReportCell.Empty);
            cells.Add(q.Discrimination is decimal di ? ItemDiscrimination.Interpretation(di) : "—");
            return cells;
        }), [0.7f, 0.7f, 0.7f, 0.6f, 0.6f, .. hasInvalid ? new[] { 0.7f } : [], 0.8f, 0.8f, 1f, 1f, 1f, 1.4f]);
        // Görev 32: tekrarlanan sorularda belirgin düşüş (ekrandaki uyarıyla aynı liste)
        if (trends.ByQuestion.Count > 0)
        {
            var drops = trends.Drops;
            questions.Paragraph($"{RepeatTrends.Method} Eşik: {trends.ThresholdPoints} puan (Notlandırma Kuralları). " +
                (drops.Count == 0
                    ? "Önceki dönemlere göre belirgin düşen soru yok."
                    : $"Önceki dönemlere göre belirgin düşen {drops.Count} soru: " +
                      string.Join("; ", drops.Select(t => $"{t.QuestionLabel} {RepeatTrend.Pct(t.PreviousRate)} → {RepeatTrend.Pct(t.CurrentRate)} " +
                                                          $"({RepeatTrend.Points(t.Drop)} puan düşüş)")) + "."));
        }

        if (r.IsMultipleChoice)
        {
            questions.Heading("Şık Dağılımı (A kitapçığına göre birleştirilmiş)")
                .Table(["Soru", .. QuestionAnalysisService.Choices.Select(c => c.ToString()), "Boş", "Doğru cevap"],
                    r.Options.Select(o =>
                    {
                        var cells = new List<ReportCell> { o.QuestionNo.ToString() };
                        if (o.IsCancelled)
                            cells.AddRange([.. QuestionAnalysisService.Choices.Select(_ => (ReportCell)"İptal"), "İptal", o.CorrectAnswers]);
                        else
                        {
                            cells.AddRange(QuestionAnalysisService.Choices.Select(c =>
                                o.Options.FirstOrDefault(x => x.Option == c) is { } share ? ReportCell.Percent(share.Percent) : ReportCell.Empty));
                            cells.Add(ReportCell.Percent(o.BlankPercent));
                            cells.Add(o.CorrectAnswers);
                        }
                        return (IReadOnlyList<ReportCell>)cells;
                    }));
        }
        questions.Heading("En Çok Yanlış Yapılan Sorular").Table(
            r.IsMultipleChoice ? ["Soru", "Başarı", "En çok seçilen yanlış şık"] : ["Soru", "Başarı"],
            r.MostMissed.Select(q => (IReadOnlyList<ReportCell>)(r.IsMultipleChoice
                ? [Q(q.QuestionNo), ReportCell.Percent(q.Rate), q.MostChosenWrong?.ToString() ?? "-"]
                : [Q(q.QuestionNo), ReportCell.Percent(q.Rate)])));
        if (r.OpenQuestions.Count > 0)
        {
            questions.Heading("Açık Uçlu Soru Analizi").Table(
                // Görev 37 (Madde 19): ekranla aynı — Zorluk sütunu yok
                ["Soru", "Soru Puanı", "Ortalama", "Başarı (Güçlük)", "En Düşük", "En Yüksek"],
                r.OpenQuestions.Select(q => (IReadOnlyList<ReportCell>)
                [
                    Q(q.QuestionNo), ReportCell.Points(q.MaxPoints), ReportCell.Points(q.Mean), ReportCell.Percent(q.SuccessRate),
                    ReportCell.Points(q.Min), ReportCell.Points(q.Max)
                ]));
        }

        // 3. Öğrenme çıktıları
        var outcomes = new SectionBuilder("Öğrenme Çıktıları");
        if (r.Outcomes.Count == 0)
            outcomes.Paragraph("Bu dersin öğrenme çıktısı tanımlı değil.");
        else
        {
            outcomes.Paragraph($"Kullanılan başarı eşiği: %{r.OutcomeThresholdPercent}" +
                (r.OutcomeThresholdIsTemporary ? $" (geçici; dönemin varsayılanı %{r.DefaultOutcomeThresholdPercent})" : " (Notlandırma Kuralları, dönem varsayılanı)") +
                $" · \"Yetersiz veri\": {OutcomeAnalysis.MinStudents} öğrenciden az ölçüm · {OutcomeAnalysis.Formula}; ÖÇ puanı ≥ eşik → başarılı.");
            var rows = r.Outcomes.Select(o =>
            {
                var measured = o.Status != OutcomeMeasureStatus.Olculmedi;
                return (IReadOnlyList<ReportCell>)
                [
                    o.Label, o.Text, ReportCell.Int(o.QuestionNos.Count),
                    measured ? ReportCell.Points(o.WeightedTotal) : ReportCell.Empty,
                    measured ? ReportCell.Int(o.StudentCount) : ReportCell.Empty,
                    measured ? $"{o.SuccessfulCount} / {o.StudentCount}" : ReportCell.Empty,
                    o.Rate is decimal rate ? ReportCell.Percent(rate) : "-",
                    OutcomeAnalysis.StatusName(o.Status)
                ];
            }).ToList();
            rows.Add(["Toplam (ağırlıklı)", string.Empty, string.Empty, ReportCell.Points(r.Outcomes.Sum(o => o.WeightedTotal)), string.Empty, string.Empty, string.Empty, string.Empty]);
            outcomes.Table(["ÖÇ", "Açıklama", "Ölçen soru sayısı", "Toplam puan (ağırlıklı)", "İlişkili öğrenci", "Başarılı / Öğrenci", "Başarı oranı", "Durum"],
                rows, [0.6f, 3f, 0.8f, 0.9f, 0.8f, 0.9f, 0.8f, 0.9f]);
            outcomes.Heading("Nasıl hesaplandı?").Table(
                ["ÖÇ", "Soru", "Rol", "Ağırlık (%)", "Soru puanı", "Katkı (tam puan × ağırlık)", "Ort. alınan", "Ort. katkı"],
                r.Outcomes.SelectMany(o => o.Details.Select(d => (IReadOnlyList<ReportCell>)
                [
                    o.Label, Q(d.QuestionNo) + (d.Cancelled ? " (iptal)" : string.Empty), OutcomeWeights.RoleName(d.Role), ReportCell.Int(d.WeightPercent),
                    ReportCell.Points(d.MaxPoints), ReportCell.Points(d.WeightedMax), ReportCell.Points(d.AverageEarned), ReportCell.Points(d.WeightedAverage)
                ])));
        }
        var sections = new List<ReportSection> { general.Build(), questions.Build(), outcomes.Build() };
        if (evaluation is not null)
            sections.Add(EvaluationSection(evaluation));
        return sections;
    }

    /// <summary>
    /// Görev 43-C (madde 10): kaydedilmiş "Sınavın Genel Değerlendirmesi" + kaynak satırı (ekrandaki <see cref="ExamEvaluationInfo"/> ile aynı).
    /// Metin satır satır paragraf; numaralı başlık satırları ("1. Genel başarı durumu") alt başlık olur. Kaydedilmemiş taslak rapora girmez.
    /// </summary>
    public static ReportSection EvaluationSection(ExamEvaluationInfo evaluation)
    {
        var section = new SectionBuilder("Sınavın Genel Değerlendirmesi");
        if (!evaluation.HasText)
            return section.Paragraph("Henüz değerlendirme yazılmadı.").Build();
        var pairs = new List<(string, ReportCell)> { ("Kaynak", evaluation.SourceLabel) };
        if (evaluation.AiModel is not null)
            pairs.Add(("Yapay zekâ modeli", evaluation.AiModel));
        pairs.Add(("Kaydeden", evaluation.UpdatedByName ?? "—"));
        pairs.Add(("Kayıt tarihi", evaluation.UpdatedAt is DateTime at ? at.ToLocalTime().ToString("dd.MM.yyyy HH:mm", Tr) : "—"));
        section.Pairs(pairs);
        foreach (var raw in evaluation.Text!.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
                continue;
            if (EvaluationHeadings.IsHeadingLine(line))
                section.Heading(line);
            else
                section.Paragraph(line);
        }
        return section.Build();
    }

    // ---------- b) Öğrenci performansı (tek öğrenci, kimlik görünür) ve örnek kâğıtlar (toplu, kimlik gizli) ----------

    private async Task<ReportResult> StudentAsync(ReportRequest request, int userId, UserRole role)
    {
        var examId = Required(request.ExamId);
        if (string.IsNullOrWhiteSpace(request.StudentNumber))
            throw new MissingParameterException();
        var report = await examReports.GetReportAsync(examId, userId, role, request.Threshold);
        if (!report.Ok)
            return FromExamStatus(report.Status);
        var student = await examReports.GetStudentReportAsync(examId, request.StudentNumber.Trim(), userId, role, request.Threshold);
        if (!student.Ok)
            return FromExamStatus(student.Status);
        var document = new ReportDocument
        {
            Header = await CourseHeaderAsync(report.CourseId, ReportKind.OgrenciPerformans, ExamText(report)),
            Code = ReportKinds.FileCode(ReportKind.OgrenciPerformans),
            Subject = report.CourseCode,
            Sections = [StudentSection("Öğrenci Performansı", report, student, student.Score!.StudentNumber, student.Score.FullName)]
        };
        return new ReportResult { Status = ReportStatus.Ok, Document = document, AuditTarget = AuditTargets.Exam, AuditTargetId = examId };
    }

    private async Task<ReportResult> SamplePapersAsync(ReportRequest request, int userId, UserRole role)
    {
        var examId = Required(request.ExamId);
        // Görev 32: her gruptan N kâğıt (analiz sayfasındaki seçim; adreste yoksa Görev 29'daki gibi 1) — ekranla aynı servis
        var result = await new SamplePaperService(examReports, scoring)
            .GetAsync(examId, SamplePapers.Normalize(request.SampleCount), userId, role, request.Threshold);
        if (!result.Ok)
            return FromExamStatus(result.Status);
        var report = result.Report!;
        var selection = result.Selection!;
        var sections = new List<ReportSection> { SampleSummarySection(selection) };
        foreach (var pick in selection.Picks)
        {
            var student = await examReports.GetStudentReportAsync(examId, pick.Row.StudentNumber, userId, role, request.Threshold);
            if (student.Ok)
                sections.Add(StudentSection($"{pick.Title} — {pick.Level}", report, student, pick.MaskedNumber, pick.Title, answerList: true, group: pick.Group)
                    with { StartsOnNewPage = true });
        }
        var document = new ReportDocument
        {
            Header = await CourseHeaderAsync(report.CourseId, ReportKind.OrnekKagitlar, ExamText(report)),
            Code = ReportKinds.FileCode(ReportKind.OrnekKagitlar),
            Subject = report.CourseCode,
            Sections = sections
        };
        return new ReportResult { Status = ReportStatus.Ok, Document = document, AuditTarget = AuditTargets.Exam, AuditTargetId = examId };
    }

    /// <summary>
    /// Örnek kâğıtların ilk bölümü: seçim kuralı, kâğıt sayısı, orta değeri, (varsa) küçültme notu ve gruplar tablosu —
    /// analiz sayfasındaki "Örnek Kâğıtlar" bölümüyle aynı <see cref="SamplePaperSelection"/>.
    /// </summary>
    public static ReportSection SampleSummarySection(SamplePaperSelection selection)
    {
        var section = new SectionBuilder("Seçim Kuralı").Paragraph(selection.Rule)
            .Pairs(
                ("Her gruptan kâğıt sayısı", ReportCell.Int(selection.PerGroup)),
                ("Giren öğrenci", ReportCell.Int(selection.Attended)),
                ($"Sınıf {SamplePapers.CenterName(selection.Center)}sı", ReportCell.Points(selection.CenterValue)));
        if (selection.Note is { } note)
            section.Paragraph(note);
        section.Heading("Seçilen Kâğıtlar").Table(
            ["Grup", "Öğrenci", "Öğrenci No", "Puan", "D/Y/B"],
            selection.Picks.Select(p => (IReadOnlyList<ReportCell>)
            [
                new ReportCell($"{p.Level} ({SamplePapers.GroupHeading(p.Group, selection.Group(p.Group).Count, selection.Center)})")
                    { Tone = ReportTones.Of(p.Group) },
                p.Title, p.MaskedNumber,
                ReportCell.Points(p.Row.DisplayScore ?? 0), $"{p.Row.CorrectCount} / {p.Row.WrongCount} / {p.Row.BlankCount}"
            ]), [2f, 1f, 1f, 0.7f, 0.9f]);
        section.Paragraph(SampleColorLegend);
        return section.Build();
    }

    /// <summary>
    /// Bir öğrencinin kâğıdı: puan özeti, soru soru cevaplar (öğrenci cevabı, doğru cevap, durum / puan) ve ÖÇ sonuçları.
    /// Kimlik: tek öğrenci raporunda gerçek numara + ad; örnek kâğıtlarda maskeli numara + "Öğrenci n".
    /// </summary>
    public static ReportSection StudentSection(string title, ExamReport r, StudentReport s, string shownNumber, string shownName,
        bool answerList = false, SampleGroup? group = null)
    {
        var score = s.Score!;
        var section = new SectionBuilder(title);
        // Görev 43-B (madde 6, MÜDEK): örnek kâğıtta renkli grup şeridi — grup, öğrenci, puan, D/Y/B, kitapçık bir bakışta
        if (group is SampleGroup g)
            section.Banner(SampleBannerText(g, shownName, score, r.IsMultipleChoice), ReportTones.Of(g));
        var pairs = new List<(string, ReportCell)>
        {
            ("Öğrenci No", shownNumber),
            ("Ad Soyad", shownName),
            ("Puan", ReportCell.Points(score.DisplayScore ?? 0)),
            ("Ham Puan", ReportCell.Points(score.RawScore ?? 0))
        };
        if (score.Bonus != 0) pairs.Add(("Bonus", ExamLabels.SignedPoints(score.Bonus)));
        if (score.ManualScore is decimal manual) pairs.Add(("Manuel Puan", ReportCell.Points(manual)));
        if (score.ProjectScore is decimal project) pairs.Add(("Proje", ReportCell.Points(project)));
        if (r.IsMixed)
        {
            pairs.Add(("ÇS Puanı", ReportCell.Points(score.MultipleChoiceScore ?? 0)));
            pairs.Add(("Açık Uçlu Puanı", ReportCell.Points(score.OpenScore ?? 0)));
        }
        if (r.IsMultipleChoice)
        {
            pairs.Add(("Kitapçık", score.Booklet ?? "-"));
            pairs.Add(("D/Y/B", $"{score.CorrectCount} / {score.WrongCount} / {score.BlankCount}"));
            if (score.DoubleCount > 0 || score.InvalidCount > 0)
                pairs.Add(("Çift / Geçersiz", $"{score.DoubleCount} / {score.InvalidCount}"));
        }
        section.Pairs(pairs);

        if (s.Warning is not null)
            section.Paragraph(s.Warning);
        else if (OptikSheets.Build(r, s) is { } sheet)
        {
            // Görev 32: cevaplar optik form gibi (PDF'te çizim; Word/Excel'de aynı bilgi sembollü tablo)
            section.Heading("Cevaplar (optik form)").Block(new ReportOptikSheet(sheet));
            // Görev 41-A (madde 6): örnek kâğıtta soru bazında "öğrenci cevabı – doğru cevap" listesi (üç biçimde aynı tablo)
            if (answerList)
                section.Heading("Soru Bazında Cevap – Doğru Cevap").Table(AnswerListHeaders, AnswerListRows(s.Questions));
        }
        else if (r.IsMultipleChoice)
        {
            section.Heading("Cevaplar").Table(
                [$"Soru ({score.Booklet})", "A Karşılığı", "Öğrenci Cevabı", "Doğru Cevap", "Durum"],
                s.Questions.Select(q => (IReadOnlyList<ReportCell>)
                [
                    q.QuestionNo.ToString(), q.AQuestionNo?.ToString() ?? "-", q.Answer?.ToString().Trim() is { Length: > 0 } a ? a : "-",
                    q.CorrectAnswers, new ReportCell(AnswerStatusName(q.Status)) { Tone = ReportTones.Of(q.Status) }
                ]));
        }
        else
        {
            section.Heading("Soru Puanları").Table(["Soru", "Aldığı Puan / Soru Puanı"],
                s.Questions.Select(q => (IReadOnlyList<ReportCell>)[$"S{q.QuestionNo}", $"{ExamLabels.Points(q.Points ?? 0)} / {ExamLabels.Points(q.MaxPoints ?? 0)}"]));
        }
        if (r.IsMixed)
        {
            section.Heading("Açık Uçlu Sorular").Table(["Soru", "Aldığı Puan / Soru Puanı"],
                s.OpenQuestions.Select(q => (IReadOnlyList<ReportCell>)
                    [$"S{q.QuestionNo}", $"{(q.Points is decimal p ? ExamLabels.Points(p) : "Boş (0)")} / {ExamLabels.Points(q.MaxPoints ?? 0)}"]));
        }
        section.Heading("Öğrenme Çıktısı Başarısı");
        if (s.Outcomes.Count == 0)
            section.Paragraph("Bu sınavda öğrenme çıktısıyla ilişkilendirilmiş soru yok.");
        else
        {
            section.Paragraph($"ÖÇ puanı = Σ (alınan puan × ağırlık) / Σ (soru puanı × ağırlık); ÖÇ puanı ≥ %{s.Outcomes[0].ThresholdPercent} → başarılı (sınıf hesabıyla aynı formül).");
            section.Table(["ÖÇ", "Açıklama", "Sorular", "ÖÇ puanı", "Sonuç"],
                s.Outcomes.Select(o => (IReadOnlyList<ReportCell>)
                [
                    o.Label, o.Text, string.Join(", ", o.QuestionNos.Select(q => ExamLabels.QuestionLabel(q, r.OpenFrom))),
                    ReportCell.Percent(o.Percent),
                    o.Successful switch { true => "Başarılı", false => "Başarısız", _ => "Değerlendirilmedi" }
                ]), [0.6f, 3f, 1.4f, 0.8f, 1f]);
        }
        return section.Build();
    }

    /// <summary>Görev 43-B: örnek kâğıtların renk açıklaması (üç biçimde aynı metin).</summary>
    public const string SampleColorLegend =
        "Renkler: grup şeridi yeşil = yüksek başarı, altın = orta başarı, kırmızı = düşük başarı. Soru tablosunda yeşil = doğru, " +
        "kırmızı = yanlış, gri = boş (veya iptal), turuncu = çift işaret / geçersiz. Öğrenci kimlikleri gizlidir.";

    /// <summary>Görev 43-B: "YÜKSEK BAŞARI · Öğrenci 1 · Puan 88 · D/Y/B 22 / 2 / 1 · Kitapçık A".</summary>
    public static string SampleBannerText(SampleGroup group, string shownName, ScoreRow score, bool multipleChoice)
    {
        var parts = new List<string>
        {
            SamplePapers.LevelName(group).ToUpper(System.Globalization.CultureInfo.GetCultureInfo("tr-TR")),
            shownName,
            $"Puan {ExamLabels.Points(score.DisplayScore ?? 0)}"
        };
        if (multipleChoice)
        {
            parts.Add($"D/Y/B {score.CorrectCount} / {score.WrongCount} / {score.BlankCount}");
            parts.Add($"Kitapçık {score.Booklet ?? "-"}");
        }
        return string.Join(" · ", parts);
    }

    /// <summary>Görev 41-A: cevap listesinde bir satırda kaç soru (yatay kaydırma olmadan sığsın diye).</summary>
    public const int AnswerListPerRow = 5;

    public static IReadOnlyList<string> AnswerListHeaders { get; } =
        Enumerable.Range(0, AnswerListPerRow).SelectMany(_ => new[] { "Soru", "Cevap – Doğru" }).ToList();

    /// <summary>"B – C (Y)": öğrenci cevabı – doğru cevap (durum: D doğru, Y yanlış, B boş, Çift, Geçersiz, İptal). PDF yazı tipinde ✓ yok.</summary>
    public static string AnswerPair(StudentQuestionRow q)
    {
        var answer = q.Answer?.ToString().Trim() is { Length: > 0 } a ? a : "-";
        var mark = q.Status switch
        {
            AnswerStatus.Correct => "D",
            AnswerStatus.Wrong => "Y",
            AnswerStatus.Blank => "B",
            AnswerStatus.Double => "Çift",
            AnswerStatus.Invalid => "Geçersiz",
            _ => "İptal"
        };
        return $"{answer} – {q.CorrectAnswers} ({mark})";
    }

    /// <summary>Satır başına <see cref="AnswerListPerRow"/> soru: "S1" | "A – A (D)" | "S2" | …</summary>
    public static List<IReadOnlyList<ReportCell>> AnswerListRows(IReadOnlyList<StudentQuestionRow> questions)
    {
        var rows = new List<IReadOnlyList<ReportCell>>();
        for (var i = 0; i < questions.Count; i += AnswerListPerRow)
        {
            var cells = new List<ReportCell>();
            for (var k = 0; k < AnswerListPerRow; k++)
            {
                var has = i + k < questions.Count;
                cells.Add(has ? $"S{questions[i + k].QuestionNo}" : "");
                // Görev 43-B: doğru yeşil, yanlış kırmızı, boş gri, çift / geçersiz turuncu
                cells.Add(has ? new ReportCell(AnswerPair(questions[i + k])) { Tone = ReportTones.Of(questions[i + k].Status) } : "");
            }
            rows.Add(cells);
        }
        return rows;
    }

    public static string AnswerStatusName(AnswerStatus status) => status switch
    {
        AnswerStatus.Correct => "Doğru",
        AnswerStatus.Wrong => "Yanlış",
        AnswerStatus.Blank => "Boş",
        AnswerStatus.Double => "Çift işaret",
        AnswerStatus.Invalid => "Geçersiz",
        _ => "İptal"
    };

    // ---------- c) Ders öğrenme çıktısı raporu ----------

    private async Task<ReportResult> CourseOutcomesAsync(ReportRequest request, int userId, UserRole role)
    {
        var courseId = Required(request.CourseId);
        var access = await courses.GetCourseForUserAsync(courseId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new ReportResult { Status = access.Status == CourseAccessStatus.NotFound ? ReportStatus.NotFound : ReportStatus.Forbidden };
        var rows = await TermAnalysisService.TermOutcomeRowsAsync(db, courseId);
        var threshold = await OutcomeAnalysis.ThresholdForCourseAsync(db, courseId);
        var document = new ReportDocument
        {
            Header = await CourseHeaderAsync(courseId, ReportKind.OgrenmeCiktilari),
            Code = ReportKinds.FileCode(ReportKind.OgrenmeCiktilari),
            Subject = access.Course!.Code,
            Sections = [OutcomeSection("Öğrenme Çıktıları (Dönem)", rows, threshold)]
        };
        return new ReportResult { Status = ReportStatus.Ok, Document = document, AuditTarget = AuditTargets.Course, AuditTargetId = courseId };
    }

    /// <summary>Dönem ÖÇ tablosu + "Nasıl hesaplandı?" (Dönem Analiz Raporu ekranı ve Excel'iyle aynı satırlar).</summary>
    public static ReportSection OutcomeSection(string title, IReadOnlyList<TermOutcomeRow> rows, int threshold)
    {
        var section = new SectionBuilder(title);
        if (rows.Count == 0)
            return section.Paragraph("Bu ders için öğrenme çıktısı tanımlı değil.").Build();
        section.Paragraph(
            $"Başarı eşiği: %{threshold} (Notlandırma Kuralları) · {OutcomeAnalysis.Formula}; ÖÇ puanı ≥ eşik → başarılı · " +
            $"Yetersiz veri: {OutcomeAnalysis.MinStudents} ölçümden az · Dönemdeki tamamlanmış sınavlar birleştirilir (başarılı ve ölçülen sayıları toplanır); " +
            "hiç bağlı sorusu olmayan çıktı \"Ölçülmedi\".");
        section.Table(
            ["ÖÇ", "Metin", "Ölçüldüğü sınavlar", "Ölçen soru sayısı", "Toplam puan (ağırlıklı)", "İlişkili öğrenci (ölçüm)", "Başarılı", "Başarı oranı", "Durum"],
            rows.Select(o => (IReadOnlyList<ReportCell>)
            [
                o.Label + (o.Retired ? " (eski sürüm)" : string.Empty), o.Text,
                o.Measured ? string.Join(", ", o.MeasuredIn) : ReportCell.Empty,
                ReportCell.Int(o.QuestionCount), o.QuestionCount > 0 ? ReportCell.Points(o.WeightedTotal) : ReportCell.Empty,
                o.Measured ? ReportCell.Int(o.Total) : ReportCell.Empty, o.Measured ? ReportCell.Int(o.Successful) : ReportCell.Empty,
                o.Measured ? ReportCell.Percent(o.Rate) : ReportCell.Empty, OutcomeAnalysis.StatusName(o.Status)
            ]), [0.7f, 3f, 1.4f, 0.8f, 0.9f, 0.9f, 0.7f, 0.8f, 0.9f]);
        section.Heading("Nasıl hesaplandı?").Table(
            ["ÖÇ", "Sınav", "Soru", "Rol", "Ağırlık (%)", "Soru puanı", "Katkı (tam puan × ağırlık)", "Ort. alınan", "Ort. katkı", "Sınavda başarılı / ölçülen"],
            rows.SelectMany(o => o.Parts.SelectMany(p => p.Details.Select(d => (IReadOnlyList<ReportCell>)
            [
                o.Label, p.Exam, ExamLabels.QuestionLabel(d.QuestionNo, p.OpenFrom), OutcomeWeights.RoleName(d.Role), ReportCell.Int(d.WeightPercent),
                ReportCell.Points(d.MaxPoints), ReportCell.Points(d.WeightedMax), ReportCell.Points(d.AverageEarned), ReportCell.Points(d.WeightedAverage),
                $"{p.Successful} / {p.Total}" + (p.Rate is decimal pr ? $" (%{ExamLabels.Points(pr)})" : string.Empty)
            ]))));
        return section.Build();
    }

    // ---------- d) Dönem Değerlendirme Raporu (TF-BM-SBA-02) ----------

    private async Task<ReportResult> TermAsync(ReportRequest request, int userId, UserRole role)
    {
        var courseId = Required(request.CourseId);
        var analysis = await termAnalysis.GetAnalysisAsync(courseId, userId, role);
        switch (analysis.Status)
        {
            case TermAnalysisStatus.NotFound: return new ReportResult { Status = ReportStatus.NotFound };
            case TermAnalysisStatus.Forbidden: return new ReportResult { Status = ReportStatus.Forbidden };
            case TermAnalysisStatus.NotAvailable:
                return new ReportResult
                {
                    Status = ReportStatus.NotAvailable,
                    Message = $"Dönem Değerlendirme henüz açılmadı. Eksik: {string.Join(", ", analysis.Missing)}."
                };
        }
        var document = new ReportDocument
        {
            Header = await CourseHeaderAsync(courseId, ReportKind.Donem),
            Code = ReportKinds.FileCode(ReportKind.Donem),
            Subject = analysis.Header!.CourseCode,
            Sections = TermSections(analysis)
        };
        return new ReportResult { Status = ReportStatus.Ok, Document = document, AuditTarget = AuditTargets.Course, AuditTargetId = courseId };
    }

    /// <summary>Dönem raporunun bölümleri (ekrandaki <see cref="TermAnalysis"/> nesnesinden).</summary>
    public static List<ReportSection> TermSections(TermAnalysis a)
    {
        var h = a.Header!;
        var s = a.Summary;
        var summary = new SectionBuilder("Özet")
            .Pairs(
                ("Değerlendirme planı", $"{(h.IsCustomPlan ? "Derse özel" : "Varsayılan")}: {AssessmentPlans.Describe(h.Plan)}"),
                ("Toplam Öğrenci", ReportCell.Int(s.StudentCount)),
                ("Değerlendirmeye Giren", ReportCell.Int(s.Evaluated)),
                ("Ağırlıklı Ortalama", ReportCell.Two(s.Mean)),
                ("Medyan", ReportCell.Two(s.Median)),
                ("Std. Sapma (n-1)", ReportCell.Two(s.StdDev)),
                ("En Düşük", ReportCell.Two(s.Min)),
                ("En Yüksek", ReportCell.Two(s.Max)),
                ("Geçme Oranı (FF değil)", ReportCell.Percent(s.PassRate)))
            .Paragraph("Birleşik sonuç: her öğrencinin dönem ortalaması = Σ (bileşen puanı × ağırlık) / 100 (Bütünleme, puanı varsa Final'in yerine geçer); " +
                       "harf notu dönemin Notlandırma Kuralları'ndan.")
            .Build();
        // Görev 31 (Not 9): DC "Şartlı geçer" ayrı sütunda (harf hücresi aynı kalır) + kısa açıklama
        var letters = new SectionBuilder("Harf Dağılımı")
            .Table(["Harf", "Öğrenci", "Oran", "Açıklama"], a.Letters.Select(l => (IReadOnlyList<ReportCell>)
                [l.Letter, ReportCell.Int(l.Count), ReportCell.Percent(l.Percent), GradeRules.LetterNote(l.Letter)]))
            .Paragraph(GradeRules.ConditionalNote)
            .Build();
        var components = new SectionBuilder("Bileşenler")
            .Table(["Bileşen", "Ağırlık", "Sınav türü", "Listedeki öğrenci", "Giren", "Ortalama", "Geçme oranı (≥ 50)"],
                a.Components.Select(c => (IReadOnlyList<ReportCell>)
                [
                    c.Label, c.Weight is int w ? $"%{w}" : "Final yerine", c.Format is { } f ? ExamLabels.FormatName(f) : "—",
                    ReportCell.Int(c.Listed), ReportCell.Int(c.Attended), ReportCell.Points(c.Mean), ReportCell.Percent(c.PassRate)
                ]))
            .Build();
        var outcomes = OutcomeSection("Öğrenme Çıktıları", a.Outcomes, a.OutcomeThresholdPercent);

        var comparison = new SectionBuilder("Karşılaştırma")
            .Paragraph("Önceki dönemlerle karşılaştırma: aynı ders kodu, aynı bölüm; yeniden eskiye.")
            .Table(["Dönem", "Plan", "Öğrenci", "Ortalama", "Geçme Oranı", "Harf Dağılımı"],
                a.Comparison.Select(c => (IReadOnlyList<ReportCell>)(c.Completed
                    ? [c.TermName + (c.IsCurrent ? " (bu dönem)" : string.Empty), c.PlanText, ReportCell.Int(c.StudentCount), ReportCell.Two(c.Mean), ReportCell.Percent(c.PassRate), c.LettersText]
                    : [c.TermName + (c.IsCurrent ? " (bu dönem)" : string.Empty), c.PlanText, "Tamamlanmadı", $"Eksik: {string.Join(", ", c.Missing)}", ReportCell.Empty, ReportCell.Empty])),
                [1.3f, 2f, 0.7f, 0.8f, 0.8f, 2f]);
        if (a.Comparison.Count == 1)
            comparison.Paragraph("Bu dersin karşılaştırılabilecek önceki dönem kaydı yok.");
        if (a.HiddenTerms > 0)
            comparison.Paragraph($"{a.HiddenTerms} önceki dönem kaydı, o dönemin dersine yetkiniz olmadığı için gösterilmedi.");
        if (a.OutcomeChanges.Count > 0)
        {
            comparison.Heading($"Değişen Çıktı Tanımları ({a.OutcomeBaselineTerm} → {h.TermName})")
                .Table(["Durum", "ÖÇ", "Önceki Metin", "Yeni Metin"],
                    a.OutcomeChanges.Select(c => (IReadOnlyList<ReportCell>)[c.KindName, c.Label, c.OldText ?? "—", c.NewText ?? "—"]),
                    [0.8f, 0.8f, 3f, 3f]);
        }
        else if (a.OutcomeBaselineTerm is not null)
            comparison.Paragraph($"Öğrenme çıktısı tanımları {a.OutcomeBaselineTerm} dönemiyle aynı.");
        return [summary, letters, components, outcomes, comparison.Build()];
    }

    // ---------- e) İyileştirme raporu ----------

    private async Task<ReportResult> ImprovementAsync(ReportRequest request, int userId, UserRole role)
    {
        var examId = Required(request.ExamId);
        var state = await improvements.GetStateAsync(examId, userId, role);
        if (!state.Ok)
            return FromFileStatus(state.Status, "Rapor sadece tamamlanmış sınav için indirilebilir.");
        var report = await examReports.GetReportAsync(examId, userId, role);
        if (!report.Ok)
            return FromExamStatus(report.Status);
        var evaluation = await evaluations.GetAsync(examId, userId, role);
        var page = await continuous.GetPageAsync(report.CourseId, userId, role);
        var document = new ReportDocument
        {
            Header = await CourseHeaderAsync(report.CourseId, ReportKind.Iyilestirme, ExamText(report)),
            Code = ReportKinds.FileCode(ReportKind.Iyilestirme),
            Subject = report.CourseCode,
            Sections = ImprovementSections(state, evaluation, page.Ok ? page.Rows : [])
        };
        return new ReportResult { Status = ReportStatus.Ok, Document = document, AuditTarget = AuditTargets.Exam, AuditTargetId = examId };
    }

    public static List<ReportSection> ImprovementSections(ImprovementState state, ExamEvaluationInfo evaluation, IReadOnlyList<ImprovementActionRow> actions)
    {
        var suggestions = new SectionBuilder("Yapay Zekâ İyileştirme Önerileri")
            .Paragraph("Yapay zekâ sadece öneri yapar; kararı öğretim elemanı verir (Kabul / Düzenle / Reddet). Öneriler sadece toplu sınav " +
                       "istatistiklerinden üretilir; öğrenci kimliği gönderilmez.");
        if (state.Rows.Count == 0)
            suggestions.Paragraph("Bu sınav için iyileştirme önerisi üretilmedi.");
        else
        {
            suggestions.Pairs(
                ("Sağlayıcı", state.Provider),
                ("Model / sürüm", state.Model ?? "—"),
                ("Üretilme zamanı", state.GeneratedAt is DateTime g ? g.ToLocalTime().ToString("dd.MM.yyyy HH:mm", Tr) : "—"),
                ("Veri durumu", state.IsStale ? ImprovementService.StaleMessage : "Güncel (öneriler bugünkü analizle aynı sayılardan)"));
            suggestions.Table(
                ["#", "Tür", "Öncelik", "Yapay zekâ önerisi", "Kanıt", "Karar", "Geçerli metin", "Kaynak", "Karar veren / tarih", "Model / sürüm"],
                state.Rows.Select((row, i) => (IReadOnlyList<ReportCell>)
                [
                    (i + 1).ToString(), ImprovementRules.KindName(row.Kind), ImprovementRules.PriorityName(row.Priority), row.AiText, row.EvidenceText,
                    ImprovementRules.StatusName(row.Status), row.Accepted ? row.FinalText : "—", row.SourceLabel,
                    row.DecidedByName is null ? "—" : $"{row.DecidedByName} · {row.DecidedAt?.ToLocalTime().ToString("dd.MM.yyyy HH:mm", Tr)}",
                    row.Model ?? "—"
                ]), [0.3f, 0.9f, 0.6f, 2.6f, 1.8f, 0.8f, 2.4f, 1.1f, 1.2f, 0.9f]);
        }

        var exam = new SectionBuilder("Sınavın Değerlendirmesi");
        if (string.IsNullOrWhiteSpace(evaluation.Text))
            exam.Paragraph("Sınavın değerlendirmesi henüz yazılmadı.");
        else
        {
            foreach (var line in evaluation.Text.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0))
                exam.Paragraph(line);
            exam.Pairs(("Kaynak", evaluation.SourceLabel), ("Kaydeden", evaluation.UpdatedByName ?? "—"),
                ("Tarih", evaluation.UpdatedAt is DateTime u ? u.ToLocalTime().ToString("dd.MM.yyyy HH:mm", Tr) : "—"));
        }

        var continuous = new SectionBuilder("Sürekli İyileştirme Eylemleri");
        if (actions.Count == 0)
            continuous.Paragraph("Bu ders için kayıtlı iyileştirme eylemi yok.");
        else
        {
            continuous.Paragraph("Etki: karar dönemindeki ÖÇ başarısı → uygulama dönemindeki aynı kodlu ÖÇ başarısı (Dönem Analiz Raporu ile aynı hesap).");
            continuous.Table(["Eylem", "ÖÇ", "Sorular", "Karar dönemi", "Uygulama dönemi", "Durum", "Sorumlu", "Kaynak", "Etki"],
                actions.Select(a => (IReadOnlyList<ReportCell>)
                [
                    a.Text, a.OutcomeCode ?? "—", a.QuestionNos is { Length: > 0 } q ? ContinuousImprovementService.QuestionLabels(q) : "—",
                    a.DecisionTerm, a.ApplyTerm, ContinuousImprovementService.StatusName(a.Status), a.Responsible ?? "—", a.Source, EffectText(a.Effect)
                ]), [2.6f, 0.6f, 0.8f, 1f, 1f, 0.9f, 1.2f, 1.1f, 2f]);
        }
        return [suggestions.Build(), exam.Build(), continuous.Build()];
    }

    /// <summary>Etki metni (ekrandaki ImprovementEffectView ile aynı bilgiler): "%86,8 → %86,8 (0 puan)".</summary>
    public static string EffectText(ImprovementEffect e)
    {
        string P(decimal v) => "%" + v.ToString("0.#", Tr);
        var text = e.Measured
            ? $"{P(e.Before!.Value)} → {P(e.After!.Value)} ({(e.Difference > 0 ? "+" : "")}{e.Difference!.Value.ToString("0.#", Tr)} puan); " +
              $"{e.BeforeLabel} {e.BeforeSuccessful}/{e.BeforeTotal} → {e.AfterLabel} {e.AfterSuccessful}/{e.AfterTotal}"
            : (e.Before is decimal b ? $"Önce: {P(b)} ({e.BeforeSuccessful}/{e.BeforeTotal}). " : string.Empty) + e.Note;
        return e.DefinitionChange is null ? text : $"{text} · {e.DefinitionChange}";
    }

    // ---------- f) Bölüm raporu, g) Fakülte raporu ----------

    private async Task<ReportResult> DepartmentAsync(ReportRequest request, int userId, UserRole role)
    {
        var report = await departments.GetDepartmentReportAsync(request.DepartmentId, request.TermId, userId, role);
        if (!report.Ok)
            return new ReportResult { Status = report.Status };
        var document = new ReportDocument
        {
            Header = new ReportHeader
            {
                ReportName = ReportKinds.Name(ReportKind.Bolum),
                Faculty = report.FacultyName,
                Department = report.DepartmentName,
                AcademicYear = report.Year,
                Semester = TermLabels.SemesterName(report.Semester)
            },
            Code = ReportKinds.FileCode(ReportKind.Bolum),
            Subject = report.DepartmentCode,
            Sections = [DepartmentSection(report)]
        };
        return new ReportResult { Status = ReportStatus.Ok, Document = document, AuditTarget = AuditTargets.Department, AuditTargetId = report.DepartmentId };
    }

    public static ReportSection DepartmentSection(DepartmentReport report) =>
        new SectionBuilder("Derslerin Dönem Özeti")
            .Pairs(("Ders sayısı", ReportCell.Int(report.Courses.Count)), ("Değerlendirmesi tamamlanan", ReportCell.Int(report.CompletedCount)))
            .Paragraph("Öğrenci sayısı, ortalama ve geçme oranı Dönem Değerlendirme ile aynı hesaptan (geçme = FF olmayan); değerlendirme planındaki tüm bileşenler " +
                       "tamamlanmadıysa boş. ÖÇ özeti Dönem Analiz Raporu'nun ÖÇ satırlarından.")
            .Table(["Ders", "Öğretim elemanı", "Öğrenci", "Ortalama", "Geçme oranı", "ÖÇ başarı özeti", "Değerlendirme tamamlandı mı"],
                report.Courses.Select(c => (IReadOnlyList<ReportCell>)
                [
                    $"{c.Code} {c.Name}", c.Instructors, ReportCell.Int(c.StudentCount), ReportCell.Two(c.Mean), ReportCell.Percent(c.PassRate),
                    c.OutcomeSummary, c.CompletedText
                ]), [2f, 2f, 0.7f, 0.8f, 0.8f, 2f, 1.4f])
            .Build();

    private async Task<ReportResult> FacultyAsync(ReportRequest request, int userId, UserRole role)
    {
        var report = await departments.GetFacultyReportAsync(request.TermId, userId, role, request.FacultyId);
        if (!report.Ok)
            return new ReportResult { Status = report.Status };
        var document = new ReportDocument
        {
            Header = new ReportHeader
            {
                ReportName = ReportKinds.Name(ReportKind.Fakulte),
                Faculty = report.FacultyName,
                AcademicYear = report.Year,
                Semester = TermLabels.SemesterName(report.Semester)
            },
            Code = ReportKinds.FileCode(ReportKind.Fakulte),
            Subject = Initials(report.FacultyName),
            Sections = [FacultySection(report)]
        };
        return new ReportResult { Status = ReportStatus.Ok, Document = document };
    }

    public static ReportSection FacultySection(FacultyReport report) =>
        new SectionBuilder("Bölümlerin Dönem Özeti")
            .Paragraph(DepartmentReportService.AggregateNote)
            .Table(["Bölüm", "Bölüm başkanı", "Ders", "Değerlendirmesi tamamlanan", "Öğrenci (ders kaydı)", "Ortalama", "Geçme oranı", "ÖÇ başarı özeti"],
                report.Departments.Select(d => (IReadOnlyList<ReportCell>)
                [
                    $"{d.Name} ({d.Code})", d.Head ?? "—", ReportCell.Int(d.CourseCount), ReportCell.Int(d.CompletedCount), ReportCell.Int(d.StudentCount),
                    ReportCell.Two(d.Mean), ReportCell.Percent(d.PassRate), d.OutcomeSummary
                ]), [2f, 1.8f, 0.6f, 1f, 0.9f, 0.8f, 0.8f, 2f])
            .Build();

    /// <summary>"Teknoloji Fakültesi" → "TF" (dosya adı için).</summary>
    public static string Initials(string name) =>
        string.Concat(name.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Select(w => ReportDocument.Ascii(w[..1]).ToUpperInvariant()));
}
