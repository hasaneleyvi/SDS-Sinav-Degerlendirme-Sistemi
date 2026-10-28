namespace Sds.Web.Services;

public record ClassListStudent(string StudentNumber, string FullName);

public class ClassListResult
{
    public List<ClassListStudent> Students { get; } = [];
    public List<string> Warnings { get; } = [];
    public List<string> Errors { get; } = [];
}

public interface IClassListReader
{
    /// <summary>Bir veya birden fazla .xlsx akışını okuyup birleştirir.</summary>
    ClassListResult Read(IEnumerable<Stream> streams);
}
