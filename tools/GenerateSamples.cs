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

// Görev 25-A: optik-cift-isaret-ornek.txt = optik-ornek.txt + 4 çift işaret ('*') + 1 geçersiz karakter ('X').
// Değişen cevapların hepsi önceden DOĞRUYDU. Satır: lines indeksi (0, 1 = anahtar); soru q → satırdaki 40 + q. karakter.
var doubleLines = lines.ToList();
void Mark(int line, int question, char mark)
{
    var chars = doubleLines[line].ToCharArray();
    chars[40 + question] = mark;
    doubleLines[line] = new string(chars);
}
Mark(4, 1, '*'); Mark(4, 2, '*');   // 233011003 Mehmet Çelik (A) S1, S2
Mark(5, 1, '*');                    // 233011004 Fatma Şahin (B) S1
Mark(6, 3, '*');                    // 233011005 Mustafa Öztürk (A) S3
Mark(7, 4, 'X');                    // 233011006 Zeynep Kaya (B) S4 — geçersiz
File.WriteAllText(Path.Combine(outDir, "optik-cift-isaret-ornek.txt"), string.Join("\r\n", doubleLines) + "\r\n", Encoding.GetEncoding(1254));

// Görev 25-B: optik-alternatif-ornek.txt = aynı veri, "Alternatif Form" düzeni:
// Ad Soyad 1–30 · Öğrenci No 31–39 · F 40 · boş 41–44 · Kitapçık 45 · Cevaplar 46–70 (1 tabanlı sütunlar)
var alternativeLines = lines.Select(l => l.Substring(10, 30) + l.Substring(0, 9) + l[9] + "    " + l.Substring(40, 26));
File.WriteAllText(Path.Combine(outDir, "optik-alternatif-ornek.txt"), string.Join("\r\n", alternativeLines) + "\r\n", Encoding.GetEncoding(1254));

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

// Açık uçlu (klasik) sınav notları: OGRENCINO, ADSOYAD, S1..S5 (her soru 20 puan, yarım puanlı).
// 233011008 ve 233011029 tamamen boş (Girmedi); 233011012'nin S3'ü 25 (sınır dışı);
// 233011099 sınıf listesinde yok (eşleşmeyen satır). S1 kolay, S5 zor olacak şekilde üretilir.
var openRng = new Random(16);
decimal[] easiness = [0.85m, 0.7m, 0.6m, 0.45m, 0.3m];
using (var wb = new XLWorkbook())
{
    var ws = wb.AddWorksheet("Notlar");
    ws.Cell(1, 1).Value = "OGRENCINO";
    ws.Cell(1, 2).Value = "ADSOYAD";
    for (var q = 1; q <= 5; q++)
        ws.Cell(1, q + 2).Value = $"S{q}";
    var rows = names.Select((n, i) => ((233011001 + i).ToString(), n)).Append(("233011099", "Listede Olmayan Öğrenci"));
    var r = 2;
    foreach (var (no, name) in rows)
    {
        ws.Cell(r, 1).Style.NumberFormat.Format = "@";
        ws.Cell(r, 1).Value = no;
        ws.Cell(r, 2).Value = name;
        if (no is not ("233011008" or "233011029"))
        {
            for (var q = 0; q < 5; q++)
            {
                // Sorunun kolaylığı etrafında ±%30 dağılım, 0-20 arası, yarım puana yuvarlanmış
                var ratio = Math.Clamp(easiness[q] + (decimal)(openRng.NextDouble() - 0.5) * 0.6m, 0, 1);
                ws.Cell(r, q + 3).Value = Math.Round(ratio * 40) / 2;
            }
        }
        if (no == "233011012")
            ws.Cell(r, 5).Value = 25;   // S3: sınır dışı
        r++;
    }
    wb.SaveAs(Path.Combine(outDir, "klasik-notlar-ornek.xlsx"));
}

// Karma sınavın açık uçlu bölümü (optik-ornek.txt ile birlikte): OGRENCINO, ADSOYAD, S26, S27, S28 (15 + 15 + 10 = 40 puan).
// ÇS bölümü 25 soru (S1-S25) olduğu için açık uçlu sorular S26'dan başlar. Elle seçilen değerler (README'deki beklenen değerler):
// 233011001 Ahmet 15/10/8, 233011002 Ayşe 12/10/5, 233011003 Mehmet 10/10/10. 233011004 Fatma boş → "Açık uçlu puanı yok"
// (optikte var, ÇS bölümüyle girer). 233011008 Elif ve 233011029 İrem boş ve optikte yok → Girmedi. Diğerleri yarım puanlı rastgele.
var mixedRng = new Random(23);
decimal[] mixedMax = [15, 15, 10];
var mixedFixed = new Dictionary<string, decimal[]>
{
    ["233011001"] = [15, 10, 8],
    ["233011002"] = [12, 10, 5],
    ["233011003"] = [10, 10, 10]
};
using (var wb = new XLWorkbook())
{
    var ws = wb.AddWorksheet("Notlar");
    ws.Cell(1, 1).Value = "OGRENCINO";
    ws.Cell(1, 2).Value = "ADSOYAD";
    for (var q = 0; q < 3; q++)
        ws.Cell(1, q + 3).Value = $"S{26 + q}";
    var r = 2;
    for (var i = 0; i < names.Length; i++)
    {
        var no = (233011001 + i).ToString();
        ws.Cell(r, 1).Style.NumberFormat.Format = "@";
        ws.Cell(r, 1).Value = no;
        ws.Cell(r, 2).Value = names[i];
        if (no is not ("233011004" or "233011008" or "233011029"))
        {
            var values = mixedFixed.TryGetValue(no, out var v)
                ? v
                : mixedMax.Select(m => Math.Round((decimal)mixedRng.NextDouble() * m * 2) / 2).ToArray();
            for (var q = 0; q < 3; q++)
                ws.Cell(r, q + 3).Value = values[q];
        }
        r++;
    }
    wb.SaveAs(Path.Combine(outDir, "karma-acik-uclu-ornek.xlsx"));
}

// Final (optik-final-ornek.txt): aynı 40 kişilik liste ve aynı düzen (A/B kitapçık, B = A + 3), yeni anahtar.
// Her öğrencinin doğru sayısı elle seçildi (README'deki beklenen değerler buna göre):
// 233011004 ve 233011036 → AA, 233011007 → 49,6 (yuvarlama yok → FF), 233011023 → FF.
// 233011014 ve 233011029 Final'e girmedi. Hatalı numara yok (Vize'de var).
int[] finalCorrect =
[
    22, 15, 17, 24, 16, 18, 12, 14, 17, 19,
    13, 20, 15, -1, 16, 20, 22, 14, 18, 17,
    21, 16, 9, 13, 15, 21, 19, 23, -1, 18,
    14, 12, 16, 20, 22, 24, 15, 13, 19, 17
];
var finalRng = new Random(2027);
var finalKeyA = Enumerable.Range(0, QuestionCount).Select(_ => "ABCDE"[finalRng.Next(5)]).ToArray();
var finalKeyB = new char[QuestionCount];
for (var i = 0; i < QuestionCount; i++)
    finalKeyB[(i + 3) % QuestionCount] = finalKeyA[i];

var finalLines = new List<string>
{
    Line("", "", 'A', finalKeyA.Select(c => (char?)c)),
    Line("", "", 'B', finalKeyB.Select(c => (char?)c))
};
for (var i = 0; i < names.Length; i++)
{
    if (finalCorrect[i] < 0) continue;                           // Final'e girmedi
    var booklet = i % 2 == 0 ? 'A' : 'B';
    var key = booklet == 'A' ? finalKeyA : finalKeyB;
    // Tam olarak finalCorrect[i] soru doğru; kalanların bir kısmı boş, diğerleri yanlış şık
    var correctSet = Enumerable.Range(0, QuestionCount).OrderBy(_ => finalRng.Next()).Take(finalCorrect[i]).ToHashSet();
    var answers = Enumerable.Range(0, QuestionCount).Select(q =>
    {
        if (correctSet.Contains(q)) return (char?)key[q];
        if (finalRng.Next(100) < 25) return null;               // boş cevap
        var wrong = "ABCDE".Where(c => c != key[q]).ToArray();
        return wrong[finalRng.Next(wrong.Length)];
    });
    finalLines.Add(Line((233011001 + i).ToString(), names[i], booklet, answers));
}
File.WriteAllText(Path.Combine(outDir, "optik-final-ornek.txt"), string.Join("\r\n", finalLines) + "\r\n", Encoding.GetEncoding(1254));

Console.WriteLine($"Üretildi: {outDir}");
