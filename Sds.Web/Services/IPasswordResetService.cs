using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public enum PasswordResetActionStatus
{
    Ok,
    Forbidden,
    NotFound,
    /// <summary>Talep zaten onaylanmış veya reddedilmiş.</summary>
    AlreadyProcessed,
    /// <summary>Bölüm başkanı kendi talebini onaylayamaz.</summary>
    OwnRequest
}

public class PasswordResetActionResult
{
    public PasswordResetActionStatus Status { get; init; }
    /// <summary>Onayda oluşturulan geçici şifre (sadece bir kez, başkana gösterilir).</summary>
    public string? TemporaryPassword { get; init; }
    public bool Ok => Status == PasswordResetActionStatus.Ok;
}

/// <summary>Talepler tablosunun bir satırı. Tarihler UTC.</summary>
public record PasswordResetRow(
    int Id, string FullName, string Email, DateTime RequestedAt,
    DateTime? ProcessedAt, string? ProcessedByName, bool IsOwnRequest);

public interface IPasswordResetService
{
    /// <summary>
    /// Anonim talep. E-posta sistemde yoksa, kullanıcı pasifse veya zaten bekleyen talebi varsa
    /// sessizce hiçbir şey yapmaz (hesabın varlığı dışarı sızmasın).
    /// </summary>
    Task CreateRequestAsync(string email);

    /// <summary>Görebildiği bekleyen talep sayısı; yetki yoksa 0.</summary>
    Task<int> CountPendingAsync(int actorUserId, UserRole role);

    /// <summary>Verilen durumdaki talepler (en yeni önce); Admin hepsini, bölüm başkanı kendi bölümünü görür. Yetki yoksa null.</summary>
    Task<List<PasswordResetRow>?> GetRequestsAsync(PasswordResetStatus status, int actorUserId, UserRole role);

    Task<PasswordResetActionResult> ApproveAsync(int requestId, int actorUserId, UserRole role);

    Task<PasswordResetActionResult> RejectAsync(int requestId, int actorUserId, UserRole role);
}
