using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;
using Sds.Web.Services.Reports;

namespace Sds.Tests;

/// <summary>
/// Görev 51-A: ÖÇ eşiği tek kaynaktan (Notlandırma Kuralları "Öğrenme Çıktısı Başarı Eşiği"); öneri, değerlendirme taslağı ve
/// yapay zekâya giden metin sabit %70 değil gerçek eşiği yazar.
/// Görev 51-B: güçlük ve ayırt edicilik sınıfı tek fonksiyon (<see cref="ItemQuality"/>); tablo = taslak metin = öneri.
/// </summary>
public class Gorev51Tests
{
    private static AiImprovementRequest Request(int threshold, params AiImprovementQuestion[] questions) =>
        new("Ara Sınav", "Çoktan Seçmeli", 40, 60, 60, 10, 80, threshold, questions,
        [
            new AiImprovementOutcome("ÖÇ1", "Kavramları açıklar.", "Ölçüldü", 62.5m, 25, 40, [1]),
            new AiImprovementOutcome("ÖÇ2", "Karşılaştırır.", "Ölçüldü", 90m, 36, 40, [2])
        ]);

    private static AiImprovementQuestion Question(int no, decimal rate, decimal? d) =>
        new(no, $"S{no}", false, false, rate, ItemQuality.Difficulty(rate), d, "A",
            [new('A', rate, true), new('B', 100 - rate, false)], 0, ["ÖÇ1"]);

    [Fact]
    public void A_outcome_suggestion_uses_grading_rule_threshold_not_fixed_70()
    {
        // Eşik %50 (demo varsayılanı): ÖÇ1 %62,5 eşiğin üstünde → çıktı önerisi YOK (önceden sabit %70 yüzünden vardı)
        var at50 = Request(50, Question(1, 85m, 0.45m));
        Assert.DoesNotContain(DemoImprovementAdvisor.Suggest(at50), i => i.Kind == ImprovementKind.CiktiDusuk);

        // Eşik %65: öneri var, metin ve kanıt aynı eşiği yazar
        var at65 = Request(65, Question(1, 85m, 0.45m));
        var outcome = Assert.Single(DemoImprovementAdvisor.Suggest(at65), i => i.Kind == ImprovementKind.CiktiDusuk);
        Assert.Equal(65m, outcome.Evidence.Threshold);
        Assert.Contains("başarı eşiği %65", outcome.Rationale);
        Assert.Empty(ImprovementVerifier.Verify(outcome, at65));

        // Yapay zekâya giden veri metni ve değerlendirme taslağı aynı eşik; sabit %70 yok
        foreach (var request in new[] { at50, at65 })
        {
            var describe = ImprovementRules.Describe(request);
            Assert.Contains($"Öğrenme çıktısı başarı eşiği (Notlandırma Kuralları): %{request.OutcomeThresholdPercent}", describe);
            var draft = string.Join("\n", DemoEvaluationWriter.Write(new AiEvaluationRequest(request, [])).Sections.Select(s => s.Text));
            Assert.Contains($"öğrenme çıktısı başarı eşiği %{request.OutcomeThresholdPercent}", draft);
            Assert.DoesNotContain("%70", describe + draft);
        }
    }

    /// <summary>Görev 51-B: kullanıcının Bulut Bilişim Ara Sınav'da gördüğü üç fark (önceki metin → şimdi tablodaki etiket).</summary>
    [Theory]
    [InlineData(65.0, null, "Kolay", null)]                       // önceden metin "orta güçlükte"
    [InlineData(45.0, -0.10, "Orta", "Ters ayırt ediyor")]         // önceden metin "zor / zayıf"
    [InlineData(70.0, 0.25, "Kolay", "Düzeltilebilir")]            // önceden metin "kabul edilebilir"
    [InlineData(85.0, 0.45, "Çok Kolay", "Çok iyi")]
    [InlineData(15.0, 0.10, "Çok Zor", "Zayıf")]
    public void B_evaluation_text_uses_same_labels_as_table(double rate, double? d, string difficulty, string? discrimination)
    {
        var q = Question(1, (decimal)rate, d is null ? null : (decimal)d.Value);
        // Tablo (ekran + PDF/Excel/Word) fonksiyonları
        Assert.Equal(difficulty, QuestionAnalysisService.DifficultyLabel(QuestionAnalysisService.Difficulty(q.SuccessRate!.Value)));
        if (q.Discrimination is decimal disc)
            Assert.Equal(discrimination, ItemDiscrimination.Interpretation(disc));

        var note = DemoEvaluationWriter.QuestionNote(q);
        Assert.Contains($"— {difficulty}", note);
        if (discrimination is not null)
            Assert.Contains($"({discrimination})", note);
        Assert.DoesNotContain("orta güçlükte", note);
        Assert.DoesNotContain("kabul edilebilir", note);
    }
}

/// <summary>
/// Görev 51-B (gerçek demo verisi) ve 51-C (gerçek HTTP): 2025-2026 Bahar Bulut Bilişim Ara Sınav — Madde Güçlük ve Ayırt Edicilik
/// tablosundaki (rapor) her etiket, değerlendirme taslağındaki ve iyileştirme önerisindeki etiketle aynı. X-Forwarded-For → işlem kaydında o IP.
/// </summary>
public sealed class Gorev51DemoTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"sds-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;

    public Gorev51DemoTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}");
        });
    }

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
    }

    [Fact]
    public async Task B_report_table_labels_equal_evaluation_and_suggestion_labels()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var oinan = await db.Users.Where(u => u.Email == "oinan@selcuk.edu.tr").Select(u => u.Id).SingleAsync();
        var examId = await db.Exams.Where(e => e.Course.Code == "3301767" && e.Course.AcademicTerm.Year == "2025-2026"
                                               && e.Course.AcademicTerm.Semester == Semester.Bahar && e.ExamType == ExamType.Vize)
            .Select(e => e.Id).SingleAsync();

        var report = await sp.GetRequiredService<IExamReportService>().GetReportAsync(examId, oinan, UserRole.OgretimUyesi);
        Assert.True(report.Ok);
        var document = (await sp.GetRequiredService<ReportService>().BuildAsync(new ReportRequest(ReportKind.Sinav, ExamId: examId), oinan, UserRole.OgretimUyesi)).Document!;
        var table = document.Sections.SelectMany(s => s.Blocks).OfType<ReportTable>().Single(t => t.Columns.Contains("Güçlük"));
        int Col(string name) => table.Columns.ToList().IndexOf(name);

        var request = ImprovementService.BuildRequest(report);
        var notes = DemoEvaluationWriter.Write(new AiEvaluationRequest(request, [])).QuestionNotes.ToDictionary(n => n.Heading, n => n.Text);
        var suggestions = DemoImprovementAdvisor.Suggest(request);
        var checkedDiscrimination = 0;
        foreach (var row in table.Rows.Where(r => r[Col("Güçlük")].Text != "—" && r[Col("Güçlük")].Text.Length > 0))
        {
            var label = "S" + row[0].Text.TrimStart('S');
            var difficulty = row[Col("Güçlük")].Text;
            var comment = row[Col("Yorum")].Text;
            var note = notes[label];
            Assert.Contains($"— {difficulty}", note);
            Assert.Equal(difficulty, request.Questions.Single(q => q.Label == label).Difficulty);   // yapay zekâya giden veri
            if (comment != "—")
            {
                Assert.Contains($"({comment})", note);
                checkedDiscrimination++;
                foreach (var s in suggestions.Where(s => s.Kind == ImprovementKind.AyirtEdicilikDusuk && s.Evidence.QuestionLabel == label))
                    Assert.Contains($"({comment})", s.Rationale);
            }
        }
        Assert.True(checkedDiscrimination > 0);
    }

    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("203.0.113.7, 10.214.3.9", "203.0.113.7")]   // Render: istemci, iç vekil → istemci
    public async Task C_forwarded_for_header_is_written_to_audit_log(string header, string expected)
    {
        var email = $"ip{Guid.NewGuid():N}"[..12] + "@selcuk.edu.tr";
        const string password = "Gecici-Sifre-123";
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = new User { Email = email, FullName = "Test", EmployeeNumber = "99997", Role = UserRole.OgretimUyesi };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Forwarded-For", header);
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");

        var login = await client.GetStringAsync("/giris");
        var token = Regex.Match(login, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"").Groups[1].Value;
        var signIn = await client.PostAsync("/giris", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["_handler"] = "login",
            ["Input.Email"] = email,
            ["Input.Password"] = password
        }));
        Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);

        using var check = _factory.Services.CreateScope();
        var logs = check.ServiceProvider.GetRequiredService<AppDbContext>();
        var userId = await logs.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
        var entry = await logs.AuditLogs.AsNoTracking().Where(a => a.UserId == userId && a.Action == AuditAction.LoginSucceeded).SingleAsync();
        Assert.Equal(expected, entry.IpAddress);
    }

    [Fact]
    public async Task C_without_header_local_requests_still_work()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/giris")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/saglik")).StatusCode);
    }
}
