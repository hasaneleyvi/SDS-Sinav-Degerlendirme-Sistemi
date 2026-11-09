// Sahte örnek dosyaları üretir (Sds.Web/SampleFiles).
// Çalıştırma: dotnet run tools/GenerateSamples.cs
#:project ../Sds.Web/Sds.Web.csproj

using System.Text;
using ClosedXML.Excel;
using Sds.Web.Data;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

var outDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Sds.Web", "SampleFiles"));
if (!Directory.Exists(outDir))
    outDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Sds.Web", "SampleFiles"));
Directory.CreateDirectory(outDir);

const int QuestionCount = 25;
var names = SeedData.StudentNames;
var rng = new Random(2026);

// A kitapçığı anahtarı; B kitapçığında A'daki i. soru ((i+2) % 25)+1. sıradadır
var keyA = Enumerable.Range(0, QuestionCount).Select(_ => "ABCDE"[rng.Next(5)]).ToArray();
var keyB = new char[QuestionCount];
for (var i = 0; i < QuestionCount; i++)
    keyB[(i + 3) % QuestionCount] = keyA[i];

string Line(string no, string name, char booklet, IEnumerable<char?> answers) =>
    no.PadRight(9) + "F" + name.PadRight(30) + booklet + new string(answers.Select(a => a ?? ' ').ToArray());

var lines = new List<string>
{
    Line("", "", 'A', keyA.Select(c => (char?)c)),
    Line("", "", 'B', keyB.Select(c => (char?)c))
};

var missing = new HashSet<int> { 7, 28 };                       // girmeyen 2 öğrenci (233011008, 233011029)
var wrongNo = new Dictionary<int, string> { [16] = "033011017", [32] = "933011033" };

for (var i = 0; i < names.Length; i++)
{
    if (missing.Contains(i)) continue;
    var no = wrongNo.TryGetValue(i, out var bad) ? bad : (233011001 + i).ToString();
    var booklet = i % 2 == 0 ? 'A' : 'B';
    var key = booklet == 'A' ? keyA : keyB;
    var answers = key.Select(k =>
    {
        var roll = rng.Next(100);
        if (roll < 8) return (char?)null;                       // boş cevap
        if (roll < 65) return k;                                // doğru
        return "ABCDE"[rng.Next(5)];
    });
    lines.Add(Line(no, names[i], booklet, answers));
}

File.WriteAllText(Path.Combine(outDir, "optik-ornek.txt"), string.Join("\r\n", lines) + "\r\n", Encoding.GetEncoding(1254));

void WriteList(string file, IEnumerable<(string No, string Name)> rows)
{
    using var wb = new XLWorkbook();
    var ws = wb.AddWorksheet("Liste");
    ws.Cell(1, 1).Value = "OGRENCINO";
    ws.Cell(1, 2).Value = "ADSOYAD";
    var r = 2;
    foreach (var (no, name) in rows)
    {
        ws.Cell(r, 1).Style.NumberFormat.Format = "@";
        ws.Cell(r, 1).Value = no;                               // metin olarak saklanır
        ws.Cell(r, 2).Value = name;
        r++;
    }
    wb.SaveAs(Path.Combine(outDir, file));
}

WriteList("sinif-listesi-ornek.xlsx", names.Select((n, i) => ((233011001 + i).ToString(), n)));
WriteList("sinif-listesi-2.xlsx",
[
    ("233011041", "Selin Karahan"), ("233011042", "Taner Öncü"), ("233011043", "Gamze Ürkmez"),
    ("233011044", "Orhan Çağlayan"), ("233011045", "İpek Şanlı")
]);

// Proje notları (OBİS yapısı): 233011015 eksik, 233011099 sınıf listesinde yok
var projectRng = new Random(13);
var projectRows = names
    .Select((n, i) => ((233011001 + i).ToString(), n))
    .Where(s => s.Item1 != "233011015")
    .Append(("233011099", "Listede Olmayan Öğrenci"))
    .ToList();
using (var wb = new XLWorkbook())
{
    var ws = wb.AddWorksheet("Notlar");
    ws.Cell(1, 1).Value = "OGRENCINO";
    ws.Cell(1, 2).Value = "ADSOYAD";
    ws.Cell(1, 3).Value = "SINAVNOTU";
    var r = 2;
    foreach (var (no, name) in projectRows)
    {
        ws.Cell(r, 1).Style.NumberFormat.Format = "@";
        ws.Cell(r, 1).Value = no;
        ws.Cell(r, 2).Value = name;
        ws.Cell(r, 3).Value = 50 + projectRng.Next(0, 101) / 2m;   // 50-100, yarım puanlı
        r++;
    }
    wb.SaveAs(Path.Combine(outDir, "proje-notlari-ornek.xlsx"));
}

Console.WriteLine($"Üretildi: {outDir}");
