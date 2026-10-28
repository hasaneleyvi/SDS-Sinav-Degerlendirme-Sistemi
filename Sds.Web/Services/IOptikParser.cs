using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Cevap anahtarı satırı (öğrenci numarası olmayan satır).</summary>
public record OptikKeyLine(int LineNumber, string? Booklet, string Answers);

/// <summary>Bir öğrencinin optik kaydı. Boş cevap = null.</summary>
public record OptikRecord(
    int LineNumber,
    string StudentNoRaw,
    string Name,
    string? Booklet,
    IReadOnlyList<char?> Answers,
    string RawLine);

public class OptikParseResult
{
    public List<OptikKeyLine> KeyLines { get; } = [];
    public List<OptikRecord> Records { get; } = [];
    public List<string> Warnings { get; } = [];
}

public interface IOptikParser
{
    OptikParseResult Parse(Stream stream, OptikFormSetting setting);
}
