namespace Sds.Web.Services;

public record ClassListStudent(string StudentNumber, string FullName);

public class ClassListResult
{
    public List<ClassListStudent> Students { get; } = [];
    /// <summary>Görev 34: ilk dosyanın sayfa adı (örn. "Sayfa1"); OBİS Excel aynı adla yazılır.</summary>
    public string? SheetName { get; set; }
    /// <summary>Görev 34: ilk dosyada tanınan başlıklar (OGRENCINO, ADSOYAD, SINAVNOTU) dosyadaki sütun sırasıyla, yazıldığı gibi.</summary>
    public List<string> Headers { get; } = [];
    public List<string> Warnings { get; } = [];
    public List<string> Errors { get; } = [];
    /// <summary>Görev 37 (Madde 12): okunamayan (bozuk) dosyaların asıl hatası — Hata Kayıtları'na yazılır; kullanıcı Errors'daki metni görür.</summary>
    public List<(string Message, Exception Error)> ReadFailures { get; } = [];
}

/// <summary>Notlu listedeki bir satır (OGRENCINO, ADSOYAD, SINAVNOTU); Excel satır numarasıyla.</summary>
public record ScoreListEntry(int RowNumber, string StudentNumber, string FullName, decimal Score);

public class ScoreListResult
{
    public List<ScoreListEntry> Entries { get; } = [];
    public List<string> Warnings { get; } = [];
    public List<string> Errors { get; } = [];
}

/// <summary>
/// Açık uçlu not şablonundaki bir satır (OGRENCINO, ADSOYAD, S1..Sn). Scores[i] = S(i+1);
/// boş veya geçersiz hücre null. Sınır kontrolü burada değil, servisde yapılır.
/// </summary>
public record QuestionScoreListEntry(int RowNumber, string StudentNumber, string FullName, decimal?[] Scores)
{
    /// <summary>Tüm puan hücreleri boş: öğrenci sınava girmedi.</summary>
    public bool AllEmpty => Scores.All(s => s is null);
}

public class QuestionScoreListResult
{
    public List<QuestionScoreListEntry> Entries { get; } = [];
    public List<string> Warnings { get; } = [];
    public List<string> Errors { get; } = [];
}

public interface IClassListReader
{
    /// <summary>Bir veya birden fazla .xlsx akışını okuyup birleştirir.</summary>
    ClassListResult Read(IEnumerable<Stream> streams);

    /// <summary>
    /// OBİS yapısındaki notlu listeyi okur (OGRENCINO, ADSOYAD, SINAVNOTU). Not 0-100 olmalı;
    /// boş/geçersiz not ve yinelenen numara uyarıyla atlanır.
    /// </summary>
    ScoreListResult ReadScoreList(Stream stream);

    /// <summary>
    /// Açık uçlu not şablonunu okur (OGRENCINO, ADSOYAD, S1..Sn). Sayı olmayan hücre uyarıyla
    /// boş sayılır; yinelenen numara uyarıyla atlanır.
    /// </summary>
    /// <param name="firstQuestionNo">İlk sütunun soru no'su (karmada açık uçlu sorular N+1'den başlar: S26…).</param>
    QuestionScoreListResult ReadQuestionScoreList(Stream stream, int questionCount, int firstQuestionNo = 1);
}
