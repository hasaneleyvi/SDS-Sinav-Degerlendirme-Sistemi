using DocumentFormat.OpenXml.Packaging;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace Sds.Tests;

/// <summary>
/// Görev 26-B: soru dosyası (PDF/Word) yükleme ve metin çıkarma (Yönerge §3 adım 1).
/// Örnekler: SampleFiles/AI/soru-kitapcigi-A.pdf ve .docx.
/// </summary>
public sealed class QuestionFileTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly QuestionFileService _files;
    private readonly int _ownerId;
    private readonly int _otherId;
    private readonly int _examId;
    private readonly int _openEndedId;
    private readonly int _completedId;

    public QuestionFileTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role, PasswordHash = "x" };
        var other = new User { Email = "b@test", FullName = "Başka", EmployeeNumber = "2", Role = Role, PasswordHash = "x" };
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 4, Department = TestDepartments.New() };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        var exam = new Exam { Course = course, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli };
        var openEnded = new Exam { Course = course, ExamType = ExamType.Final, Format = ExamFormat.AcikUcLu };
        var completed = new Exam { Course = course, ExamType = ExamType.Butunleme, Format = ExamFormat.CoktanSecmeli, Status = ExamStatus.Tamamlandi };
        _db.AddRange(owner, other, exam, openEnded, completed);
        _db.SaveChanges();
        (_ownerId, _otherId, _examId, _openEndedId, _completedId) = (owner.Id, other.Id, exam.Id, openEnded.Id, completed.Id);

        var examService = new ExamService(_db, new CourseService(_db));
        _files = new QuestionFileService(_db, examService);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static string SamplePath(string name) => Path.Combine(AppContext.BaseDirectory, "SampleFiles", "AI", name);

    private static ExamUploadFile Sample(string name) => new(name, File.OpenRead(SamplePath(name)));

    // ---------- Metin çıkarma ----------

    [Theory]
    [InlineData("soru-kitapcigi-A.pdf")]
    [InlineData("soru-kitapcigi-A.docx")]
    public void Extracts_text_with_turkish_characters_and_image_marker(string name)
    {
        var result = QuestionTextExtractor.Extract(File.ReadAllBytes(SamplePath(name)), name);

        Assert.True(result.Ok, result.Error);
        Assert.Contains("Öğretim Elemanı: Dr. Öğr. Üyesi Şükrü Aydoğan", result.Text);
        Assert.Contains("saydogan@selcuk.edu.tr", result.Text);
        Assert.Contains("Cevap: D ya da C", result.Text);
        Assert.Contains("25. Verinin hem aktarımda", result.Text);
        Assert.Single(result.Text.Split(AiTextMarkers.Image)[1..]);
        // Görsel 7. sorunun hemen altında
        var lines = result.Text.Split('\n').Where(l => l.Trim().Length > 0).ToList();
        Assert.Equal(AiTextMarkers.Image, lines[lines.FindIndex(l => l.StartsWith("7. ")) + 1].Trim());
    }

    [Fact]
    public void Rejects_unsupported_corrupt_and_text_less_files()
    {
        Assert.False(QuestionTextExtractor.Extract([1, 2, 3], "sorular.doc").Ok);
        Assert.Contains("okunamadı", QuestionTextExtractor.Extract([1, 2, 3], "sorular.pdf").Error);
        Assert.Contains("okunamadı", QuestionTextExtractor.Extract([1, 2, 3], "sorular.docx").Error);
        Assert.Contains("metin bulunamadı", QuestionTextExtractor.Extract(EmptyDocx(), "bos.docx").Error);
    }

    private static byte[] EmptyDocx()
    {
        using var memory = new MemoryStream();
        using (var document = WordprocessingDocument.Create(memory, DocumentFormat.OpenXml.WordprocessingDocumentType.Document))
        {
            var main = document.AddMainDocumentPart();
            main.Document = new W.Document(new W.Body(new W.Paragraph(new W.Run(new W.Text(" ")))));
            main.Document.Save();
        }
        return memory.ToArray();
    }

    // ---------- Yükleme ----------

    [Fact]
    public async Task Upload_stores_file_and_text_and_writes_audit_log()
    {
        var result = await _files.UploadAsync(_examId, "A", Sample("soru-kitapcigi-A.pdf"), _ownerId, Role);

        Assert.True(result.Ok, string.Join("; ", result.Errors));
        Assert.False(result.Replaced);
        var stored = await _db.ExamQuestionFiles.SingleAsync();
        Assert.Equal(("A", "soru-kitapcigi-A.pdf", "application/pdf"), (stored.Booklet, stored.FileName, stored.ContentType));
        Assert.Equal(new FileInfo(SamplePath("soru-kitapcigi-A.pdf")).Length, stored.SizeBytes);
        Assert.Contains("Cevap: A", stored.ExtractedText);
        var log = await _db.AuditLogs.SingleAsync();
        Assert.Equal(AuditAction.QuestionFileUploaded, log.Action);
        Assert.Contains("Kitapçık A (soru-kitapcigi-A.pdf", log.Description);

        var state = await _files.GetFilesAsync(_examId, _ownerId, Role);
        Assert.Equal("soru-kitapcigi-A.pdf", Assert.Single(state.Files).FileName);
    }

    [Fact]
    public async Task Replace_and_delete_are_logged_and_remove_unapproved_draft()
    {
        await _files.UploadAsync(_examId, "A", Sample("soru-kitapcigi-A.pdf"), _ownerId, Role);
        _db.BookletQuestions.AddRange(
            new BookletQuestion { ExamId = _examId, Booklet = "A", QuestionNo = 1, Text = "taslak" },
            new BookletQuestion { ExamId = _examId, Booklet = "A", QuestionNo = 2, Text = "onaylı", ApprovedAt = DateTime.UtcNow, ApprovedAnswer = "B" });
        await _db.SaveChangesAsync();

        var replaced = await _files.UploadAsync(_examId, "A", Sample("soru-kitapcigi-A.docx"), _ownerId, Role);

        Assert.True(replaced.Replaced);
        Assert.Equal("soru-kitapcigi-A.docx", (await _db.ExamQuestionFiles.SingleAsync()).FileName);
        // Onaylanmamış taslak silindi, onaylanmış satır kaldı
        Assert.Equal("onaylı", (await _db.BookletQuestions.SingleAsync()).Text);

        Assert.True((await _files.DeleteAsync(_examId, "A", _ownerId, Role)).Ok);
        Assert.Empty(_db.ExamQuestionFiles);
        var actions = await _db.AuditLogs.OrderBy(l => l.Id).Select(l => l.Action).ToListAsync();
        Assert.Equal([AuditAction.QuestionFileUploaded, AuditAction.QuestionFileReplaced, AuditAction.QuestionFileDeleted], actions);
        Assert.Contains("soru-kitapcigi-A.pdf → soru-kitapcigi-A.docx", (await _db.AuditLogs.OrderBy(l => l.Id).Skip(1).FirstAsync()).Description);
    }

    [Fact]
    public async Task One_file_per_booklet()
    {
        await _files.UploadAsync(_examId, "A", Sample("soru-kitapcigi-A.pdf"), _ownerId, Role);
        await _files.UploadAsync(_examId, "B", Sample("soru-kitapcigi-A.docx"), _ownerId, Role);

        var state = await _files.GetFilesAsync(_examId, _ownerId, Role);
        Assert.Equal(["A", "B"], state.Files.Select(f => f.Booklet));
        Assert.False((await _files.UploadAsync(_examId, "E", Sample("soru-kitapcigi-A.pdf"), _ownerId, Role)).Ok);
    }

    [Fact]
    public async Task Upload_is_rejected_for_wrong_type_other_user_open_ended_and_completed_exam()
    {
        var wrongType = await _files.UploadAsync(_examId, "A", new ExamUploadFile("sorular.txt", new MemoryStream([65])), _ownerId, Role);
        var unreadable = await _files.UploadAsync(_examId, "A", new ExamUploadFile("sorular.pdf", new MemoryStream([1, 2, 3])), _ownerId, Role);
        var otherUser = await _files.UploadAsync(_examId, "A", Sample("soru-kitapcigi-A.pdf"), _otherId, Role);
        var openEnded = await _files.UploadAsync(_openEndedId, "A", Sample("soru-kitapcigi-A.pdf"), _ownerId, Role);
        var completed = await _files.UploadAsync(_completedId, "A", Sample("soru-kitapcigi-A.pdf"), _ownerId, Role);

        Assert.Contains(".pdf", wrongType.Errors.Single());
        Assert.Contains("okunamadı", unreadable.Errors.Single());
        Assert.Equal(ExamFileStatus.Forbidden, otherUser.Status);
        Assert.Equal(ExamFileStatus.Invalid, openEnded.Status);
        Assert.Equal(ExamService.LockedMessage, completed.Errors.Single());
        Assert.Empty(_db.ExamQuestionFiles);
        Assert.Equal(ExamFileStatus.Forbidden, (await _files.GetFilesAsync(_examId, _otherId, Role)).Status);
    }

    [Fact]
    public async Task Deleting_exam_deletes_question_files()
    {
        await _files.UploadAsync(_examId, "A", Sample("soru-kitapcigi-A.pdf"), _ownerId, Role);
        var owner = await _db.Users.FirstAsync(u => u.Id == _ownerId);
        owner.PasswordHash = new Microsoft.AspNetCore.Identity.PasswordHasher<User>().HashPassword(owner, "Sifre123*");
        await _db.SaveChangesAsync();

        var status = await new ExamService(_db, new CourseService(_db)).DeleteExamAsync(_examId, "Sifre123*", _ownerId, Role);

        Assert.Equal(DeleteExamStatus.Deleted, status);
        Assert.Empty(_db.ExamQuestionFiles);
    }
}
