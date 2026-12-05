using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public record ExamInfo(int Id, int CourseId, ExamType ExamType, ExamFormat Format, ExamStatus Status, int CurrentStep)
{
    /// <summary>Aynı bileşenden birden fazla varsa sıra no (Kısa Sınav 2); eski sınavlar 1.</summary>
    public int Sequence { get; init; } = 1;
    public ExamSlot Slot => new(ExamType, Sequence);
    /// <summary>"Ara Sınav", "Kısa Sınav 1"...</summary>
    public string Name => ExamLabels.ExamName(ExamType, Sequence);
    /// <summary>Optik dosyasını okuyan şablon sürümü, örn. "Fakülte Formu (2026) (Sürüm 1)"; yüklenmemişse null (Görev 25-C).</summary>
    public string? OptikTemplateLabel { get; init; }
}

public enum CreateExamStatus
{
    Created,
    CourseNotFound,
    Forbidden,
    AlreadyExists,
    /// <summary>Ders kapalı dönemde; yeni sınav girilemez.</summary>
    TermClosed,
    /// <summary>Bu bileşen dersin değerlendirme planında yok (Bütünleme için: planda Final yok).</summary>
    NotInPlan
}

public record CreateExamResult(CreateExamStatus Status, ExamInfo? Exam);

public record ExamAccessResult(CourseAccessStatus Status, ExamInfo? Exam, CourseSummary? Course);

public enum DeleteExamStatus
{
    Deleted,
    NotFound,
    Forbidden,
    /// <summary>Ders kapalı dönemde; sınav silinemez.</summary>
    TermClosed,
    /// <summary>Girilen şifre, giriş yapmış kullanıcının şifresi değil.</summary>
    WrongPassword
}

public interface IExamService
{
    Task<List<ExamInfo>> GetExamsAsync(int courseId, int userId, UserRole role);
    /// <summary>
    /// Yeni sınav. Bileşen + sıra no dersin değerlendirme planında olmalıdır (Bütünleme: planda Final olmalı);
    /// aynı yerde ikinci sınav açılamaz.
    /// </summary>
    Task<CreateExamResult> CreateExamAsync(int courseId, ExamType examType, ExamFormat format, int userId, UserRole role, int sequence = 1);
    Task<ExamAccessResult> GetExamForUserAsync(int examId, int userId, UserRole role);
    /// <summary>
    /// Değişiklik yapan her servis bunu kullanır: görüntüleme yetkisine ek olarak ders aktif dönemde olmalıdır.
    /// Kapalı dönemde <see cref="CourseAccessStatus.TermClosed"/> döner (sunucu tarafı salt okunur kuralı).
    /// </summary>
    Task<ExamAccessResult> GetExamForEditAsync(int examId, int userId, UserRole role);
    /// <summary>Sihirbazda kalınan adımı (1-5) kaydeder; yetkisi yoksa false döner.</summary>
    Task<bool> SaveCurrentStepAsync(int examId, int step, int userId, UserRole role);

    /// <summary>
    /// Sınavı ve ona bağlı tüm kayıtları (dosyalar, anahtar, eşleşmeler, puanlar, ayarlamalar,
    /// çıktı-soru ilişkileri) siler. Önce yetki, sonra kullanıcının şifresi sunucuda doğrulanır.
    /// Dersin öğrenme çıktıları (ders seviyesinde) silinmez.
    /// </summary>
    Task<DeleteExamStatus> DeleteExamAsync(int examId, string password, int userId, UserRole role);
}
