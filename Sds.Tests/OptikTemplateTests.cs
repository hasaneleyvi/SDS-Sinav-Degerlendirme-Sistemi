using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 25-B/C: birden fazla optik şablonu ve şablon sürümleme (Yönerge §3 adım 3, §6; Kabul kriteri 7).
/// Faz 4 (Not 24): hazır tek şablon "Fakülte Formu (2026)" (varsayılan). İkinci şablon ("Alternatif Form") hazır gelmez: testler onu
/// Dekanlık hesabıyla Optik Şablonlar servisinden KENDİSİ tanımlar (Yönerge §3: yeni şablon kod değişikliği olmadan tanımlanır).
/// </summary>
public sealed class OptikTemplateTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Sds.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly OptikSettingsService _templates;
    private readonly ExamFileService _files;
    private readonly AnswerKeyService _keys;
    private readonly ScoringService _scoring;
    private readonly MatchingService _matching;
    private readonly int _ownerId;
    private readonly int _deanId;
    private readonly int _vizeId;
    private readonly int _finalId;
    private readonly int _quizId;
    private readonly int _closedExamId;

    static OptikTemplateTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public OptikTemplateTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var closedTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar, IsActive = false };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var dean = new User { Email = "d@test", FullName = "Dekan", EmployeeNumber = "2", Role = UserRole.Admin, PasswordHash = "x" };
        var dept = TestDepartments.New();
        var course = new Course { Code = "1", Name = "Ders", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 1, Department = dept };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var oldCourse = new Course { Code = "1", Name = "Ders", AcademicTerm = closedTerm, EducationType = EducationType.Normal, ClassLevel = 1, Department = dept };
        oldCourse.CourseInstructors.Add(new CourseInstructor { Course = oldCourse, User = owner });
        var vize = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        var final = new Exam { Course = course, ExamType = ExamType.Final, Format = ExamFormat.CoktanSecmeli };
        var quiz = new Exam { Course = course, ExamType = ExamType.KisaSinav, Format = ExamFormat.CoktanSecmeli };
        // Kapalı dönemde kalmış taslak sınav (arşiv)
        var closedExam = new Exam { Course = oldCourse, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(owner, dean, vize, final, quiz, closedExam);
        _db.SaveChanges();
        OptikTemplateStore.EnsureSeedAsync(_db).GetAwaiter().GetResult();
        _ownerId = owner.Id;
        _deanId = dean.Id;
        _vizeId = vize.Id;
        _finalId = final.Id;
        _quizId = quiz.Id;
        _closedExamId = closedExam.Id;

        var examService = new ExamService(_db, new CourseService(_db));
        _templates = new OptikSettingsService(_db, new OptikParser(), new TestEnvironment());
        _files = new ExamFileService(_db, examService, new OptikParser(), new ClassListReader());
        _keys = new AnswerKeyService(_db, examService);
        _scoring = new ScoringService(_db, examService);
        _matching = new MatchingService(_db, examService, _scoring);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private Task<OptikTemplate> FacultyFormAsync() => TemplateAsync(OptikTemplateStore.FacultyName);

    /// <summary>Dekanlık "Alternatif Form"u ekrandaki gibi tanımlar (kod değişikliği yok); şablon Id'si.</summary>
    private async Task<int> CreateAlternativeAsync()
    {
        var created = await _templates.CreateAsync(TestSamples.AlternativeForm(), UserRole.Admin, _deanId);
        Assert.True(created.Ok, string.Join("; ", created.Errors));
        return created.TemplateId!.Value;
    }

    private async Task<OptikTemplate> AlternativeAsync()
    {
        var id = await CreateAlternativeAsync();
        return await _db.OptikTemplates.AsNoTracking().SingleAsync(t => t.Id == id);
    }

    private Task<OptikTemplate> TemplateAsync(string name) => _db.OptikTemplates.AsNoTracking().SingleAsync(t => t.Name == name);

    private static ExamUploadFile Open(string name) =>
        new(name, File.OpenRead(TestSamples.File(name)));

    private Task<ExamFileUploadResult> UploadAsync(int examId, string optikFile, int? templateId) =>
        _files.UploadAsync(examId, Open(optikFile), [Open("sinif-listesi-ornek.xlsx")], _ownerId, Role, templateId);

    /// <summary>Yükle → dosyadaki A/B anahtarı → önerileri kabul → puanla.</summary>
    private async Task<ExamScoresResult> ScoreAsync(int examId, string optikFile, int? templateId)
    {
        var upload = await UploadAsync(examId, optikFile, templateId);
        Assert.Equal(ExamFileStatus.Ok, upload.Status);
        foreach (var line in await _db.OptikRecords.Where(r => r.ExamId == examId && r.IsKeyLine).OrderBy(r => r.LineNumber).ToListAsync())
        {
            var saved = await _keys.SaveBookletAsync(examId, new AnswerKeySettings(100, 2, true, false), line.Booklet,
                line.Answers.Select(c => c.ToString()).ToList(), null, _ownerId, Role);
            Assert.True(saved.Ok, string.Join("; ", saved.Errors));
        }
        await _matching.GetStateAsync(examId, _ownerId, Role);
        await _matching.AcceptSuggestionsAsync(examId, null, _ownerId, Role);
        Assert.True((await _matching.CompleteAsync(examId, _ownerId, Role)).Ok);
        return await _scoring.GetScoresAsync(examId, _ownerId, Role);
    }

    private async Task<int?> ExamVersionIdAsync(int examId) =>
        (await _db.Exams.AsNoTracking().SingleAsync(e => e.Id == examId)).OptikFormSettingId;

    private async Task CompleteAsync(int examId) =>
        await _db.Exams.Where(e => e.Id == examId).ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, ExamStatus.Tamamlandi));

    // ---------- Seed ----------

    [Fact]
    public async Task Seed_creates_only_faculty_form_as_default()
    {
        // Faz 4 (Not 24): "Standart Form" ve "Alternatif Form" artık hazır gelmez; tek şablon Fakülte Formu (hocanın gerçek çıktısı)
        var rows = (await _templates.ListAsync(UserRole.Admin))!;

        var faculty = Assert.Single(rows);
        Assert.Equal(OptikTemplateStore.FacultyName, faculty.Name);
        Assert.True(faculty.IsDefault);
        // Öğrenci No 1–9 · Kitapçık 21 · Ad Soyad 22–42 · Cevaplar 43–67 (25 soru) · F alanı yok · anahtar satırı 000000000
        Assert.Equal((1, 1, 21, 22, 43, 25, false), (faculty.Version, faculty.Form.StudentNoStart, faculty.Form.BookletColumn,
            faculty.Form.NameStart, faculty.Form.AnswersStart, faculty.Form.QuestionCount, faculty.Form.HasExamTypeField));
        Assert.Equal(("-", "*", "000000000"), (faculty.Form.BlankChars, faculty.Form.DoubleMarkChar, faculty.Form.KeyLineStudentNo));
        Assert.Empty(OptikSettingsService.Validate(faculty.Form));
    }

    [Fact]
    public async Task Dean_defines_new_template_without_code_change()
    {
        // Yönerge §3: Dekanlık yeni optik formu ekrandan tanımlar; hazır şablon gerekmez
        var id = await CreateAlternativeAsync();

        var rows = (await _templates.ListAsync(UserRole.Admin))!;
        Assert.Equal([OptikTemplateStore.FacultyName, "Alternatif Form"], rows.Select(r => r.Name));
        var alternative = rows.Single(r => r.Id == id);
        Assert.False(alternative.IsDefault);
        // Alternatif Form: Ad Soyad 1–30, Öğrenci No 31–39, F 40, Kitapçık 45, Cevaplar 46–70
        Assert.Equal((31, 1, 40, 45, 46, 1), (alternative.Form.StudentNoStart, alternative.Form.NameStart, alternative.Form.ExamTypeStart,
            alternative.Form.BookletColumn, alternative.Form.AnswersStart, alternative.Version));
        Assert.Empty(OptikSettingsService.Validate(alternative.Form));
        Assert.Equal(_deanId, (await _db.AuditLogs.AsNoTracking().SingleAsync(l => l.Action == AuditAction.OptikTemplateCreated)).UserId);
    }

    [Fact]
    public async Task Seed_links_legacy_setting_and_is_idempotent()
    {
        // Görev 25 öncesi veritabanı: şablonsuz tek ayar kaydı + o ayarla okunmuş sınav
        await _db.OptikFormSettings.ExecuteUpdateAsync(s => s.SetProperty(x => x.OptikTemplateId, (int?)null));
        await _db.OptikTemplates.ExecuteDeleteAsync();
        var legacy = await _db.OptikFormSettings.SingleAsync();
        _db.OptikRecords.Add(new OptikRecord { ExamId = _vizeId, StudentNoRaw = "1", Answers = "A" });
        await _db.SaveChangesAsync();

        await OptikTemplateStore.EnsureSeedAsync(_db);
        await OptikTemplateStore.EnsureSeedAsync(_db);

        // Eski kayıt "Standart Form" uyumluluk şablonuna bağlanır (yeni kurulumda bu ad yok)
        var standard = Assert.Single(await _db.OptikTemplates.AsNoTracking().ToListAsync());
        Assert.Equal(OptikTemplateStore.LegacyName, standard.Name);
        var linked = await _db.OptikFormSettings.AsNoTracking().SingleAsync(s => s.Id == legacy.Id);
        Assert.Equal((standard.Id, 1), (linked.OptikTemplateId, linked.Version));
        Assert.Equal(legacy.Id, await ExamVersionIdAsync(_vizeId));    // optik yüklenmiş eski sınav bağlandı
        Assert.Null(await ExamVersionIdAsync(_finalId));               // optiği olmayan sınav boş kalır
    }

    // ---------- Birden fazla şablon ----------

    [Fact]
    public async Task Alternative_template_reads_alternative_sample_with_same_results()
    {
        var alternativeId = await CreateAlternativeAsync();

        var standardScores = await ScoreAsync(_vizeId, "optik-ornek.txt", null);
        var alternativeScores = await ScoreAsync(_finalId, TestSamples.AlternativeOptikName, alternativeId);

        static List<string> Records(AppDbContext db, int examId) => db.OptikRecords.AsNoTracking()
            .Where(r => r.ExamId == examId).OrderBy(r => r.LineNumber)
            .Select(r => r.StudentNoRaw + "|" + r.Name + "|" + r.Booklet + "|" + r.Answers + "|" + r.IsKeyLine).ToList();
        Assert.Equal(Records(_db, _vizeId), Records(_db, _finalId));
        Assert.Equal(
            standardScores.Rows.Select(r => (r.StudentNumber, r.DisplayScore, r.CorrectCount, r.WrongCount, r.BlankCount)),
            alternativeScores.Rows.Select(r => (r.StudentNumber, r.DisplayScore, r.CorrectCount, r.WrongCount, r.BlankCount)));
        var rows = alternativeScores.Rows.ToDictionary(r => r.StudentNumber);
        Assert.Equal((72m, 52m), (rows["233011001"].DisplayScore, rows["233011002"].DisplayScore));
        Assert.Equal(62.74m, new StatisticsService().Calculate(alternativeScores.Rows).Mean);

        // Sınav hangi şablon sürümüyle okunduğunu saklar
        var access = await new ExamService(_db, new CourseService(_db)).GetExamForUserAsync(_finalId, _ownerId, Role);
        Assert.Equal("Alternatif Form (Sürüm 1)", access.Exam!.OptikTemplateLabel);
        Assert.Equal("Fakülte Formu (2026) (Sürüm 1)", (await _files.GetSummaryAsync(_vizeId, _ownerId, Role)).OptikTemplateLabel);
    }

    [Fact]
    public async Task Wrong_template_does_not_read_the_file()
    {
        // Alternatif düzendeki dosya varsayılan Fakülte Formu ile okunursa öğrenci numaraları ad sütunundan gelir
        var preview = await _files.PreviewOptikAsync(_vizeId, Open(TestSamples.AlternativeOptikName).Content, null, _ownerId, Role);
        Assert.DoesNotContain(preview.Rows, r => r.StudentNo == "233011001");

        var alternativeId = await CreateAlternativeAsync();
        var good = await _files.PreviewOptikAsync(_vizeId, Open(TestSamples.AlternativeOptikName).Content, alternativeId, _ownerId, Role);
        Assert.Equal(("233011001", "Ahmet Yılmaz", "A"), (good.Rows[2].StudentNo, good.Rows[2].Name, good.Rows[2].Booklet));
        Assert.Equal(38, good.RecordCount);
    }

    [Fact]
    public async Task Create_copy_and_unique_name()
    {
        var copy = (await _templates.ListAsync(UserRole.Admin))![0].Form.Copy();
        copy.Name = "Fakülte Formu (2026) (kopya)";
        copy.DoubleMarkChar = "#";

        var created = await _templates.CreateAsync(copy, UserRole.Admin, _deanId, OptikTemplateStore.FacultyName);
        var duplicate = await _templates.CreateAsync(copy, UserRole.Admin, _deanId);

        Assert.True(created.Ok, string.Join("; ", created.Errors));
        Assert.Equal(OptikSettingsStatus.Invalid, duplicate.Status);
        Assert.Contains(duplicate.Errors, e => e.Contains("zaten var"));
        var row = (await _templates.ListAsync(UserRole.Admin))!.Single(r => r.Id == created.TemplateId);
        Assert.Equal(("#", 1, false), (row.Form.DoubleMarkChar, row.Version, row.IsDefault));
        var log = await _db.AuditLogs.AsNoTracking().SingleAsync(l => l.Action == AuditAction.OptikTemplateCreated);
        Assert.Contains("kopyalandı", log.Description);
        Assert.Equal(_deanId, log.UserId);
    }

    [Fact]
    public async Task Deactivate_and_default_rules()
    {
        var standard = await FacultyFormAsync();
        var alternative = await AlternativeAsync();

        // Varsayılan pasif yapılamaz; pasif şablon varsayılan yapılamaz ve sihirbazda görünmez
        Assert.Equal(OptikSettingsStatus.Invalid, (await _templates.SetActiveAsync(standard.Id, false, UserRole.Admin, _deanId)).Status);
        Assert.True((await _templates.SetActiveAsync(alternative.Id, false, UserRole.Admin, _deanId)).Ok);
        Assert.Equal(OptikSettingsStatus.Invalid, (await _templates.SetDefaultAsync(alternative.Id, UserRole.Admin, _deanId)).Status);
        Assert.Equal([standard.Id], (await _templates.ActiveTemplatesAsync()).Select(t => t.Id));
        var upload = await UploadAsync(_vizeId, TestSamples.AlternativeOptikName, alternative.Id);
        Assert.Equal(ExamFileStatus.Invalid, upload.Status);
        Assert.Contains(ExamFileService.TemplateMissing, upload.Errors);

        // Tekrar aktif + varsayılan → seçim olmadan yükleme bu şablonu kullanır
        Assert.True((await _templates.SetActiveAsync(alternative.Id, true, UserRole.Admin, _deanId)).Ok);
        Assert.True((await _templates.SetDefaultAsync(alternative.Id, UserRole.Admin, _deanId)).Ok);
        Assert.Equal(ExamFileStatus.Ok, (await UploadAsync(_vizeId, TestSamples.AlternativeOptikName, null)).Status);
        Assert.Equal("Alternatif Form (Sürüm 1)", (await _files.GetSummaryAsync(_vizeId, _ownerId, Role)).OptikTemplateLabel);
        Assert.Single(await _db.OptikTemplates.Where(t => t.IsDefault).ToListAsync());

        var actions = await _db.AuditLogs.AsNoTracking().Select(l => l.Action).ToListAsync();
        Assert.Contains(AuditAction.OptikTemplateDeactivated, actions);
        Assert.Contains(AuditAction.OptikTemplateActivated, actions);
        Assert.Contains(AuditAction.OptikTemplateDefaultChanged, actions);
    }

    [Fact]
    public async Task Only_dean_can_change_templates()
    {
        var standard = await FacultyFormAsync();
        var form = (await _templates.ListAsync(UserRole.Admin))![0].Form;

        foreach (var role in new[] { UserRole.BolumBaskani, UserRole.OgretimUyesi })
        {
            Assert.Equal(OptikSettingsStatus.Forbidden, (await _templates.CreateAsync(form, role)).Status);
            Assert.Equal(OptikSettingsStatus.Forbidden, (await _templates.UpdateAsync(standard.Id, form, role)).Status);
            Assert.Equal(OptikSettingsStatus.Forbidden, (await _templates.SetActiveAsync(standard.Id, false, role)).Status);
            Assert.Equal(OptikSettingsStatus.Forbidden, (await _templates.SetDefaultAsync(standard.Id, role)).Status);
        }
        Assert.Null(await _templates.ListAsync(UserRole.OgretimUyesi));
        // Görev 37 (Madde 9): bölüm başkanı şablon listesini de göremez
        Assert.Null(await _templates.ListAsync(UserRole.BolumBaskani));
    }

    // ---------- Sürümleme ----------

    [Fact]
    public async Task Editing_unused_template_updates_in_place()
    {
        var alternative = await AlternativeAsync();
        var form = (await _templates.ListAsync(UserRole.Admin))!.Single(r => r.Id == alternative.Id).Form.Copy();
        form.BlankChars = "-.";

        var result = await _templates.UpdateAsync(alternative.Id, form, UserRole.Admin, _deanId);

        Assert.True(result.Ok);
        Assert.Equal((OptikTemplateChange.Edited, 1), (result.Change, result.Version));
        Assert.Equal(1, await _db.OptikFormSettings.CountAsync(s => s.OptikTemplateId == alternative.Id));
        Assert.Equal(" -.", (await _db.OptikFormSettings.AsNoTracking().SingleAsync(s => s.OptikTemplateId == alternative.Id)).BlankChars);
        Assert.Single(await _db.AuditLogs.Where(l => l.Action == AuditAction.OptikSettingsChanged).ToListAsync());
    }

    [Fact]
    public async Task Completed_exam_closed_term_and_uploaded_draft_stay_on_old_version()
    {
        var standard = await FacultyFormAsync();
        // Tamamlanmış sınav (Vize), açık dönem taslağı (Final, dosyası yüklenmiş), kapalı dönem taslağı (arşiv) — hepsi Sürüm 1
        var before = await ScoreAsync(_vizeId, "optik-ornek.txt", standard.Id);
        await CompleteAsync(_vizeId);
        Assert.Equal(ExamFileStatus.Ok, (await UploadAsync(_finalId, "optik-ornek.txt", standard.Id)).Status);
        var v1 = (await ExamVersionIdAsync(_vizeId))!.Value;
        await _db.Exams.Where(e => e.Id == _closedExamId).ExecuteUpdateAsync(s => s.SetProperty(e => e.OptikFormSettingId, (int?)v1));
        var v1Before = await _db.OptikFormSettings.AsNoTracking().SingleAsync(s => s.Id == v1);

        // Dekanlık düzenler: çift karakteri '*' → '#', soru sayısı 25 → 20
        var form = (await _templates.ListAsync(UserRole.Admin))![0].Form.Copy();
        form.DoubleMarkChar = "#";
        form.QuestionCount = 20;
        var result = await _templates.UpdateAsync(standard.Id, form, UserRole.Admin, _deanId);

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        Assert.Equal((OptikTemplateChange.NewVersion, 2, 0), (result.Change, result.Version, result.MovedDraftCount));

        // Eski sürüm değişmedi, emekli edildi; yeni sürüm yürürlükte
        var v1After = await _db.OptikFormSettings.AsNoTracking().SingleAsync(s => s.Id == v1);
        Assert.True(OptikTemplateStore.SameReading(v1Before, v1After));
        Assert.NotNull(v1After.RetiredAt);
        var v2 = await _db.OptikFormSettings.AsNoTracking().SingleAsync(s => s.OptikTemplateId == standard.Id && s.RetiredAt == null);
        Assert.Equal((2, "#", 20), (v2.Version, v2.DoubleMarkChar, v2.AnswersLength));   // Fakülte Formu: kitapçık ayrı sütunda

        // Tamamlanmış, kapalı dönemdeki ve dosyası yüklenmiş taslak Sürüm 1'de kalır (ham dosya saklanmadığı için yeniden okunamaz)
        Assert.Equal(v1, await ExamVersionIdAsync(_vizeId));
        Assert.Equal(v1, await ExamVersionIdAsync(_closedExamId));
        Assert.Equal(v1, await ExamVersionIdAsync(_finalId));
        var examService = new ExamService(_db, new CourseService(_db));
        Assert.Equal("Fakülte Formu (2026) (Sürüm 1)", (await examService.GetExamForUserAsync(_vizeId, _ownerId, Role)).Exam!.OptikTemplateLabel);
        Assert.Equal("Fakülte Formu (2026) (Sürüm 1)", (await examService.GetExamForUserAsync(_finalId, _ownerId, Role)).Exam!.OptikTemplateLabel);

        // Tamamlanmış sınavın puanları yeniden hesaplansa da aynı (kayıtlı karakterler değişmedi)
        await ScoringService.RescoreAsync(_db, _vizeId);
        var after = await _scoring.GetScoresAsync(_vizeId, _ownerId, Role);
        Assert.Equal(before.Rows.Select(r => (r.StudentNumber, r.DisplayScore)), after.Rows.Select(r => (r.StudentNumber, r.DisplayScore)));
        Assert.Equal(62.74m, new StatisticsService().Calculate(after.Rows).Mean);

        // Yeni yükleme yeni sürümle okunur (20 soru)
        Assert.Equal(ExamFileStatus.Ok, (await UploadAsync(_quizId, "optik-ornek.txt", standard.Id)).Status);
        Assert.Equal(v2.Id, await ExamVersionIdAsync(_quizId));
        Assert.Equal(20, (await _db.Exams.AsNoTracking().SingleAsync(e => e.Id == _quizId)).QuestionCount);

        // Liste: Sürüm 2, 2 sürüm, 4 sınav kullanıyor; işlem kaydı
        var row = (await _templates.ListAsync(UserRole.Admin))!.Single(r => r.Id == standard.Id);
        Assert.Equal((2, 2, 4), (row.Version, row.VersionCount, row.ExamCount));
        var log = await _db.AuditLogs.AsNoTracking().SingleAsync(l => l.Action == AuditAction.OptikTemplateVersionCreated);
        Assert.Contains("Fakülte Formu (2026) (Sürüm 2)", log.Description);
        Assert.Contains("0 taslak sınav", log.Description);
    }

    [Fact]
    public async Task Second_edit_of_new_version_without_locked_exam_stays_in_place()
    {
        var standard = await FacultyFormAsync();
        await ScoreAsync(_vizeId, "optik-ornek.txt", standard.Id);
        await CompleteAsync(_vizeId);
        var form = (await _templates.ListAsync(UserRole.Admin))![0].Form.Copy();
        form.DoubleMarkChar = "#";
        Assert.Equal(OptikTemplateChange.NewVersion, (await _templates.UpdateAsync(standard.Id, form, UserRole.Admin, _deanId)).Change);

        form.DoubleMarkChar = "+";
        var second = await _templates.UpdateAsync(standard.Id, form, UserRole.Admin, _deanId);

        Assert.Equal((OptikTemplateChange.Edited, 2), (second.Change, second.Version));
        Assert.Equal(2, await _db.OptikFormSettings.CountAsync(s => s.OptikTemplateId == standard.Id));
    }

    [Fact]
    public async Task Rename_only_does_not_create_version()
    {
        var standard = await FacultyFormAsync();
        await ScoreAsync(_vizeId, "optik-ornek.txt", standard.Id);
        await CompleteAsync(_vizeId);
        var form = (await _templates.ListAsync(UserRole.Admin))![0].Form.Copy();
        form.Name = "Fakülte Formu 2026";

        var result = await _templates.UpdateAsync(standard.Id, form, UserRole.Admin, _deanId);

        Assert.Equal((OptikTemplateChange.None, 1), (result.Change, result.Version));
        Assert.Equal("Fakülte Formu 2026", (await _db.OptikTemplates.AsNoTracking().SingleAsync(t => t.Id == standard.Id)).Name);
    }

    [Fact]
    public async Task Template_double_char_is_applied_when_reading()
    {
        // '#' çift karakterli şablonla optik-cift-isaret-ornek.txt okunursa '*' geçersiz sayılır (aynı puan, farklı tür)
        var form = (await _templates.ListAsync(UserRole.Admin))![0].Form.Copy();
        form.Name = "Diyez";
        form.DoubleMarkChar = "#";
        var created = await _templates.CreateAsync(form, UserRole.Admin, _deanId);

        await ScoreAsync(_vizeId, "optik-cift-isaret-ornek.txt", created.TemplateId);
        var issues = await _scoring.GetMarkIssuesAsync(_vizeId, _ownerId, Role);

        Assert.Equal((0, 5), (issues.DoubleCount, issues.InvalidCount));
    }

    // ---------- Görev 25-E ----------

    [Fact]
    public async Task Wrong_template_preview_warns_per_row_and_overall()
    {
        // Alternatif dosya varsayılan Fakülte Formu ile okunur: öğrenci no rakam değil → satır uyarıları + genel uyarı
        var preview = await _files.PreviewOptikAsync(_vizeId, Open(TestSamples.AlternativeOptikName).Content, null, _ownerId, Role);

        Assert.Equal(OptikParser.TemplateMismatchWarning, preview.Warnings[0]);
        Assert.Contains(preview.Warnings, w => w.Contains("öğrenci numarası sadece rakamlardan") && w.StartsWith("Satır 3"));

        // Doğru şablonda uyarı yok
        var alternativeId = await CreateAlternativeAsync();
        var good = await _files.PreviewOptikAsync(_vizeId, Open(TestSamples.AlternativeOptikName).Content, alternativeId, _ownerId, Role);
        Assert.Empty(good.Warnings);
    }

    [Fact]
    public async Task Wrong_template_upload_returns_same_warnings()
    {
        var upload = await UploadAsync(_vizeId, TestSamples.AlternativeOptikName, null);

        Assert.Equal(ExamFileStatus.Ok, upload.Status);
        Assert.Equal(OptikParser.TemplateMismatchWarning, upload.Warnings[0]);
    }

    [Fact]
    public async Task Key_lines_and_a_few_bad_rows_do_not_trigger_mismatch_warning()
    {
        // Cevap anahtarı satırları (000000000) hata sayılmaz; az sayıda hatalı satırda sadece satır uyarısı
        var lines = File.ReadAllLines(TestSamples.File("optik-ornek.txt"), Encoding.GetEncoding(1254)).ToList();
        lines[2] = "23301100X" + lines[2][9..];
        var result = new OptikParser().Parse(new MemoryStream(Encoding.GetEncoding(1254).GetBytes(string.Join("\r\n", lines))),
            OptikSettingsService.ToEntity(OptikSettingsService.Defaults()));

        var warning = Assert.Single(result.Warnings);
        Assert.StartsWith("Satır 3:", warning);
        Assert.Equal(2, result.KeyLines.Count);
    }

    [Fact]
    public void Mismatch_rule_needs_more_than_half_bad_rows()
    {
        Assert.False(OptikParser.IsTemplateMismatch(0, 0));
        Assert.False(OptikParser.IsTemplateMismatch(10, 5));
        Assert.True(OptikParser.IsTemplateMismatch(10, 6));
    }

    [Fact]
    public async Task Draft_with_uploaded_file_stays_on_its_version_even_without_locked_exam()
    {
        // Sadece taslak (dosyası yüklenmiş) sınav kullanıyor: yerinde düzenlenmez; Sürüm 2 açılır, taslak Sürüm 1'de kalır
        // (ham dosya yok → eski '*' ile okunmuş veri Sürüm 2 etiketiyle durmamalı)
        var standard = await FacultyFormAsync();
        await UploadAsync(_finalId, "optik-cift-isaret-ornek.txt", standard.Id);
        var v1 = (await ExamVersionIdAsync(_finalId))!.Value;
        var storedBefore = await _db.OptikRecords.AsNoTracking().Where(r => r.ExamId == _finalId).Select(r => r.Answers).ToListAsync();
        var form = (await _templates.ListAsync(UserRole.Admin))![0].Form.Copy();
        form.DoubleMarkChar = "#";

        var result = await _templates.UpdateAsync(standard.Id, form, UserRole.Admin, _deanId);

        Assert.Equal((OptikTemplateChange.NewVersion, 2, 0), (result.Change, result.Version, result.MovedDraftCount));
        Assert.Equal(v1, await ExamVersionIdAsync(_finalId));
        Assert.Equal("Fakülte Formu (2026) (Sürüm 1)",
            (await new ExamService(_db, new CourseService(_db)).GetExamForUserAsync(_finalId, _ownerId, Role)).Exam!.OptikTemplateLabel);
        Assert.Equal(storedBefore, await _db.OptikRecords.AsNoTracking().Where(r => r.ExamId == _finalId).Select(r => r.Answers).ToListAsync());

        // Dosya yeniden yüklenince yeni sürümle okunur ve etiket de Sürüm 2 olur
        await UploadAsync(_finalId, "optik-cift-isaret-ornek.txt", standard.Id);
        Assert.NotEqual(v1, await ExamVersionIdAsync(_finalId));
        Assert.Equal("Fakülte Formu (2026) (Sürüm 2)",
            (await new ExamService(_db, new CourseService(_db)).GetExamForUserAsync(_finalId, _ownerId, Role)).Exam!.OptikTemplateLabel);
    }

    [Fact]
    public async Task Exam_report_shows_optik_template_label()
    {
        var alternativeId = await CreateAlternativeAsync();
        await ScoreAsync(_finalId, TestSamples.AlternativeOptikName, alternativeId);
        await CompleteAsync(_finalId);
        await CompleteAsync(_quizId);
        var exams = new ExamService(_db, new CourseService(_db));
        var reports = new ExamReportService(_db, exams, _scoring, new StatisticsService(),
            new QuestionAnalysisService(_db, exams), new LearningOutcomeService(_db, exams, new CourseService(_db)));

        var report = await reports.GetReportAsync(_finalId, _ownerId, Role);

        Assert.Equal("Alternatif Form (Sürüm 1)", report.OptikTemplateLabel);
        // Optik dosyası olmayan sınavda satır yok
        Assert.Null((await reports.GetReportAsync(_quizId, _ownerId, Role)).OptikTemplateLabel);
    }
}
