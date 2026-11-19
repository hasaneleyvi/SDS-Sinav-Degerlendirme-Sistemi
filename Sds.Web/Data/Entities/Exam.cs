namespace Sds.Web.Data.Entities;

/// <summary>
/// Değerlendirme bileşeni (Yönerge Bölüm 3): ara sınav, final, bütünleme, proje, ödev, uygulama, kısa sınav.
/// Veritabanında adıyla (string) saklanır; yeni değerler SONA eklenir (eski kayıtlar "Vize/Final/Butunleme" aynen kalır).
/// Bütünleme plana eklenmez: plan Final içeriyorsa Final'in yerine geçer.
/// </summary>
public enum ExamType
{
    /// <summary>Ara Sınav (eski adıyla Vize).</summary>
    Vize,
    Final,
    Butunleme,
    Proje,
    Odev,
    Uygulama,
    KisaSinav
}

public enum ExamFormat
{
    CoktanSecmeli,
    AcikUcLu,
    /// <summary>Karma (Görev 23-B): çoktan seçmeli (optik) bölüm + açık uçlu bölüm aynı sınavda. Kurallar: MixedExam.</summary>
    Karma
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
    /// <summary>Aynı bileşenden birden fazla varsa sıra no (Kısa Sınav 1, 2...). Eski sınavlar 1.</summary>
    public int Sequence { get; set; } = 1;
    public ExamFormat Format { get; set; }
    public ExamStatus Status { get; set; } = ExamStatus.Taslak;
    public int CurrentStep { get; set; } = 1;
    public decimal MaxScore { get; set; } = 100;
    /// <summary>
    /// Karma sınavda çoktan seçmeli bölümün puanı (örn. 60); açık uçlu bölüm = MaxScore − bu değer.
    /// Diğer sınav türlerinde null. Kural: MixedExam.
    /// </summary>
    public decimal? MultipleChoiceMaxScore { get; set; }
    public int BookletCount { get; set; } = 1;
    public int QuestionCount { get; set; }
    public bool DynamicScoring { get; set; } = true;
    public bool AllowMultipleCorrect { get; set; }
    /// <summary>Cevap anahtarı kaydedilmiş kitapçıklar, örn. "A,B".</summary>
    public string KeyBookletsSaved { get; set; } = string.Empty;
    /// <summary>İptal edilen soru varsa puanlama yöntemi.</summary>
    public CancelMethod CancelMethod { get; set; } = CancelMethod.FullPoints;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>
    /// İLK "Tamamlandı" zamanı (UTC; Görev 27). Sınav analiz raporunda "Ölçülmedi" satırları sadece bu anda var olan çıktılar
    /// içindir → sonradan eklenen çıktı/sürüm eski raporu değiştirmez (Kabul Kriteri 3). Görev 27'den önce tamamlanan sınavda boş.
    /// </summary>
    public DateTime? CompletedAt { get; set; }
    /// <summary>Proje notu yüklendiyse sınavın yüzdesi (örn. 80); proje yoksa null.</summary>
    public int? ExamWeightPercent { get; set; }
    /// <summary>Proje notu yüklendiyse projenin yüzdesi (örn. 20); proje yoksa null.</summary>
    public int? ProjectWeightPercent { get; set; }
    /// <summary>
    /// Optik dosyasını okuyan şablon SÜRÜMÜ (Görev 25-C). Yüklemede yazılır; şablon yeni sürüme geçerse sadece taslak sınavlar
    /// (açık dönemde) taşınır, tamamlanmış sınav ve kapalı dönem eski sürümde kalır. Optik yüklenmemişse null.
    /// </summary>
    public int? OptikFormSettingId { get; set; }
    public OptikFormSetting? OptikFormSetting { get; set; }
    /// <summary>Yüklenen optik dosyasının adı (düzenleme modunda Adım 1'de gösterilir).</summary>
    public string? OptikFileName { get; set; }
    /// <summary>Yüklenen sınıf listesi dosyalarının adları, örn. "liste1.xlsx, liste2.xlsx".</summary>
    public string? ClassListFileNames { get; set; }
    /// <summary>
    /// Görev 34: yüklenen (ilk) sınıf listesinin sayfa adı, örn. "Sayfa1". OBİS Excel aynı sayfa adıyla yazılır; boşsa "Notlar".
    /// </summary>
    public string? ClassListSheetName { get; set; }
    /// <summary>
    /// Görev 34: sınıf listesindeki tanınan başlıklar, dosyadaki sütun sırasıyla ve yazıldığı gibi (";" ile), örn. "OGRENCINO;ADSOYAD;SINAVNOTU".
    /// OBİS Excel bu sırayla yazılır; boşsa OGRENCINO, ADSOYAD, SINAVNOTU.
    /// </summary>
    public string? ClassListHeaders { get; set; }
}
