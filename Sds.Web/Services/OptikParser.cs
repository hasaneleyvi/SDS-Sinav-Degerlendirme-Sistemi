using System.Text;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class OptikParser : IOptikParser
{
    static OptikParser()
    {
        // Windows-1254 (Türkçe) için gerekli
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public OptikParseResult Parse(Stream stream, OptikFormSetting setting)
    {
        var result = new OptikParseResult();

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var text = DecodeText(memory.ToArray());

        // Hem CRLF hem LF kabul edilir
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var seenNumbers = new HashSet<string>();
        var minLength = RequiredLength(setting);

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var lineNumber = i + 1;
            if (string.IsNullOrWhiteSpace(line))
                continue;

            if (line.Length < minLength)
            {
                result.Warnings.Add($"Satır {lineNumber}: Satır çok kısa ({line.Length} karakter, en az {minLength} bekleniyor); atlandı.");
                continue;
            }

            var studentNo = line.Substring(setting.StudentNoStart, setting.StudentNoLength);
            var name = line.Substring(setting.NameStart, setting.NameLength).Trim();
            var answerField = line.Substring(setting.AnswersStart, setting.AnswersLength);

            string? booklet = null;
            if (setting.BookletInFirstChar && answerField.Length > 0)
            {
                booklet = answerField[0] == ' ' ? null : answerField[0].ToString();
                answerField = answerField[1..];
            }

            if (string.IsNullOrWhiteSpace(studentNo))
            {
                result.KeyLines.Add(new OptikKeyLine(lineNumber, booklet, answerField.TrimEnd()));
                continue;
            }

            // Şablonun boş/çift karakterleri standart karakterlere çevrilir (kural: OptikMarks); boş = null
            var answers = answerField
                .Select(c => OptikMarks.Normalize(c, setting.BlankChars, setting.DoubleMarkChar))
                .Select(c => c == OptikMarks.StoredBlank ? (char?)null : c)
                .ToList();
            var number = studentNo.Trim();
            if (!seenNumbers.Add(number))
                result.Warnings.Add($"Satır {lineNumber}: {number} numarası dosyada birden fazla kez geçiyor.");

            result.Records.Add(new OptikParsedRecord(lineNumber, studentNo, name, booklet, answers, line));
        }

        return result;
    }

    // Ayarlardaki en sağdaki alanın bittiği konum
    private static int RequiredLength(OptikFormSetting s) =>
        new[]
        {
            s.StudentNoStart + s.StudentNoLength,
            s.ExamTypeStart + 1,
            s.NameStart + s.NameLength,
            s.AnswersStart + s.AnswersLength
        }.Max();

    /// <summary>BOM varsa UTF-8; yoksa katı UTF-8, olmazsa Windows-1254.</summary>
    private static string DecodeText(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return new UTF8Encoding(false).GetString(bytes, 3, bytes.Length - 3);

        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.GetEncoding(1254).GetString(bytes);
        }
    }
}
