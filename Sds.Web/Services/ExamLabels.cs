using System.Globalization;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

// Enum değerlerinin ekranda görünen Türkçe karşılıkları
public static class ExamLabels
{
    public static string ExamTypeName(ExamType type) => type switch
    {
        ExamType.Vize => "Vize",
        ExamType.Final => "Final",
        _ => "Bütünleme"
    };

    public static string FormatName(ExamFormat format) =>
        format == ExamFormat.CoktanSecmeli ? "Çoktan Seçmeli" : "Açık Uçlu";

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
