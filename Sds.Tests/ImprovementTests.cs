using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Görev 28: madde ayırt edicilik (üst/alt %27) — saf hesap.</summary>
public class ItemDiscriminationTests
{
    private static IReadOnlyDictionary<int, QuestionPoints> Student(params (int Q, decimal Earned)[] points) =>
        points.ToDictionary(p => p.Q, p => new QuestionPoints(p.Earned, 1));

    [Fact]
    public void Upper_minus_lower_group_success()
    {
        // 10 öğrenci → grup 3 (round 2,7). S1: üst grup hepsi doğru, alt grup hepsi yanlış → D = 1; S2 tersi → D = −1
        var students = Enumerable.Range(0, 10)
            .Select(i => Student((1, i < 5 ? 1 : 0), (2, i < 5 ? 0 : 1), (3, 1), (4, i < 5 ? 1 : 0), (5, i < 5 ? 1 : 0)))
            .ToList();
        var d = ItemDiscrimination.Calculate(students, [1, 2, 3]);
        Assert.Equal(1m, d[1]);
        Assert.Equal(-1m, d[2]);
        Assert.Equal(0m, d[3]);   // herkes doğru: ayırt etmiyor
        Assert.Equal("Ters ayırt ediyor", ItemDiscrimination.Interpretation(d[2]));
    }

    [Fact]
    public void Not_enough_students_gives_no_value()
    {
        var students = Enumerable.Range(0, ItemDiscrimination.MinStudents - 1).Select(_ => Student((1, 1))).ToList();
        Assert.Empty(ItemDiscrimination.Calculate(students, [1]));
    }
}

/// <summary>Görev 28: demo öneri kuralları ve Kabul Kriteri 8 doğrulayıcısı (saf).</summary>
public class ImprovementRulesTests
{
    private static AiImprovementQuestion Question(int no, decimal rate, decimal? d, string correct, params (char O, decimal P)[] options) =>
        new(no, $"S{no}", false, false, rate, "Orta", d, correct,
            options.Select(o => new AiOptionShare(o.O, o.P, correct.Contains(o.O))).ToList(), 0, ["ÖÇ1"]);

    private static AiImprovementRequest Request(params AiImprovementQuestion[] questions) =>
        new("Test", "Çoktan Seçmeli", 40, 60, 60, 10, 80, 65, questions,
        [
            new AiImprovementOutcome("ÖÇ1", "Kavramları açıklar.", "Ölçüldü", 62.5m, 25, 40, questions.Select(q => q.QuestionNo).ToList()),
            new AiImprovementOutcome("ÖÇ2", "Karşılaştırır.", "Ölçüldü", 90m, 36, 40, [])
        ]);

    [Fact]
    public void Each_rule_produces_one_suggestion_with_evidence()
    {
        var request = Request(
            Question(1, 30m, 0.45m, "A", ('A', 30m), ('B', 35m), ('C', 20m), ('D', 10m), ('E', 5m)),   // düşük + çeldirici (doğrudan fazla)
            Question(2, 80m, -0.10m, "C", ('A', 5m), ('B', 5m), ('C', 80m), ('D', 5m), ('E', 5m)));    // negatif ayırt edicilik
        var items = DemoImprovementAdvisor.Suggest(request);

        Assert.Equal(
        [
            (ImprovementKind.CiktiDusuk, ImprovementPriority.Orta, (int?)null, "ÖÇ1"),
            (ImprovementKind.SoruDusuk, ImprovementPriority.Yuksek, 1, null),
            (ImprovementKind.Celdirici, ImprovementPriority.Yuksek, 1, null),
            (ImprovementKind.AyirtEdicilikDusuk, ImprovementPriority.Yuksek, 2, null)
        ], items.OrderBy(i => i.Kind).Select(i => (i.Kind, i.Priority, i.Evidence.QuestionNo, i.Evidence.OutcomeCode)));
        var outcome = items.Single(i => i.Kind == ImprovementKind.CiktiDusuk);
        // Görev 51-A: eşik sabit %70 değil, istekteki Notlandırma Kuralları eşiği (bu testte %65)
        Assert.Equal("ÖÇ1 başarı oranı %62,5 (25/40 öğrenci), başarı eşiği %65 altında. İlgili sorular: S1, S2.", outcome.Rationale);
        var distractor = items.Single(i => i.Kind == ImprovementKind.Celdirici);
        Assert.Equal(('B', 35m, 30m), (distractor.Evidence.Option!.Value, distractor.Evidence.OptionPercent!.Value, distractor.Evidence.CorrectPercent!.Value));
        Assert.Contains("-0,10", items.Single(i => i.Kind == ImprovementKind.AyirtEdicilikDusuk).Rationale);
        // Hepsi kendi isteğiyle tutarlı (Kabul Kriteri 8)
        Assert.All(items, i => Assert.Empty(ImprovementVerifier.Verify(i, request)));
        // Belirlenimci
        Assert.Equal(items.Select(i => i.Text), DemoImprovementAdvisor.Suggest(request).Select(i => i.Text));
    }

    [Fact]
    public void Verifier_rejects_numbers_that_do_not_match_the_analysis()
    {
        var request = Request(Question(1, 30m, 0.45m, "A", ('A', 30m), ('B', 35m), ('C', 20m), ('D', 10m), ('E', 5m)));
        var good = DemoImprovementAdvisor.Suggest(request).First(i => i.Kind == ImprovementKind.SoruDusuk);

        // Kanıttaki oran analizden farklı
        Assert.NotEmpty(ImprovementVerifier.Verify(good with { Evidence = good.Evidence with { QuestionRate = 25m } }, request));
        // Metinde kanıtta olmayan bir yüzde / soru / çıktı
        Assert.Contains(ImprovementVerifier.Verify(good with { Rationale = "S1 başarısı %28 idi." }, request), e => e.Contains("%28"));
        Assert.Contains(ImprovementVerifier.Verify(good with { Text = "S3 sorusunu tekrar edin." }, request), e => e.Contains("S3"));
        Assert.Contains(ImprovementVerifier.Verify(good with { Text = "ÖÇ2 konusunu tekrar edin." }, request), e => e.Contains("ÖÇ2"));
        // İddia sayıyla tutmuyor: başarısı eşiğin üstündeki çıktı için "düşük" önerisi
        var high = new AiImprovementItem(ImprovementKind.CiktiDusuk, ImprovementPriority.Orta, "ÖÇ2 için süre ayırın.", "ÖÇ2 başarı %90.",
            new ImprovementEvidence { OutcomeCode = "ÖÇ2", OutcomeRate = 90m, Threshold = 70m });
        Assert.NotEmpty(ImprovementVerifier.Verify(high, request));
        // Görev 51-A: eşik Notlandırma Kuralları'ndakinden (%65) farklıysa (eski sabit %70) öneri reddedilir
        var oldTarget = DemoImprovementAdvisor.Suggest(request).Single(i => i.Kind == ImprovementKind.CiktiDusuk);
        Assert.Empty(ImprovementVerifier.Verify(oldTarget, request));
        Assert.Contains(ImprovementVerifier.Verify(oldTarget with { Evidence = oldTarget.Evidence with { Threshold = 70m } }, request),
            e => e.Contains("Notlandırma Kuralları"));
    }

    [Fact]
    public void Fingerprint_changes_only_with_numbers()
    {
        var request = Request(Question(1, 30m, 0.45m, "A", ('A', 30m), ('B', 35m), ('C', 20m), ('D', 10m), ('E', 5m)));
        var masked = request with { Outcomes = request.Outcomes.Select(o => o with { Text = "[AD SOYAD]" }).ToList() };
        Assert.Equal(ImprovementRules.Fingerprint(request), ImprovementRules.Fingerprint(masked));
        Assert.NotEqual(ImprovementRules.Fingerprint(request), ImprovementRules.Fingerprint(request with { Mean = 61 }));
    }
}

/// <summary>
/// Görev 28-A: iyileştirme önerisi akışı (Yönerge §4, Kabul Kriteri 8) — demo Ara Sınav (optik-ornek.txt, 2025-2026 Bahar Bulut Bilişim ile aynı).
/// Önerideki her sayı Sınav Başarı Analiz Raporu'ndaki ile aynı; öğrenci verisi gitmez; onaysız kesinleşmez; veri değişince "Güncel değil".
/// </summary>
public sealed class ImprovementServiceTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;
    private readonly AcademicTerm _term;
    private readonly AcademicTerm _nextTerm;
    private readonly int _courseId;
    private readonly int _ownerId;
    private readonly int _otherId;
    private readonly int _headId;

    static ImprovementServiceTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public ImprovementServiceTests()
    {
        _connection.Open();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));
        services.AddScoped<CourseService>();
        services.AddScoped<IExamService, ExamService>();
        services.AddScoped<IOptikParser, OptikParser>();
        services.AddScoped<IClassListReader, ClassListReader>();
        services.AddScoped<IExamFileService, ExamFileService>();
        services.AddScoped<IAnswerKeyService, AnswerKeyService>();
        services.AddScoped<IScoringService, ScoringService>();
        services.AddScoped<IMatchingService, MatchingService>();
        services.AddScoped<ILearningOutcomeService, LearningOutcomeService>();
        services.AddScoped<IStatisticsService, StatisticsService>();
        services.AddScoped<IQuestionAnalysisService, QuestionAnalysisService>();
        services.AddScoped<IExamReportService, ExamReportService>();
        services.AddScoped<IGradeHistoryService, GradeHistoryService>();
        services.AddScoped<IGradeAdjustmentService, GradeAdjustmentService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<TermService>();
        services.AddScoped<AnonymizationService>();
        services.AddScoped<AiRequestLogService>();
        services.AddSingleton<SpyAiService>();
        services.AddSingleton<IAiService>(sp => sp.GetRequiredService<SpyAiService>());
        services.AddScoped<IImprovementService, ImprovementService>();
        services.AddScoped<ExamEvaluationService>();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _db.Database.EnsureCreated();

        _term = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar, IsActive = true };
        _nextTerm = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz };
        var owner = new User { Email = "a@test", FullName = "Dr. Öğr. Üyesi Şükrü Aydoğan", FirstName = "Şükrü", LastName = "Aydoğan", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var other = new User { Email = "b@test", FullName = "Başka", EmployeeNumber = "2", Role = Role, PasswordHash = "x" };
        var head = new User { Email = "c@test", FullName = "Başkan", EmployeeNumber = "3", Role = UserRole.BolumBaskani, PasswordHash = "x" };
        var dept = TestDepartments.New();
        head.Department = dept;
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = _term, EducationType = EducationType.Normal, ClassLevel = 4, Department = dept };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        _db.AddRange(_nextTerm, owner, other, head, course);
        _db.GradingRules.Add(GradingRuleService.CreateRule(_term, GradeRules.Default));
        _db.OptikFormSettings.Add(OptikTemplateStore.FacultyLayout());   // Faz 4: örnek dosyalar Fakülte Formu düzeninde
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, dept, head);
        (_courseId, _ownerId, _otherId, _headId) = (course.Id, owner.Id, other.Id, head.Id);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
        _connection.Dispose();
    }

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();
    private IImprovementService Service => Get<IImprovementService>();

    private async Task<int> SeedVizeAsync() =>
        await DemoPastTermSeeder.CreateCompletedVizeAsync(_scope.ServiceProvider, _courseId, _ownerId,
            TestSamples.DemoDir);

    private async Task<int> GenerateAsync()
    {
        var examId = await SeedVizeAsync();
        Assert.True((await Service.GenerateAsync(examId, _ownerId, Role)).Ok);
        return examId;
    }

    [Fact]
    public async Task Demo_suggestions_for_the_midterm_match_the_report_numbers()
    {
        var examId = await GenerateAsync();
        var state = await Service.GetStateAsync(examId, _ownerId, Role);
        var report = await Get<IExamReportService>().GetReportAsync(examId, _ownerId, Role);

        // Beklenen demo listesi (README / CLAUDE.md'de raporlanan)
        Assert.Equal(
        [
            (ImprovementPriority.Yuksek, ImprovementKind.AyirtEdicilikDusuk, (int?)2),
            (ImprovementPriority.Yuksek, ImprovementKind.AyirtEdicilikDusuk, 13),
            (ImprovementPriority.Yuksek, ImprovementKind.AyirtEdicilikDusuk, 19),
            (ImprovementPriority.Orta, ImprovementKind.SoruDusuk, 2),
            (ImprovementPriority.Orta, ImprovementKind.Celdirici, 9),
            (ImprovementPriority.Orta, ImprovementKind.AyirtEdicilikDusuk, 9),
            (ImprovementPriority.Orta, ImprovementKind.AyirtEdicilikDusuk, 21),
            (ImprovementPriority.Orta, ImprovementKind.AyirtEdicilikDusuk, 24)
        ], state.Rows.Select(r => (r.Priority, r.Kind, r.Evidence.QuestionNo)));
        Assert.All(state.Rows, r => Assert.Equal(ImprovementSuggestionStatus.Bekliyor, r.Status));
        Assert.False(state.IsStale);
        Assert.Equal("demo-iyilestirme 1.0", state.Model);

        // Kabul Kriteri 8: her sayı ekrandaki Soru Bazlı Başarı / Şık Dağılımı / Ayırt Edicilik ile birebir aynı
        foreach (var row in state.Rows)
        {
            var q = report.Questions.Single(x => x.QuestionNo == row.Evidence.QuestionNo);
            if (row.Evidence.QuestionRate is decimal rate)
                Assert.Equal(q.Rate, rate);
            if (row.Evidence.Discrimination is decimal d)
                Assert.Equal(q.Discrimination, d);
            if (row.Evidence.Option is char option)
                Assert.Equal(report.Options.Single(o => o.QuestionNo == q.QuestionNo).Options.Single(o => o.Option == option).Percent, row.Evidence.OptionPercent);
        }
        var low = state.Rows.Single(r => r.Kind == ImprovementKind.SoruDusuk);
        Assert.Equal(47.4m, low.Evidence.QuestionRate);
        Assert.Equal("S2 başarısı %47,4, %50 eşiğinin altında.", low.Rationale);
        Assert.Equal("S2 sorusunun konusunu (ÖÇ1) derste tekrar edin ve örnek soru çözümü gösterin.", low.AiText);
        var distractor = state.Rows.Single(r => r.Kind == ImprovementKind.Celdirici);
        Assert.Equal(('B', 23.7m, "D", 60.5m), (distractor.Evidence.Option!.Value, distractor.Evidence.OptionPercent!.Value,
            distractor.Evidence.CorrectAnswers, distractor.Evidence.CorrectPercent!.Value));
        Assert.Equal(-0.2m, state.Rows.Single(r => r.Evidence.QuestionNo == 13).Evidence.Discrimination);

        // Mevcut değerler değişmez (Görev 28 madde 12): ortalama 62,74; ÖÇ %86,8 / %84,2 / %86,8
        Assert.Equal(62.74m, report.Statistics.Mean);
        Assert.Equal([86.8m, 84.2m, 86.8m], report.Outcomes.Select(o => o.Rate!.Value));
    }

    [Fact]
    public async Task Only_aggregate_statistics_are_sent_no_student_data()
    {
        var examId = await SeedVizeAsync();
        var preview = await Service.PreviewAsync(examId, _ownerId, Role);
        Assert.True(preview.Ok);
        Assert.False(await _db.ImprovementSuggestions.AnyAsync());   // önizleme gönderim/kayıt yapmaz
        Assert.False(await _db.AiRequestLogs.AnyAsync());

        Assert.True((await Service.GenerateAsync(examId, _ownerId, Role)).Ok);
        var request = Get<SpyAiService>().LastRequest!;
        var sent = ImprovementRules.Describe(request) + string.Join("|", request.Outcomes.Select(o => o.Text)) + request.ExamName;
        foreach (var name in SeedData.StudentNames)
            Assert.DoesNotContain(name, sent);
        Assert.DoesNotContain("23301", sent);
        Assert.DoesNotContain("23301", preview.MaskedText);
        Assert.Equal(38, request.Participants);

        var log = await _db.AiRequestLogs.SingleAsync();
        Assert.Equal((AiPurposes.Improvement, "demo-iyilestirme", "1.0", true, AiRequestStatus.Basarili),
            (log.Purpose, log.ModelName, log.ModelVersion, log.Anonymized, log.Status));
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == AuditAction.ImprovementSuggested));
    }

    [Fact]
    public async Task Inconsistent_suggestion_is_rejected_and_logged()
    {
        var examId = await SeedVizeAsync();
        Get<SpyAiService>().Tamper = items =>
        [
            .. items,
            // Gerçek oran %47,4; sağlayıcı %30 diyor → kaydedilmez
            new AiImprovementItem(ImprovementKind.SoruDusuk, ImprovementPriority.Yuksek, "S2 sorusunu tekrar edin.", "S2 başarısı %30, %40 eşiğinin altında.",
                new ImprovementEvidence { QuestionNo = 2, QuestionLabel = "S2", QuestionRate = 30m, Threshold = 40m })
        ];
        var result = await Service.GenerateAsync(examId, _ownerId, Role);
        Assert.True(result.Ok);
        Assert.Contains("1 öneri", Assert.Single(result.Warnings));
        Assert.Equal(8, await _db.ImprovementSuggestions.CountAsync());
        Assert.DoesNotContain(await _db.ImprovementSuggestions.Select(s => s.Rationale).ToListAsync(), r => r.Contains("%30"));
        var audit = await _db.AuditLogs.SingleAsync(a => a.Action == AuditAction.ImprovementSuggested);
        Assert.Contains("analizle tutarsız", audit.Description);
        Assert.Contains("%30 ≠ analiz %47,4", audit.Description);
    }

    [Fact]
    public async Task Decisions_are_recorded_and_grades_never_change()
    {
        var examId = await GenerateAsync();
        var before = await _db.ExamScores.AsNoTracking().Where(s => s.ExamId == examId).OrderBy(s => s.StudentNumber).Select(s => s.RawScore).ToListAsync();
        var rows = (await Service.GetStateAsync(examId, _ownerId, Role)).Rows;

        Assert.True((await Service.DecideAsync(examId, rows[0].Id, ImprovementDecisionKind.Accept, null, _ownerId, Role)).Ok);
        Assert.True((await Service.DecideAsync(examId, rows[3].Id, ImprovementDecisionKind.Edit, "S2 için ek ders saati planlayın.", _ownerId, Role)).Ok);
        Assert.True((await Service.DecideAsync(examId, rows[4].Id, ImprovementDecisionKind.Reject, null, _ownerId, Role)).Ok);
        Assert.False((await Service.DecideAsync(examId, rows[0].Id, ImprovementDecisionKind.Reject, null, _ownerId, Role)).Ok);   // zaten karar verildi
        Assert.False((await Service.DecideAsync(examId, rows[1].Id, ImprovementDecisionKind.Edit, "  ", _ownerId, Role)).Ok);

        var after = (await Service.GetStateAsync(examId, _ownerId, Role)).Rows;
        Assert.Equal((ImprovementSuggestionStatus.Kabul, "Yapay zekâ"), (after[0].Status, after[0].SourceLabel));
        Assert.Equal(ImprovementSuggestionStatus.Duzenlendi, after[3].Status);
        Assert.Equal("S2 için ek ders saati planlayın.", after[3].FinalText);
        Assert.Equal(rows[3].AiText, after[3].AiText);   // AI metni korunur (AI → Öğretim elemanı)
        Assert.Equal("Dr. Öğr. Üyesi Şükrü Aydoğan", after[3].DecidedByName);
        Assert.Equal(ImprovementSuggestionStatus.Reddedildi, after[4].Status);
        Assert.Equal(3, await _db.AuditLogs.CountAsync(a => a.Action == AuditAction.ImprovementDecided));
        Assert.Contains("AI: \"S2 sorusunun", (await _db.AuditLogs.Where(a => a.Action == AuditAction.ImprovementDecided).Select(a => a.Description).ToListAsync())[1]);

        // Yapay zekâ notları değiştirmez
        Assert.Equal(before, await _db.ExamScores.AsNoTracking().Where(s => s.ExamId == examId).OrderBy(s => s.StudentNumber).Select(s => s.RawScore).ToListAsync());
        Assert.False(await _db.GradeChangeLogs.AnyAsync());
    }

    [Fact]
    public async Task Grade_correction_marks_suggestions_out_of_date()
    {
        var examId = await GenerateAsync();
        var row = (await Service.GetStateAsync(examId, _ownerId, Role)).Rows[0];

        // Not düzeltmesi (bonus, gerekçeli) → ortalama değişir → öneriler güncel değil
        Assert.True((await Get<IGradeAdjustmentService>().AddBonusAsync(examId, 5, ["233011001"], _ownerId, Role, "İtiraz sonucu bonus")).Ok);
        var state = await Service.GetStateAsync(examId, _ownerId, Role);
        Assert.True(state.IsStale);
        var accept = await Service.DecideAsync(examId, row.Id, ImprovementDecisionKind.Accept, null, _ownerId, Role);
        Assert.Equal(ImprovementService.StaleMessage, Assert.Single(accept.Errors));
        // Reddetmek her zaman mümkün; yeniden üretince güncel olur
        Assert.True((await Service.DecideAsync(examId, row.Id, ImprovementDecisionKind.Reject, null, _ownerId, Role)).Ok);
        Assert.True((await Service.GenerateAsync(examId, _ownerId, Role)).Ok);
        Assert.False((await Service.GetStateAsync(examId, _ownerId, Role)).IsStale);
    }

    [Fact]
    public async Task Only_instructors_in_open_term_can_generate_and_decide()
    {
        var examId = await GenerateAsync();
        var row = (await Service.GetStateAsync(examId, _ownerId, Role)).Rows[0];

        Assert.Equal(ExamFileStatus.Forbidden, (await Service.GetStateAsync(examId, _otherId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await Service.GenerateAsync(examId, _otherId, Role)).Status);
        // Bölüm başkanı (eğitmen değil) görür, karar veremez
        var headState = await Service.GetStateAsync(examId, _headId, UserRole.BolumBaskani);
        Assert.True(headState.Ok);
        Assert.False(headState.CanEdit);
        Assert.Equal(ExamFileStatus.Forbidden, (await Service.DecideAsync(examId, row.Id, ImprovementDecisionKind.Accept, null, _headId, UserRole.BolumBaskani)).Status);

        // Dönem kapanınca salt okunur
        await Get<TermService>().SetActiveAsync(_nextTerm.Id, UserRole.Admin);
        _db.ChangeTracker.Clear();
        var closed = await Service.GetStateAsync(examId, _ownerId, Role);
        Assert.False(closed.CanEdit);
        Assert.Equal(TermClosedText.Message, closed.ReadOnlyReason);
        Assert.Equal(ExamFileStatus.Forbidden, (await Service.GenerateAsync(examId, _ownerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await Service.DecideAsync(examId, row.Id, ImprovementDecisionKind.Accept, null, _ownerId, Role)).Status);
    }

    // ---------- Görev 28-B: Sınavın Değerlendirmesi ----------

    [Fact]
    public async Task Evaluation_draft_from_accepted_suggestions_and_save()
    {
        var examId = await GenerateAsync();
        var evaluations = Get<ExamEvaluationService>();
        Assert.Equal(ExamEvaluationService.NoAcceptedMessage, Assert.Single((await evaluations.BuildDraftAsync(examId, _ownerId, Role)).Errors));

        var rows = (await Service.GetStateAsync(examId, _ownerId, Role)).Rows;
        await Service.DecideAsync(examId, rows[3].Id, ImprovementDecisionKind.Accept, null, _ownerId, Role);
        await Service.DecideAsync(examId, rows[4].Id, ImprovementDecisionKind.Edit, "S9 B şıkkını yeniden yazın.", _ownerId, Role);
        await Service.DecideAsync(examId, rows[5].Id, ImprovementDecisionKind.Reject, null, _ownerId, Role);

        var draft = await evaluations.BuildDraftAsync(examId, _ownerId, Role);
        Assert.Equal(
            "Ara Sınav (2025-2026 Bahar) değerlendirmesi: 38 öğrenci sınava girdi; ortalama 62,74, başarı oranı (≥ 50) %92,1. " +
            "Öğrenme çıktıları: ÖÇ1 %86,8, ÖÇ2 %84,2, ÖÇ3 %86,8.\n\nKararlaştırılan iyileştirmeler:\n" +
            "- S2 sorusunun konusunu (ÖÇ1) derste tekrar edin ve örnek soru çözümü gösterin.\n" +
            "- S9 B şıkkını yeniden yazın.", draft.Text);
        Assert.Null((await evaluations.GetAsync(examId, _ownerId, Role)).Text);   // taslak kaydedilmez

        Assert.False((await evaluations.SaveAsync(examId, "   ", _ownerId, Role)).Ok);
        Assert.True((await evaluations.SaveAsync(examId, draft.Text + "\nEk not.", _ownerId, Role)).Ok);
        var saved = await evaluations.GetAsync(examId, _ownerId, Role);
        Assert.EndsWith("Ek not.", saved.Text);
        Assert.Equal("Dr. Öğr. Üyesi Şükrü Aydoğan", saved.UpdatedByName);
        Assert.NotNull(saved.UpdatedAt);
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == AuditAction.ExamEvaluationSaved && a.TargetId == examId));

        // Bölüm başkanı görür, yazamaz; başka hoca göremez
        var head = await evaluations.GetAsync(examId, _headId, UserRole.BolumBaskani);
        Assert.Equal((true, false), (head.Ok, head.CanEdit));
        Assert.Equal(ExamFileStatus.Forbidden, (await evaluations.SaveAsync(examId, "x x x", _headId, UserRole.BolumBaskani)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await evaluations.GetAsync(examId, _otherId, Role)).Status);

        // Kapalı dönemde salt okunur
        await Get<TermService>().SetActiveAsync(_nextTerm.Id, UserRole.Admin);
        _db.ChangeTracker.Clear();
        var closed = await evaluations.GetAsync(examId, _ownerId, Role);
        Assert.Equal((false, TermClosedText.Message), (closed.CanEdit, closed.ReadOnlyReason));
        Assert.EndsWith("Ek not.", closed.Text);
        Assert.Equal(TermClosedText.Message, Assert.Single((await evaluations.SaveAsync(examId, "Yeni metin", _ownerId, Role)).Errors));
    }

    /// <summary>Demo sağlayıcıyı sarar: son isteği saklar; Tamper ile sonuç değiştirilebilir.</summary>
    private sealed class SpyAiService : IAiService
    {
        public AiImprovementRequest? LastRequest { get; private set; }
        public Func<IReadOnlyList<AiImprovementItem>, IReadOnlyList<AiImprovementItem>>? Tamper { get; set; }
        public string ProviderName => "Demo";

        public Task<AiAnswerKeyResult> ParseAnswerKeyAsync(AiAnswerKeyRequest request, CancellationToken cancellationToken = default) =>
            new DemoAiService().ParseAnswerKeyAsync(request, cancellationToken);

        public Task<AiOutcomeResult> SuggestOutcomesAsync(AiOutcomeRequest request, CancellationToken cancellationToken = default) =>
            new DemoAiService().SuggestOutcomesAsync(request, cancellationToken);

        public async Task<AiImprovementResult> SuggestImprovementsAsync(AiImprovementRequest request, CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            var result = await new DemoAiService().SuggestImprovementsAsync(request, cancellationToken);
            return Tamper is null ? result : result with { Items = Tamper(result.Items) };
        }
    }
}
