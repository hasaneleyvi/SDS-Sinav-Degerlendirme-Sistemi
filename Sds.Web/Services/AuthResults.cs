using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

// Giriş yapan kullanıcının cookie'ye yazılacak bilgileri
public record AuthenticatedUser(int Id, string Email, string FullName, UserRole Role, bool MustChangePassword);

public record AuthResult(bool Succeeded, AuthenticatedUser? User, string? ErrorMessage)
{
    public static AuthResult Success(AuthenticatedUser user) => new(true, user, null);
    public static AuthResult Fail(string errorMessage) => new(false, null, errorMessage);
}

public record ChangePasswordResult(bool Succeeded, AuthenticatedUser? User, IReadOnlyList<string> Errors)
{
    public static ChangePasswordResult Success(AuthenticatedUser user) => new(true, user, []);
    public static ChangePasswordResult Fail(IReadOnlyList<string> errors) => new(false, null, errors);
    public static ChangePasswordResult Fail(string error) => new(false, null, [error]);
}
