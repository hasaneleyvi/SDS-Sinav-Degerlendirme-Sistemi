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
}
