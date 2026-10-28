using System.Text;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

public class OptikParserTests
{
    private static readonly string SamplePath = Path.Combine(AppContext.BaseDirectory, "SampleFiles", "optik-ornek.txt");

    static OptikParserTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static OptikFormSetting DefaultSetting() => new()
    {
        StudentNoStart = 0, StudentNoLength = 9, ExamTypeStart = 9,
        NameStart = 10, NameLength = 30, AnswersStart = 40, AnswersLength = 26, BookletInFirstChar = true
    };

    private static OptikParseResult Parse(byte[] bytes, OptikFormSetting? setting = null) =>
        new OptikParser().Parse(new MemoryStream(bytes), setting ?? DefaultSetting());

    private static byte[] SampleBytes() => File.ReadAllBytes(SamplePath);
    private static string SampleText() => Encoding.GetEncoding(1254).GetString(SampleBytes());

    [Fact]
    public void Finds_two_key_lines_and_38_records()
    {
        var result = Parse(SampleBytes());

        Assert.Equal(2, result.KeyLines.Count);
        Assert.Equal(["A", "B"], result.KeyLines.Select(k => k.Booklet));
        Assert.All(result.KeyLines, k => Assert.Equal(25, k.Answers.Length));
        Assert.Equal(38, result.Records.Count);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Wrong_student_numbers_are_kept_raw()
    {
        var result = Parse(SampleBytes());

        Assert.Contains(result.Records, r => r.StudentNoRaw == "033011017");
        Assert.Contains(result.Records, r => r.StudentNoRaw == "933011033");
        Assert.DoesNotContain(result.Records, r => r.StudentNoRaw == "233011008");
    }

    [Fact]
    public void Turkish_characters_are_preserved_in_windows_1254()
    {
        var result = Parse(SampleBytes());

        AssertAllNamesMatchSeed(result);
        Assert.Contains(result.Records, r => r.Name == "Ayşe Demir");
        Assert.Contains(result.Records, r => r.Name == "İbrahim Koç");
    }

    [Fact]
    public void Turkish_characters_are_preserved_in_utf8()
    {
        var utf8 = new UTF8Encoding(false).GetBytes(SampleText());
        var withBom = new UTF8Encoding(true).GetPreamble().Concat(utf8).ToArray();

        foreach (var bytes in new[] { utf8, withBom })
        {
            var result = Parse(bytes);
            Assert.Equal(38, result.Records.Count);
            AssertAllNamesMatchSeed(result);
        }
    }

    private static void AssertAllNamesMatchSeed(OptikParseResult result)
    {
        foreach (var record in result.Records)
        {
            // Hatalı ilk haneli iki numara, son 8 haneyle eşleştirilir
            var index = int.Parse(record.StudentNoRaw.Trim()[1..]) - 33011001;
            Assert.Equal(SeedData.StudentNames[index], record.Name);
        }
    }

    [Fact]
    public void Blank_answers_are_null()
    {
        var result = Parse(SampleBytes());

        Assert.Contains(result.Records, r => r.Answers.Any(a => a is null));
        Assert.All(result.Records, r =>
        {
            Assert.Equal(25, r.Answers.Count);
            Assert.All(r.Answers, a => Assert.True(a is null || "ABCDE".Contains(a.Value)));
            // Ham satırdaki boşluklar ile null konumları aynı olmalı
            for (var i = 0; i < 25; i++)
                Assert.Equal(r.RawLine[41 + i] == ' ', r.Answers[i] is null);
        });
    }

    [Fact]
    public void Accepts_crlf_and_lf()
    {
        var crlf = SampleText();
        Assert.Contains("\r\n", crlf);
        var lf = crlf.Replace("\r\n", "\n");
        var cp1254 = Encoding.GetEncoding(1254);

        var a = Parse(cp1254.GetBytes(crlf));
        var b = Parse(cp1254.GetBytes(lf));

        Assert.Equal(38, a.Records.Count);
        Assert.Equal(38, b.Records.Count);
        Assert.Equal(2, b.KeyLines.Count);
    }

    [Fact]
    public void Broken_line_gives_warning_and_does_not_crash()
    {
        var text = SampleText() + "\r\n233011099FKISA SATIR\r\n";

        var result = Parse(Encoding.GetEncoding(1254).GetBytes(text));

        Assert.Equal(38, result.Records.Count);
        var warning = Assert.Single(result.Warnings);
        Assert.Contains("çok kısa", warning);
    }

    [Fact]
    public void Duplicate_student_number_gives_warning()
    {
        var lines = SampleText().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var text = string.Join("\r\n", lines.Append(lines[2])) + "\r\n";

        var result = Parse(Encoding.GetEncoding(1254).GetBytes(text));

        Assert.Equal(39, result.Records.Count);
        var warning = Assert.Single(result.Warnings);
        Assert.Contains("233011001", warning);
    }

    [Fact]
    public void Different_setting_shifts_columns()
    {
        // Her satırın başına 2 karakter eklenirse, ancak kaydırılmış ayarla doğru okunur
        var shifted = string.Join("\r\n",
            SampleText().Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Select(l => "XX" + l)) + "\r\n";
        var bytes = Encoding.GetEncoding(1254).GetBytes(shifted);

        var shiftedSetting = DefaultSetting();
        shiftedSetting.StudentNoStart += 2;
        shiftedSetting.ExamTypeStart += 2;
        shiftedSetting.NameStart += 2;
        shiftedSetting.AnswersStart += 2;

        var good = Parse(bytes, shiftedSetting);
        var bad = Parse(bytes, DefaultSetting());

        Assert.Equal("233011001", good.Records[0].StudentNoRaw);
        Assert.Equal("Ahmet Yılmaz", good.Records[0].Name);
        // Yanlış ayarla numara alanı kayar ve bozuk okunur
        Assert.DoesNotContain(bad.Records, r => r.StudentNoRaw == "233011001");
        Assert.Equal("XX2330110", bad.Records[2].StudentNoRaw);
    }
}
