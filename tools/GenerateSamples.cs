// Sahte örnek dosyaları üretir (Sds.Web/SampleFiles: Demo-Veri/, Ozel-Durumlar/, Yapay-Zeka/; Faz 4 klasör düzeni).
// Hoca/ (hocanın dosyaları) ve Bologna/ (elle yazılmış JSON) bu betikle ÜRETİLMEZ.
// Çalıştırma: dotnet run tools/GenerateSamples.cs
#:project ../Sds.Web/Sds.Web.csproj

using System.Text;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using Sds.Web.Data;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

var outDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Sds.Web", "SampleFiles"));
if (!Directory.Exists(outDir))
    outDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Sds.Web", "SampleFiles"));
Directory.CreateDirectory(outDir);
// Faz 4 (Not 25): demo veritabanının kaynağı (Demo-Veri) ve karşılığı olmayan özel durum örnekleri (Ozel-Durumlar)
var demoDir = Directory.CreateDirectory(Path.Combine(outDir, "Demo-Veri")).FullName;
var specialDir = Directory.CreateDirectory(Path.Combine(outDir, "Ozel-Durumlar")).FullName;

const int QuestionCount = 25;
var names = SeedData.StudentNames;
var rng = new Random(2026);

// A kitapçığı anahtarı; B kitapçığında A'daki i. soru ((i+2) % 25)+1. sıradadır
var keyA = Enumerable.Range(0, QuestionCount).Select(_ => "ABCDE"[rng.Next(5)]).ToArray();
var keyB = new char[QuestionCount];
for (var i = 0; i < QuestionCount; i++)
    keyB[(i + 3) % QuestionCount] = keyA[i];

// Faz 4 (Not 24): "Fakülte Formu (2026)" düzeni (hocanın gerçek çıktısıyla aynı; 1 tabanlı): Öğrenci No 1–9 · 19. konum "1"
// (anahtar satırında boş; okunmaz) · Kitapçık 21 · Ad Soyad 22–42 (21 karakter) · Cevaplar 43–67. Anahtar satırının numarası "000000000".
// Öğrenciler, kitapçıklar ve cevaplar eski "Standart Form" dosyalarıyla AYNI (sadece sütun konumları değişti).
const int AnswersIndex = 42;   // 0 tabanlı
string Line(string no, string name, char booklet, IEnumerable<char?> answers)
{
    var key = no.Length == 0;
    if (name.Length > 21)
        throw new InvalidOperationException($"Ad Soyad 21 karakteri geçemez: {name}");
    return (key ? "000000000" : no.PadRight(9)) + new string(' ', 9) + (key ? ' ' : '1') + ' ' + booklet
        + name.PadRight(21) + new string(answers.Select(a => a ?? ' ').ToArray());
}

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

File.WriteAllText(Path.Combine(demoDir, "optik-ornek.txt"), string.Join("\r\n", lines) + "\r\n", Encoding.GetEncoding(1254));

// Görev 25-A: optik-cift-isaret-ornek.txt = optik-ornek.txt + 4 çift işaret ('*') + 1 geçersiz karakter ('X').
// Değişen cevapların hepsi önceden DOĞRUYDU. Satır: lines indeksi (0, 1 = anahtar); soru q → satırdaki AnswersIndex + q - 1. karakter.
var doubleLines = lines.ToList();
void Mark(int line, int question, char mark)
{
    var chars = doubleLines[line].ToCharArray();
    chars[AnswersIndex + question - 1] = mark;
    doubleLines[line] = new string(chars);
}
Mark(4, 1, '*'); Mark(4, 2, '*');   // 233011003 Mehmet Çelik (A) S1, S2
Mark(5, 1, '*');                    // 233011004 Fatma Şahin (B) S1
Mark(6, 3, '*');                    // 233011005 Mustafa Öztürk (A) S3
Mark(7, 4, 'X');                    // 233011006 Zeynep Kaya (B) S4 — geçersiz
File.WriteAllText(Path.Combine(specialDir, "optik-cift-isaret-ornek.txt"), string.Join("\r\n", doubleLines) + "\r\n", Encoding.GetEncoding(1254));

void WriteList(string path, IEnumerable<(string No, string Name)> rows)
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
    wb.SaveAs(path);
}

// Faz 4 (Not 25): ikinci şube listesi (sinif-listesi-2.xlsx) kaldırıldı; birleştirme testi listeyi kendisi üretir (TestSamples)
WriteList(Path.Combine(demoDir, "sinif-listesi-ornek.xlsx"), names.Select((n, i) => ((233011001 + i).ToString(), n)));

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
    wb.SaveAs(Path.Combine(specialDir, "proje-notlari-ornek.xlsx"));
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
    wb.SaveAs(Path.Combine(specialDir, "klasik-notlar-ornek.xlsx"));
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
    wb.SaveAs(Path.Combine(specialDir, "karma-acik-uclu-ornek.xlsx"));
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
File.WriteAllText(Path.Combine(demoDir, "optik-final-ornek.txt"), string.Join("\r\n", finalLines) + "\r\n", Encoding.GetEncoding(1254));


// ---------------------------------------------------------------------------------------------------------------------
// Görev 26: yapay zekâ cevap anahtarı ayrıştırma örnekleri (SampleFiles/Yapay-Zeka): soru-kitapcigi-A.pdf ve soru-kitapcigi-A.docx.
// 25 soru × 5 seçenek × 4 puan; doğru cevaplar optik-ornek.txt A anahtarıyla AYNI (keyA). Kasıtlı durumlar:
//   S7  → sadece görsel (metin/seçenek/cevap görselde) → Okunamadı (doğrusu D)
//   S14 → "Cevap: D ya da C" → Düşük güven, öneri D (yanlış) → öğretim elemanı C yapar
//   Başlıkta öğretim elemanı adı + e-postası → kimliksizleştirmede maskelenir
// Yazım: PdfPig (PdfDocumentBuilder + Windows Arial TrueType, Türkçe karakter için) ve DocumentFormat.OpenXml.
// ---------------------------------------------------------------------------------------------------------------------
var aiDir = Path.Combine(outDir, "Yapay-Zeka");
Directory.CreateDirectory(aiDir);

const int ImageOnlyQuestion = 7;
const int AmbiguousQuestion = 14;
(string Text, string Correct, string[] Wrong)[] cloudQuestions =
[
    ("Bulut bilişimde sunucu, depolama ve ağ altyapısının hizmet olarak sunulduğu model hangisidir?", "IaaS", ["SaaS", "PaaS", "FaaS", "DaaS"]),
    ("Uygulama geliştiricilere çalışma ortamı ve araçlarını hizmet olarak sunan model hangisidir?", "PaaS", ["IaaS", "SaaS", "NaaS", "BaaS"]),
    ("Son kullanıcıya hazır yazılımın internet üzerinden sunulduğu model hangisidir?", "SaaS", ["IaaS", "PaaS", "CaaS", "HaaS"]),
    ("Kaynakların talebe göre otomatik olarak artırılıp azaltılmasına ne ad verilir?", "Esneklik (elasticity)", ["Sanallaştırma", "Yedeklilik", "Önbellekleme", "Dağıtık kilit"]),
    ("Ortak gereksinimleri olan birden fazla kurumun paylaştığı bulut dağıtım modeli hangisidir?", "Topluluk bulutu", ["Genel bulut", "Özel bulut", "Hibrit bulut", "Yerel sunucu"]),
    ("Fiziksel sunucu üzerinde birden çok sanal makine çalıştırmayı sağlayan yazılım hangisidir?", "Hipervizör", ["Derleyici", "Yük dengeleyici", "DNS sunucusu", "Güvenlik duvarı"]),
    ("(Görsel soru: metin ve seçenekler görselin içinde)", "-", ["-", "-", "-", "-"]),
    ("Konteyner teknolojilerinde, çok sayıda sunucudaki konteynerlerin ölçeklenebilir yönetimi için kullanılan açık kaynak araç hangisidir?", "Kubernetes", ["Apache", "MySQL", "Git", "Nginx"]),
    ("Kullanılan kaynak kadar ödeme yapılan fiyatlandırma modeline ne denir?", "Kullandıkça öde", ["Sabit lisans", "Ömür boyu lisans", "Ön ödemeli donanım", "Açık artırma"]),
    ("Sunucu yönetimi olmadan olay tetiklemeli fonksiyon çalıştırma yaklaşımı hangisidir?", "Sunucusuz (serverless)", ["Ana bilgisayar", "İstemci-sunucu", "Eşler arası", "Toplu işlem"]),
    ("Verinin birden fazla bölgede kopyalanmasının temel amacı nedir?", "Yüksek erişilebilirlik ve felaket kurtarma", ["Lisans maliyetini artırmak", "Ağ gecikmesini artırmak", "Şifrelemeyi kaldırmak", "Kullanıcı sayısını sınırlamak"]),
    ("Ölçeklenebilir bir uygulamada gelen trafiği birden çok sunucuya dağıtan bileşen hangisidir?", "Yük dengeleyici", ["Hipervizör", "Nesne deposu", "Anahtar yönetim servisi", "Sanal özel ağ"]),
    ("Dosyaların anahtar-nesne biçiminde saklandığı depolama türü hangisidir?", "Nesne depolama", ["Blok depolama", "Teyp yedekleme", "RAM disk", "Önbellek belleği"]),
    ("Bulut sağlayıcısı ile müşteri arasında hizmet düzeyini tanımlayan sözleşme hangisidir?", "SLA", ["API", "VPN", "CDN", "DNS"]),
    ("İçeriği kullanıcıya en yakın sunucudan dağıtan ağ hangisidir?", "CDN", ["LAN", "SAN", "VPN", "WAN"]),
    ("Paylaşılan sorumluluk modelinde müşterinin her zaman sorumlu olduğu konu hangisidir?", "Kendi verisi ve erişim yetkileri", ["Veri merkezinin fiziksel güvenliği", "Sunucu donanımı", "Soğutma sistemi", "Elektrik altyapısı"]),
    ("Uygulamanın küçük ve bağımsız servislere bölündüğü mimari hangisidir?", "Mikroservis", ["Monolitik", "Katmanlı istemci", "Ana bilgisayar", "Toplu işlem"]),
    ("Altyapının kod ile tanımlanması yaklaşımına ne ad verilir?", "Kod olarak altyapı (IaC)", ["Elle kurulum", "Donanım sanallaştırma", "Yazılım lisanslama", "Kapasite planlama"]),
    ("Docker görüntüsünden çalıştırılan yalıtılmış ortama ne denir?", "Konteyner", ["Hipervizör", "Sanal ağ", "Fiziksel sunucu", "Disk bölümü"]),
    ("Özel bulut ile genel bulutun birlikte kullanıldığı dağıtım modeli hangisidir?", "Hibrit bulut", ["Topluluk bulutu", "Yerel bulut", "Kapalı bulut", "Tek kiracılı bulut"]),
    ("Birden çok müşterinin aynı fiziksel altyapıyı yalıtılmış biçimde paylaşmasına ne denir?", "Çok kiracılık (multi-tenancy)", ["Tek kiracılık", "Ölçek küçültme", "Kümeleme", "Yük devri"]),
    ("Sanal makine yerine konteyner kullanmanın temel avantajı hangisidir?", "Daha hafif olması ve hızlı başlatılması", ["Ayrı işletim sistemi çekirdeği gerektirmesi", "Daha fazla bellek kullanması", "Donanıma doğrudan bağımlı olması", "Taşınamaz olması"]),
    ("Güvenli bir bulut uygulamasında kaynaklara erişimi kullanıcı ve rol bazında yöneten hizmet hangisidir?", "Kimlik ve erişim yönetimi (IAM)", ["İçerik dağıtım ağı", "Nesne depolama", "Yük dengeleyici", "Mesaj kuyruğu"]),
    ("Yatay ölçekleme (scale out) neyi ifade eder?", "Sisteme yeni sunucu eklenmesini", ["İşlemcinin yükseltilmesini", "Belleğin artırılmasını", "Diskin büyütülmesini", "Sunucunun kapatılmasını"]),
    ("Verinin hem aktarımda hem depolamada korunması için kullanılan yöntem hangisidir?", "Şifreleme", ["Sıkıştırma", "Önbellekleme", "Çoğaltma", "İndeksleme"]),
];

// Seçenekler: doğru cevap A anahtarındaki harfe, yanlışlar sırayla kalan harflere
string[] OptionsFor(int index)
{
    var (_, correct, wrong) = cloudQuestions[index];
    var options = new string[5];
    var position = "ABCDE".IndexOf(keyA[index]);
    var w = 0;
    for (var o = 0; o < 5; o++)
        options[o] = o == position ? correct : wrong[w++];
    return options;
}

string[] header =
[
    "T.C. SELÇUK ÜNİVERSİTESİ TEKNOLOJİ FAKÜLTESİ",
    "Bilgisayar Mühendisliği - 3301767 Bulut Bilişim - Ara Sınav (2026-2027 Güz)",
    "Kitapçık: A - Süre: 60 dakika - 25 soru, her soru 4 puan",
    "Öğretim Elemanı: Doç. Dr. Onur İNAN - E-posta: oinan@selcuk.edu.tr",
    "Öğrenci No: ..................   Ad Soyad: ..............................",
    "Öğretim elemanı nüshası: doğru cevaplar her sorunun altında yazılıdır."
];

// Bir sorunun satırları; görsel soruda sadece numara + puan (soru, seçenekler ve cevap görselin içinde)
List<string> QuestionLines(int index)
{
    var no = index + 1;
    if (no == ImageOnlyQuestion)
        return [$"{no}. (4 puan)"];
    var options = OptionsFor(index);
    var lines = new List<string> { $"{no}. {cloudQuestions[index].Text} (4 puan)" };
    lines.AddRange(options.Select((o, i) => $"{"ABCDE"[i]}) {o}"));
    lines.Add(no == AmbiguousQuestion ? "Cevap: D ya da C" : $"Cevap: {keyA[index]}");
    return lines;
}

// Görsel: basit bir mimari çizimi (kutular + çizgiler); içinde okunabilir metin yok
byte[] DiagramPng()
{
    const int width = 360, height = 140;
    var pixels = new byte[height, width];
    void Box(int x0, int y0, int x1, int y1)
    {
        for (var x = x0; x <= x1; x++) { pixels[y0, x] = 1; pixels[y1, x] = 1; pixels[y0 + 1, x] = 1; pixels[y1 - 1, x] = 1; }
        for (var y = y0; y <= y1; y++) { pixels[y, x0] = 1; pixels[y, x1] = 1; pixels[y, x0 + 1] = 1; pixels[y, x1 - 1] = 1; }
    }
    Box(10, 50, 80, 90); Box(140, 20, 220, 60); Box(140, 80, 220, 120); Box(280, 50, 350, 90);
    for (var x = 80; x < 140; x++) { pixels[60, x] = 1; pixels[100, x] = 1; }
    for (var x = 220; x < 280; x++) { pixels[45, x] = 1; pixels[95, x] = 1; }

    var raw = new MemoryStream();
    for (var y = 0; y < height; y++)
    {
        raw.WriteByte(0);
        for (var x = 0; x < width; x++)
        {
            var v = pixels[y, x] == 1 ? (byte)30 : (byte)250;
            raw.WriteByte(v); raw.WriteByte(v); raw.WriteByte(pixels[y, x] == 1 ? (byte)120 : (byte)250);
        }
    }
    var compressed = new MemoryStream();
    using (var z = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal, true))
        raw.WriteTo(z);

    var png = new MemoryStream();
    png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
    void BigEndian(uint value) => png.Write([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);
    void Chunk(string type, byte[] data)
    {
        BigEndian((uint)data.Length);
        var typed = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        png.Write(typed);
        var crc = 0xFFFFFFFFu;
        foreach (var b in typed)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        BigEndian(crc ^ 0xFFFFFFFFu);
    }
    Chunk("IHDR", [0, 0, width >> 8, width & 255, 0, 0, height >> 8, height & 255, 8, 2, 0, 0, 0]);
    Chunk("IDAT", compressed.ToArray());
    Chunk("IEND", []);
    return png.ToArray();
}
var diagram = DiagramPng();

// ----- PDF -----
{
    var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
    var font = builder.AddTrueTypeFont(File.ReadAllBytes(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf")));
    var page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
    double y = 800;
    void Write(string text, double size = 10, double indent = 0)
    {
        // Uzun satır 95 karakterde kelime sınırından bölünür
        var remaining = text;
        while (remaining.Length > 0)
        {
            var cut = remaining.Length <= 95 ? remaining.Length : remaining.LastIndexOf(' ', 95);
            if (cut <= 0) cut = Math.Min(95, remaining.Length);
            if (y < 50) { page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4); y = 800; }
            page.AddText(remaining[..cut].Trim(), size, new UglyToad.PdfPig.Core.PdfPoint(50 + indent, y), font);
            y -= size + 5;
            remaining = remaining[cut..].Trim();
        }
    }
    foreach (var line in header)
        Write(line);
    y -= 8;
    for (var i = 0; i < QuestionCount; i++)
    {
        if (y < 150) { page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4); y = 800; }
        var questionLines = QuestionLines(i);
        Write(questionLines[0]);
        foreach (var line in questionLines.Skip(1))
            Write(line, 10, 14);
        if (i + 1 == ImageOnlyQuestion)
        {
            page.AddPng(new MemoryStream(diagram), new UglyToad.PdfPig.Core.PdfRectangle(64, y - 100, 64 + 257, y));
            y -= 112;
        }
        y -= 6;
    }
    File.WriteAllBytes(Path.Combine(aiDir, "soru-kitapcigi-A.pdf"), builder.Build());
}

// ----- DOCX -----
{
    using var memory = new MemoryStream();
    using (var document = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Create(memory, DocumentFormat.OpenXml.WordprocessingDocumentType.Document))
    {
        var main = document.AddMainDocumentPart();
        var body = new DocumentFormat.OpenXml.Wordprocessing.Body();
        main.Document = new DocumentFormat.OpenXml.Wordprocessing.Document(body);
        void Paragraph(string text, bool bold = false)
        {
            var run = new DocumentFormat.OpenXml.Wordprocessing.Run(new DocumentFormat.OpenXml.Wordprocessing.Text(text) { Space = DocumentFormat.OpenXml.SpaceProcessingModeValues.Preserve });
            if (bold) run.PrependChild(new DocumentFormat.OpenXml.Wordprocessing.RunProperties(new DocumentFormat.OpenXml.Wordprocessing.Bold()));
            body.AppendChild(new DocumentFormat.OpenXml.Wordprocessing.Paragraph(run));
        }
        void Image()
        {
            var imagePart = main.AddImagePart(DocumentFormat.OpenXml.Packaging.ImagePartType.Png);
            imagePart.FeedData(new MemoryStream(diagram));
            var relationshipId = main.GetIdOfPart(imagePart);
            const long cx = 360L * 9525 * 3 / 2, cy = 140L * 9525 * 3 / 2;     // piksel → EMU (×1,5)
            var drawing = new DocumentFormat.OpenXml.Wordprocessing.Drawing(
                new DocumentFormat.OpenXml.Drawing.Wordprocessing.Inline(
                    new DocumentFormat.OpenXml.Drawing.Wordprocessing.Extent { Cx = cx, Cy = cy },
                    new DocumentFormat.OpenXml.Drawing.Wordprocessing.DocProperties { Id = 1U, Name = "Soru 7 sekli" },
                    new DocumentFormat.OpenXml.Drawing.Graphic(
                        new DocumentFormat.OpenXml.Drawing.GraphicData(
                            new DocumentFormat.OpenXml.Drawing.Pictures.Picture(
                                new DocumentFormat.OpenXml.Drawing.Pictures.NonVisualPictureProperties(
                                    new DocumentFormat.OpenXml.Drawing.Pictures.NonVisualDrawingProperties { Id = 0U, Name = "sekil.png" },
                                    new DocumentFormat.OpenXml.Drawing.Pictures.NonVisualPictureDrawingProperties()),
                                new DocumentFormat.OpenXml.Drawing.Pictures.BlipFill(
                                    new DocumentFormat.OpenXml.Drawing.Blip { Embed = relationshipId },
                                    new DocumentFormat.OpenXml.Drawing.Stretch(new DocumentFormat.OpenXml.Drawing.FillRectangle())),
                                new DocumentFormat.OpenXml.Drawing.Pictures.ShapeProperties(
                                    new DocumentFormat.OpenXml.Drawing.Transform2D(
                                        new DocumentFormat.OpenXml.Drawing.Offset { X = 0L, Y = 0L },
                                        new DocumentFormat.OpenXml.Drawing.Extents { Cx = cx, Cy = cy }),
                                    new DocumentFormat.OpenXml.Drawing.PresetGeometry(new DocumentFormat.OpenXml.Drawing.AdjustValueList()) { Preset = DocumentFormat.OpenXml.Drawing.ShapeTypeValues.Rectangle })))
                        { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }))
                { DistanceFromTop = 0U, DistanceFromBottom = 0U, DistanceFromLeft = 0U, DistanceFromRight = 0U });
            body.AppendChild(new DocumentFormat.OpenXml.Wordprocessing.Paragraph(new DocumentFormat.OpenXml.Wordprocessing.Run(drawing)));
        }

        for (var h = 0; h < header.Length; h++)
            Paragraph(header[h], bold: h < 2);
        Paragraph(string.Empty);
        for (var i = 0; i < QuestionCount; i++)
        {
            var questionLines = QuestionLines(i);
            Paragraph(questionLines[0], bold: true);
            if (i + 1 == ImageOnlyQuestion)
                Image();
            foreach (var line in questionLines.Skip(1))
                Paragraph(line);
            Paragraph(string.Empty);
        }
        main.Document.Save();
    }
    File.WriteAllBytes(Path.Combine(aiDir, "soru-kitapcigi-A.docx"), memory.ToArray());
}
// ---------------------------------------------------------------------------------------------------------------------
// Görev 43-A (madde 9): üç kitapçık (A, B, C) — hem soru sırası hem ŞIK sırası karışık (SampleFiles/Ozel-Durumlar/Uc-Kitapcik).
// Kaynak: optik-ornek.txt'nin AYNI öğrencileri ve AYNI cevapları (A sırasına çevrilip yeniden kodlanır) → her öğrencinin doğru/yanlış/boş
// durumu aynı → puanlar aynı (Ahmet 72, Ayşe 52, ortalama 62,74). Öğrencinin kitapçığı: satır sırasıyla A, B, C, A, B, C…
//   B: A'daki i. soru B'de ((i+3) mod 25)+1. sırada; şık kaydırması rB = (2i+1) mod 5
//   C: A'daki i. soru C'de ((7i+4) mod 25)+1. sırada; şık kaydırması rC = (3i+2) mod 5
//   Kaydırma r: kitapçıktaki o. şık = A'daki ((o+r) mod 5). şık → şık eşlemesi "ABCDE"[(o+r) mod 5] (o = 0..4); r = 0 → aynı.
// Soru dosyaları (uc-kitapcik-soru-A/B/C.docx): aynı 25 soru metni, kitapçığın soru ve şık sırasıyla, "Cevap: X" (öğretim elemanı nüshası).
// Yapay zekâ (Demo) bu dosyalardan soru + şık eşleştirmesini önerir; doğru eşleştirmeyle şık analizi optik-ornek.txt ile AYNI.
// ---------------------------------------------------------------------------------------------------------------------
{
    var threeDir = Directory.CreateDirectory(Path.Combine(specialDir, "Uc-Kitapcik")).FullName;
    int PositionB(int i) => (i + 3) % QuestionCount;
    int PositionC(int i) => (7 * i + 4) % QuestionCount;
    int ShiftB(int i) => (2 * i + 1) % 5;
    int ShiftC(int i) => (3 * i + 2) % 5;
    // A harfi → kitapçık harfi (kaydırma r): o = (a − r) mod 5; şık harfi değilse (boş, *, ?) aynı
    char FromA(char mark, int shift) => "ABCDE".IndexOf(mark) is var a and >= 0 ? "ABCDE"[(a - shift + 5) % 5] : mark;

    (Func<int, int> Position, Func<int, int> Shift) Layout(char booklet) => booklet switch
    {
        'B' => (PositionB, ShiftB),
        'C' => (PositionC, ShiftC),
        _ => (i => i, _ => 0)
    };

    // A sırasındaki 25 karakteri kitapçığa göre yeniden kodlar
    char?[] Encode(char booklet, IReadOnlyList<char> aOrder)
    {
        var (position, shift) = Layout(booklet);
        var result = new char?[QuestionCount];
        for (var i = 0; i < QuestionCount; i++)
            result[position(i)] = aOrder[i] == ' ' ? null : FromA(aOrder[i], shift(i));
        return result;
    }

    var threeLines = new List<string>
    {
        Line("", "", 'A', keyA.Select(c => (char?)c)),
        Line("", "", 'B', Encode('B', keyA)),
        Line("", "", 'C', Encode('C', keyA))
    };
    var studentLines = lines.Skip(2).ToList();
    for (var k = 0; k < studentLines.Count; k++)
    {
        var source = studentLines[k];
        var no = source[..9].Trim();
        var name = source.Substring(21, 21).TrimEnd();
        var sourceBooklet = source[20];
        var answers = source[AnswersIndex..].PadRight(QuestionCount);
        // optik-ornek.txt'deki cevapları A sırasına çevir (B'de A'daki i. soru (i+3). sırada, şıklar aynı)
        var aOrder = Enumerable.Range(0, QuestionCount).Select(i => sourceBooklet == 'B' ? answers[PositionB(i)] : answers[i]).ToArray();
        var booklet = "ABC"[k % 3];
        threeLines.Add(Line(no, name, booklet, Encode(booklet, aOrder)));
    }
    File.WriteAllText(Path.Combine(threeDir, "optik-uc-kitapcik-sik-karisik.txt"), string.Join("\r\n", threeLines) + "\r\n", Encoding.GetEncoding(1254));

    // S7 kaynak listede sadece görsel (seçenekler "-"); burada metinli soru (doğru cevap yine keyA[6])
    (string Text, string[] Options) QuestionFor(int i)
    {
        if (i + 1 != ImageOnlyQuestion)
            return (cloudQuestions[i].Text, OptionsFor(i));
        var options = new string[5];
        var position = "ABCDE".IndexOf(keyA[i]);
        string[] wrong = ["Nesne depolama", "Mesaj kuyruğu", "İçerik dağıtım ağı", "Kimlik doğrulama"];
        for (int o = 0, w = 0; o < 5; o++)
            options[o] = o == position ? "Yük dengeleyici" : wrong[w++];
        return ("İstemci isteklerini birden çok sunucuya dağıtan bulut bileşeni hangisidir?", options);
    }

    // Soru dosyaları (.docx): kitapçık sırasıyla sorular, şıklar kaydırılmış, doğru cevap kitapçığın harfiyle
    foreach (var booklet in "ABC")
    {
        var (position, shift) = Layout(booklet);
        var order = new int[QuestionCount];                       // kitapçık sırası → A soru indeksi
        for (var i = 0; i < QuestionCount; i++)
            order[position(i)] = i;
        using var memory = new MemoryStream();
        using (var document = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Create(memory, DocumentFormat.OpenXml.WordprocessingDocumentType.Document))
        {
            var main = document.AddMainDocumentPart();
            var body = new DocumentFormat.OpenXml.Wordprocessing.Body();
            main.Document = new DocumentFormat.OpenXml.Wordprocessing.Document(body);
            void Paragraph(string text, bool bold = false)
            {
                var run = new DocumentFormat.OpenXml.Wordprocessing.Run(new DocumentFormat.OpenXml.Wordprocessing.Text(text) { Space = DocumentFormat.OpenXml.SpaceProcessingModeValues.Preserve });
                if (bold) run.PrependChild(new DocumentFormat.OpenXml.Wordprocessing.RunProperties(new DocumentFormat.OpenXml.Wordprocessing.Bold()));
                body.AppendChild(new DocumentFormat.OpenXml.Wordprocessing.Paragraph(run));
            }
            Paragraph("T.C. SELÇUK ÜNİVERSİTESİ TEKNOLOJİ FAKÜLTESİ", bold: true);
            Paragraph("Bilgisayar Mühendisliği - 3301767 Bulut Bilişim - Ara Sınav", bold: true);
            Paragraph($"Kitapçık: {booklet} - 25 soru, her soru 4 puan (soru ve şık sırası kitapçığa göre değişir)");
            Paragraph("Öğretim elemanı nüshası: doğru cevaplar her sorunun altında yazılıdır.");
            Paragraph(string.Empty);
            for (var p = 0; p < QuestionCount; p++)
            {
                var i = order[p];
                var (questionText, aOptions) = QuestionFor(i);
                Paragraph($"{p + 1}. {questionText} (4 puan)", bold: true);
                for (var o = 0; o < 5; o++)
                    Paragraph($"{"ABCDE"[o]}) {aOptions[(o + shift(i)) % 5]}");
                Paragraph($"Cevap: {FromA(keyA[i], shift(i))}");
                Paragraph(string.Empty);
            }
            main.Document.Save();
        }
        File.WriteAllBytes(Path.Combine(threeDir, $"uc-kitapcik-soru-{booklet}.docx"), memory.ToArray());
    }
}

Console.WriteLine($"Üretildi: {outDir}");
