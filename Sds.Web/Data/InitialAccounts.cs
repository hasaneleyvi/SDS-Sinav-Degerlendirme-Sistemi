using Microsoft.AspNetCore.Identity;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Web.Data;

/// <summary>Başlangıç hesabı tanımı (şifre YOK). <see cref="InDepartment"/>: hesap kurulumdaki bölüme (BM) bağlanır.</summary>
public sealed record InitialAccount(string RoleLabel, string Email, string Title, string FirstName, string LastName,
    string EmployeeNumber, UserRole Role, bool InDepartment);

/// <summary>
/// Görev 45-C (T7): her rol için bir başlangıç hesabı — temiz kurulumda (<see cref="InitialSetupSeeder"/>) oluşturulur; demo verisi de
/// aynı 5 tanımı kullanır (sunum senaryosundaki hesaplar). Kodda ve git'te ŞİFRE YOK:
/// <list type="bullet">
/// <item>Development: <c>Demo:Sifre</c> (appsettings.Development.json; davranış değişmedi).</item>
/// <item>Diğer ortamlar: <c>Sds:BaslangicSifresi</c> (ortam değişkeni <c>Sds__BaslangicSifresi</c>) — <see cref="PasswordPolicy"/>'ye
/// uymalı; uymuyorsa veya yoksa her hesaba AYRI rastgele güçlü geçici şifre (<see cref="TemporaryPasswordGenerator"/>) üretilir ve
/// SADECE hesap oluşturulurken (ilk açılış) konsola bir kez yazılır.</item>
/// </list>
/// Tüm başlangıç hesaplarında ilk girişte şifre değişimi zorunludur (<c>MustChangePassword</c>; yeni şifre <see cref="PasswordPolicy"/>).
/// </summary>
public static class InitialAccounts
{
    public const string PasswordKey = "Sds:BaslangicSifresi";

    public static readonly InitialAccount Rectorate = new("Rektörlük", SeedData.RectorateEmail, "",
        SeedData.RectorateFirstName, SeedData.RectorateLastName, SeedData.RectorateEmployeeNumber, UserRole.Rektorluk, false);
    /// <summary>Dekanlık; ders verdiği bölüm BM (Görev 31 Not 15, demo ile aynı).</summary>
    public static readonly InitialAccount Dean = new("Dekanlık", "hornek@selcuk.edu.tr", "Prof. Dr.", "Humar", "KAHRAMANLI ÖRNEK",
        "10001", UserRole.Admin, true);
    public static readonly InitialAccount Head = new("Bölüm Başkanı", "fbasciftci@selcuk.edu.tr", "Prof. Dr.", "Fatih", "BAŞÇİFTÇİ",
        "10002", UserRole.BolumBaskani, true);
    public static readonly InitialAccount Instructor = new("Öğretim Elemanı", "oinan@selcuk.edu.tr", "Doç. Dr.", "Onur", "İNAN",
        "10003", UserRole.OgretimUyesi, true);
    /// <summary>Yardımcılık ders + dönem bazında (global rol değil): hesap Öğretim Elemanı rolündedir; sorumlu "Yardımcı Ekle" ile atar.</summary>
    public static readonly InitialAccount Assistant = new("Yardımcı Öğretim Elemanı", "zacar@selcuk.edu.tr", "Dr. Öğr. Üyesi", "Züleyha",
        "YILMAZ ACAR", "10004", UserRole.OgretimUyesi, true);

    public static readonly IReadOnlyList<InitialAccount> All = [Rectorate, Dean, Head, Instructor, Assistant];

    /// <summary>
    /// Ortak geçici şifre (varsa): Development'ta <c>Demo:Sifre</c>, diğer ortamlarda <c>Sds:BaslangicSifresi</c>. Kurala uymayan
    /// ayar kullanılmaz (<paramref name="problem"/> doldurulur; şifrenin kendisi asla yazılmaz) → hesaplar rastgele şifre alır.
    /// </summary>
    public static string? ConfiguredPassword(IConfiguration configuration, IHostEnvironment environment, out string? problem)
    {
        problem = null;
        if (environment.IsDevelopment() && configuration["Demo:Sifre"] is { Length: > 0 } demo)
            return demo;
        if (configuration[PasswordKey] is not { Length: > 0 } configured)
            return null;
        if (PasswordPolicy.IsValid(configured))
            return configured;
        problem = $"{PasswordKey} şifre kuralına uymuyor ({string.Join("; ", PasswordPolicy.Rules.Where(r => !r.IsMet(configured)).Select(r => r.Text))}); "
            + "başlangıç hesaplarına rastgele geçici şifre verildi.";
        return null;
    }

    /// <summary>Hesabı oluşturur (kaydetmez); ilk girişte şifre değişimi zorunlu.</summary>
    public static User CreateUser(InitialAccount account, Department? department, string password)
    {
        var user = new User
        {
            Email = account.Email,
            Title = account.Title,
            FirstName = account.FirstName,
            LastName = account.LastName,
            FullName = User.BuildFullName(account.Title, account.FirstName, account.LastName),
            EmployeeNumber = account.EmployeeNumber,
            Role = account.Role,
            Department = account.InDepartment ? department : null,
            MustChangePassword = true
        };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
        return user;
    }

    /// <summary>Konsol satırı. Ortak şifre ayardan geldiyse şifre YAZILMAZ; rastgele ise bir kez yazılır.</summary>
    public static string ConsoleLine(InitialAccount account, string? generatedPassword) => generatedPassword is null
        ? $"Başlangıç hesabı oluşturuldu ({account.RoleLabel}): {account.Email} · geçici şifre: ayardaki ortak şifre · ilk girişte değiştirilecek"
        : $"Başlangıç hesabı oluşturuldu ({account.RoleLabel}): {account.Email} · geçici şifre (bir kez gösterilir): {generatedPassword} · ilk girişte değiştirilecek";
}
