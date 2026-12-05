using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 26-C: yapay zekâ ile cevap anahtarı ayrıştırma ve onay (Yönerge §3 adım 1–2, §4, Kabul Kriteri 5).
/// Örnek: SampleFiles/AI/soru-kitapcigi-A.pdf/.docx (cevaplar optik-ornek.txt A anahtarıyla aynı; S7 sadece görsel,
/// S14 "Cevap: D ya da C"; başlıkta öğretim elemanı adı + e-postası).
/// </summary>
public sealed class AiAnswerKeyTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    // optik-ornek.txt A kitapçığı anahtarı
    private const string KeyA = "ABEEEADEDBEACCABCACDAEBEB";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly ExamService _exams;
    private readonly ExamFileService _files;
    private readonly AnswerKeyService _keys;
    private readonly ScoringService _scoring;
    private readonly MatchingService _matching;
    private readonly QuestionFileService _questionFiles;
    private readonly int _ownerId;
    private readonly int _otherId;
    private readonly int _examId;

    static AiAnswerKeyTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public AiAnswerKeyTests()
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
        (_ownerId, _otherId, _examId) = (owner.Id, other.Id, exam.Id);

        _exams = new ExamService(_db, new CourseService(_db));
        _files = new ExamFileService(_db, _exams, new OptikParser(), new ClassListReader());
        _keys = new AnswerKeyService(_db, _exams);
        _scoring = new ScoringService(_db, _exams);
        _matching = new MatchingService(_db, _exams, _scoring);
        _questionFiles = new QuestionFileService(_db, _exams);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private AiAnswerKeyService Service(IAiService? ai = null) =>
        new(_db, _exams, _keys, ai ?? new DemoAiService(), new AnonymizationService(_db), new AiRequestLogService(_db));

    private static readonly AnswerKeySettings Settings = new(100, 2, true, false);

    private static ExamUploadFile Open(string path) =>
        new(Path.GetFileName(path), File.OpenRead(Path.Combine(AppContext.BaseDirectory, "SampleFiles", path)));

    /// <summary>optik-ornek.txt + sınıf listesi + 2 kitapçık ayarı + A soru dosyası.</summary>
    private async Task PrepareAsync(string questionFile = "soru-kitapcigi-A.pdf")
    {
        Assert.Equal(ExamFileStatus.Ok, (await _files.UploadAsync(_examId, Open("optik-ornek.txt"), [Open("sinif-listesi-ornek.xlsx")], _ownerId, Role)).Status);
        Assert.True((await _keys.SaveSettingsAsync(_examId, Settings, _ownerId, Role)).Ok);
        var upload = await _questionFiles.UploadAsync(_examId, "A", Open(Path.Combine("AI", questionFile)), _ownerId, Role);
        Assert.True(upload.Ok, string.Join("; ", upload.Errors));
    }

    // Ekrandaki gibi: öneri + öğretim elemanının düzeltmeleri
    private static List<AiApprovalRow> Rows(AiKeyState state, params (int No, string Answer)[] changes) =>
        state.Rows.Select(r => new AiApprovalRow(r.QuestionNo,
            changes.FirstOrDefault(c => c.No == r.QuestionNo).Answer ?? r.AiAnswer, null)).ToList();

    // ---------- Ayrıştırma ----------

    [Theory]
    [InlineData("soru-kitapcigi-A.pdf")]
    [InlineData("soru-kitapcigi-A.docx")]
    public async Task Parses_sample_without_inventing_unreadable_answer(string file)
    {
        await PrepareAsync(file);
        var service = Service();

        var parsed = await service.ParseAsync(_examId, "A", _ownerId, Role);
        var state = await service.GetStateAsync(_examId, "A", _ownerId, Role);

        Assert.True(parsed.Ok, string.Join("; ", parsed.Errors));
        Assert.Equal(25, state.Rows.Count);
        Assert.False(state.Approved);
        // Önerilen anahtar: S7 boş (okunamadı, uydurulmadı), S14 D (yanlış, düşük güven); diğerleri A anahtarıyla aynı
        Assert.Equal("ABEEEA_EDBEACDABCACDAEBEB", string.Concat(state.Rows.Select(r => r.AiAnswer.Length == 0 ? "_" : r.AiAnswer)));
        Assert.Equal((AiParseStatus.Okunamadi, ""), (state.Rows[6].Status, state.Rows[6].AiAnswer));
        Assert.Equal((AiParseStatus.DusukGuven, "D"), (state.Rows[13].Status, state.Rows[13].AiAnswer));
        Assert.Equal(23, state.Rows.Count(r => r.Status == AiParseStatus.Okundu));
        Assert.All(state.Rows, r => Assert.Equal(4m, r.AiPoints));
        Assert.Equal("demo-ayristirici 1.0", state.Model);
    }

    [Fact]
    public async Task Question_texts_and_options_are_stored()
    {
        await PrepareAsync();
        await Service().ParseAsync(_examId, "A", _ownerId, Role);

        var q1 = await _db.BookletQuestions.SingleAsync(q => q.Booklet == "A" && q.QuestionNo == 1);
        Assert.Equal("Bulut bilişimde sunucu, depolama ve ağ altyapısının hizmet olarak sunulduğu model hangisidir?", q1.Text);
        Assert.Equal(new string?[] { "IaaS", "SaaS", "PaaS", "FaaS", "DaaS" }, q1.Options);
        var q7 = await _db.BookletQuestions.SingleAsync(q => q.QuestionNo == 7);
        Assert.Equal(("", null), (q7.Text, q7.OptionA));
        Assert.Contains("görsel", q7.AiNote);
    }

    [Fact]
    public async Task Text_is_anonymized_before_sending_and_model_is_logged()
    {
        await PrepareAsync();
        var spy = new SpyAiService();

        var preview = await Service(spy).PreviewAsync(_examId, "A", _ownerId, Role);
        Assert.Null(spy.LastRequest);                       // önizleme gönderim yapmaz
        await Service(spy).ParseAsync(_examId, "A", _ownerId, Role);

        Assert.Equal((1, 0, 1), (preview.Masking!.EmailCount, preview.Masking.NumberCount, preview.Masking.NameCount));
        var sent = spy.LastRequest!.Text;
        Assert.DoesNotContain("saydogan@selcuk.edu.tr", sent);
        Assert.DoesNotContain("Şükrü Aydoğan", sent);
        Assert.Contains("Dr. Öğr. Üyesi [AD SOYAD] - E-posta: [E-POSTA]", sent);
        Assert.Equal(preview.MaskedText, sent);

        var log = await _db.AiRequestLogs.SingleAsync();
        Assert.Equal((_ownerId, _examId, AiPurposes.AnswerKeyParsing, "Demo", "spy-model", "9.9"),
            (log.UserId, log.ExamId, log.Purpose, log.Provider, log.ModelName, log.ModelVersion));
        Assert.Equal((true, 2, AiRequestStatus.Basarili, sent.Length), (log.Anonymized, log.MaskedCount, log.Status, log.InputLength));
        Assert.Contains("Kitapçık A", log.ExamLabel);
        var audit = await _db.AuditLogs.SingleAsync(a => a.Action == AuditAction.AiRequestSent);
        Assert.Contains("spy-model 9.9", audit.Description);
        Assert.Contains("2 öğe maskelendi", audit.Description);
    }

    [Fact]
    public async Task Provider_error_is_logged_and_nothing_is_saved()
    {
        await PrepareAsync();

        var result = await Service(new FailingAiService()).ParseAsync(_examId, "A", _ownerId, Role);

        Assert.False(result.Ok);
        Assert.Contains("kota aşıldı", result.Errors.Single());
        Assert.Empty(_db.BookletQuestions);
        var log = await _db.AiRequestLogs.SingleAsync();
        Assert.Equal((AiRequestStatus.Hata, "kota aşıldı"), (log.Status, log.ErrorMessage));
        Assert.Contains(_db.AuditLogs, a => a.Action == AuditAction.AiRequestSent && a.Description.Contains("başarısız"));
    }

    [Fact]
    public async Task Provider_answer_for_unreadable_question_is_discarded()
    {
        // Sağlayıcı "Okunamadı" deyip yine de cevap döndürse bile cevap boş kalır; dosyada olmayan soru eklenir; fazlası alınmaz
        AiParsedQuestion Q(int no, string? answer, AiParseStatus status) => new(no, "s", ["a", "b", "c", "d", "e"], answer, 4, status, null);
        var (rows, warnings) = AiAnswerKeyService.Normalize(
            [Q(1, "B", AiParseStatus.Okunamadi), Q(2, "X", AiParseStatus.Okundu), Q(4, "AC", AiParseStatus.Okundu), Q(5, "A", AiParseStatus.Okundu)],
            questionCount: 4, allowMultiple: false);

        Assert.Equal([1, 2, 3, 4], rows.Select(r => r.QuestionNo));
        Assert.All(rows.Take(3), r => Assert.Equal((AiParseStatus.Okunamadi, (string?)null), (r.Status, r.SuggestedAnswer)));
        Assert.Contains("bulunamadı", rows[2].Note);
        Assert.Equal((AiParseStatus.DusukGuven, "A"), (rows[3].Status, rows[3].SuggestedAnswer));
        Assert.Contains("1 soru", warnings.Single());
    }

    [Fact]
    public async Task Other_instructor_cannot_preview_parse_or_approve()
    {
        await PrepareAsync();
        var service = Service();

        Assert.Equal(ExamFileStatus.Forbidden, (await service.PreviewAsync(_examId, "A", _otherId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await service.ParseAsync(_examId, "A", _otherId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await service.ApproveAsync(_examId, Settings, "A", [], _otherId, Role)).Status);
        Assert.Empty(_db.AiRequestLogs);
    }

    // ---------- Onay ----------

    [Fact]
    public async Task Key_is_not_final_without_approval()
    {
        await PrepareAsync();
        await Service().ParseAsync(_examId, "A", _ownerId, Role);

        var key = await _keys.GetStateAsync(_examId, _ownerId, Role);
        Assert.DoesNotContain("A", key.SavedBooklets);
        Assert.Empty(_db.AnswerKeyItems);
        Assert.False(key.AiBooklets["A"].Approved);
    }

    [Fact]
    public async Task Unreadable_question_must_be_filled_before_approval()
    {
        await PrepareAsync();
        var service = Service();
        await service.ParseAsync(_examId, "A", _ownerId, Role);
        var state = await service.GetStateAsync(_examId, "A", _ownerId, Role);

        var result = await service.ApproveAsync(_examId, Settings, "A", Rows(state), _ownerId, Role);

        Assert.False(result.Ok);
        Assert.Contains("Soru 7", result.Errors.Single());
        Assert.Empty(_db.AnswerKeyItems);
        Assert.All(_db.BookletQuestions, q => Assert.Null(q.ApprovedAt));
    }

    [Fact]
    public async Task Approval_saves_key_and_records_corrections_then_scores_match_reference()
    {
        await PrepareAsync();
        var service = Service();
        await service.ParseAsync(_examId, "A", _ownerId, Role);
        var state = await service.GetStateAsync(_examId, "A", _ownerId, Role);

        var result = await service.ApproveAsync(_examId, Settings, "A", Rows(state, (7, "D"), (14, "C")), _ownerId, Role);

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        Assert.Equal(["S7 AI: (okunamadı) → Öğretim elemanı: D", "S14 AI: D → Öğretim elemanı: C"], result.Corrections);
        // Kayıtlı anahtar = optik-ornek.txt A anahtarı
        var saved = await _db.AnswerKeyItems.Where(k => k.Booklet == "A").OrderBy(k => k.QuestionNo).ToListAsync();
        Assert.Equal(KeyA, string.Concat(saved.Select(k => k.CorrectAnswers)));
        Assert.All(saved, k => Assert.Equal(4m, k.Points));
        // Yapay zekâ önerisi ve onay birlikte saklanır
        var q14 = await _db.BookletQuestions.SingleAsync(q => q.QuestionNo == 14);
        Assert.Equal(("D", "C", true), (q14.AiAnswer, q14.ApprovedAnswer, q14.AnswerCorrected));
        Assert.Equal(_ownerId, q14.ApprovedByUserId);
        var after = await service.GetStateAsync(_examId, "A", _ownerId, Role);
        Assert.True(after.Approved);
        var audit = await _db.AuditLogs.SingleAsync(a => a.Action == AuditAction.AnswerKeyApprovedFromAi);
        Assert.Contains("S14 AI: D → Öğretim elemanı: C", audit.Description);
        var summary = (await _keys.GetStateAsync(_examId, _ownerId, Role)).AiBooklets["A"];
        Assert.Equal((true, "demo-ayristirici 1.0", 2), (summary.Approved, summary.Model, summary.Corrections.Count));

        // B kitapçığı optik dosyasındaki anahtar satırından; puanlama referans değerlerle aynı (Ahmet 72, ortalama 62,74)
        var keyB = await _db.OptikRecords.Where(r => r.ExamId == _examId && r.IsKeyLine && r.Booklet == "B").SingleAsync();
        Assert.True((await _keys.SaveBookletAsync(_examId, Settings, "B", keyB.Answers.Select(c => c.ToString()).ToList(), null, _ownerId, Role)).Ok);
        await _matching.GetStateAsync(_examId, _ownerId, Role);
        await _matching.AcceptSuggestionsAsync(_examId, null, _ownerId, Role);
        Assert.True((await _matching.CompleteAsync(_examId, _ownerId, Role)).Ok);
        var scores = (await _scoring.GetScoresAsync(_examId, _ownerId, Role)).Rows.ToDictionary(r => r.StudentNumber);
        Assert.Equal(72m, scores["233011001"].DisplayScore);
        Assert.Equal(62.74m, new StatisticsService().Calculate(scores.Values).Mean);
    }

    [Fact]
    public async Task Point_corrections_are_recorded_when_dynamic_scoring_is_off()
    {
        await PrepareAsync();
        var manual = Settings with { DynamicScoring = false };
        Assert.True((await _keys.SaveSettingsAsync(_examId, manual, _ownerId, Role)).Ok);
        var service = Service();
        await service.ParseAsync(_examId, "A", _ownerId, Role);
        var state = await service.GetStateAsync(_examId, "A", _ownerId, Role);
        // S1 8 puan, S2 0 puan (toplam yine 100)
        var rows = state.Rows.Select(r => new AiApprovalRow(r.QuestionNo, r.QuestionNo == 7 ? "D" : r.AiAnswer,
            r.QuestionNo switch { 1 => 8m, 2 => 0m, _ => 4m })).ToList();

        var result = await service.ApproveAsync(_examId, manual, "A", rows, _ownerId, Role);

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        Assert.Contains("S1 AI puan: 4 → Öğretim elemanı: 8", result.Corrections);
        Assert.Contains("S2 AI puan: 4 → Öğretim elemanı: 0", result.Corrections);
    }

    [Fact]
    public async Task Manual_edit_after_approval_keeps_ai_suggestion_and_reset_returns_to_draft()
    {
        await PrepareAsync();
        var service = Service();
        await service.ParseAsync(_examId, "A", _ownerId, Role);
        var state = await service.GetStateAsync(_examId, "A", _ownerId, Role);
        await service.ApproveAsync(_examId, Settings, "A", Rows(state, (7, "D"), (14, "C")), _ownerId, Role);

        // Elle "Düzenle": S1 A → B
        var answers = KeyA.Select(c => c.ToString()).ToList();
        answers[0] = "B";
        Assert.True((await _keys.SaveBookletAsync(_examId, Settings, "A", answers, null, _ownerId, Role)).Ok);
        var q1 = await _db.BookletQuestions.AsNoTracking().SingleAsync(q => q.QuestionNo == 1);
        Assert.Equal(("A", "B"), (q1.AiAnswer, q1.ApprovedAnswer));

        Assert.True((await _keys.ResetAsync(_examId, _ownerId, Role)).Ok);
        Assert.All(_db.BookletQuestions.AsNoTracking(), q => Assert.Null(q.ApprovedAt));
        Assert.Equal(25, _db.BookletQuestions.Count());     // soru metinleri kalır
    }

    [Fact]
    public async Task Requires_question_file_and_valid_booklet()
    {
        Assert.Equal(ExamFileStatus.Ok, (await _files.UploadAsync(_examId, Open("optik-ornek.txt"), [Open("sinif-listesi-ornek.xlsx")], _ownerId, Role)).Status);
        var service = Service();

        Assert.Contains("soru dosyası yüklenmedi", (await service.ParseAsync(_examId, "A", _ownerId, Role)).Errors.Single());
        // Görev 31-B: optikte A ve B anahtar satırı var → kitapçık sayısı otomatik 2; C geçersiz (önceden 1 kitapçıkla B denenirdi)
        Assert.Contains("Geçersiz kitapçık", (await service.ParseAsync(_examId, "C", _ownerId, Role)).Errors.Single());   // 2 kitapçık
        Assert.Contains("önce soru dosyasını ayrıştırın", (await service.ApproveAsync(_examId, Settings, "A", [], _ownerId, Role)).Errors.Single());
    }

    [Fact]
    public async Task Mixed_exam_uses_only_multiple_choice_part()
    {
        await PrepareAsync();
        var exam = await _db.Exams.SingleAsync();
        exam.Format = ExamFormat.Karma;
        exam.MultipleChoiceMaxScore = 60;
        exam.QuestionCount = 20;                  // ÇS bölümü 20 soru varsayımı: dosyadaki 21–25 alınmaz
        await _db.SaveChangesAsync();

        var result = await Service().ParseAsync(_examId, "A", _ownerId, Role);

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        Assert.Contains("5 soru", result.Warnings.Single());
        Assert.Equal(20, _db.BookletQuestions.Count());
    }

    private sealed class SpyAiService : IAiService
    {
        public AiAnswerKeyRequest? LastRequest { get; private set; }
        public string ProviderName => "Demo";

        public async Task<AiAnswerKeyResult> ParseAnswerKeyAsync(AiAnswerKeyRequest request, CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            var demo = await new DemoAiService().ParseAnswerKeyAsync(request, cancellationToken);
            return demo with { ModelName = "spy-model", ModelVersion = "9.9" };
        }

        public Task<AiOutcomeResult> SuggestOutcomesAsync(AiOutcomeRequest request, CancellationToken cancellationToken = default) =>
            new DemoAiService().SuggestOutcomesAsync(request, cancellationToken);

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
