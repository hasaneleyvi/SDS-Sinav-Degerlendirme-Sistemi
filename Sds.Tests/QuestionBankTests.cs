using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;
using Xunit.Abstractions;

namespace Sds.Tests;

/// <summary>
/// Görev 30-A (Yönerge §5): soru bankası. Demo ile aynı veri: 2024-2025 Güz ve 2025-2026 Bahar Bulut Bilişim (DemoPastTermSeeder) +
/// Ara Sınav soru metinleri (DemoQuestionBankSeeder: Güz S1/S4/S6/S10/S19/S23 = Bahar S1/S4/S6/S12/S19/S23; Güz S14 ≈ Bahar S14).
/// </summary>
public sealed class QuestionBankTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private readonly ITestOutputHelper _output;
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;
    private readonly AcademicTerm _olderTerm;
    private readonly AcademicTerm _pastTerm;
    private readonly AcademicTerm _activeTerm;
    private readonly int _olderCourseId;
    private readonly int _pastCourseId;
    private readonly int _ownerId;
    private readonly int _otherId;
    private readonly int _assistantId;
    private readonly int _headId;
    private readonly int _otherHeadId;
    private readonly int _adminId;

    static QuestionBankTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public QuestionBankTests(ITestOutputHelper output)
    {
        _output = output;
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
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<TermService>();
        services.AddScoped<QuestionBankService>();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _db.Database.EnsureCreated();

        _olderTerm = new AcademicTerm { Year = "2024-2025", Semester = Semester.Guz };
        _pastTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar };
        _activeTerm = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Dr. Öğr. Üyesi Şükrü Aydoğan", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var other = new User { Email = "b@test", FullName = "Başka Hoca", EmployeeNumber = "2", Role = Role, PasswordHash = "x" };
        var assistant = new User { Email = "y@test", FullName = "Arş. Gör. Mert Yalın", EmployeeNumber = "6", Role = Role, PasswordHash = "x" };
        var head = new User { Email = "c@test", FullName = "Prof. Dr. Murat Yıldırım", EmployeeNumber = "3", Role = UserRole.BolumBaskani, PasswordHash = "x" };
        var otherHead = new User { Email = "e@test", FullName = "Prof. Dr. Ahmet Kurt", EmployeeNumber = "5", Role = UserRole.BolumBaskani, PasswordHash = "x" };
        var admin = new User { Email = "d@test", FullName = "Dekan", EmployeeNumber = "4", Role = UserRole.Admin, PasswordHash = "x" };
        var faculty = new Faculty { Name = "Teknoloji Fakültesi" };
        var dept = TestDepartments.New(faculty: faculty);
        var otherDept = TestDepartments.New("Elektrik-Elektronik Mühendisliği", "EEM", faculty);
        head.Department = dept;
        otherHead.Department = otherDept;
        Course NewCourse(AcademicTerm term)
        {
            var c = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 4, Department = dept };
            c.CourseInstructors.Add(new CourseInstructor { Course = c, User = owner });
            return c;
        }
        var older = NewCourse(_olderTerm);
        var past = NewCourse(_pastTerm);
        // Yardımcı sadece 2025-2026 Bahar kaydında (ders + dönem bazında)
        past.CourseInstructors.Add(new CourseInstructor { Course = past, User = assistant, Role = InstructorRole.Yardimci });
        var active = NewCourse(_activeTerm);
        _db.AddRange(owner, other, assistant, head, otherHead, admin, older, past, active, otherDept);
        foreach (var t in new[] { _olderTerm, _pastTerm, _activeTerm })
            _db.GradingRules.Add(GradingRuleService.CreateRule(t, GradeRules.Default));
        _db.OptikFormSettings.Add(new OptikFormSetting
        {
            StudentNoStart = 0, StudentNoLength = 9, ExamTypeStart = 9,
            NameStart = 10, NameLength = 30, AnswersStart = 40, AnswersLength = 26, BookletInFirstChar = true
        });
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, dept, head);
        TestDepartments.MakeHead(_db, otherDept, otherHead);
        (_olderCourseId, _pastCourseId) = (older.Id, past.Id);
        (_ownerId, _otherId, _assistantId, _headId, _otherHeadId, _adminId) = (owner.Id, other.Id, assistant.Id, head.Id, otherHead.Id, admin.Id);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
        _connection.Dispose();
    }

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();
    private QuestionBankService Bank => Get<QuestionBankService>();
    private static string SampleDir => Path.Combine(AppContext.BaseDirectory, "SampleFiles");

    private async Task ActivateAsync(AcademicTerm term)
    {
        await Get<TermService>().SetActiveAsync(term.Id, UserRole.Admin);
        _db.ChangeTracker.Clear();
    }

    /// <summary>Demo ile aynı (SeedData). Güz ve Bahar Ara Sınav Id'leri döner.</summary>
    private async Task<(int Autumn, int Spring)> SeedAsync()
    {
        var sp = _scope.ServiceProvider;
        await ActivateAsync(_olderTerm);
        var autumn = await DemoPastTermSeeder.CreateCompletedExamAsync(sp, _olderCourseId, _ownerId, SampleDir,
            ExamType.Vize, DemoPastTermSeeder.FinalOptikFile, DemoPastTermSeeder.OlderOutcomeTexts);
        await DemoPastTermSeeder.CreateCompletedExamAsync(sp, _olderCourseId, _ownerId, SampleDir,
            ExamType.Final, DemoPastTermSeeder.VizeOptikFile, DemoPastTermSeeder.OlderOutcomeTexts);
        await ActivateAsync(_pastTerm);
        var spring = await DemoPastTermSeeder.CreateCompletedVizeAsync(sp, _pastCourseId, _ownerId, SampleDir);
        await DemoPastTermSeeder.CreateCompletedFinalAsync(sp, _pastCourseId, _ownerId, SampleDir);
        await ActivateAsync(_activeTerm);
        await DemoQuestionBankSeeder.SeedAsync(_db, _olderCourseId, _pastCourseId);
        _db.ChangeTracker.Clear();
        return (autumn, spring);
    }

    private static BankQuestion FindBy(QuestionBankPage page, int examId, int questionNo) =>
        page.Questions.Single(q => q.Usages.Any(u => u.ExamId == examId && u.QuestionNo == questionNo));

    // ---------- Kimlik (parmak izi) ----------

    [Fact]
    public void Fingerprint_SameTextIgnoringCaseSpacesAndPunctuation_IsSameKey()
    {
        var a = QuestionBankKeys.Fingerprint("Kaynakların talebe göre otomatik olarak artırılıp azaltılmasına ne ad verilir?");
        var b = QuestionBankKeys.Fingerprint("  KAYNAKLARIN talebe göre   otomatik olarak artırılıp azaltılmasına ne ad verilir");
        Assert.NotNull(a);
        Assert.Equal(a, b);
        Assert.NotEqual(a, QuestionBankKeys.Fingerprint("Kaynakların talebe göre elle artırılmasına ne ad verilir?"));
        Assert.Equal("ıaas nedir", QuestionBankKeys.Normalize("IaaS, nedir?"));
    }

    [Fact]
    public void Fingerprint_ImageOnlyOrEmptyText_IsNotInBank()
    {
        Assert.Null(QuestionBankKeys.Fingerprint("[GÖRSEL]"));
        Assert.Null(QuestionBankKeys.Fingerprint("  ?! "));
        Assert.Null(QuestionBankKeys.Fingerprint(null));
    }

    // ---------- Banka sayfası ----------

    [Fact]
    public async Task CourseBank_SameText_IsOneBankQuestion_ReusedOnTop()
    {
        var (autumn, spring) = await SeedAsync();
        var page = await Bank.GetCourseBankAsync(_pastCourseId, _ownerId, Role);

        Assert.True(page.Ok);
        Assert.True(page.CanEdit);
        Assert.Equal(4, page.ExamCount);   // iki dönem × Ara Sınav + Final (Final'lerde metin yok)
        // 25 + 25 soru, 6 tanesi ortak → 44 banka sorusu; tekrar kullanılanlar üstte
        Assert.Equal(44, page.Questions.Count);
        Assert.Equal(6, page.Questions.Count(q => q.IsReused));
        Assert.All(page.Questions.Take(6), q => Assert.Equal(2, q.UsageCount));

        // Güz S10 = Bahar S12 (farklı numara), Güz S4 = Bahar S4 (yazım farkı)
        var s12 = FindBy(page, spring, 12);
        Assert.Contains(s12.Usages, u => u.ExamId == autumn && u.QuestionNo == 10);
        var s4 = FindBy(page, spring, 4);
        Assert.Contains(s4.Usages, u => u.ExamId == autumn && u.QuestionNo == 4);
        Assert.All(s4.Usages, u => Assert.Equal(BankMatch.Otomatik, u.Match));
        // Kullanımlar dönem sırasıyla: önce 2024-2025 Güz
        Assert.Equal("2024-2025 Güz", s12.Usages[0].TermName);
        Assert.Equal("2025-2026 Bahar", s12.Usages[1].TermName);
        // Güz S14 ile Bahar S14 metni farklı → ayrı
        Assert.Equal(1, FindBy(page, spring, 14).UsageCount);
    }

    [Fact]
    public async Task CourseBank_Values_AreTheSameAsExamAnalysis()
    {
        var (autumn, spring) = await SeedAsync();
        var page = await Bank.GetCourseBankAsync(_pastCourseId, _ownerId, Role);
        var reports = new Dictionary<int, ExamReport>
        {
            [autumn] = await Get<IExamReportService>().GetReportAsync(autumn, _ownerId, Role),
            [spring] = await Get<IExamReportService>().GetReportAsync(spring, _ownerId, Role)
        };

        // Puanlar değişmedi (soru metinleri eklenince ortalama aynı)
        Assert.Equal(62.74m, reports[spring].Statistics.Mean);

        foreach (var usage in page.Questions.SelectMany(q => q.Usages))
        {
            var q = reports[usage.ExamId].Questions.Single(x => x.QuestionNo == usage.QuestionNo);
            Assert.Equal(q.Rate, usage.Rate);
            Assert.Equal(q.Discrimination, usage.Discrimination);
            var outcomes = reports[usage.ExamId].Outcomes.Where(o => o.QuestionNos.Contains(usage.QuestionNo)).Select(o => o.Label);
            Assert.Equal(string.Join(", ", outcomes), usage.Outcomes);
        }

        // Trend = ilk (Güz) → son (Bahar) başarı
        foreach (var q in page.Questions.Where(q => q.IsReused))
        {
            Assert.Equal((q.Usages[0].Rate!.Value, q.Usages[1].Rate!.Value), q.Trend);
            _output.WriteLine($"{q.Usages[0].QuestionLabel}→{q.Usages[1].QuestionLabel}: %{q.Usages[0].Rate} → %{q.Usages[1].Rate} " +
                              $"D {q.Usages[0].Discrimination} → {q.Usages[1].Discrimination} ÖÇ {q.Usages[0].Outcomes} / {q.Usages[1].Outcomes} · {q.Text}");
        }
        var s14 = (FindBy(page, autumn, 14).Usages[0], FindBy(page, spring, 14).Usages[0]);
        _output.WriteLine($"S14: Güz %{s14.Item1.Rate} · Bahar %{s14.Item2.Rate}");
    }

    [Fact]
    public async Task CourseBank_HasNoStudentIdentity()
    {
        await SeedAsync();
        var page = await Bank.GetCourseBankAsync(_pastCourseId, _ownerId, Role);
        var json = JsonSerializer.Serialize(page);
        var students = await _db.ClassListEntries.AsNoTracking().Select(s => new { s.StudentNumber, s.FullName }).Distinct().ToListAsync();
        Assert.NotEmpty(students);
        foreach (var s in students)
        {
            Assert.DoesNotContain(s.StudentNumber, json);
            Assert.DoesNotContain(s.FullName, json);
        }
        Assert.DoesNotContain("233011", json);
    }

    [Fact]
    public async Task ExamBadges_ShowUsageCount()
    {
        var (_, spring) = await SeedAsync();
        var badges = await Bank.GetExamBadgesAsync(spring, _ownerId, Role);
        Assert.Equal(25, badges.Count);
        Assert.Equal(2, badges[12].UsageCount);
        Assert.Equal(1, badges[2].UsageCount);
        Assert.Equal(new[] { 1, 4, 6, 12, 19, 23 }, badges.Where(b => b.Value.UsageCount == 2).Select(b => b.Key).Order());
        Assert.Empty(await Bank.GetExamBadgesAsync(spring, _adminId, UserRole.Admin));
        Assert.Empty(await Bank.GetExamBadgesAsync(spring, _otherId, Role));
    }

    // ---------- Elle bağlama / bağ kaldırma ----------

    [Fact]
    public async Task Link_TwoDifferentTexts_BecomeSameBankQuestion_UnlinkRestores()
    {
        var (autumn, spring) = await SeedAsync();
        var page = await Bank.GetCourseBankAsync(_pastCourseId, _ownerId, Role);
        var target = FindBy(page, spring, 14);

        var linked = await Bank.LinkAsync(_pastCourseId, autumn, 14, target.Key, _ownerId, Role);
        Assert.True(linked.Ok, linked.Error);

        page = await Bank.GetCourseBankAsync(_pastCourseId, _ownerId, Role);
        var merged = FindBy(page, spring, 14);
        Assert.Equal(2, merged.UsageCount);
        Assert.Equal(7, page.Questions.Count(q => q.IsReused));
        var usage = merged.Usages.Single(u => u.ExamId == autumn);
        Assert.Equal(BankMatch.ElleBaglandi, usage.Match);
        Assert.Contains("Aydoğan", usage.LinkedBy);
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == AuditAction.QuestionBankLinked && a.TargetId == autumn));

        var unlinked = await Bank.UnlinkAsync(_pastCourseId, autumn, 14, _ownerId, Role);
        Assert.True(unlinked.Ok, unlinked.Error);
        page = await Bank.GetCourseBankAsync(_pastCourseId, _ownerId, Role);
        Assert.Equal(1, FindBy(page, spring, 14).UsageCount);
        Assert.Equal(BankMatch.Otomatik, FindBy(page, autumn, 14).Usages[0].Match);
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == AuditAction.QuestionBankUnlinked && a.TargetId == autumn));
    }

    [Fact]
    public async Task Unlink_AutomaticMatch_SeparatesQuestion_SecondUnlinkMergesBack()
    {
        var (autumn, spring) = await SeedAsync();

        Assert.True((await Bank.UnlinkAsync(_pastCourseId, autumn, 1, _ownerId, Role)).Ok);
        var page = await Bank.GetCourseBankAsync(_pastCourseId, _ownerId, Role);
        Assert.Equal(1, FindBy(page, spring, 1).UsageCount);
        Assert.Equal(BankMatch.ElleAyrildi, FindBy(page, autumn, 1).Usages[0].Match);

        Assert.True((await Bank.UnlinkAsync(_pastCourseId, autumn, 1, _ownerId, Role)).Ok);
        page = await Bank.GetCourseBankAsync(_pastCourseId, _ownerId, Role);
        Assert.Equal(2, FindBy(page, spring, 1).UsageCount);

        // Tek başına duran otomatik soru: bağ yok
        var single = await Bank.UnlinkAsync(_pastCourseId, spring, 2, _ownerId, Role);
        Assert.Equal(QuestionBankStatus.Invalid, single.Status);
    }

    [Fact]
    public async Task Link_InvalidTargetOrSameGroup_IsRejected()
    {
        var (autumn, spring) = await SeedAsync();
        var page = await Bank.GetCourseBankAsync(_pastCourseId, _ownerId, Role);
        Assert.Equal(QuestionBankStatus.Invalid, (await Bank.LinkAsync(_pastCourseId, autumn, 14, "h:yok", _ownerId, Role)).Status);
        Assert.Equal(QuestionBankStatus.Invalid,
            (await Bank.LinkAsync(_pastCourseId, autumn, 1, FindBy(page, spring, 1).Key, _ownerId, Role)).Status);
        Assert.False(await _db.QuestionBankLinks.AnyAsync());
    }

    // ---------- Yetkiler ----------

    [Fact]
    public async Task Access_OtherInstructorAndAdminAndOtherHead_AreForbidden()
    {
        var (autumn, spring) = await SeedAsync();
        Assert.Equal(QuestionBankStatus.Forbidden, (await Bank.GetCourseBankAsync(_pastCourseId, _otherId, Role)).Status);
        // Dekanlık soru bankasını görmez (soru metinleri gizli)
        Assert.Equal(QuestionBankStatus.Forbidden, (await Bank.GetCourseBankAsync(_pastCourseId, _adminId, UserRole.Admin)).Status);
        Assert.Equal(QuestionBankStatus.Forbidden, (await Bank.GetCourseBankAsync(_pastCourseId, _otherHeadId, UserRole.BolumBaskani)).Status);
        var page = await Bank.GetCourseBankAsync(_pastCourseId, _ownerId, Role);
        var key = FindBy(page, spring, 14).Key;
        Assert.Equal(QuestionBankStatus.Forbidden, (await Bank.LinkAsync(_pastCourseId, autumn, 14, key, _otherId, Role)).Status);
        Assert.Equal(QuestionBankStatus.Forbidden, (await Bank.LinkAsync(_pastCourseId, autumn, 14, key, _adminId, UserRole.Admin)).Status);
        Assert.Equal(QuestionBankStatus.Forbidden, (await Bank.UnlinkAsync(_pastCourseId, autumn, 1, _otherId, Role)).Status);
    }

    [Fact]
    public async Task Access_DepartmentHead_ViewsOnly()
    {
        var (autumn, spring) = await SeedAsync();
        var page = await Bank.GetCourseBankAsync(_pastCourseId, _headId, UserRole.BolumBaskani);
        Assert.True(page.Ok);
        Assert.False(page.CanEdit);
        Assert.Equal(6, page.Questions.Count(q => q.IsReused));
        var key = FindBy(page, spring, 14).Key;
        Assert.Equal(QuestionBankStatus.Forbidden, (await Bank.LinkAsync(_pastCourseId, autumn, 14, key, _headId, UserRole.BolumBaskani)).Status);
        Assert.Equal(QuestionBankStatus.Forbidden, (await Bank.UnlinkAsync(_pastCourseId, autumn, 1, _headId, UserRole.BolumBaskani)).Status);
        Assert.False(await _db.QuestionBankLinks.AnyAsync());
    }

    [Fact]
    public async Task Access_Assistant_SeesOwnTermRecordOnly_AndCanEditLinks()
    {
        var (_, spring) = await SeedAsync();
        var page = await Bank.GetCourseBankAsync(_pastCourseId, _assistantId, Role);
        Assert.True(page.Ok);
        Assert.True(page.CanEdit);
        // Yardımcı sadece Bahar kaydında: Güz kaydı (görüntüleme yetkisi yok) bankaya alınmaz
        Assert.Equal(2, page.HiddenCourseCount);
        Assert.Equal(2, page.ExamCount);
        Assert.Equal(25, page.Questions.Count);
        Assert.DoesNotContain(page.Questions, q => q.IsReused);
        Assert.Equal(QuestionBankStatus.Forbidden, (await Bank.GetCourseBankAsync(_olderCourseId, _assistantId, Role)).Status);
        Assert.True((await Bank.LinkAsync(_pastCourseId, spring, 2, FindBy(page, spring, 3).Key, _assistantId, Role)).Ok);
    }
}
