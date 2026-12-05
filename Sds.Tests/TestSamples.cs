using System.Text;
using ClosedXML.Excel;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Faz 4 (Not 25): örnek dosyalar klasörlere ayrıldı (SampleFiles/Demo-Veri, Ozel-Durumlar, Yapay-Zeka, Hoca, Bologna).
/// Testler dosyayı ADIYLA ister (adlar klasörler arasında benzersiz); yol buradan bulunur. SampleFiles'tan kaldırılan, sadece testlerin
/// kullandığı dosyalar (ikinci şube listesi, "Alternatif Form" düzenindeki optik) testte üretilir — uygulamanın örnek klasöründe yok.
/// </summary>
internal static class TestSamples
{
    static TestSamples() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static string Root => Path.Combine(AppContext.BaseDirectory, "SampleFiles");

    /// <summary>Demo veritabanının kaynak dosyaları (DemoPastTermSeeder bu klasörü ister).</summary>
    public static string DemoDir => Path.Combine(Root, "Demo-Veri");

    public static string BolognaDir => Path.Combine(Root, "Bologna");

    /// <summary>İkinci şube gibi 5 öğrenci (233011041–045); ana listede yok (sınıf listesi birleştirme testleri).</summary>
    public const string SecondClassListName = "sinif-listesi-2.xlsx";

    /// <summary>Demo-Veri/optik-ornek.txt ile aynı veri, "Alternatif Form" düzeninde (bkz. <see cref="AlternativeLayout"/>).</summary>
    public const string AlternativeOptikName = "optik-alternatif-ornek.txt";

    private static readonly Lazy<string> Generated = new(Generate, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Dosyanın tam yolu. Ad ("optik-ornek.txt") veya klasörlü ad ("Hoca/ornek_optik_cikti.txt", "AI/…" eski yazım) kabul edilir;
    /// SampleFiles altında aynı adlı tek dosya aranır, yoksa testte üretilen dosyalara bakılır.
    /// </summary>
    public static string File(params string[] parts)
    {
        var relative = Path.Combine(parts);
        var direct = Path.Combine(Root, relative);
        if (System.IO.File.Exists(direct))
            return direct;
        var name = Path.GetFileName(relative);
        var generated = Path.Combine(Generated.Value, name);
        if (System.IO.File.Exists(generated))
            return generated;
        var matches = Directory.GetFiles(Root, name, SearchOption.AllDirectories);
        return matches.Length == 1
            ? matches[0]
            : throw new FileNotFoundException($"Örnek dosya bulunamadı veya birden fazla: {name} ({matches.Length})");
    }

    /// <summary>
    /// "Alternatif Form" düzeni (0 tabanlı; eski hazır şablon, Faz 4'te kaldırıldı — testler kendisi tanımlar):
    /// Ad Soyad 1–30 · Öğrenci No 31–39 · F 40 · boş 41–44 · Kitapçık 45 · Cevaplar 46–70 (1 tabanlı sütunlar).
    /// </summary>
    public static OptikFormSetting AlternativeLayout() => new()
    {
        NameStart = 0, NameLength = 30,
        StudentNoStart = 30, StudentNoLength = 9,
        ExamTypeStart = 39,
        AnswersStart = 44, AnswersLength = 26, BookletInFirstChar = true,
        BlankChars = OptikMarks.DefaultBlankChars, DoubleMarkChar = OptikMarks.DefaultDoubleChar
    };

    /// <summary>Optik Şablonlar ekranındaki form karşılığı (Dekanlığın yeni şablon olarak gireceği değerler).</summary>
    public static OptikSettingsForm AlternativeForm(string name = "Alternatif Form")
    {
        var form = OptikSettingsService.FromEntity(AlternativeLayout());
        form.Name = name;
        return form;
    }

    private static string Generate()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "TestFiles");
        Directory.CreateDirectory(dir);

        // İkinci şube listesi
        var listPath = Path.Combine(dir, SecondClassListName);
        if (!System.IO.File.Exists(listPath))
        {
            using var wb = new XLWorkbook();
            var ws = wb.AddWorksheet("Liste");
            ws.Cell(1, 1).Value = "OGRENCINO";
            ws.Cell(1, 2).Value = "ADSOYAD";
            (string No, string Name)[] rows =
            [
                ("233011041", "Selin Karahan"), ("233011042", "Taner Öncü"), ("233011043", "Gamze Ürkmez"),
                ("233011044", "Orhan Çağlayan"), ("233011045", "İpek Şanlı")
            ];
            for (var i = 0; i < rows.Length; i++)
            {
                ws.Cell(i + 2, 1).Style.NumberFormat.Format = "@";
                ws.Cell(i + 2, 1).Value = rows[i].No;
                ws.Cell(i + 2, 2).Value = rows[i].Name;
            }
            wb.SaveAs(listPath);
        }

        // Fakülte Formu (No 1–9, Kitapçık 21, Ad 22–42, Cevaplar 43–67; anahtar no "000000000") → Alternatif Form (anahtar no boş)
        var optikPath = Path.Combine(dir, AlternativeOptikName);
        if (!System.IO.File.Exists(optikPath))
        {
            var cp1254 = Encoding.GetEncoding(1254);
            var source = System.IO.File.ReadAllLines(Path.Combine(DemoDir, "optik-ornek.txt"), cp1254);
            var lines = source.Select(l =>
            {
                var no = l[..9] == OptikFormSetting.DefaultKeyLineStudentNo ? new string(' ', 9) : l[..9];
                return l.Substring(21, 21).PadRight(30) + no + "F" + "    " + l[20] + l.Substring(42, 25);
            });
            System.IO.File.WriteAllText(optikPath, string.Join("\r\n", lines) + "\r\n", cp1254);
        }
        return dir;
    }
}
