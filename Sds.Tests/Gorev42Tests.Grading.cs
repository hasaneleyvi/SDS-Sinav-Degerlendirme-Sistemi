using Microsoft.EntityFrameworkCore;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Görev 42-D: Notlandırma Kuralları sadece Ara Sınav + Final (+ Bütünleme kuralı); diğer bileşenler dersin planında; demo değerleri aynı.</summary>
public sealed partial class Gorev42Tests
{
    private static PlanComponent P(ExamType type, int weight, int sequence = 1) => new(type, sequence, weight);

    [Fact]
    public void Gorev42D_default_plan_accepts_only_midterm_and_final()
    {
        Assert.Empty(AssessmentPlans.ValidateDefault(AssessmentPlans.Default.ToList()));
        Assert.Empty(AssessmentPlans.ValidateDefault([P(ExamType.Vize, 20), P(ExamType.Vize, 20, 2), P(ExamType.Final, 60)]));
        foreach (var other in new[] { ExamType.KisaSinav, ExamType.Odev, ExamType.Uygulama, ExamType.Proje })
        {
            var errors = AssessmentPlans.ValidateDefault([P(ExamType.Vize, 30), P(other, 10), P(ExamType.Final, 60)]);
            Assert.Contains(errors, e => e.Contains("sadece Ara Sınav ve Final") && e.Contains(ExamLabels.ExamTypeName(other)));
            // Aynı bileşenler dersin (öğretim elemanının) planında serbest
            Assert.Empty(AssessmentPlans.ValidateCourse([P(ExamType.Vize, 30), P(other, 10), P(ExamType.Final, 60)]));
        }
        Assert.Equal([ExamType.Vize, ExamType.Final], AssessmentPlans.ComponentsFor(defaultPlan: true));
        Assert.Contains(ExamType.Proje, AssessmentPlans.ComponentsFor(defaultPlan: false));
        // Bütünleme her iki planda da elle eklenmez (Final'in yerine otomatik geçer)
        Assert.Contains(AssessmentPlans.ValidateDefault([P(ExamType.Vize, 40), P(ExamType.Final, 60), P(ExamType.Butunleme, 10)]), e => e.Contains("Bütünleme"));
    }

    [Fact]
    public async Task Gorev42D_server_rejects_quiz_in_faculty_rule_and_reference_values_are_unchanged()
    {
        var dean = await UserAsync("hornek");
        var term = await _db.AcademicTerms.AsNoTracking().SingleAsync(t => t.IsActive);
        var rules = Get<GradingRuleService>();
        var current = await rules.GetRuleAsync(term.Id, await _db.Faculties.Where(f => f.DeanUserId == dean.Id).Select(f => (int?)f.Id).SingleAsync());
        var withQuiz = current with { Plan = [P(ExamType.Vize, 30), P(ExamType.KisaSinav, 10), P(ExamType.Final, 60)] };
        var rejected = await rules.SaveRuleAsync(term.Id, withQuiz, UserRole.Admin, dean.Id);
        Assert.Equal(GradingRuleStatus.Invalid, rejected.Status);
        Assert.Contains(rejected.Errors, e => e.Contains("Kısa Sınav"));
        Assert.Equal(GradingRuleStatus.Ok,
            (await rules.SaveRuleAsync(term.Id, current with { Plan = [P(ExamType.Vize, 30), P(ExamType.Final, 70)] }, UserRole.Admin, dean.Id)).Status);

        // Demo referans değerleri (geçmiş dönem; Bütünleme kuralı ve arşiv aynı)
        var oinan = await UserAsync("oinan");
        var springCourse = await _db.Courses.Where(c => c.Code == "3301767" && c.AcademicTerm.Year == "2025-2026" && c.AcademicTerm.Semester == Semester.Bahar)
            .Select(c => c.Id).SingleAsync();
        var spring = await Get<TermAnalysisService>().GetAnalysisAsync(springCourse, oinan.Id, UserRole.OgretimUyesi);
        Assert.Equal((63.20m, 82.5m), (spring.Summary.Mean, spring.Summary.PassRate));
    }
}
