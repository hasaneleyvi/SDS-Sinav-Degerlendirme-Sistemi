using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class ExcelFileResult
{
    public ExamFileStatus Status { get; init; }
    public string FileName { get; init; } = string.Empty;
    public byte[] Content { get; init; } = [];
    public bool Ok => Status == ExamFileStatus.Ok;
}

public interface IExcelExportService
{
    /// <summary>OBİS'e yüklenecek notlu Excel (OGRENCINO, ADSOYAD, SINAVNOTU); yetki sunucuda kontrol edilir.</summary>
    Task<ExcelFileResult> ExportObisAsync(int examId, int userId, UserRole role);
}
