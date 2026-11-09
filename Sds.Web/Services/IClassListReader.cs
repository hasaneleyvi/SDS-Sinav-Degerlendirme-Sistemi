namespace Sds.Web.Services;

public record ClassListStudent(string StudentNumber, string FullName);

public class ClassListResult
{
    public List<ClassListStudent> Students { get; } = [];
    public List<string> Warnings { get; } = [];
    public List<string> Errors { get; } = [];
}

/// <summary>Notlu listedeki bir satır (OGRENCINO, ADSOYAD, SINAVNOTU); Excel satır numarasıyla.</summary>
public record ScoreListEntry(int RowNumber, string StudentNumber, string FullName, decimal Score);

public class ScoreListResult
{
    public List<ScoreListEntry> Entries { get; } = [];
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
}
