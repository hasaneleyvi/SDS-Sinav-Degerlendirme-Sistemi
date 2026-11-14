using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Görev 27-B: demo sağlayıcının soru–çıktı eşleştiricisi (anahtar kelime benzerliği, belirlenimci).</summary>
public class DemoOutcomeMatcherTests
{
    private static readonly AiOutcomeDefinition[] Outcomes =
    [
        new("ÖÇ1", "Bulut bilişim kavramlarını ve hizmet modellerini (IaaS, PaaS, SaaS) açıklar."),
        new("ÖÇ2", "Sanallaştırma ve konteyner teknolojilerini karşılaştırır."),
        new("ÖÇ3", "Bulut üzerinde ölçeklenebilir ve güvenli bir uygulama mimarisi tasarlar.")
    ];

    private static AiOutcomeSuggestion One(string text, string? answer = null, params string?[] options) =>
        DemoOutcomeMatcher.Suggest(new AiOutcomeRequest([new AiOutcomeQuestion(1, text, options, answer)], Outcomes)).Single();

    [Fact]
    public void Primary_and_secondary_with_shared_concepts()
    {
        var s = One("Uygulama geliştiricilere çalışma ortamı ve araçlarını hizmet olarak sunan model hangisidir?", "C",
            "IaaS", "SaaS", "PaaS", "NaaS", "BaaS");

        Assert.Equal([("ÖÇ1", OutcomeLinkRole.Birincil, 70), ("ÖÇ3", OutcomeLinkRole.Ikincil, 30)],
            s.Matches.Select(m => (m.OutcomeCode, m.Role, m.WeightPercent)));
        Assert.Equal("Ortak kavramlar: ÖÇ1: hizmet, model, PaaS · ÖÇ3: Uygulama", s.Rationale);
    }

    [Fact]
    public void Only_correct_option_counts_and_single_match_is_100()
    {
        // Yanlış seçenekteki "Güvenlik duvarı" ÖÇ3'e işaret etmez
        var s = One("Fiziksel sunucu üzerinde birden çok sanal makine çalıştırmayı sağlayan yazılım hangisidir?", "A",
            "Hipervizör", "Derleyici", "Yük dengeleyici", "DNS sunucusu", "Güvenlik duvarı");
        Assert.Equal(("ÖÇ2", OutcomeLinkRole.Birincil, 100), (s.Matches.Single().OutcomeCode, s.Matches.Single().Role, s.Matches.Single().WeightPercent));
    }

    [Fact]
    public void No_suggestion_when_unsure_or_unreadable()
    {
        Assert.Empty(One("Dosyaların anahtar-nesne biçiminde saklandığı depolama türü hangisidir?").Matches);
        // ÖÇ1 (model) ve ÖÇ3 (güvenli) eşit → emin değil
        var tie = One("Paylaşılan sorumluluk modelinde güvenlik kime aittir?");
        Assert.Empty(tie.Matches);
        Assert.Contains("eşit benzerlikte", tie.Note);
        Assert.Contains("Öneri yok, elle eşleştirin", One("").Note);
    }

    [Fact]
    public void Same_input_gives_same_output()
    {
        var request = new AiOutcomeRequest([new AiOutcomeQuestion(3, "Bulut uygulamalarında yatay ölçekleme neyi ifade eder?", [])], Outcomes);
        Assert.Equal(
            DemoOutcomeMatcher.Suggest(request).Single().Matches,
            DemoOutcomeMatcher.Suggest(request).Single().Matches);
    }
}

/// <summary>
/// Görev 27-B: yapay zekâ ile soru–çıktı eşleştirme önerisi (Yönerge §3 adım 5, §4). Örnek: SampleFiles/AI/soru-kitapcigi-A.pdf
/// (Görev 26) + Bulut Bilişim ÖÇ1–ÖÇ3. Öneri kabul edilmeden ilişki yazılmaz; düzenlenen satır "AI → Öğretim elemanı" saklanır.
/// </summary>
public sealed class AiOutcomeServiceTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly ExamService _exams;
    private readonly LearningOutcomeService _outcomes;
    private readonly int _ownerId;
    private readonly int _otherId;
    private readonly int _examId;
    private readonly int _courseId;

    static AiOutcomeServiceTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public AiOutcomeServiceTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User
        {
            Email = "saydogan@selcuk.edu.tr", Title = "Dr. Öğr. Üyesi", FirstName = "Şükrü", LastName = "Aydoğan",
            FullName = "Dr. Öğr. Üyesi Şükrü Aydoğan", EmployeeNumber = "1", Role = Role, PasswordHash = "x"
        };
        var other = new User { Email = "b@test", FullName = "Başka Hoca", EmployeeNumber = "2", Role = Role, PasswordHash = "x" };
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 4, Department = TestDepartments.New() };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var exam = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(owner, other, exam);
        _db.OptikFormSettings.Add(new OptikFormSetting
        {
            StudentNoStart = 0, StudentNoLength = 9, ExamTypeStart = 9,
            NameStart = 10, NameLength = 30, AnswersStart = 40, AnswersLength = 26, BookletInFirstChar = true
        });
        _db.SaveChanges();
        (_ownerId, _otherId, _examId, _courseId) = (owner.Id, other.Id, exam.Id, course.Id);
        _exams = new ExamService(_db, new CourseService(_db));
        _outcomes = new LearningOutcomeService(_db, _exams, new CourseService(_db));
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private AiOutcomeService Service(IAiService? ai = null) =>
        new(_db, _exams, _outcomes, ai ?? new DemoAiService(), new AnonymizationService(_db), new AiRequestLogService(_db));

    private static ExamUploadFile Open(string path) =>
        new(Path.GetFileName(path), File.OpenRead(Path.Combine(AppContext.BaseDirectory, "SampleFiles", path)));

    /// <summary>Görev 26 akışı: optik + 2 kitapçık + A soru dosyası ayrıştırıldı (onay gerekmez) + B = A + 3 + ÖÇ1–ÖÇ3.</summary>
    private async Task PrepareAsync(bool questionFile = true)
    {
        var files = new ExamFileService(_db, _exams, new OptikParser(), new ClassListReader());
        var keys = new AnswerKeyService(_db, _exams);
        Assert.Equal(ExamFileStatus.Ok, (await files.UploadAsync(_examId, Open("optik-ornek.txt"), [Open("sinif-listesi-ornek.xlsx")], _ownerId, Role)).Status);
        Assert.True((await keys.SaveSettingsAsync(_examId, new AnswerKeySettings(100, 2, true, false), _ownerId, Role)).Ok);
        if (questionFile)
        {
            Assert.True((await new QuestionFileService(_db, _exams).UploadAsync(_examId, "A", Open(Path.Combine("AI", "soru-kitapcigi-A.pdf")), _ownerId, Role)).Ok);
            var ai = new AiAnswerKeyService(_db, _exams, keys, new DemoAiService(), new AnonymizationService(_db), new AiRequestLogService(_db));
            Assert.True((await ai.ParseAsync(_examId, "A", _ownerId, Role)).Ok);
        }
        Assert.True((await _outcomes.SaveBookletMapAsync(_examId, new() { ["B"] = DemoPastTermSeeder.CorrectBookletRow() }, _ownerId, Role)).Ok);
        foreach (var text in DemoPastTermSeeder.OutcomeTexts)
            Assert.True((await _outcomes.AddOutcomeAsync(_courseId, text, _ownerId, Role)).Ok);
    }

    private async Task<Dictionary<string, int>> OutcomeIdsAsync() =>
        (await _outcomes.GetOutcomesAsync(_courseId, _ownerId, Role)).Outcomes.ToDictionary(o => o.Label, o => o.Id);

    [Fact]
    public async Task Button_is_disabled_without_question_text_but_manual_matching_works()
    {
        await PrepareAsync(questionFile: false);
        var state = await Service().GetStateAsync(_examId, _ownerId, Role);

        Assert.False(state.Available);
        Assert.Equal(AiOutcomeService.NoTextReason, state.UnavailableReason);
        Assert.Equal(ExamFileStatus.Invalid, (await Service().SuggestAsync(_examId, _ownerId, Role)).Status);
        Assert.False(await _db.AiRequestLogs.AnyAsync(l => l.Purpose == AiPurposes.OutcomeMatching));

        var ids = await OutcomeIdsAsync();
        Assert.True((await _outcomes.SaveMatrixAsync(_examId, [(ids["ÖÇ1"], 1)], _ownerId, Role)).Ok);
    }

    [Fact]
    public async Task Sample_booklet_suggestions_are_stored_as_draft_only()
    {
        await PrepareAsync();
        var service = Service();
        var result = await service.SuggestAsync(_examId, _ownerId, Role);
        Assert.True(result.Ok, string.Join("; ", result.Errors));

        var state = await service.GetStateAsync(_examId, _ownerId, Role);
        var ids = await OutcomeIdsAsync();
        var label = ids.ToDictionary(p => p.Value, p => p.Key);
        string Describe(AiOutcomeRow r) => OutcomeWeights.Describe(r.Suggested, id => label[id]);

        Assert.Equal(25, state.Rows.Count);
        Assert.Equal("demo-eslestirici 1.0", state.Model);
        // README'deki demo sonucu: 3 soruda ikincil çıktı, 9 soruda öneri yok
        Assert.Equal("ÖÇ1 Birincil %70 + ÖÇ3 İkincil %30", Describe(state.Rows[1]));
        Assert.Equal("ÖÇ2 Birincil %70 + ÖÇ3 İkincil %30", Describe(state.Rows[7]));
        Assert.Equal("ÖÇ3 Birincil %70 + ÖÇ1 İkincil %30", Describe(state.Rows[22]));
        Assert.Equal([2, 8, 23], state.Rows.Where(r => r.Suggested.Count > 1).Select(r => r.QuestionNo));
        Assert.Equal([4, 7, 10, 11, 13, 15, 18, 21, 25], state.Rows.Where(r => !r.HasSuggestion).Select(r => r.QuestionNo));
        Assert.Contains("okunamadı", state.Rows[6].Note);
        Assert.Equal("ÖÇ1 Birincil %100", Describe(state.Rows[13]));   // S14 (belirsiz cevap) metni okunur
        Assert.Equal([1, 3, 5, 9, 14, 16, 20], Primary("ÖÇ1"));
        Assert.Equal([6, 19, 22], Primary("ÖÇ2"));
        Assert.Equal([12, 17, 24], Primary("ÖÇ3"));
        Assert.All(state.Rows, r => Assert.Equal(OutcomeSuggestionStatus.Bekliyor, r.Status));

        // Kabul edilmeden ilişki yazılmaz; istek kaydı amaç ve model ile
        Assert.False(await _db.OutcomeQuestions.AnyAsync());
        var log = await _db.AiRequestLogs.SingleAsync(l => l.Purpose == AiPurposes.OutcomeMatching);
        Assert.Equal(("demo-eslestirici", "1.0", true, AiRequestStatus.Basarili), (log.ModelName, log.ModelVersion, log.Anonymized, log.Status));
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == AuditAction.AiRequestSent && a.Description.Contains("soru–çıktı")));

        List<int> Primary(string code) => state.Rows
            .Where(r => r.Suggested.Count == 1 && r.Suggested[0].OutcomeId == ids[code]).Select(r => r.QuestionNo).ToList();
    }

    [Fact]
    public async Task Texts_are_anonymized_before_sending()
    {
        await PrepareAsync();
        var q3 = await _db.BookletQuestions.SingleAsync(q => q.Booklet == "A" && q.QuestionNo == 3);
        q3.Text = "Şükrü Aydoğan (saydogan@selcuk.edu.tr) ve 233011001 numaralı öğrenci için SaaS modeli hangisidir?";
        await _db.SaveChangesAsync();
        var spy = new SpyAiService();

        var preview = await Service(spy).PreviewAsync(_examId, _ownerId, Role);
        Assert.True((await Service(spy).SuggestAsync(_examId, _ownerId, Role)).Ok);

        var sent = spy.LastRequest!.Questions.Single(q => q.QuestionNo == 3).Text;
        Assert.DoesNotContain("Aydoğan", sent);
        Assert.DoesNotContain("saydogan@", sent);
        Assert.DoesNotContain("233011001", sent);
        Assert.Contains(Anonymizer.NameMask, sent);
        Assert.Equal(3, preview.Masking!.Total);
        Assert.Contains(Anonymizer.EmailMask, preview.MaskedText);
        Assert.Contains("ÖÇ1: Bulut bilişim", preview.MaskedText);
        Assert.Equal(3, (await _db.AiRequestLogs.SingleAsync(l => l.Purpose == AiPurposes.OutcomeMatching)).MaskedCount);
        // Çıktılar sağlayıcıya veritabanı kimliğiyle değil etiketle gider
        Assert.Equal(["ÖÇ1", "ÖÇ2", "ÖÇ3"], spy.LastRequest.Outcomes.Select(o => o.Code));
    }

    [Fact]
    public async Task Accept_edit_reject_are_saved_with_ai_to_instructor_record()
    {
        await PrepareAsync();
        var service = Service();
        await service.SuggestAsync(_examId, _ownerId, Role);
        var ids = await OutcomeIdsAsync();

        var result = await service.ApplyAsync(_examId,
        [
            new AiOutcomeDecision(1, AiOutcomeAction.Accept),
            new AiOutcomeDecision(2, AiOutcomeAction.Edit, [new OutcomeLink(ids["ÖÇ1"], 2)]),
            new AiOutcomeDecision(3, AiOutcomeAction.Reject),
            // Değiştirilmeden "düzenlenen" satır kabuldür
            new AiOutcomeDecision(8, AiOutcomeAction.Edit,
                [new OutcomeLink(ids["ÖÇ2"], 8, OutcomeLinkRole.Birincil, 70), new OutcomeLink(ids["ÖÇ3"], 8, OutcomeLinkRole.Ikincil, 30)]),
            // Önerisi olmayan soru elle düzenlenebilir
            new AiOutcomeDecision(4, AiOutcomeAction.Edit, [new OutcomeLink(ids["ÖÇ1"], 4)])
        ], _ownerId, Role);

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        Assert.Equal((2, 2, 1), (result.Accepted, result.Edited, result.Rejected));
        Assert.Contains("S2 AI: ÖÇ1 Birincil %70 + ÖÇ3 İkincil %30 → Öğretim elemanı: ÖÇ1 Birincil %100", result.Corrections);
        Assert.Contains("S4 AI: (yok) → Öğretim elemanı: ÖÇ1 Birincil %100", result.Corrections);

        var links = await _db.OutcomeQuestions.AsNoTracking().OrderBy(q => q.QuestionNo).ThenBy(q => q.WeightPercent).ToListAsync();
        Assert.Equal([1, 2, 4, 8, 8], links.Select(l => l.QuestionNo));   // S3 silindi → ilişki yok
        Assert.Equal(OutcomeLinkSource.YapayZeka, links[0].Source);
        Assert.StartsWith("Ortak kavramlar", links[0].Rationale);
        Assert.Equal(OutcomeLinkSource.OgretimElemani, links[1].Source);
        Assert.All(links.Where(l => l.QuestionNo == 8), l => Assert.Equal(OutcomeLinkSource.YapayZeka, l.Source));

        var rows = (await service.GetStateAsync(_examId, _ownerId, Role)).Rows.ToDictionary(r => r.QuestionNo);
        Assert.Equal(OutcomeSuggestionStatus.Kabul, rows[1].Status);
        Assert.Equal(OutcomeSuggestionStatus.Duzenlendi, rows[2].Status);
        Assert.Equal("S2 AI: ÖÇ1 Birincil %70 + ÖÇ3 İkincil %30 → Öğretim elemanı: ÖÇ1 Birincil %100", rows[2].CorrectionLabel);
        Assert.Equal(OutcomeSuggestionStatus.Silindi, rows[3].Status);
        Assert.Equal(OutcomeSuggestionStatus.Bekliyor, rows[5].Status);
        var audit = await _db.AuditLogs.SingleAsync(a => a.Action == AuditAction.OutcomeSuggestionsApplied);
        Assert.Contains("S2 AI: ÖÇ1 Birincil %70", audit.Description);

        // Karara bağlanmış öneri tekrar uygulanamaz
        Assert.Equal(ExamFileStatus.Invalid, (await service.ApplyAsync(_examId, [new AiOutcomeDecision(1, AiOutcomeAction.Accept)], _ownerId, Role)).Status);
    }

    [Fact]
    public async Task Invalid_edit_rejects_whole_batch()
    {
        await PrepareAsync();
        var service = Service();
        await service.SuggestAsync(_examId, _ownerId, Role);
        var ids = await OutcomeIdsAsync();

        var result = await service.ApplyAsync(_examId,
        [
            new AiOutcomeDecision(1, AiOutcomeAction.Accept),
            new AiOutcomeDecision(2, AiOutcomeAction.Edit,
                [new OutcomeLink(ids["ÖÇ1"], 2, OutcomeLinkRole.Birincil, 70), new OutcomeLink(ids["ÖÇ3"], 2, OutcomeLinkRole.Ikincil, 20)]),
            new AiOutcomeDecision(4, AiOutcomeAction.Accept)   // önerisi yok
        ], _ownerId, Role);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Contains(result.Errors, e => e.Contains("%100"));
        Assert.Contains(result.Errors, e => e.Contains("Soru 4") && e.Contains("öneri yok"));
        Assert.False(await _db.OutcomeQuestions.AnyAsync());
        Assert.All(await _db.OutcomeSuggestions.ToListAsync(), s => Assert.Equal(OutcomeSuggestionStatus.Bekliyor, s.Status));
    }

    [Fact]
    public async Task Provider_error_is_logged_and_nothing_is_saved()
    {
        await PrepareAsync();
        var result = await Service(new FailingAiService()).SuggestAsync(_examId, _ownerId, Role);

        Assert.Equal(ExamFileStatus.Invalid, result.Status);
        Assert.Contains("kota aşıldı", result.Errors.Single());
        Assert.False(await _db.OutcomeSuggestions.AnyAsync());
        Assert.Equal(AiRequestStatus.Hata, (await _db.AiRequestLogs.SingleAsync(l => l.Purpose == AiPurposes.OutcomeMatching)).Status);
    }

    [Fact]
    public async Task Stranger_cannot_suggest_or_apply()
    {
        await PrepareAsync();
        await Service().SuggestAsync(_examId, _ownerId, Role);

        Assert.Equal(ExamFileStatus.Forbidden, (await Service().GetStateAsync(_examId, _otherId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await Service().PreviewAsync(_examId, _otherId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await Service().SuggestAsync(_examId, _otherId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await Service().ApplyAsync(_examId, [new AiOutcomeDecision(1, AiOutcomeAction.Accept)], _otherId, Role)).Status);
        Assert.False(await _db.OutcomeQuestions.AnyAsync());
    }

    private sealed class SpyAiService : IAiService
    {
        public AiOutcomeRequest? LastRequest { get; private set; }
        public string ProviderName => "Demo";

        public Task<AiAnswerKeyResult> ParseAnswerKeyAsync(AiAnswerKeyRequest request, CancellationToken cancellationToken = default) =>
            new DemoAiService().ParseAnswerKeyAsync(request, cancellationToken);

        public Task<AiOutcomeResult> SuggestOutcomesAsync(AiOutcomeRequest request, CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            return new DemoAiService().SuggestOutcomesAsync(request, cancellationToken);
        }

        public Task<AiImprovementResult> SuggestImprovementsAsync(AiImprovementRequest request, CancellationToken cancellationToken = default) =>
            new DemoAiService().SuggestImprovementsAsync(request, cancellationToken);
    }

    private sealed class FailingAiService : IAiService
    {
        public string ProviderName => "Test";

        public Task<AiAnswerKeyResult> ParseAnswerKeyAsync(AiAnswerKeyRequest request, CancellationToken cancellationToken = default) =>
            throw new AiException("kota aşıldı");

        public Task<AiOutcomeResult> SuggestOutcomesAsync(AiOutcomeRequest request, CancellationToken cancellationToken = default) =>
            throw new AiException("kota aşıldı");

        public Task<AiImprovementResult> SuggestImprovementsAsync(AiImprovementRequest request, CancellationToken cancellationToken = default) =>
            throw new AiException("kota aşıldı");
    }
}
