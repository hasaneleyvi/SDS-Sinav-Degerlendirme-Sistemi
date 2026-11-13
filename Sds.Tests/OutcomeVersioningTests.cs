using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 24-B: öğrenme çıktısı sürümleme. Kabul kriteri 3 ("Bologna değişiklikleri eski kayıtları bozmaz") ve 7 ("arşivdeki dönemler
/// yeni ayarlardan etkilenmez"). Demo ile aynı: 2025-2026 Bahar Bulut Bilişim (kapalı; ÖÇ1 %88,2 · ÖÇ2 %88,2 · ÖÇ3 %86,8) ve aktif
/// dönemde aynı dosyalarla tamamlanmış Bulut Bilişim; Bologna güncellemesi (bologna-2026-guz-guncel.json: ÖÇ3 metni değişti, ÖÇ4 eklendi).
/// </summary>
public sealed class OutcomeVersioningTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private const string Updated = "bologna-2026-guz-guncel.json";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;
    private readonly AcademicTerm _pastTerm;
    private readonly AcademicTerm _activeTerm;
    private readonly int _pastCourseId;
    private readonly int _courseId;
    private readonly int _ownerId;
    private readonly int _headId;

    public OutcomeVersioningTests()
    {
        _connection.Open();
        var services = new ServiceCollection();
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
        services.AddScoped<IGradeAdjustmentService, GradeAdjustmentService>();
        services.AddScoped<IStatisticsService, StatisticsService>();
        services.AddScoped<IQuestionAnalysisService, QuestionAnalysisService>();
        services.AddScoped<IExamReportService, ExamReportService>();
        services.AddScoped<TermService>();
        services.AddScoped<GradingRuleService>();
        services.AddScoped<TermEvaluationService>();
        services.AddScoped<AssessmentPlanService>();
        services.AddScoped<TermAnalysisService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddSingleton<IBolognaService>(new DemoBolognaService(Path.Combine(AppContext.BaseDirectory, "SampleFiles", "Bologna")));
        services.AddScoped<BolognaImportService>();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _db.Database.EnsureCreated();

        _pastTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar };
        _activeTerm = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var dept = TestDepartments.New();
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role, PasswordHash = "x", Department = dept };
        var head = new User { Email = "h@test", FullName = "Başkan", EmployeeNumber = "2", Role = UserRole.BolumBaskani, PasswordHash = "x", Department = dept };
        Course NewCourse(AcademicTerm term)
        {
            var c = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 4, Department = dept };
            c.CourseInstructors.Add(new CourseInstructor { Course = c, User = owner });
            return c;
        }
        var past = NewCourse(_pastTerm);
        var current = NewCourse(_activeTerm);
        _db.AddRange(owner, head, past, current);
        foreach (var t in new[] { _pastTerm, _activeTerm })
            _db.GradingRules.Add(GradingRuleService.CreateRule(t, GradeRules.Default));
        _db.OptikFormSettings.Add(new OptikFormSetting
        {
            StudentNoStart = 0, StudentNoLength = 9, ExamTypeStart = 9,
            NameStart = 10, NameLength = 30, AnswersStart = 40, AnswersLength = 26, BookletInFirstChar = true
        });
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, dept, head);
        (_pastCourseId, _courseId, _ownerId, _headId) = (past.Id, current.Id, owner.Id, head.Id);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
        _connection.Dispose();
    }

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    private static string SampleDir => Path.Combine(AppContext.BaseDirectory, "SampleFiles");

    private async Task ActivateAsync(AcademicTerm term)
    {
        await Get<TermService>().SetActiveAsync(term.Id, UserRole.Admin);
        _db.ChangeTracker.Clear();
    }

    /// <summary>2025-2026 Bahar (kapalı) ve aktif dönem: ikisinde de demo dosyalarıyla tamamlanmış Ara Sınav + Final.</summary>
    private async Task SeedAsync()
    {
        var sp = _scope.ServiceProvider;
        await ActivateAsync(_pastTerm);
        await DemoPastTermSeeder.CreateCompletedVizeAsync(sp, _pastCourseId, _ownerId, SampleDir);
        await DemoPastTermSeeder.CreateCompletedFinalAsync(sp, _pastCourseId, _ownerId, SampleDir);
        await ActivateAsync(_activeTerm);
        await DemoPastTermSeeder.CreateCompletedVizeAsync(sp, _courseId, _ownerId, SampleDir);
        await DemoPastTermSeeder.CreateCompletedFinalAsync(sp, _courseId, _ownerId, SampleDir);
        _db.ChangeTracker.Clear();
    }

    /// <summary>Bologna güncel dosyasındaki tüm değişiklikler bölüm başkanınca uygulanır.</summary>
    private async Task<BolognaApplyResult> ApplyUpdatedBolognaAsync()
    {
        var import = Get<BolognaImportService>();
        var comparison = await import.CompareAsync(null, Updated, _headId, UserRole.BolumBaskani);
        var keys = comparison.Changes.Where(c => c.CourseId == _courseId).Select(c => c.Key).ToList();
        var result = await import.ApplyAsync(Updated, keys, _headId, UserRole.BolumBaskani);
        _db.ChangeTracker.Clear();
        return result;
    }

    private static List<string> Rates(TermAnalysis report) =>
        report.Outcomes.Select(o => $"{o.Label}|{o.Text}|{o.Successful}/{o.Total}|{o.Rate}|{string.Join(",", o.MeasuredIn)}").ToList();

    private async Task<List<string>> ExamOutcomeSnapshotAsync(int courseId)
    {
        var result = new List<string>();
        var outcomes = Get<ILearningOutcomeService>();
        foreach (var examId in await _db.Exams.Where(e => e.CourseId == courseId).OrderBy(e => e.Id).Select(e => e.Id).ToListAsync())
        {
            foreach (var o in (await outcomes.GetOutcomeSuccessAsync(examId, _ownerId, Role))!.Where(o => o.QuestionNos.Count > 0))
                result.Add($"{examId}|{o.OutcomeId}|{o.Text}|{string.Join(",", o.QuestionNos)}|{o.SuccessfulCount}/{o.StudentCount}|{o.Rate}");
            foreach (var o in (await Get<IExamReportService>().GetReportAsync(examId, _ownerId, Role)).Outcomes)
                result.Add($"rapor {examId}|{o.Text}|{o.SuccessfulCount}/{o.StudentCount}|{o.Rate}");
        }
        return result;
    }

    // ---------- Kabul kriteri 3 ve 7 ----------

    [Fact]
    public async Task Closed_term_results_are_identical_before_and_after_bologna_update()
    {
        await SeedAsync();
        var analysis = Get<TermAnalysisService>();
        var before = await analysis.GetAnalysisAsync(_pastCourseId, _ownerId, Role);
        Assert.Equal([88.2m, 88.2m, 86.8m], before.Outcomes.Select(o => o.Rate!.Value));   // demo değerleri (CLAUDE.md)
        var examsBefore = await ExamOutcomeSnapshotAsync(_pastCourseId);
        var evaluationBefore = (await Get<TermEvaluationService>().GetEvaluationAsync(_pastCourseId, _ownerId, Role)).ClassAverage;

        Assert.True((await ApplyUpdatedBolognaAsync()).Ok);

        var after = await analysis.GetAnalysisAsync(_pastCourseId, _ownerId, Role);
        Assert.Equal(Rates(before), Rates(after));
        Assert.Equal([88.2m, 88.2m, 86.8m], after.Outcomes.Select(o => o.Rate!.Value));
        Assert.Equal(examsBefore, await ExamOutcomeSnapshotAsync(_pastCourseId));
        Assert.Equal(63.20m, (await Get<TermEvaluationService>().GetEvaluationAsync(_pastCourseId, _ownerId, Role)).ClassAverage);
        Assert.Equal(evaluationBefore, after.Summary.Mean);
    }

    [Fact]
    public async Task Completed_exam_in_active_term_keeps_old_version_and_same_numbers()
    {
        await SeedAsync();
        var analysis = Get<TermAnalysisService>();
        var before = await analysis.GetAnalysisAsync(_courseId, _ownerId, Role);
        Assert.Equal(["ÖÇ1", "ÖÇ2", "ÖÇ3"], before.Outcomes.Select(o => o.Label));
        Assert.Equal([88.2m, 88.2m, 86.8m], before.Outcomes.Select(o => o.Rate!.Value));   // aynı dosyalar → Bahar ile aynı
        var examsBefore = await ExamOutcomeSnapshotAsync(_courseId);
        var oldOutcome3 = await _db.LearningOutcomes.AsNoTracking().SingleAsync(o => o.CourseId == _courseId && o.Code == "ÖÇ3");

        var applied = await ApplyUpdatedBolognaAsync();
        Assert.Equal((1, 1, 1), (applied.OutcomesChanged, applied.OutcomesAdded, applied.CoursesUpdated));

        // Eski kayıt değişmedi, emekli edildi; aynı kodla sürüm 2 oluştu
        var versions = await _db.LearningOutcomes.AsNoTracking().Where(o => o.CourseId == _courseId && o.Code == "ÖÇ3").OrderBy(o => o.Version).ToListAsync();
        Assert.Equal(2, versions.Count);
        Assert.Equal((oldOutcome3.Id, oldOutcome3.Text, 1), (versions[0].Id, versions[0].Text, versions[0].Version));
        Assert.NotNull(versions[0].RetiredAt);
        Assert.Equal((2, OutcomeSource.Bologna), (versions[1].Version, versions[1].Source));
        Assert.Null(versions[1].RetiredAt);
        // Tamamlanmış sınavların bağlantıları eski sürümde
        Assert.False(await _db.OutcomeQuestions.AnyAsync(q => q.LearningOutcomeId == versions[1].Id));
        Assert.True(await _db.OutcomeQuestions.AnyAsync(q => q.LearningOutcomeId == oldOutcome3.Id));

        // Sınav bazında sonuçlar (başarı, analiz raporu) aynen aynı
        Assert.Equal(examsBefore, await ExamOutcomeSnapshotAsync(_courseId));

        // Dönem Analiz Raporu: ÖÇ1–ÖÇ3 (eski sürüm) aynı sayılar; yeni tanımlar henüz ölçülmedi
        var after = await analysis.GetAnalysisAsync(_courseId, _ownerId, Role);
        Assert.Equal(["ÖÇ1", "ÖÇ2", "ÖÇ3 (s1)", "ÖÇ3 (s2)", "ÖÇ4"], after.Outcomes.Select(o => o.Label));
        Assert.Equal(Rates(before).Take(2), Rates(after).Take(2));
        var old = after.Outcomes[2];
        Assert.True(old.Retired);
        Assert.Equal((before.Outcomes[2].Successful, before.Outcomes[2].Total, 86.8m), (old.Successful, old.Total, old.Rate!.Value));
        Assert.Equal(DemoPastTermSeeder.OutcomeTexts[2], old.Text);
        Assert.False(after.Outcomes[3].Measured);
        Assert.False(after.Outcomes[4].Measured);
        Assert.Equal(before.Summary, after.Summary);
    }

    [Fact]
    public async Task Draft_exam_links_move_to_new_version_and_removed_outcome_links_are_reported()
    {
        await SeedAsync();
        // Taslak Kısa Sınav (doğrudan veri): ÖÇ2 → S1, ÖÇ3 → S2
        var draft = new Exam { CourseId = _courseId, ExamType = ExamType.KisaSinav, Sequence = 1, Format = ExamFormat.AcikUcLu, Status = ExamStatus.Taslak, QuestionCount = 2 };
        _db.Exams.Add(draft);
        await _db.SaveChangesAsync();
        var current = await _db.LearningOutcomes.Where(o => o.CourseId == _courseId).ToDictionaryAsync(o => o.Code, o => o.Id);
        _db.OutcomeQuestions.AddRange(
            new OutcomeQuestion { ExamId = draft.Id, LearningOutcomeId = current["ÖÇ2"], QuestionNo = 1 },
            new OutcomeQuestion { ExamId = draft.Id, LearningOutcomeId = current["ÖÇ3"], QuestionNo = 2 });
        await _db.SaveChangesAsync();
        var completedLinksBefore = await _db.OutcomeQuestions.Where(q => q.ExamId != draft.Id).OrderBy(q => q.Id)
            .Select(q => $"{q.ExamId}|{q.LearningOutcomeId}|{q.QuestionNo}").ToListAsync();
        _db.ChangeTracker.Clear();

        // Bologna: ÖÇ3 metni değişir → taslak bağlantı yeni sürüme taşınır
        Assert.True((await ApplyUpdatedBolognaAsync()).Ok);
        var v2 = await _db.LearningOutcomes.SingleAsync(o => o.CourseId == _courseId && o.Code == "ÖÇ3" && o.RetiredAt == null);
        Assert.Equal(v2.Id, (await _db.OutcomeQuestions.SingleAsync(q => q.ExamId == draft.Id && q.QuestionNo == 2)).LearningOutcomeId);

        // Elle: ÖÇ2 kaldırılır → taslaktaki bağlantısı kaldırılır ve bildirilir; tamamlanmış sınavlarınki kalır
        var removal = await Get<ILearningOutcomeService>().DeleteOutcomeAsync(current["ÖÇ2"], _ownerId, Role);
        Assert.True(removal.Ok);
        var note = Assert.Single(removal.Notes);
        Assert.Contains("Kısa Sınav 1 (taslak)", note);
        Assert.Contains("ÖÇ2", note);
        Assert.False(await _db.OutcomeQuestions.AnyAsync(q => q.ExamId == draft.Id && q.QuestionNo == 1));
        Assert.Equal(completedLinksBefore, await _db.OutcomeQuestions.Where(q => q.ExamId != draft.Id).OrderBy(q => q.Id)
            .Select(q => $"{q.ExamId}|{q.LearningOutcomeId}|{q.QuestionNo}").ToListAsync());
        Assert.NotNull((await _db.LearningOutcomes.AsNoTracking().SingleAsync(o => o.Id == current["ÖÇ2"])).RetiredAt);
    }

    [Fact]
    public async Task Manual_edit_in_step5_follows_the_same_rule()
    {
        await SeedAsync();
        var service = Get<ILearningOutcomeService>();
        var vize = await _db.Exams.Where(e => e.CourseId == _courseId && e.ExamType == ExamType.Vize).Select(e => e.Id).SingleAsync();
        var before = await ExamOutcomeSnapshotAsync(_courseId);
        var outcome1 = (await service.GetOutcomesAsync(_courseId, _ownerId, Role)).Outcomes.First();

        var result = await service.UpdateOutcomeAsync(outcome1.Id, "Bulut hizmet modellerini açıklar.", _ownerId, Role);
        Assert.True(result.Ok);
        _db.ChangeTracker.Clear();

        Assert.Equal(before, await ExamOutcomeSnapshotAsync(_courseId));
        // Tamamlanmış sınavın matrisinde eski sürüm (bağlı) + yeni sürüm (bağlantısız) birlikte görünür
        var matrix = await service.GetMatrixAsync(vize, _ownerId, Role);
        Assert.Equal(["ÖÇ1 (s1)", "ÖÇ1 (s2)", "ÖÇ2", "ÖÇ3"], matrix.Outcomes.Select(o => o.Label));
        Assert.True(matrix.Outcomes[0].Retired);
        Assert.Contains(matrix.Links, l => l.OutcomeId == outcome1.Id);
        Assert.DoesNotContain(matrix.Links, l => l.OutcomeId == result.NewOutcomeId);
        // Dersin güncel listesinde sadece yeni sürüm
        Assert.Equal(["ÖÇ1 (s2)", "ÖÇ2", "ÖÇ3"], (await service.GetOutcomesAsync(_courseId, _ownerId, Role)).Outcomes.Select(o => o.Label));
    }

    [Fact]
    public async Task Draft_exam_cannot_link_a_retired_version_but_completed_exam_keeps_its_own()
    {
        await SeedAsync();
        var service = Get<ILearningOutcomeService>();
        var vize = await _db.Exams.Where(e => e.CourseId == _courseId && e.ExamType == ExamType.Vize).Select(e => e.Id).SingleAsync();
        var final = await _db.Exams.Where(e => e.CourseId == _courseId && e.ExamType == ExamType.Final).Select(e => e.Id).SingleAsync();
        var oldId = (await service.GetOutcomesAsync(_courseId, _ownerId, Role)).Outcomes.First().Id;
        await service.UpdateOutcomeAsync(oldId, "Yeni metin.", _ownerId, Role);
        _db.ChangeTracker.Clear();

        // Tamamlanmış sınav düzenlenirken kendi eski bağlantıları kaydedilebilir
        var links = (await service.GetMatrixAsync(vize, _ownerId, Role)).Links.ToList();
        Assert.True((await service.SaveMatrixAsync(vize, links, _ownerId, Role)).Ok);
        // Ama eski sürüm, ona bağlı olmayan bir sınava (burada Final'i ondan ayırıp tekrar bağlamaya çalışmak) eklenemez
        var finalLinks = (await service.GetMatrixAsync(final, _ownerId, Role)).Links.Where(l => l.OutcomeId != oldId).ToList();
        Assert.True((await service.SaveMatrixAsync(final, finalLinks, _ownerId, Role)).Ok);
        Assert.Equal(ExamFileStatus.Invalid, (await service.SaveMatrixAsync(final, [.. finalLinks, (oldId, 1)], _ownerId, Role)).Status);
    }

    [Fact]
    public async Task Bologna_removal_retires_outcome_instead_of_deleting()
    {
        await SeedAsync();
        var outcomes = await _db.LearningOutcomes.Where(o => o.CourseId == _courseId).ToListAsync();
        // Dersin fazladan elle girilmiş ÖÇ'sü: Bologna'da yok → "Çıkarılan" önerilir
        _db.LearningOutcomes.Add(new LearningOutcome { CourseId = _courseId, Code = "ÖÇ9", Text = "Fazla", OrderNo = 9 });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var import = Get<BolognaImportService>();
        var removal = (await import.CompareAsync(null, Updated, _headId, UserRole.BolumBaskani)).OutcomeChanges.Single(c => c.Kind == BolognaChangeKind.OutcomeRemoved);
        Assert.Equal("ÖÇ9", removal.OutcomeCode);
        Assert.True((await import.ApplyAsync(Updated, [removal.Key], _headId, UserRole.BolumBaskani)).Ok);

        var retired = await _db.LearningOutcomes.AsNoTracking().SingleAsync(o => o.Code == "ÖÇ9");
        Assert.NotNull(retired.RetiredAt);
        Assert.Equal(outcomes.Count + 1, await _db.LearningOutcomes.CountAsync(o => o.CourseId == _courseId));
        Assert.DoesNotContain("ÖÇ9", (await Get<ILearningOutcomeService>().GetOutcomesAsync(_courseId, _ownerId, Role)).Outcomes.Select(o => o.Code));
        Assert.Contains("1 çıkarıldı", (await _db.AuditLogs.SingleAsync(l => l.Action == AuditAction.BolognaImported)).Description);
    }

    // ---------- Dönem Analiz Raporu: Değişen Çıktı Tanımları (kod + sürüm) ----------

    [Fact]
    public async Task Changed_outcome_definitions_match_by_code_and_show_versions()
    {
        await SeedAsync();
        Assert.Empty((await Get<TermAnalysisService>().GetAnalysisAsync(_courseId, _ownerId, Role)).OutcomeChanges);

        await ApplyUpdatedBolognaAsync();
        var report = await Get<TermAnalysisService>().GetAnalysisAsync(_courseId, _ownerId, Role);

        Assert.Equal("2025-2026 Bahar", report.OutcomeBaselineTerm);
        Assert.Equal([OutcomeChangeKind.TextChanged, OutcomeChangeKind.Added], report.OutcomeChanges.Select(c => c.Kind));
        var changed = report.OutcomeChanges[0];
        Assert.Equal(("ÖÇ3", "ÖÇ3 (s1 → s2)"), (changed.Code, changed.Label));
        Assert.Equal(DemoPastTermSeeder.OutcomeTexts[2], changed.OldText);
        Assert.Equal(("ÖÇ4", 1), (report.OutcomeChanges[1].Code, report.OutcomeChanges[1].NewVersion!.Value));
        // Excel de aynı etiketi yazar
        Assert.Contains(report.OutcomeChanges, c => c.Label == "ÖÇ3 (s1 → s2)");
    }

    [Fact]
    public async Task Course_transfer_copies_only_current_versions_with_code_and_version()
    {
        await SeedAsync();
        await ApplyUpdatedBolognaAsync();
        var next = new AcademicTerm { Year = "2026-2027", Semester = Semester.Bahar };
        _db.AcademicTerms.Add(next);
        await _db.SaveChangesAsync();

        var result = await Get<TermService>().CopyCoursesAsync(_activeTerm.Id, next.Id, _headId, UserRole.BolumBaskani);
        Assert.Equal(TermActionStatus.Ok, result.Status);

        var copy = await _db.Courses.SingleAsync(c => c.AcademicTermId == next.Id);
        Assert.Equal((7, 3, 5), (copy.CurriculumSemester!.Value, copy.Credit!.Value, copy.Ects!.Value));
        var copied = await _db.LearningOutcomes.Where(o => o.CourseId == copy.Id).OrderBy(o => o.OrderNo).ThenBy(o => o.Code).ToListAsync();
        Assert.Equal(["ÖÇ1:1", "ÖÇ2:1", "ÖÇ3:2", "ÖÇ4:1"], copied.Select(o => $"{o.Code}:{o.Version}"));
        Assert.All(copied, o => Assert.Null(o.RetiredAt));
        Assert.All(copied, o => Assert.Equal(OutcomeSource.Bologna, o.Source));
    }
}
