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
        var badRows = 0;
        var rowWarnings = 0;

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
            if (setting.BookletStart is int bookletColumn)
            {
                // Görev 34 (Fakülte Formu): kitapçık harfi cevaplardan ayrı bir sütunda
                booklet = char.IsWhiteSpace(line[bookletColumn]) ? null : line[bookletColumn].ToString();
            }
            else if (setting.BookletInFirstChar && answerField.Length > 0)
            {
                booklet = answerField[0] == ' ' ? null : answerField[0].ToString();
                answerField = answerField[1..];
            }

            if (IsKeyLineNumber(studentNo, setting.KeyLineStudentNo))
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

            // Okunamayan haneli numara ("2133110 2") reddedilmez: kayıt alınır, Adım 3'te eşleştirme önerisi yapılır
            result.Records.Add(new OptikParsedRecord(lineNumber, studentNo, name, booklet, answers, line));

            // Şablon uyumu: öğrenci no sadece rakam, F alanı 'F' olmalı (cevap anahtarı satırları yukarıda ayrıldı)
            var examTypeChar = setting.NoExamTypeField ? (char?)null : line[setting.ExamTypeStart];
            var problem = RowProblem(number, examTypeChar);
            var note = problem is null ? UnreadableDigitNote(number) : null;
            if (problem is not null)
                badRows++;
            var warning = problem ?? note;
            if (warning is not null && ++rowWarnings <= MaxRowWarnings)
                result.Warnings.Add($"Satır {lineNumber}: {warning}");
        }

        if (rowWarnings > MaxRowWarnings)
            result.Warnings.Add($"… ve {rowWarnings - MaxRowWarnings} satırda daha aynı türden sorun var.");
        if (IsTemplateMismatch(result.Records.Count, badRows))
            result.Warnings.Insert(0, TemplateMismatchWarning);

        return result;
    }

    public const int MaxRowWarnings = 20;
    public const string TemplateMismatchWarning =
        "Seçilen şablon bu dosyaya uymuyor olabilir: satırların çoğunda öğrenci numarası rakamlardan oluşmuyor veya F alanı 'F' değil. Başka bir optik şablon seçin.";

    /// <summary>
    /// Cevap anahtarı satırı mı? Numarası boş satır her zaman; ayrıca şablonun "Anahtar satırı öğrenci numarası" (örn. 000000000) — Görev 34.
    /// </summary>
    public static bool IsKeyLineNumber(string studentNo, string? keyLineStudentNo) =>
        string.IsNullOrWhiteSpace(studentNo)
        || (!string.IsNullOrWhiteSpace(keyLineStudentNo) && studentNo.Trim() == keyLineStudentNo.Trim());

    /// <summary>Satırların yarısından fazlası hatalıysa şablon dosyaya uymuyor olabilir (TEK kural; önizleme ve yükleme aynı sonucu görür).</summary>
    public static bool IsTemplateMismatch(int studentRows, int badRows) => studentRows > 0 && badRows * 2 > studentRows;

    /// <summary>
    /// Öğrenci satırı şablona uymuyorsa Türkçe neden, uyuyorsa null. examTypeChar null = şablonda F alanı yok (Görev 34).
    /// Okunamayan hanesi olan ama çoğu rakam olan numara ("2133110 2") şablon sorunu SAYILMAZ (bkz. <see cref="UnreadableDigitNote"/>).
    /// </summary>
    public static string? RowProblem(string studentNo, char? examTypeChar)
    {
        var problems = new List<string>();
        if (!studentNo.All(char.IsAsciiDigit) && !MostlyDigits(studentNo))
            problems.Add($"öğrenci numarası sadece rakamlardan oluşmalı (\"{studentNo}\")");
        if (examTypeChar is char f && char.ToUpperInvariant(f) != 'F')
            problems.Add($"F alanında 'F' bekleniyor ('{f}' okundu)");
        return problems.Count == 0 ? null : string.Join("; ", problems) + ".";
    }

    /// <summary>Numarada okunamayan hane varsa bilgi notu (satır yine okunur), yoksa null.</summary>
    public static string? UnreadableDigitNote(string studentNo) =>
        studentNo.All(char.IsAsciiDigit) || !MostlyDigits(studentNo)
            ? null
            : $"öğrenci numarasında okunamayan hane var (\"{studentNo}\"); satır okundu, Adım 3'te eşleştirme önerisi yapılır.";

    // Hanelerin en az yarısı rakam: numara okunmuş ama bazı haneler okunamamış
    private static bool MostlyDigits(string number) =>
        number.Length > 0 && number.Count(char.IsAsciiDigit) * 2 >= number.Length;

    // Ayarlardaki en sağdaki alanın bittiği konum
    private static int RequiredLength(OptikFormSetting s) =>
        new[]
        {
            s.StudentNoStart + s.StudentNoLength,
            s.NoExamTypeField ? 0 : s.ExamTypeStart + 1,
            s.NameStart + s.NameLength,
            s.AnswersStart + s.AnswersLength,
            s.BookletStart is int b ? b + 1 : 0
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
