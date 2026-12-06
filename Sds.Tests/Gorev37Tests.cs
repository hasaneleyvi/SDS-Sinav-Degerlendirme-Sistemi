using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 37 (Madde 17): Adım 2'de Soru Sayısı düzenlenebilir — varsayılan anahtar satırındaki son dolu cevaba kadar,
/// 1 .. şablonun cevap alanı (fazlası açık mesajla reddedilir, sunucuda); Puanları Dinamik Dağıt 100/N, toplam tam 100.
/// </summary>
public sealed class Gorev37Tests : IDisposable
{
    private const UserRole Instructor = UserRole.OgretimUyesi;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly ExamFileService _files;
    private readonly AnswerKeyService _keys;
    private readonly User _owner;
    private readonly int _examId;

    public Gorev37Tests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var bm = TestDepartments.New();
        _owner = new User
        {
            Email = "saydogan@selcuk.edu.tr", Title = "Dr. Öğr. Üyesi", FirstName = "Şükrü", LastName = "Aydoğan",
            FullName = "Dr. Öğr. Üyesi Şükrü Aydoğan", EmployeeNumber = "10003", Role = Instructor, PasswordHash = "x", Department = bm
        };
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, Department = bm, EducationType = EducationType.Normal, ClassLevel = 4 };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = _owner, Role = InstructorRole.Sorumlu });
        var exam = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        _db.AddRange(_owner, exam);
        _db.OptikFormSettings.Add(OptikTemplateStore.FacultyLayout());   // cevap alanı 25 (Fakülte Formu)
        _db.SaveChanges();
        _examId = exam.Id;

        var exams = new ExamService(_db, new CourseService(_db));
        _files = new ExamFileService(_db, exams, new OptikParser(), new ClassListReader());
        _keys = new AnswerKeyService(_db, exams);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static ExamUploadFile Open(string name) => new(name, File.OpenRead(TestSamples.File(name)));

    /// <summary>optik-ornek.txt; anahtar satırlarında cevap alanının son (25 − filled) karakteri boşaltılır.</summary>
    private static ExamUploadFile OptikWithKeyFilledTo(int filled)
    {
        const int answersStart = 42, answersLength = 25;
        var lines = File.ReadAllLines(TestSamples.File("optik-ornek.txt"), Encoding.UTF8)
            .Select(line => line.StartsWith("000000000") && line.Length >= answersStart + answersLength
                ? line[..(answersStart + filled)] + new string(' ', answersLength - filled) + line[(answersStart + answersLength)..]
                : line);
        return new ExamUploadFile("optik-ornek.txt", new MemoryStream(Encoding.UTF8.GetBytes(string.Join("\r\n", lines))));
    }

    [Fact]
    public void Default_question_count_is_last_filled_answer_of_key_lines()
    {
        Assert.Equal(5, AnswerKeyService.DefaultQuestionCount(["ABCDE   "], 25));
        Assert.Equal(7, AnswerKeyService.DefaultQuestionCount(["ABCDE", "AB  C D  "], 25));     // iki satırın en büyüğü
        Assert.Equal(25, AnswerKeyService.DefaultQuestionCount([], 25));                       // anahtar satırı yok → cevap alanı
        Assert.Equal(25, AnswerKeyService.DefaultQuestionCount(["     "], 25));                 // hepsi boş → cevap alanı
        Assert.Equal(3, AnswerKeyService.DefaultQuestionCount(["ABCDE"], 3));                   // alan dışı okunmaz
    }

    [Fact]
    public async Task Upload_sets_default_and_settings_accept_1_to_template_length()
    {
        Assert.Equal(ExamFileStatus.Ok, (await _files.UploadAsync(_examId, Open("optik-ornek.txt"), [Open("sinif-listesi-ornek.xlsx")], _owner.Id, Instructor)).Status);
        var state = await _keys.GetStateAsync(_examId, _owner.Id, Instructor);
        Assert.Equal((25, 25), (state.QuestionCount, state.MaxQuestionCount));   // demo dosyası: değer değişmedi

        // Fazlası: açık Türkçe mesaj, kaydedilmez
        var tooMany = await _keys.SaveSettingsAsync(_examId, new AnswerKeySettings(100, 2, true, false, 26), _owner.Id, Instructor);
        Assert.False(tooMany.Ok);
        Assert.Contains("Bu optik şablon en fazla 25 soru okuyabilir; Dekanlık daha geniş bir şablon tanımlamalı.", tooMany.Errors);
        Assert.False((await _keys.SaveSettingsAsync(_examId, new AnswerKeySettings(100, 2, true, false, 0), _owner.Id, Instructor)).Ok);
        Assert.Equal(25, (await _db.Exams.AsNoTracking().SingleAsync(e => e.Id == _examId)).QuestionCount);

        // Geçerli değer kaydedilir; dinamik dağıtım 100/N, toplam tam 100
        Assert.True((await _keys.SaveSettingsAsync(_examId, new AnswerKeySettings(100, 2, true, false, 20), _owner.Id, Instructor)).Ok);
        Assert.Equal(20, (await _keys.GetStateAsync(_examId, _owner.Id, Instructor)).QuestionCount);
        Assert.Equal(20, (await _db.Exams.AsNoTracking().SingleAsync(e => e.Id == _examId)).QuestionCount);
        Assert.Contains(await _db.AuditLogs.Select(a => a.Description).ToListAsync(), d => d.Contains("soru sayısı 25 → 20"));
    }

    [Fact]
    public async Task Upload_with_shorter_key_line_defaults_to_last_filled_answer()
    {
        Assert.Equal(ExamFileStatus.Ok, (await _files.UploadAsync(_examId, OptikWithKeyFilledTo(20), [Open("sinif-listesi-ornek.xlsx")], _owner.Id, Instructor)).Status);
        var state = await _keys.GetStateAsync(_examId, _owner.Id, Instructor);
        Assert.Equal((20, 25), (state.QuestionCount, state.MaxQuestionCount));
    }

    [Theory]
    [InlineData(25)]
    [InlineData(30)]
    [InlineData(7)]
    [InlineData(1)]
    public void Dynamic_distribution_totals_exactly_100(int count)
    {
        var points = AnswerKeyService.DistributePoints(100, count);
        Assert.Equal(count, points.Count);
        Assert.Equal(100m, points.Sum());
        // Tam bölünmüyorsa yuvarlama farkı son soruya eklenir ve ekranda açıkça yazılır
        var note = AnswerKeyService.DistributionNote(100, count);
        if (100 % count == 0)
            Assert.Null(note);
        else
            Assert.Contains($"yuvarlama farkı son soruya eklendi (S{count}:", note);
    }

    [Fact]
    public void Distribution_note_for_30_questions()
    {
        Assert.Equal("100 / 30 = 3,33 puan; yuvarlama farkı son soruya eklendi (S30: 3,43), toplam tam 100.",
            AnswerKeyService.DistributionNote(100, 30));
    }
}
