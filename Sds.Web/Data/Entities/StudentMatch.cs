namespace Sds.Web.Data.Entities;

public enum MatchMethod
{
    /// <summary>Optik numarası listedeki numarayla birebir aynı.</summary>
    Exact,
    /// <summary>Sistem önerdi (ilk/son hane farklı; Görev 34: ad soyad aynıysa okunamayan hane veya tek hane farkı). Onaylanmadan birleşmez.</summary>
    Suggested,
    /// <summary>Kullanıcı Adım 3'te elle eşleştirdi.</summary>
    Manual
}

/// <summary>Bir optik satırının sınıf listesindeki öğrenciyle eşleşmesi.</summary>
public class StudentMatch
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public int OptikRecordId { get; set; }
    public OptikRecord OptikRecord { get; set; } = null!;
    /// <summary>ClassListEntry'deki öğrenci numarası.</summary>
    public string StudentNumber { get; set; } = string.Empty;
    public MatchMethod Method { get; set; }
    /// <summary>Exact eşleşmeler ve kabul edilen öneriler onaylıdır.</summary>
    public bool Confirmed { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
