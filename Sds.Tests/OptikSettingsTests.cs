using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Optik form ayarlarının doğrulanması, kaydedilmesi ve yeni ayarla ayrıştırma.</summary>
public sealed class OptikSettingsTests : IDisposable
{
    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Sds.Tests";
        // Örnek dosyalar test çıktısındaki SampleFiles klasörüne kopyalanır
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly OptikSettingsService _settings;
    private readonly ExamFileService _files;
    private readonly AnswerKeyService _keys;
    private readonly int _ownerId;
    private readonly int _oldExamId;
    private readonly int _newExamId;

    static OptikSettingsTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public OptikSettingsTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        _settings = new OptikSettingsService(_db, new OptikParser(), new TestEnvironment());

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = UserRole.OgretimUyesi, PasswordHash = "x" };
        var dept = TestDepartments.New();
        var course = new Course { Code = "1", Name = "Ders", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 1, Department = dept };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var oldExam = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        var newExam = new Exam { Course = course, ExamType = ExamType.Final, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(owner, oldExam, newExam);
        _db.OptikFormSettings.Add(OptikSettingsService.ToEntity(Defaults()));
        _db.SaveChanges();
        _ownerId = owner.Id;
        _oldExamId = oldExam.Id;
        _newExamId = newExam.Id;

        var parser = new OptikParser();
        var examService = new ExamService(_db, new CourseService(_db));
        _files = new ExamFileService(_db, examService, parser, new ClassListReader());
        _keys = new AnswerKeyService(_db, examService);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    // Faz 4 (Not 24): varsayılan = "Fakülte Formu (2026)" (No 1–9, F yok, Kitapçık 21, Ad 22–42, Cevaplar 43–67)
    private OptikSettingsForm Defaults() => _settings.GetDefaults();

    /// <summary>
    /// Sadece alan doğrulama testleri için klasik düzen (F alanı var, kitapçık cevaplardan hemen önce): No 1–9, F 10, Ad 11–40,
    /// Kitapçık 41, Cevaplar 42–66. Eskiden hazır "Standart Form"du; Faz 4'te demo verisinden kaldırıldı, kural testleri aynı kaldı.
    /// </summary>
    private static OptikSettingsForm ClassicForm() => new()
    {
        Name = "Klasik Düzen", StudentNoStart = 1, StudentNoLength = 9, ExamTypeStart = 10, NameStart = 11, NameLength = 30,
        HasBooklet = true, AnswersStart = 42, QuestionCount = 25, BlankChars = "-", DoubleMarkChar = OptikMarks.DefaultDoubleChar
    };

    private static string SamplePath(string name) => TestSamples.File(name);

    // Örnek dosyanın her satırının başına 2 karakter eklenmiş hali
    private static byte[] ShiftedSample()
    {
        var cp1254 = Encoding.GetEncoding(1254);
        var lines = cp1254.GetString(File.ReadAllBytes(SamplePath("optik-ornek.txt")))
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        return cp1254.GetBytes(string.Join("\r\n", lines.Select(l => "XX" + l)) + "\r\n");
    }

    private OptikSettingsForm ShiftedForm()
    {
        var form = Defaults();
        form.StudentNoStart += 2;
        if (form.HasExamTypeField)
            form.ExamTypeStart += 2;
        if (form.SeparateBookletColumn is int booklet)
            form.SeparateBookletColumn = booklet + 2;
        form.NameStart += 2;
        form.AnswersStart += 2;
        return form;
    }

    private Task<ExamFileUploadResult> UploadAsync(int examId, string optikName, Stream optik) =>
        _files.UploadAsync(examId, new ExamUploadFile(optikName, optik),
            [new ExamUploadFile("sinif-listesi-ornek.xlsx", File.OpenRead(SamplePath("sinif-listesi-ornek.xlsx")))],
            _ownerId, UserRole.OgretimUyesi);

    // ---- Dönüşüm ----

    [Fact]
    public void Defaults_match_sample_layout_in_zero_based_columns()
    {
        var entity = OptikSettingsService.ToEntity(Defaults());

        // Fakülte Formu: No 0–8, F yok, Kitapçık 20 (ayrı sütun), Ad 21–41, Cevaplar 42–66, anahtar satırı 000000000
        Assert.Equal((0, 9, true, 20, 21, 21, 42, 25, false, "000000000"),
            (entity.StudentNoStart, entity.StudentNoLength, entity.NoExamTypeField, entity.BookletStart, entity.NameStart,
             entity.NameLength, entity.AnswersStart, entity.AnswersLength, entity.BookletInFirstChar, entity.KeyLineStudentNo));
        Assert.True(OptikTemplateStore.SameReading(OptikTemplateStore.FacultyLayout(), entity));

        var back = OptikSettingsService.FromEntity(entity);
        Assert.Equal(1, back.StudentNoStart);
        Assert.Equal(21, back.BookletColumn);
        Assert.Equal(43, back.AnswersStart);
        Assert.Equal(25, back.QuestionCount);
    }

    [Fact]
    public void Without_booklet_answers_field_has_no_booklet_char()
    {
        var form = ClassicForm();
        form.HasBooklet = false;

        var entity = OptikSettingsService.ToEntity(form);

        Assert.False(entity.BookletInFirstChar);
        Assert.Equal(41, entity.AnswersStart);
        Assert.Equal(25, entity.AnswersLength);
        Assert.Equal(42, OptikSettingsService.FromEntity(entity).AnswersStart);
    }

    // ---- Doğrulama ----

    [Fact]
    public void Default_settings_are_valid() => Assert.Empty(OptikSettingsService.Validate(Defaults()));

    [Fact]
    public void Classic_layout_is_still_valid() => Assert.Empty(OptikSettingsService.Validate(ClassicForm()));

    [Theory]
    [InlineData(0, 9, "Öğrenci No: Başlangıç")]
    [InlineData(-3, 9, "Öğrenci No: Başlangıç")]
    [InlineData(1, 0, "Öğrenci No: Uzunluk")]
    [InlineData(1, -1, "Öğrenci No: Uzunluk")]
    public void Zero_or_negative_values_are_rejected(int start, int length, string expected)
    {
        var form = Defaults();
        form.StudentNoStart = start;
        form.StudentNoLength = length;

        var errors = OptikSettingsService.Validate(form);

        Assert.Contains(errors, e => e.StartsWith(expected));
    }

    [Fact]
    public void Zero_question_count_is_rejected()
    {
        var form = Defaults();
        form.QuestionCount = 0;

        Assert.Contains(OptikSettingsService.Validate(form), e => e.StartsWith("Cevaplar: Uzunluk"));
    }

    [Fact]
    public void Overlapping_fields_are_rejected()
    {
        var form = ClassicForm();
        form.StudentNoLength = 11; // 1-11: F (10) ve Ad Soyad (11) ile çakışır

        var errors = OptikSettingsService.Validate(form);

        Assert.Contains("Öğrenci No ile Sınav Türü (F) alanları çakışıyor (sütun 10).", errors);
        Assert.Contains("Öğrenci No ile Ad Soyad alanları çakışıyor (sütun 11).", errors);
    }

    [Fact]
    public void Answers_overlapping_name_and_booklet_are_rejected()
    {
        var form = ClassicForm();
        form.AnswersStart = 38; // kitapçık 37 ve cevaplar 38-62 ad soyad alanına (11-40) girer

        var errors = OptikSettingsService.Validate(form);

        Assert.Contains("Ad Soyad ile Kitapçık alanları çakışıyor (sütun 37).", errors);
        Assert.Contains("Ad Soyad ile Cevaplar alanları çakışıyor (sütun 38-40).", errors);
    }

    [Fact]
    public void Booklet_needs_a_column_before_answers()
    {
        var form = new OptikSettingsForm
        {
            StudentNoStart = 40, StudentNoLength = 9, ExamTypeStart = 50, NameStart = 60, NameLength = 10,
            HasBooklet = true, AnswersStart = 1, QuestionCount = 25
        };

        var errors = OptikSettingsService.Validate(form);

        Assert.Contains(errors, e => e.StartsWith("Kitapçık:"));
        form.HasBooklet = false;
        Assert.Empty(OptikSettingsService.Validate(form));
    }

    [Fact]
    public void Field_past_max_column_is_rejected()
    {
        var form = Defaults();
        form.QuestionCount = int.MaxValue;

        Assert.Contains("Cevaplar: Alan 1000. sütunu geçemez.", OptikSettingsService.Validate(form));
    }

    // ---- Kaydetme ve yetki ----

    [Fact]
    public async Task Invalid_setting_is_not_saved()
    {
        var form = Defaults();
        form.NameStart = 5; // Öğrenci No ile çakışır

        var result = await _settings.SaveAsync(form, UserRole.Admin);

        Assert.Equal(OptikSettingsStatus.Invalid, result.Status);
        Assert.NotEmpty(result.Errors);
        var saved = await _db.OptikFormSettings.AsNoTracking().SingleAsync();
        Assert.Equal(21, saved.NameStart);   // Fakülte Formu (Ad Soyad 22. sütun) değişmedi
    }

    [Fact]
    public async Task Instructor_cannot_read_save_or_preview()
    {
        const UserRole role = UserRole.OgretimUyesi;
        Assert.Null(await _settings.GetAsync(role));
        Assert.Equal(OptikSettingsStatus.Forbidden, (await _settings.SaveAsync(ShiftedForm(), role)).Status);
        Assert.Equal(OptikSettingsStatus.Forbidden, _settings.PreviewSample(Defaults(), role).Status);
        Assert.Equal(OptikSettingsStatus.Forbidden, _settings.Preview(new MemoryStream(ShiftedSample()), Defaults(), role).Status);

        var saved = await _db.OptikFormSettings.AsNoTracking().SingleAsync();
        Assert.Equal(0, saved.StudentNoStart);
    }

    [Fact]
    public async Task Department_head_cannot_read_preview_or_save()
    {
        // Görev 37 (Madde 9): Optik Şablonlar bölüm başkanından kaldırıldı (önce: görür + önizler, kaydedemez)
        const UserRole role = UserRole.BolumBaskani;
        Assert.Null(await _settings.GetAsync(role));
        Assert.Null(await _settings.ListAsync(role));
        Assert.Equal(OptikSettingsStatus.Forbidden, _settings.PreviewSample(Defaults(), role).Status);
        Assert.Equal(OptikSettingsStatus.Forbidden, _settings.Preview(new MemoryStream(ShiftedSample()), Defaults(), role).Status);
        Assert.Equal(OptikSettingsStatus.Forbidden, (await _settings.SaveAsync(ShiftedForm(), role)).Status);

        Assert.Equal(0, (await _db.OptikFormSettings.AsNoTracking().SingleAsync()).StudentNoStart);
    }

    [Fact]
    public async Task Valid_setting_is_saved_and_read_back()
    {
        var result = await _settings.SaveAsync(ShiftedForm(), UserRole.Admin);

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var saved = await _db.OptikFormSettings.AsNoTracking().SingleAsync();
        Assert.Equal((2, 22, 44), (saved.StudentNoStart, saved.BookletStart, saved.AnswersStart));
        var form = await _settings.GetAsync(UserRole.Admin);
        Assert.Equal(45, form!.AnswersStart);
    }

    // ---- Önizleme ----

    [Fact]
    public void Sample_preview_with_defaults_reads_first_rows()
    {
        // Varsayılan örnek = hocanın dosyası (15 öğrenci + 2 anahtar satırı)
        var real = _settings.PreviewSample(Defaults(), UserRole.Admin);
        Assert.Equal((OptikSettingsStatus.Ok, 15, 2), (real.Status, real.RecordCount, real.KeyLineCount));
        Assert.Equal(("193301103", "A"), (real.Rows[2].StudentNo, real.Rows[2].Booklet));

        // Demo-Veri dosyası (40 kişilik sınıf, Fakülte Formu düzeni)
        var preview = _settings.PreviewSample(Defaults(), UserRole.Admin, OptikSettingsService.DemoSampleFileName);

        Assert.Equal(OptikSettingsStatus.Ok, preview.Status);
        Assert.Equal(38, preview.RecordCount);
        Assert.Equal(2, preview.KeyLineCount);
        Assert.Equal(OptikSettingsService.PreviewRowCount, preview.Rows.Count);
        Assert.True(preview.Rows[0].IsKeyLine);
        Assert.Equal("A", preview.Rows[0].Booklet);
        var first = preview.Rows[2];
        Assert.Equal(("233011001", "Ahmet Yılmaz", "A"), (first.StudentNo, first.Name, first.Booklet));
        Assert.Equal(25, first.Answers.Length);
        Assert.Contains('·', first.Answers); // boş cevap
    }

    [Fact]
    public void Preview_uses_changed_setting()
    {
        var good = _settings.Preview(new MemoryStream(ShiftedSample()), ShiftedForm(), UserRole.Admin);
        var bad = _settings.Preview(new MemoryStream(ShiftedSample()), Defaults(), UserRole.Admin);

        Assert.Equal("233011001", good.Rows[2].StudentNo);
        Assert.Equal("Ahmet Yılmaz", good.Rows[2].Name);
        Assert.Equal(38, good.RecordCount);
        Assert.Equal("XX2330110", bad.Rows[2].StudentNo);
    }

    [Fact]
    public void Preview_rejects_invalid_setting()
    {
        var form = Defaults();
        form.NameLength = 0;

        var preview = _settings.PreviewSample(form, UserRole.Admin);

        Assert.Equal(OptikSettingsStatus.Invalid, preview.Status);
        Assert.Empty(preview.Rows);
    }

    // ---- Yeni sınavlar yeni ayarı kullanır, eskiler değişmez ----

    [Fact]
    public async Task New_upload_uses_saved_setting_and_old_exam_is_unchanged()
    {
        var oldUpload = await UploadAsync(_oldExamId, "optik-ornek.txt", File.OpenRead(SamplePath("optik-ornek.txt")));
        Assert.Equal(ExamFileStatus.Ok, oldUpload.Status);
        var oldBefore = await _db.OptikRecords.AsNoTracking().Where(r => r.ExamId == _oldExamId)
            .OrderBy(r => r.LineNumber).Select(r => r.StudentNoRaw + r.Name + r.Booklet + r.Answers).ToListAsync();

        // Yeni ayar: sütunlar 2 kaydırılmış, soru sayısı 20
        var form = ShiftedForm();
        form.QuestionCount = 20;
        Assert.True((await _settings.SaveAsync(form, UserRole.Admin)).Ok);

        var newUpload = await UploadAsync(_newExamId, "kaydirilmis.txt", new MemoryStream(ShiftedSample()));

        Assert.Equal(ExamFileStatus.Ok, newUpload.Status);
        var newRecord = await _db.OptikRecords.AsNoTracking()
            .FirstAsync(r => r.ExamId == _newExamId && r.StudentNoRaw == "233011001");
        Assert.Equal("Ahmet Yılmaz", newRecord.Name);
        Assert.Equal(20, newRecord.Answers.Length);

        var oldAfter = await _db.OptikRecords.AsNoTracking().Where(r => r.ExamId == _oldExamId)
            .OrderBy(r => r.LineNumber).Select(r => r.StudentNoRaw + r.Name + r.Booklet + r.Answers).ToListAsync();
        Assert.Equal(oldBefore, oldAfter);

        // Eski sınavın cevap anahtarı hâlâ 25 soru ister
        var oldKey = await _keys.GetStateAsync(_oldExamId, _ownerId, UserRole.OgretimUyesi);
        Assert.Equal(25, oldKey.QuestionCount);
        var newKey = await _keys.GetStateAsync(_newExamId, _ownerId, UserRole.OgretimUyesi);
        Assert.Equal(20, newKey.QuestionCount);
        var save = await _keys.SaveBookletAsync(_oldExamId, new AnswerKeySettings(100, 1, true, false), "A",
            Enumerable.Repeat("A", 25).ToList(), null, _ownerId, UserRole.OgretimUyesi);
        Assert.True(save.Ok, string.Join("; ", save.Errors));
    }
}
