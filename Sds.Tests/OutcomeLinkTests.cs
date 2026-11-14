using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Görev 27-A: soru–çıktı ilişkisinde rol (birincil/ikincil), ağırlık (%), gerekçe ve kaynak — saf kurallar.</summary>
public class OutcomeWeightRuleTests
{
    private static OutcomeLink L(int outcome, int q, OutcomeLinkRole role, int weight) => new(outcome, q, role, weight);

    [Theory]
    [InlineData(1, new[] { 100 })]
    [InlineData(2, new[] { 50, 50 })]
    [InlineData(3, new[] { 34, 33, 33 })]
    [InlineData(6, new[] { 17, 17, 17, 17, 16, 16 })]
    public void Equal_split_always_sums_to_100(int count, int[] expected)
    {
        Assert.Equal(expected, OutcomeWeights.EqualSplit(count));
        Assert.Equal(100, OutcomeWeights.EqualSplit(count).Sum());
    }

    [Fact]
    public void Single_outcome_is_primary_100()
    {
        var result = OutcomeWeights.Rebalance([L(5, 1, OutcomeLinkRole.Ikincil, 30)]);
        Assert.Equal((OutcomeLinkRole.Birincil, 100), (result[0].Role, result[0].WeightPercent));
    }

    [Fact]
    public void Default_is_primary_70_secondary_30()
    {
        var two = OutcomeWeights.Rebalance([L(1, 3, OutcomeLinkRole.Birincil, 100), L(2, 3, OutcomeLinkRole.Ikincil, 0)]);
        Assert.Equal([(OutcomeLinkRole.Birincil, 70), (OutcomeLinkRole.Ikincil, 30)], two.Select(l => (l.Role, l.WeightPercent)));

        // İki ikincil kalan %30'u paylaşır; birincil yoksa eşit
        var three = OutcomeWeights.Rebalance([L(1, 3, OutcomeLinkRole.Ikincil, 0), L(2, 3, OutcomeLinkRole.Birincil, 0), L(3, 3, OutcomeLinkRole.Ikincil, 0)]);
        Assert.Equal([15, 70, 15], three.Select(l => l.WeightPercent));
        var none = OutcomeWeights.Rebalance([L(1, 3, OutcomeLinkRole.Ikincil, 0), L(2, 3, OutcomeLinkRole.Ikincil, 0)]);
        Assert.Equal([50, 50], none.Select(l => l.WeightPercent));
        Assert.All([two, three, none], links => Assert.Equal(100, links.Sum(l => l.WeightPercent)));
    }

    [Fact]
    public void Validate_requires_total_100_and_at_most_one_primary()
    {
        Assert.Empty(OutcomeWeights.Validate([L(1, 1, OutcomeLinkRole.Birincil, 70), L(2, 1, OutcomeLinkRole.Ikincil, 30), L(1, 2, OutcomeLinkRole.Birincil, 100)]));

        var sum = OutcomeWeights.Validate([L(1, 1, OutcomeLinkRole.Birincil, 70), L(2, 1, OutcomeLinkRole.Ikincil, 20)]);
        Assert.Contains(sum, e => e.Contains("toplamı %100") && e.Contains("%90"));
        Assert.Contains(OutcomeWeights.Validate([L(1, 4, OutcomeLinkRole.Birincil, 50), L(2, 4, OutcomeLinkRole.Birincil, 50)]),
            e => e.Contains("en fazla bir birincil"));
        Assert.Contains(OutcomeWeights.Validate([L(1, 4, OutcomeLinkRole.Birincil, 101), L(2, 4, OutcomeLinkRole.Ikincil, -1)]),
            e => e.Contains("1 ile 100"));
    }

    [Fact]
    public void Normalize_forces_single_outcome_to_primary_100()
    {
        var result = OutcomeWeights.Normalize([L(1, 1, OutcomeLinkRole.Ikincil, 40) with { Rationale = "   " }]);
        Assert.Equal((OutcomeLinkRole.Birincil, 100, (string?)null), (result[0].Role, result[0].WeightPercent, result[0].Rationale));
    }

    [Fact]
    public void Describe_lists_primary_first()
    {
        string Label(int id) => $"ÖÇ{id}";
        Assert.Equal("ÖÇ2 Birincil %70 + ÖÇ3 İkincil %30",
            OutcomeWeights.Describe([L(3, 1, OutcomeLinkRole.Ikincil, 30), L(2, 1, OutcomeLinkRole.Birincil, 70)], Label));
        Assert.Equal("(yok)", OutcomeWeights.Describe([], Label));
    }

    // ---------- Ekrandaki taslak ----------

    private static OutcomeMatrixState State(params (int Outcome, int Question)[] links) => new()
    {
        Status = ExamFileStatus.Ok,
        QuestionCount = 5,
        Outcomes = [new(1, "ÖÇ1", "bir"), new(2, "ÖÇ2", "iki"), new(3, "ÖÇ3", "üç")],
        Links = links.ToHashSet()
    };

    [Fact]
    public void Draft_adding_second_outcome_gives_70_30()
    {
        var draft = new OutcomeMatrixDraft(State());
        draft.Set(2, 3, true);
        Assert.Equal((OutcomeLinkRole.Birincil, 100), (draft.Get(2, 3)!.Role, draft.Get(2, 3)!.WeightPercent));

        draft.Set(3, 3, true);
        Assert.Equal((OutcomeLinkRole.Birincil, 70), (draft.Get(2, 3)!.Role, draft.Get(2, 3)!.WeightPercent));
        Assert.Equal((OutcomeLinkRole.Ikincil, 30), (draft.Get(3, 3)!.Role, draft.Get(3, 3)!.WeightPercent));
        Assert.Empty(draft.Errors());

        // Birincil kaldırılınca kalan tek çıktı Birincil %100
        draft.Set(2, 3, false);
        Assert.Equal((OutcomeLinkRole.Birincil, 100), (draft.Get(3, 3)!.Role, draft.Get(3, 3)!.WeightPercent));
    }

    [Fact]
    public void Draft_role_change_keeps_single_primary_and_manual_weight_is_validated()
    {
        var draft = new OutcomeMatrixDraft(State());
        draft.Set(1, 2, true);
        draft.Set(2, 2, true);
        draft.SetRole(2, 2, OutcomeLinkRole.Birincil);
        Assert.Equal(OutcomeLinkRole.Ikincil, draft.Get(1, 2)!.Role);
        Assert.Equal((OutcomeLinkRole.Birincil, 70), (draft.Get(2, 2)!.Role, draft.Get(2, 2)!.WeightPercent));

        draft.SetWeight(2, 2, 60);
        Assert.Contains(draft.Errors(), e => e.Contains("%90"));
        draft.SetWeight(1, 2, 40);
        Assert.Empty(draft.Errors());
    }

    [Fact]
    public void Draft_keeps_saved_details_and_ai_source_until_changed()
    {
        var state = State((1, 1), (2, 1));
        state.Details[(1, 1)] = new OutcomeLink(1, 1, OutcomeLinkRole.Birincil, 70, "Ortak kavramlar: bulut", OutcomeLinkSource.YapayZeka);
        state.Details[(2, 1)] = new OutcomeLink(2, 1, OutcomeLinkRole.Ikincil, 30, null, OutcomeLinkSource.YapayZeka);
        var draft = new OutcomeMatrixDraft(state);
        Assert.Equal(OutcomeLinkSource.YapayZeka, draft.Get(1, 1)!.Source);
        Assert.False(draft.Dirty);

        draft.SetWeight(1, 1, 80);
        Assert.Equal(OutcomeLinkSource.OgretimElemani, draft.Get(1, 1)!.Source);
        Assert.Equal(OutcomeLinkSource.YapayZeka, draft.Get(2, 1)!.Source);
    }
}

/// <summary>Görev 27-A: ilişkilerin kaydı (sunucu kuralları) — gerçek SQLite, bellekte.</summary>
public sealed class OutcomeLinkSaveTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly LearningOutcomeService _service;
    private readonly int _examId;
    private readonly int _courseId;
    private readonly int _ownerId;

    public OutcomeLinkSaveTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 4, Department = TestDepartments.New() };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var exam = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli, BookletCount = 1, QuestionCount = 4 };
        _db.AddRange(owner, exam);
        _db.SaveChanges();
        (_examId, _courseId, _ownerId) = (exam.Id, course.Id, owner.Id);
        var exams = new ExamService(_db, new CourseService(_db));
        _service = new LearningOutcomeService(_db, exams, new CourseService(_db));
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private async Task<(int, int)> TwoOutcomesAsync()
    {
        await _service.AddOutcomeAsync(_courseId, "Bulut hizmet modelleri", _ownerId, Role);
        await _service.AddOutcomeAsync(_courseId, "Sanallaştırma", _ownerId, Role);
        var ids = (await _service.GetOutcomesAsync(_courseId, _ownerId, Role)).Outcomes.Select(o => o.Id).ToList();
        return (ids[0], ids[1]);
    }

    [Fact]
    public async Task Weights_must_total_100_and_one_primary()
    {
        var (o1, o2) = await TwoOutcomesAsync();

        var bad = await _service.SaveLinksAsync(_examId,
            [new(o1, 1, OutcomeLinkRole.Birincil, 70), new(o2, 1, OutcomeLinkRole.Ikincil, 20)], _ownerId, Role);
        Assert.Equal(ExamFileStatus.Invalid, bad.Status);
        Assert.Contains(bad.Errors, e => e.Contains("toplamı %100"));
        var twoPrimary = await _service.SaveLinksAsync(_examId,
            [new(o1, 1, OutcomeLinkRole.Birincil, 50), new(o2, 1, OutcomeLinkRole.Birincil, 50)], _ownerId, Role);
        Assert.Equal(ExamFileStatus.Invalid, twoPrimary.Status);
        Assert.False(await _db.OutcomeQuestions.AnyAsync());

        Assert.True((await _service.SaveLinksAsync(_examId,
            [new(o1, 1, OutcomeLinkRole.Birincil, 70, "  kavram  "), new(o2, 1, OutcomeLinkRole.Ikincil, 30), new(o2, 2, OutcomeLinkRole.Ikincil, 40)],
            _ownerId, Role)).Ok);
        var saved = await _db.OutcomeQuestions.AsNoTracking().OrderBy(q => q.QuestionNo).ThenBy(q => q.LearningOutcomeId).ToListAsync();
        Assert.Equal([(1, OutcomeLinkRole.Birincil, 70), (1, OutcomeLinkRole.Ikincil, 30), (2, OutcomeLinkRole.Birincil, 100)],
            saved.Select(q => (q.QuestionNo, q.Role, q.WeightPercent)));
        Assert.Equal("kavram", saved[0].Rationale);
        // Her sorunun ağırlık toplamı 100
        Assert.All(saved.GroupBy(q => q.QuestionNo), g => Assert.Equal(100, g.Sum(q => q.WeightPercent)));
    }

    [Fact]
    public async Task Legacy_pair_save_keeps_existing_weights_and_balances_changed_questions()
    {
        var (o1, o2) = await TwoOutcomesAsync();
        Assert.True((await _service.SaveLinksAsync(_examId,
            [new(o1, 1, OutcomeLinkRole.Birincil, 60), new(o2, 1, OutcomeLinkRole.Ikincil, 40), new(o1, 2)], _ownerId, Role)).Ok);

        // Soru 1 aynı → 60/40 korunur; soru 2'ye ÖÇ2 eklendi → varsayılan 70/30; soru 3 yeni, tek → %100
        var links = (await _service.GetMatrixAsync(_examId, _ownerId, Role)).Links.Append((o2, 2)).Append((o1, 3)).ToList();
        Assert.True((await _service.SaveMatrixAsync(_examId, links, _ownerId, Role)).Ok);

        var details = (await _service.GetMatrixAsync(_examId, _ownerId, Role)).Details;
        Assert.Equal(60, details[(o1, 1)].WeightPercent);
        Assert.Equal(40, details[(o2, 1)].WeightPercent);
        Assert.Equal((OutcomeLinkRole.Birincil, 70), (details[(o1, 2)].Role, details[(o1, 2)].WeightPercent));
        Assert.Equal((OutcomeLinkRole.Ikincil, 30), (details[(o2, 2)].Role, details[(o2, 2)].WeightPercent));
        Assert.Equal(100, details[(o1, 3)].WeightPercent);
    }

    [Fact]
    public async Task Ai_source_stays_only_while_unchanged()
    {
        var (o1, o2) = await TwoOutcomesAsync();
        _db.OutcomeQuestions.AddRange(
            new OutcomeQuestion { ExamId = _examId, LearningOutcomeId = o1, QuestionNo = 1, Role = OutcomeLinkRole.Birincil, WeightPercent = 70, Rationale = "Ortak kavramlar: bulut", Source = OutcomeLinkSource.YapayZeka },
            new OutcomeQuestion { ExamId = _examId, LearningOutcomeId = o2, QuestionNo = 1, Role = OutcomeLinkRole.Ikincil, WeightPercent = 30, Source = OutcomeLinkSource.YapayZeka });
        await _db.SaveChangesAsync();

        // İstemci kaynağı "Yapay zekâ" gönderse de ağırlık değiştiyse sunucu "Öğretim elemanı" yazar
        Assert.True((await _service.SaveLinksAsync(_examId,
        [
            new(o1, 1, OutcomeLinkRole.Birincil, 70, "Ortak kavramlar: bulut", OutcomeLinkSource.YapayZeka),
            new(o2, 1, OutcomeLinkRole.Ikincil, 30, null, OutcomeLinkSource.YapayZeka),
            new(o2, 2, OutcomeLinkRole.Birincil, 100, null, OutcomeLinkSource.YapayZeka)
        ], _ownerId, Role)).Ok);
        var details = (await _service.GetMatrixAsync(_examId, _ownerId, Role)).Details;
        Assert.Equal(OutcomeLinkSource.YapayZeka, details[(o1, 1)].Source);
        Assert.Equal(OutcomeLinkSource.YapayZeka, details[(o2, 1)].Source);
        Assert.Equal(OutcomeLinkSource.OgretimElemani, details[(o2, 2)].Source);

        Assert.True((await _service.SaveLinksAsync(_examId,
            [new(o1, 1, OutcomeLinkRole.Birincil, 80, "Ortak kavramlar: bulut"), new(o2, 1, OutcomeLinkRole.Ikincil, 20)], _ownerId, Role)).Ok);
        details = (await _service.GetMatrixAsync(_examId, _ownerId, Role)).Details;
        Assert.All(details.Values, l => Assert.Equal(OutcomeLinkSource.OgretimElemani, l.Source));
    }
}

/// <summary>Migration AddOutcomeLinkWeights: tek çıktılı sorular Birincil %100, çok çıktılı eski sorular eşit dağıtılır.</summary>
public sealed class OutcomeLinkMigrationTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Existing_links_get_primary_100_or_equal_split()
    {
        _connection.Open();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261114121541_AddQuestionFilesAndBookletQuestions");

        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
        // Sınav 1: S1 → ÖÇ10 (tek), S2 → ÖÇ10 + ÖÇ11, S3 → ÖÇ10 + ÖÇ11 + ÖÇ12; sınav 2: S2 → ÖÇ10 (tek; aynı soru no)
        db.Database.ExecuteSqlRaw(
            "INSERT INTO OutcomeQuestions (Id, ExamId, LearningOutcomeId, QuestionNo) VALUES " +
            "(1, 1, 10, 1), (2, 1, 10, 2), (3, 1, 11, 2), (4, 1, 10, 3), (5, 1, 11, 3), (6, 1, 12, 3), (7, 2, 10, 2);");

        await migrator.MigrateAsync();

        var rows = await db.OutcomeQuestions.AsNoTracking().OrderBy(q => q.Id).ToListAsync();
        Assert.Equal(
        [
            (OutcomeLinkRole.Birincil, 100), (OutcomeLinkRole.Ikincil, 50), (OutcomeLinkRole.Ikincil, 50),
            (OutcomeLinkRole.Ikincil, 34), (OutcomeLinkRole.Ikincil, 33), (OutcomeLinkRole.Ikincil, 33), (OutcomeLinkRole.Birincil, 100)
        ], rows.Select(q => (q.Role, q.WeightPercent)));
        Assert.All(rows, q => Assert.Equal(OutcomeLinkSource.OgretimElemani, q.Source));
        Assert.All(rows.GroupBy(q => (q.ExamId, q.QuestionNo)), g => Assert.Equal(100, g.Sum(q => q.WeightPercent)));
    }
}
