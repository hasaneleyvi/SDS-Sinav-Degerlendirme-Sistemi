namespace Sds.Web.Data.Entities;

public enum ExamType
{
    Vize,
    Final,
    Butunleme
}

public enum ExamFormat
{
    CoktanSecmeli,
    AcikUcLu
}

public enum ExamStatus
{
    Taslak,
    Tamamlandi
}

/// <summary>İptal edilen soruların puanının nasıl verileceği (sınav seviyesi).</summary>
public enum CancelMethod
{
    /// <summary>Herkese tam puan: iptal sorusu sınava giren herkese doğru sayılır.</summary>
    FullPoints,
    /// <summary>Puanı diğer sorulara dağıt: iptal sorusu çıkar, maksimum puan aynı kalır.</summary>
    Redistribute
}

public class Exam
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public ExamType ExamType { get; set; }
    public ExamFormat Format { get; set; }
    public ExamStatus Status { get; set; } = ExamStatus.Taslak;
    public int CurrentStep { get; set; } = 1;
    public decimal MaxScore { get; set; } = 100;
    public int BookletCount { get; set; } = 1;
    public int QuestionCount { get; set; }
    public bool DynamicScoring { get; set; } = true;
    public bool AllowMultipleCorrect { get; set; }
    /// <summary>Cevap anahtarı kaydedilmiş kitapçıklar, örn. "A,B".</summary>
    public string KeyBookletsSaved { get; set; } = string.Empty;
    /// <summary>İptal edilen soru varsa puanlama yöntemi.</summary>
    public CancelMethod CancelMethod { get; set; } = CancelMethod.FullPoints;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Proje notu yüklendiyse sınavın yüzdesi (örn. 80); proje yoksa null.</summary>
    public int? ExamWeightPercent { get; set; }
    /// <summary>Proje notu yüklendiyse projenin yüzdesi (örn. 20); proje yoksa null.</summary>
    public int? ProjectWeightPercent { get; set; }
    /// <summary>Yüklenen optik dosyasının adı (düzenleme modunda Adım 1'de gösterilir).</summary>
    public string? OptikFileName { get; set; }
    /// <summary>Yüklenen sınıf listesi dosyalarının adları, örn. "liste1.xlsx, liste2.xlsx".</summary>
    public string? ClassListFileNames { get; set; }
}
