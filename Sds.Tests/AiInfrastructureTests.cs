using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 26-A: kimliksizleştirme (Yönerge §4), deneme yapay zekâ sağlayıcısı ve yapay zekâ kayıtları (sadece Dekanlık).
/// </summary>
public sealed class AiInfrastructureTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;

    public AiInfrastructureTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    // ---------- Kimliksizleştirme ----------

    [Fact]
    public void Masks_email_nine_digit_number_and_known_names()
    {
        var text = "Öğretim Elemanı: Dr. Öğr. Üyesi Şükrü Aydoğan (saydogan@selcuk.edu.tr)\nÖğrenci 233011001 Ahmet Yılmaz";

        var result = Anonymizer.Mask(text, ["Şükrü Aydoğan", "Ahmet Yılmaz"]);

        Assert.Equal("Öğretim Elemanı: Dr. Öğr. Üyesi [AD SOYAD] ([E-POSTA])\nÖğrenci [NUMARA] [AD SOYAD]", result.Text);
        Assert.Equal((1, 1, 2, 4), (result.EmailCount, result.NumberCount, result.NameCount, result.Total));
        Assert.DoesNotContain("selcuk", result.Text);
    }

    [Fact]
    public void Name_match_ignores_case_turkish_letters_and_extra_spaces()
    {
        var result = Anonymizer.Mask("ŞÜKRÜ   AYDOĞAN ve şükrü aydoğan", ["Şükrü Aydoğan"]);

        Assert.Equal("[AD SOYAD] ve [AD SOYAD]", result.Text);
        Assert.Equal(2, result.NameCount);
    }

    [Fact]
    public void Does_not_mask_partial_words_short_numbers_or_single_word_names()
    {
        // 7 haneli ders kodu ve 10 haneli sayı numara değildir; "Kaya" tek kelime olduğu için maskelenmez;
        // "Ahmet Yılmazer" farklı bir kelimedir
        var result = Anonymizer.Mask("Ders 3301767, telefon 0332223344, Kaya, Ahmet Yılmazer", ["Kaya", "Ahmet Yılmaz"]);

        Assert.Equal("Ders 3301767, telefon 0332223344, Kaya, Ahmet Yılmazer", result.Text);
        Assert.Equal(0, result.Total);
    }

    [Fact]
    public async Task Service_uses_users_students_and_class_lists_from_database()
    {
        _db.Users.Add(new User { Email = "e@test", FirstName = "Elif", LastName = "Karataş", FullName = "Dr. Öğr. Üyesi Elif Karataş", Role = UserRole.OgretimUyesi, PasswordHash = "x" });
        _db.Students.Add(new Student { StudentNumber = "233011002", FullName = "Ayşe Demir" });
        _db.SaveChanges();

        var result = await new AnonymizationService(_db).AnonymizeAsync("Elif Karataş, Ayşe Demir, Mehmet Çelik");

        Assert.Equal("[AD SOYAD], [AD SOYAD], Mehmet Çelik", result.Text);
    }

    // ---------- Deneme sağlayıcı ----------

    private static async Task<IReadOnlyList<AiParsedQuestion>> ParseAsync(string text, int count, bool multiple = false) =>
        (await new DemoAiService().ParseAnswerKeyAsync(new AiAnswerKeyRequest(text, count, multiple))).Questions;

    [Fact]
    public async Task Demo_returns_model_name_and_version()
    {
        var result = await new DemoAiService().ParseAnswerKeyAsync(new AiAnswerKeyRequest("1. Soru\nA) a\nCevap: A", 1));

        Assert.Equal(("demo-ayristirici", "1.0"), (result.ModelName, result.ModelVersion));
        Assert.Equal("Demo", new DemoAiService().ProviderName);
    }

    [Fact]
    public async Task Demo_parses_question_options_answer_and_points()
    {
        var questions = await ParseAsync("""
            Bulut Bilişim Ara Sınavı 1. Kitapçık değil başlık
            1. Hangisi bir hizmet modelidir? (4 puan)
            A) IaaS
            B) LAN   C) RAID
            D) BIOS
            E) DNS
            Cevap: A
            2) İkinci soru
            metnin devamı
            A) a B) b C) c D) d E) e
            Doğru cevap: d
            Puan: 6
            """, 2);

        Assert.Equal(2, questions.Count);
        var q1 = questions[0];
        Assert.Equal((1, "Hangisi bir hizmet modelidir?", "A", 4m, AiParseStatus.Okundu), (q1.QuestionNo, q1.Text, q1.SuggestedAnswer, q1.Points, q1.Status));
        Assert.Equal(["IaaS", "LAN", "RAID", "BIOS", "DNS"], q1.Options);
        var q2 = questions[1];
        Assert.Equal(("İkinci soru metnin devamı", "D", 6m, AiParseStatus.Okundu), (q2.Text, q2.SuggestedAnswer, q2.Points, q2.Status));
    }

    [Fact]
    public async Task Demo_does_not_invent_unreadable_question_or_missing_answer()
    {
        var questions = await ParseAsync($"""
            1. {AiTextMarkers.Image}
            2. Cevabı yazılmamış soru
            A) a
            B) b
            C) c
            D) d
            E) e
            """, 2);

        Assert.All(questions, q => Assert.Equal(AiParseStatus.Okunamadi, q.Status));
        Assert.All(questions, q => Assert.Null(q.SuggestedAnswer));
        Assert.Contains("görsel", questions[0].Note);
    }

    [Theory]
    [InlineData("Cevap: D ya da C", "D")]
    [InlineData("Cevap: B?", "B")]
    [InlineData("Cevap: A, C", "A")]
    public async Task Demo_marks_ambiguous_answer_as_low_confidence(string answerLine, string suggested)
    {
        var questions = await ParseAsync($"1. Soru\nA) a\nB) b\nC) c\nD) d\nE) e\n{answerLine}", 1);

        Assert.Equal((AiParseStatus.DusukGuven, suggested), (questions[0].Status, questions[0].SuggestedAnswer));
    }

    [Fact]
    public async Task Demo_accepts_multiple_answers_when_allowed_and_flags_missing_options()
    {
        var multiple = await ParseAsync("1. Soru\nA) a\nB) b\nC) c\nD) d\nE) e\nCevap: C, A", 1, multiple: true);
        var missing = await ParseAsync("1. Soru\nA) a\nB) b\nCevap: B", 1);

        Assert.Equal((AiParseStatus.Okundu, "AC"), (multiple[0].Status, multiple[0].SuggestedAnswer));
        Assert.Equal((AiParseStatus.DusukGuven, "B"), (missing[0].Status, missing[0].SuggestedAnswer));
    }

    // ---------- Yapay zekâ kayıtları ----------

    [Fact]
    public async Task Logs_are_listed_only_for_deanery()
    {
        var service = new AiRequestLogService(_db);
        await service.AddAsync(new AiRequestLog
        {
            UserName = "Test", Purpose = AiPurposes.AnswerKeyParsing, Provider = "Demo", ModelName = DemoAiService.ModelName,
            ModelVersion = DemoAiService.ModelVersion, Anonymized = true, MaskedCount = 2, Status = AiRequestStatus.Basarili
        });
        await service.AddAsync(new AiRequestLog { UserName = "Test", Purpose = AiPurposes.AnswerKeyParsing, Status = AiRequestStatus.Hata, ErrorMessage = "x" });

        Assert.Null(await service.SearchAsync(0, 25, null, UserRole.BolumBaskani));
        Assert.Null(await service.SearchAsync(0, 25, null, UserRole.OgretimUyesi));
        var all = await service.SearchAsync(0, 25, null, UserRole.Admin);
        Assert.Equal(2, all!.TotalCount);
        var successful = await service.SearchAsync(0, 25, AiRequestStatus.Basarili, UserRole.Admin);
        var row = Assert.Single(successful!.Rows);
        Assert.Equal(("demo-ayristirici", "1.0", true, 2), (row.ModelName, row.ModelVersion, row.Anonymized, row.MaskedCount));
    }
}
