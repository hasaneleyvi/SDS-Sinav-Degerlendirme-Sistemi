using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Dönem bazında notlandırma kuralları: sadece Dekanlık değiştirir, bölüm başkanı görür, kapalı dönem değişmez, sunucu doğrulaması, yeni döneme kopyalama.</summary>
public sealed class GradingRuleServiceTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly GradingRuleService _rules;
    private readonly AcademicTerm _activeTerm;
    private readonly AcademicTerm _closedTerm;

    public GradingRuleServiceTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _rules = new GradingRuleService(_db);

        _activeTerm = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        _closedTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar, IsActive = false };
        _db.AcademicTerms.AddRange(_activeTerm, _closedTerm);
        _db.GradingRules.AddRange(
            GradingRuleService.CreateRule(_activeTerm, GradeRules.Default),
            GradingRuleService.CreateRule(_closedTerm, GradeRules.Default));
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static GradingRuleData Custom => new([new(ExamType.Vize, 1, 30), new(ExamType.Final, 1, 70)],
    [
        new("AA", 90), new("BA", 85), new("BB", 75), new("CB", 65),
        new("CC", 55), new("DC", 45), new("FF", 0)
    ]);

    /// <summary>Varsayılan plan ağırlıkları (Ara Sınav, Final sırasıyla).</summary>
    private static IEnumerable<int> Weights(GradingRuleData rule) => rule.Plan.Select(p => p.WeightPercent);

    [Fact]
    public async Task Dean_saves_rule_of_active_term()
    {
        var result = await _rules.SaveRuleAsync(_activeTerm.Id, Custom, UserRole.Admin);

        Assert.True(result.Ok, result.Message);
        _db.ChangeTracker.Clear();
        var saved = await _rules.GetRuleAsync(_activeTerm.Id);
        Assert.Equal([30, 70], Weights(saved));
        Assert.Equal(Custom.Letters, saved.Letters);
        // Kapalı dönemin kuralı etkilenmez
        Assert.Equal(GradeRules.Default.Letters, (await _rules.GetRuleAsync(_closedTerm.Id)).Letters);
    }

    [Fact]
    public async Task Closed_term_rule_cannot_be_changed()
    {
        var result = await _rules.SaveRuleAsync(_closedTerm.Id, Custom, UserRole.Admin);

        Assert.Equal(GradingRuleStatus.TermClosed, result.Status);
        _db.ChangeTracker.Clear();
        var rule = await _rules.GetRuleAsync(_closedTerm.Id);
        Assert.Equal([40, 60], Weights(rule));
        Assert.Equal(GradeRules.Default.Letters, rule.Letters);

        var page = await _rules.GetRulePageAsync(_closedTerm.Id, UserRole.BolumBaskani);
        Assert.True(page.Ok);
        Assert.True(page.IsReadOnly);
    }

    [Fact]
    public async Task Instructor_can_neither_view_nor_save()
    {
        Assert.Equal(GradingRuleStatus.Forbidden, (await _rules.SaveRuleAsync(_activeTerm.Id, Custom, UserRole.OgretimUyesi)).Status);
        Assert.Equal(GradingRuleStatus.Forbidden, (await _rules.GetRulePageAsync(null, UserRole.OgretimUyesi)).Status);
        _db.ChangeTracker.Clear();
        Assert.Equal(40, (await _rules.GetRuleAsync(_activeTerm.Id)).Plan[0].WeightPercent);
    }

    [Fact]
    public async Task Head_of_department_views_but_cannot_save()
    {
        var page = await _rules.GetRulePageAsync(null, UserRole.BolumBaskani);
        Assert.True(page.Ok);
        Assert.False(page.CanEdit);

        Assert.Equal(GradingRuleStatus.Forbidden, (await _rules.SaveRuleAsync(_activeTerm.Id, Custom, UserRole.BolumBaskani)).Status);
        _db.ChangeTracker.Clear();
        Assert.Equal(40, (await _rules.GetRuleAsync(_activeTerm.Id)).Plan[0].WeightPercent);
        Assert.True((await _rules.GetRulePageAsync(null, UserRole.Admin)).CanEdit);
    }

    [Fact]
    public async Task Server_rejects_weights_not_summing_to_100()
    {
        var result = await _rules.SaveRuleAsync(_activeTerm.Id, Custom with { Plan = [new(ExamType.Vize, 1, 50), new(ExamType.Final, 1, 70)] }, UserRole.Admin);

        Assert.Equal(GradingRuleStatus.Invalid, result.Status);
        Assert.Contains(result.Errors, e => e.Contains("toplamı 100"));
    }

    [Fact]
    public async Task Server_rejects_overlapping_letter_bounds()
    {
        var letters = Custom.Letters.Select(l => l.Letter == "BB" ? l with { MinScore = 85 } : l).ToList();
        var result = await _rules.SaveRuleAsync(_activeTerm.Id, Custom with { Letters = letters }, UserRole.Admin);

        Assert.Equal(GradingRuleStatus.Invalid, result.Status);
        _db.ChangeTracker.Clear();
        Assert.Equal(GradeRules.Default.Letters, (await _rules.GetRuleAsync(_activeTerm.Id)).Letters);
    }

    [Fact]
    public async Task Page_defaults_to_active_term_and_lists_terms()
    {
        var page = await _rules.GetRulePageAsync(null, UserRole.BolumBaskani);

        Assert.True(page.Ok);
        Assert.Equal(_activeTerm.Id, page.TermId);
        Assert.False(page.IsReadOnly);
        Assert.Equal(2, page.Terms.Count);
        Assert.Equal(GradingRuleStatus.NotFound, (await _rules.GetRulePageAsync(999, UserRole.BolumBaskani)).Status);
    }

    [Fact]
    public async Task New_term_copies_rule_of_active_term()
    {
        Assert.True((await _rules.SaveRuleAsync(_activeTerm.Id, Custom, UserRole.Admin)).Ok);

        var added = await new TermService(_db).AddTermAsync("2026-2027", Semester.Bahar, UserRole.Admin);

        Assert.True(added.Ok, added.Message);
        _db.ChangeTracker.Clear();
        var copied = await _rules.GetRuleAsync(added.TermId);
        Assert.Equal([30, 70], Weights(copied));
        Assert.Equal(Custom.Letters, copied.Letters);
        Assert.Equal(3, await _db.GradingRules.CountAsync());
    }

    [Fact]
    public async Task Term_without_stored_rule_uses_default()
    {
        var term = new AcademicTerm { Year = "2024-2025", Semester = Semester.Guz };
        _db.AcademicTerms.Add(term);
        await _db.SaveChangesAsync();

        Assert.Same(GradeRules.Default, await _rules.GetRuleAsync(term.Id));
        Assert.False(await _db.GradingRules.AnyAsync(r => r.AcademicTermId == term.Id));   // okuma veritabanına yazmaz
    }
}
