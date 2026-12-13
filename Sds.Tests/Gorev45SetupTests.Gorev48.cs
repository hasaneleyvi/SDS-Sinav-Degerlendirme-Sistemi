using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 48: canlı sürümde (Production + demo) Derslerim'de sadece "2026-2027 Güz (aktif)" vardı. Neden: demo ayarı
/// (Sds__DemoVerisiYukle=true) sadece render.yaml'daydı; Render servisi Blueprint'siz açılınca okunmuyor → Production varsayılanı
/// "temiz kurulum" çalışıyordu. Düzeltme: canlı imajın (Dockerfile) varsayılanı demo. Testler: (1) Dockerfile'ın ortam değişkenleri
/// tek başına demo açar, (2) Production demosu Development/Testing demosuyla aynı geçmiş dönemleri ve değerleri içerir.
/// </summary>
public sealed partial class Gorev45SetupTests
{
    private static string RepoFile(string name) =>
        File.ReadAllText(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", name)));

    /// <summary>Dockerfile'daki ENV satırlarını (ters bölü ile devam eden) yapılandırma anahtarlarına çevirir (Sds__X → Sds:X).</summary>
    private static Dictionary<string, string?> DockerfileEnvironment()
    {
        var result = new Dictionary<string, string?>();
        var inEnv = false;
        foreach (var raw in RepoFile("Dockerfile").Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim();
            if (line.StartsWith("ENV ", StringComparison.Ordinal))
            {
                inEnv = true;
                line = line[4..];
            }
            if (!inEnv)
                continue;
            foreach (Match m in Regex.Matches(line, @"([A-Za-z_][A-Za-z0-9_]*)=(\S+)"))
                result[m.Groups[1].Value.Replace("__", ":")] = m.Groups[2].Value.TrimEnd('\\');
            inEnv = line.EndsWith('\\');
        }
        return result;
    }

    [Fact]
    public void Gorev48_docker_image_loads_demo_data_without_render_blueprint()
    {
        var env = DockerfileEnvironment();
        Assert.Equal("Production", env["ASPNETCORE_ENVIRONMENT"]);
        Assert.Equal("true", env[StartupSettings.LoadDemoDataKey]);
        // Sadece imajın kendi ortam değişkenleriyle (render.yaml / panel olmadan) demo verisi açılır
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(env).Build();
        Assert.True(StartupSettings.FromConfiguration(config, new Env(Production)).LoadDemoData);
        // Blueprint ile açılan serviste de aynı değer
        Assert.Contains("key: Sds__DemoVerisiYukle", RepoFile("render.yaml"));
        // Panelde açıkça false verilirse temiz kurulum (gerçek kurulum için)
        config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(env).AddInMemoryCollection([new(StartupSettings.LoadDemoDataKey, "false")]).Build();
        Assert.False(StartupSettings.FromConfiguration(config, new Env(Production)).LoadDemoData);
    }

    private static Task<(int Terms, int Courses, int Exams, int Completed, int Scores, int Students, int Outcomes, int Submissions, int Actions)>
        DemoCountsAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory) =>
        WithDbAsync(factory, async db => (
            await db.AcademicTerms.CountAsync(), await db.Courses.CountAsync(), await db.Exams.CountAsync(),
            await db.Exams.CountAsync(e => e.Status == ExamStatus.Tamamlandi), await db.ExamScores.CountAsync(),
            await db.Students.CountAsync(), await db.LearningOutcomes.CountAsync(), await db.ReportSubmissions.CountAsync(),
            await db.ImprovementActions.CountAsync()));

    [Fact]
    public async Task Gorev48_production_demo_has_same_past_terms_and_values_as_development_demo()
    {
        var production = Start(Production, (StartupSettings.LoadDemoDataKey, "true"), (InitialAccounts.PasswordKey, SharedPassword));

        // Dönemler: Derslerim'deki seçim listesi (oinan) — üç dönem, sadece 2026-2027 Güz aktif
        using (var scope = production.Services.CreateScope())
        {
            var terms = await scope.ServiceProvider.GetRequiredService<CourseService>().GetTermOptionsAsync();
            Assert.Equal(["2026-2027 Güz", "2025-2026 Bahar", "2024-2025 Güz"], terms.Select(t => t.Name));
            Assert.Equal([true, false, false], terms.Select(t => t.IsActive));

            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var oinan = await db.Users.AsNoTracking().SingleAsync(u => u.Email == InitialAccounts.Instructor.Email);
            int CloudId(string year, Semester semester) => db.Courses
                .Where(c => c.Code == "3301767" && c.AcademicTerm.Year == year && c.AcademicTerm.Semester == semester)
                .Select(c => c.Id).Single();

            // oinan Bulut Bilişim'in üç dönemde de eğitmeni
            foreach (var (year, semester) in new[] { ("2026-2027", Semester.Guz), ("2025-2026", Semester.Bahar), ("2024-2025", Semester.Guz) })
            {
                var courseId = CloudId(year, semester);
                Assert.True(await db.CourseInstructors.AnyAsync(ci => ci.CourseId == courseId && ci.UserId == oinan.Id));
            }

            // 2025-2026 Bahar Bulut Bilişim: Ara Sınav + Final tamamlanmış; Dönem Değerlendirme 63,20 / %82,5 (Development ile aynı)
            var spring = CloudId("2025-2026", Semester.Bahar);
            Assert.Equal([ExamType.Vize, ExamType.Final], (
                await db.Exams.Where(e => e.CourseId == spring && e.Status == ExamStatus.Tamamlandi).Select(e => e.ExamType).ToListAsync()).Order());
            var analysis = scope.ServiceProvider.GetRequiredService<TermAnalysisService>();
            var springReport = await analysis.GetAnalysisAsync(spring, oinan.Id, UserRole.OgretimUyesi);
            Assert.Equal((63.20m, 82.5m), (springReport.Summary.Mean, springReport.Summary.PassRate));
            Assert.Equal([88.2m, 88.2m, 86.8m], springReport.Outcomes.Select(o => o.Rate!.Value));
            var autumnReport = await analysis.GetAnalysisAsync(CloudId("2024-2025", Semester.Guz), oinan.Id, UserRole.OgretimUyesi);
            Assert.Equal((62.00m, 85.0m), (autumnReport.Summary.Mean, autumnReport.Summary.PassRate));
        }

        // Development/Testing demosuyla aynı veri (sadece Development'a özel ek fakülteler hariç; Testing ortamında da yoklar)
        var testing = Start("Testing", (StartupSettings.LoadDemoDataKey, "true"));
        Assert.Equal(await DemoCountsAsync(testing), await DemoCountsAsync(production));
    }
}
