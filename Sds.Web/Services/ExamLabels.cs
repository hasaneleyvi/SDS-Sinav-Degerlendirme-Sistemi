using System.Globalization;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

// Enum değerlerinin ekranda görünen Türkçe karşılıkları
public static class ExamLabels
{
    public static string ExamTypeName(ExamType type) => type switch
    {
        ExamType.Vize => "Ara Sınav",
        ExamType.Final => "Final",
        ExamType.Butunleme => "Bütünleme",
        ExamType.Proje => "Proje",
        ExamType.Odev => "Ödev",
        ExamType.Uygulama => "Uygulama",
        _ => "Kısa Sınav"
    };

    /// <summary>
    /// Sıra no gösterilir mi: Kısa Sınav ve Ödev her zaman numaralıdır (Kısa Sınav 1); diğer bileşenler
    /// sadece 2. ve sonraki satırda (Ara Sınav, Ara Sınav 2). Tek kural: plan, kartlar, sihirbaz ve kayıtlar aynı adı gösterir.
    /// </summary>
    public static bool ShowsSequence(ExamType type, int sequence) =>
        type is ExamType.KisaSinav or ExamType.Odev || sequence > 1;

    /// <summary>Bileşen + (gerekirse) sıra no: "Ara Sınav", "Kısa Sınav 1", "Proje".</summary>
    public static string ExamName(ExamType type, int sequence) =>
        ShowsSequence(type, sequence) ? $"{ExamTypeName(type)} {sequence}" : ExamTypeName(type);

    /// <summary>
    /// Dosya adında kullanılan bileşen anahtarı: ekrandaki bileşen adının Türkçe karaktersiz, boşluksuz hâli
    /// ("AraSinav", "Final", "Butunleme", "Proje", "Odev1", "KisaSinav1", "AraSinav2"). Görev 35: önceden enum adı
    /// kullanıldığı için Ara Sınav dosyaları "Vize" adıyla iniyordu.
    /// </summary>
    public static string FileKey(ExamType type, int sequence)
    {
        var name = type switch
        {
            ExamType.Vize => "AraSinav",
            ExamType.Butunleme => "Butunleme",
            ExamType.Odev => "Odev",
            ExamType.KisaSinav => "KisaSinav",
            _ => type.ToString()   // Final, Proje, Uygulama
        };
        return ShowsSequence(type, sequence) ? $"{name}{sequence}" : name;
    }

    public static string FormatName(ExamFormat format) => format switch
    {
        ExamFormat.CoktanSecmeli => "Çoktan Seçmeli",
        ExamFormat.Karma => "Karma (Çoktan Seçmeli + Açık Uçlu)",
        _ => "Açık Uçlu"
    };

    /// <summary>
    /// Raporda/matriste soru etiketi: çoktan seçmeli soru "7", açık uçlu soru "S26".
    /// openFrom: ilk açık uçlu soru no (açık uçlu sınavda 1, karmada N+1, çoktan seçmelide null).
    /// </summary>
    public static string QuestionLabel(int questionNo, int? openFrom) =>
        openFrom is int first && questionNo >= first ? $"S{questionNo}" : questionNo.ToString();

    public static string StatusName(ExamStatus status) =>
        status == ExamStatus.Taslak ? "Taslak" : "Tamamlandı";

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Puan gösterimi: tam sayıysa "4", değilse "3,85" (Türkçe ondalık virgül).</summary>
    public static string Points(decimal value) => value.ToString("0.##", Turkish);

    /// <summary>Boş olabilen puan (not geçmişi): null → "—" (yok / girmedi / boş hücre).</summary>
    public static string Points(decimal? value) => value is decimal v ? Points(v) : "—";

    /// <summary>Her zaman 2 ondalık: "81,60" (dönem ağırlıklı ortalaması).</summary>
    public static string TwoDecimals(decimal value) => value.ToString("0.00", Turkish);

    /// <summary>İptal sonrası dağıtılmış soru puanı: "4,1667" (4 ondalığa kadar).</summary>
    public static string PrecisePoints(decimal value) => value.ToString("0.####", Turkish);

    /// <summary>İşaretli puan (bonus için): "+5", "-2,5", "0".</summary>
    public static string SignedPoints(decimal value) => (value > 0 ? "+" : string.Empty) + Points(value);
}
