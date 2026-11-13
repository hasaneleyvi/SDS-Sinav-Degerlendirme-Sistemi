using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Açık uçlu sınavın bir sorusu: numara (S1…) ve maksimum puanı.</summary>
public record OpenQuestionInfo(int QuestionNo, decimal MaxPoints);

/// <summary>Sihirbazın açık uçlu adımlarının durumu (hangi adım hazır).</summary>
public class OpenEndedState
{
    public ExamFileStatus Status { get; init; }
    /// <summary>Sınıf listesindeki öğrenci sayısı (Adım 1 hazır: &gt; 0).</summary>
    public int StudentCount { get; init; }
    public decimal MaxScore { get; init; } = 100;
    /// <summary>Karma sınav: açık uçlu sorular ÇS bölümünden sonra gelir.</summary>
    public bool Mixed { get; init; }
    /// <summary>Karma: ÇS bölüm puanı (cevap anahtarı ayarından); açık uçlu toplam = MaxScore − bu.</summary>
    public decimal MultipleChoiceMaxScore { get; init; }
    /// <summary>İlk açık uçlu sorudan önceki numara (karmada ÇS soru sayısı N; açık uçluda 0).</summary>
    public int NumberOffset { get; init; }
    public List<OpenQuestionInfo> Questions { get; init; } = [];
    /// <summary>Soru ayarları kaydedilmiş mi (Adım 2 hazır).</summary>
    public bool QuestionsSaved { get; init; }
    /// <summary>Notlar kaydedilmiş mi (Adım 3 hazır).</summary>
    public bool HasScores { get; init; }
    /// <summary>Yüklenen sınıf listelerinin adları (eski kayıtlarda null).</summary>
    public string? ClassListFileNames { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>
/// Bir öğrencinin not girişi satırı. Points[i] = S(i+1) puanı; boş hücre null (toplamda 0).
/// Absent (Girmedi) işaretliyse veya tüm hücreler boşsa öğrenci sınava girmemiş sayılır.
/// </summary>
public record GradeInput(string StudentNumber, bool Absent, decimal?[] Points)
{
    public bool IsAbsent => Absent || Points.All(p => p is null);
}

/// <summary>Not girişi ekranı: sorular ve sınıf listesindeki sırayla öğrenciler.</summary>
public class GradeEntryState
{
    public ExamFileStatus Status { get; init; }
    public List<OpenQuestionInfo> Questions { get; init; } = [];
    /// <summary>Sınıf listesi sırasıyla (öğrenci no → ad soyad).</summary>
    public List<(string StudentNumber, string FullName)> Students { get; init; } = [];
    /// <summary>Kayıtlı notlar (öğrenci no → satır). Henüz kayıt yoksa boş.</summary>
    public Dictionary<string, GradeInput> Saved { get; init; } = [];
    /// <summary>Karma: "Girmedi" sütunu yok; boş satır = açık uçlu puanı yok (katılım optikten de gelir).</summary>
    public bool Mixed { get; init; }
    public bool HasScores { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>Sınır dışı hücre: soru puanından büyük veya negatif değer.</summary>
public record OutOfRangeCell(int RowNumber, string StudentNumber, int QuestionNo, decimal Value, decimal MaxPoints);

/// <summary>
/// Excel'den yüklenen notlar. Kaydedilmez; ekrandaki tabloya doldurulur, kullanıcı "Kaydet"e basar.
/// </summary>
public class GradeImportResult
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    public List<string> Warnings { get; init; } = [];
    /// <summary>Sınıf listesiyle eşleşen satırlar (sınır dışı değerler dahil, ekranda kırmızı görünür).</summary>
    public List<GradeInput> Rows { get; init; } = [];
    /// <summary>Numarası sınıf listesinde olmayan satırlar (alınmadı).</summary>
    public List<QuestionScoreListEntry> Unmatched { get; init; } = [];
    public List<OutOfRangeCell> OutOfRange { get; init; } = [];
    /// <summary>Sınıf listesinde olup dosyada olmayan öğrenciler (ekrandaki değerleri değişmez).</summary>
    public List<string> MissingStudents { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

public class OpenEndedResult
{
    public ExamFileStatus Status { get; init; }
    public List<string> Errors { get; init; } = [];
    /// <summary>Not kaydında: sınava giren öğrenci sayısı.</summary>
    public int AttendedCount { get; init; }
    public int AbsentCount { get; init; }
    public bool Ok => Status == ExamFileStatus.Ok;
}

/// <summary>
/// Açık uçlu (klasik) sınav: Adım 1 sınıf listesi, Adım 2 soru ayarları, Adım 3 not girişi.
/// Notlar kaydedilince ExamScore da yazılır; böylece Adım 4 (bonus, proje, istatistik, OBİS Excel)
/// çoktan seçmeli sınavla aynı kodu kullanır. Her işlemde sunucuda ders eğitmeni kontrolü yapılır.
/// </summary>
public interface IOpenEndedExamService
{
    Task<OpenEndedState> GetStateAsync(int examId, int userId, UserRole role);

    /// <summary>Sınıf listelerini (bir veya daha fazla .xlsx) kaydeder; öncekinin yerine geçer.</summary>
    Task<ExamFileUploadResult> UploadClassListAsync(int examId, IReadOnlyList<ExamUploadFile> classLists, int userId, UserRole role);

    /// <summary>Soru sayısı = points.Count. Puanların toplamı maxScore olmalı.</summary>
    Task<OpenEndedResult> SaveQuestionsAsync(int examId, decimal maxScore, IReadOnlyList<decimal> points, int userId, UserRole role);

    Task<GradeEntryState> GetGradeEntryAsync(int examId, int userId, UserRole role);

    /// <summary>Soru bazlı notları kaydeder (öncekilerin yerine); ham puan = soru puanları toplamı.</summary>
    Task<OpenEndedResult> SaveGradesAsync(int examId, IReadOnlyList<GradeInput> rows, int userId, UserRole role, string? reason = null);

    /// <summary>Doldurulmuş Excel şablonunu okur ve sınıf listesiyle eşleştirir (kaydetmez).</summary>
    Task<GradeImportResult> ImportGradesAsync(int examId, ExamUploadFile file, int userId, UserRole role);

    /// <summary>Not şablonu: OGRENCINO, ADSOYAD, S1..Sn (sınıf listesiyle dolu).</summary>
    Task<ExcelFileResult> CreateTemplateAsync(int examId, int userId, UserRole role);
}
