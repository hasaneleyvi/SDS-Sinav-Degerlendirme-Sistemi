using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Örnek kâğıt grubunun "orta" tanımı: ortalamaya mı medyana mı en yakın (BELİRSİZ — hocaya sorulacak).</summary>
public enum SampleCenter { Mean, Median }

/// <summary>Örnek kâğıt grubu: en yüksek N, ortaya en yakın N, en düşük N.</summary>
public enum SampleGroup { High, Middle, Low }

/// <summary>Seçilen bir kâğıt: sıra no ("Öğrenci 4"), grubu ve puan satırı.</summary>
public record SamplePaperPick(int Index, SampleGroup Group, ScoreRow Row)
{
    public string Title => $"Öğrenci {Index}";
    public string Level => SamplePapers.LevelName(Group);
    public string MaskedNumber => SamplePapers.Mask(Row.StudentNumber);
}

/// <summary>Örnek kâğıt seçimi sonucu (ekran ve rapor aynı nesneyi kullanır).</summary>
public record SamplePaperSelection(int PerGroup, int Attended, SampleCenter Center, decimal CenterValue, IReadOnlyList<SamplePaperPick> Picks)
{
    public IReadOnlyList<SamplePaperPick> Group(SampleGroup group) => Picks.Where(p => p.Group == group).ToList();

    /// <summary>Giren sayısı 3N'den az: gruplar küçültüldü (her öğrenci tek grupta).</summary>
    public bool Reduced => Attended < 3 * PerGroup;

    /// <summary>Ekranda ve raporda gösterilen durum notu (sadece gruplar küçültüldüyse).</summary>
    public string? Note => !Reduced ? null :
        Attended == 0 ? "Sınava giren öğrenci yok." :
        $"Sınava giren {Attended} öğrenci, {PerGroup} × 3 = {3 * PerGroup} kâğıttan az: gruplar çakışmasın diye (her öğrenci tek grupta) " +
        $"{SamplePapers.GroupHeading(SampleGroup.High, Group(SampleGroup.High).Count, Center)} · " +
        $"{SamplePapers.GroupHeading(SampleGroup.Middle, Group(SampleGroup.Middle).Count, Center)} · " +
        $"{SamplePapers.GroupHeading(SampleGroup.Low, Group(SampleGroup.Low).Count, Center)} kâğıt gösterildi.";

    public string Rule => SamplePapers.RuleText(Center);
}

/// <summary>
/// Örnek kâğıt seçimi — TEK yer (Görev 29, Görev 32; Yönerge §5 öğrenci bazlı: yüksek / orta / düşük başarıyı temsil eden kâğıtlar).
/// Danışman (18-11): kâğıt sayısını hoca seçer (1, 3, 5, 10). Seçim: sınava giren ve puanı olan öğrenciler son puana (Adım 4) göre;
/// önce en yüksek N, sonra kalanlardan en düşük N, sonra kalanlardan ortaya (<see cref="Center"/>) en yakın N. Eşitlikte küçük numara.
/// Giren sayısı 3N'den azsa gruplar çakışmaz: her gruba ⌊giren / 3⌋, artan 1–2 öğrenci önce yükseğe sonra düşüğe.
/// </summary>
public static class SamplePapers
{
    /// <summary>
    /// BELİRSİZ (hocaya sorulacak): "orta" grup ortalamaya mı medyana mı en yakın? Danışmanın sözü "ortalama"; değiştirmek için
    /// sadece bu satır değişir (Görev 29'da medyandı).
    /// </summary>
    public const SampleCenter Center = SampleCenter.Mean;

    /// <summary>Hocanın seçebileceği "her gruptan kâğıt sayısı" (Görev 41-A, BMU Son Kontroller madde 6: 1–5).</summary>
    public static IReadOnlyList<int> PerGroupOptions { get; } = [1, 2, 3, 4, 5];

    /// <summary>Analiz sayfasındaki varsayılan seçim (Görev 41-A: 1).</summary>
    public const int DefaultPerGroup = 1;

    /// <summary>
    /// Adreste kâğıt sayısı yoksa (Görev 29'un eski adresi <c>/rapor/ornek-kagitlar/…?sinav=</c>): her gruptan 1 kâğıt (eski rapor aynı kalır).
    /// Analiz sayfasındaki menü her zaman seçili sayıyı (<c>adet=</c>) gönderir.
    /// </summary>
    public const int LegacyPerGroup = 1;


    /// <summary>Değer 1–5 aralığına çekilir (Görev 41-A; adresteki adet=10 → 5, adet=0 → 1).</summary>
    public static int Normalize(int? perGroup) =>
        perGroup is int n ? Math.Clamp(n, PerGroupOptions[0], PerGroupOptions[^1]) : LegacyPerGroup;

    public static IReadOnlyList<string> Levels { get; } = ["Yüksek başarı", "Orta başarı", "Düşük başarı"];

    public static string LevelName(SampleGroup group) => Levels[(int)group];

    public static string CenterName(SampleCenter center) => center == SampleCenter.Mean ? "ortalama" : "medyan";

    /// <summary>"En yüksek 3", "Ortalamaya en yakın 3", "En düşük 3".</summary>
    public static string GroupHeading(SampleGroup group, int count, SampleCenter center = Center) => group switch
    {
        SampleGroup.High => $"En yüksek {count}",
        SampleGroup.Middle => $"{(center == SampleCenter.Mean ? "Ortalamaya" : "Medyana")} en yakın {count}",
        _ => $"En düşük {count}"
    };

    public static string RuleText(SampleCenter center = Center) =>
        "Seçim kuralı: sınava giren öğrenciler son puana (Adım 4) göre sıralanır. Önce en yüksek N, sonra kalanlardan en düşük N, " +
        $"sonra kalanlardan puanı sınıf {CenterName(center)}sına en yakın N öğrenci seçilir (her öğrenci tek grupta). Eşitlikte öğrenci " +
        "numarası küçük olan önce gelir. Giren sayısı 3N'den azsa gruplar küçültülür. Toplu raporda öğrenci kimlikleri gizlenir " +
        "(Öğrenci 1, 2, …; numara maskeli).";

    /// <summary>Sınıf istatistiğinden "orta" değeri (ortalama veya medyan, <see cref="Center"/>).</summary>
    public static decimal CenterValue(ScoreStatistics statistics, SampleCenter center = Center) =>
        center == SampleCenter.Mean ? statistics.Mean : statistics.Median;

    /// <summary>Grup başına kâğıt sayıları (yüksek, orta, düşük); giren &lt; 3N ise çakışmasın diye küçültülür.</summary>
    public static (int High, int Middle, int Low) GroupSizes(int attended, int perGroup)
    {
        if (attended >= 3 * perGroup)
            return (perGroup, perGroup, perGroup);
        var each = attended / 3;
        var rest = attended % 3;
        return (each + (rest >= 1 ? 1 : 0), each, each + (rest >= 2 ? 1 : 0));
    }

    /// <summary>
    /// Seçim: önce en yüksek N (puan azalan), sonra kalanlardan en düşük N (puan artan; en düşük önce), sonra kalanlardan
    /// ortaya en yakın N (yakınlık sırası). Numaralandırma: yüksek → orta → düşük (Öğrenci 1, 2, …).
    /// </summary>
    public static SamplePaperSelection Select(IEnumerable<ScoreRow> rows, decimal centerValue, int perGroup, SampleCenter center = Center)
    {
        perGroup = Math.Max(1, perGroup);
        var attended = rows.Where(r => r.Attended && r.DisplayScore is not null).ToList();
        var (highCount, middleCount, lowCount) = GroupSizes(attended.Count, perGroup);

        var high = attended.OrderByDescending(r => r.DisplayScore).ThenBy(r => r.StudentNumber, StringComparer.Ordinal).Take(highCount).ToList();
        var rest = attended.Except(high).ToList();
        var low = rest.OrderBy(r => r.DisplayScore).ThenBy(r => r.StudentNumber, StringComparer.Ordinal).Take(lowCount).ToList();
        rest = rest.Except(low).ToList();
        var middle = rest.OrderBy(r => Math.Abs(r.DisplayScore!.Value - centerValue)).ThenBy(r => r.StudentNumber, StringComparer.Ordinal)
            .Take(middleCount).ToList();

        var picks = new List<SamplePaperPick>();
        foreach (var (group, list) in new[] { (SampleGroup.High, high), (SampleGroup.Middle, middle), (SampleGroup.Low, low) })
            foreach (var row in list)
                picks.Add(new SamplePaperPick(picks.Count + 1, group, row));
        return new SamplePaperSelection(perGroup, attended.Count, center, centerValue, picks);
    }

    /// <summary>Sınıf istatistiğiyle seçim (orta = <see cref="Center"/>).</summary>
    public static SamplePaperSelection Select(IEnumerable<ScoreRow> rows, ScoreStatistics statistics, int perGroup) =>
        Select(rows, CenterValue(statistics), perGroup);

    /// <summary>Görev 29 uyumluluğu: her gruptan 1 kâğıt, orta = verilen değere en yakın (yüksek, orta, düşük).</summary>
    public static List<(string Level, ScoreRow Row)> Pick(IEnumerable<ScoreRow> rows, decimal center) =>
        Select(rows, center, 1).Picks.Select(p => (p.Level, p.Row)).ToList();

    /// <summary>"233011001" → "233******" (ilk 3 hane görünür).</summary>
    public static string Mask(string studentNumber) =>
        studentNumber.Length <= 3 ? new string('*', studentNumber.Length) : studentNumber[..3] + new string('*', studentNumber.Length - 3);

}

/// <summary>Ekran ve rapor için örnek kâğıt sonucu (yetki ve tamamlanma kontrolü rapor servisinde).</summary>
public class SamplePaperResult
{
    public ExamReportStatus Status { get; init; }
    public ExamReport? Report { get; init; }
    public SamplePaperSelection? Selection { get; init; }
    public bool Ok => Status == ExamReportStatus.Ok;
}

/// <summary>
/// Örnek kâğıtlar (Görev 32): analiz sayfası ve "Rapor İndir → Örnek Kâğıtlar" AYNI seçimi buradan alır. Hesap yok: puanlar
/// <see cref="IScoringService"/> (Adım 4), ortalama/medyan <see cref="IExamReportService"/> (Sınav Başarı Analiz Raporu).
/// </summary>
public class SamplePaperService(IExamReportService reports, IScoringService scoring)
{
    public async Task<SamplePaperResult> GetAsync(int examId, int perGroup, int userId, UserRole role, int? outcomeThresholdPercent = null)
    {
        var report = await reports.GetReportAsync(examId, userId, role, outcomeThresholdPercent);
        if (!report.Ok)
            return new SamplePaperResult { Status = report.Status };
        var scores = await scoring.GetScoresAsync(examId, userId, role);
        return new SamplePaperResult
        {
            Status = ExamReportStatus.Ok,
            Report = report,
            Selection = SamplePapers.Select(scores.Rows, report.Statistics, perGroup)
        };
    }
}
