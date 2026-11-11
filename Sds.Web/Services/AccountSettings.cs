namespace Sds.Web.Services;

/// <summary>
/// appsettings.json → "Hesap" bölümü. Yeni kullanıcı ve "Şifreyi Sıfırla" bu varsayılan şifreyi alır;
/// kullanıcı ilk girişte şifresini değiştirmek zorundadır.
/// </summary>
public sealed record AccountSettings(string DefaultPassword)
{
    public const string SectionName = "Hesap";
    public const string FallbackPassword = "Sds12345*";

    public static AccountSettings FromConfiguration(IConfiguration configuration) =>
        new(configuration[$"{SectionName}:VarsayilanSifre"] is { Length: > 0 } value ? value : FallbackPassword);
}
