using System.Net;
using System.Net.Mail;
using System.Text;

namespace Sds.Web.Services;

/// <summary>Gönderilecek düz metin e-posta.</summary>
public record EmailMessage(string To, string Subject, string Body);

/// <summary>
/// E-posta gönderimi. Development'ta (ve SMTP ayarı yokken) <see cref="FileEmailService"/> kullanılır: GERÇEK e-posta
/// gönderilmez, mesaj App_Data/GidenEpostalar klasörüne .eml olarak yazılır. Sadece Production + dolu SMTP ayarı
/// ile <see cref="SmtpEmailService"/> seçilir (bkz. <see cref="EmailSettings.ShouldUseSmtp"/>).
/// Hata durumunda istisna fırlatır; çağıran yakalar.
/// </summary>
public interface IEmailService
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

/// <summary>appsettings → "Eposta" bölümü. Kod değişikliği olmadan SMTP açılabilir.</summary>
public sealed record EmailSettings(string Host, int Port, string UserName, string Password, string From, bool UseSsl)
{
    public const string SectionName = "Eposta";

    /// <summary>Gönderen adresi ayarlanmamışsa dosyaya yazılan e-postalarda kullanılan adres.</summary>
    public const string FallbackFrom = "sds-noreply@localhost";

    public static EmailSettings Empty { get; } = new(string.Empty, 587, string.Empty, string.Empty, string.Empty, true);

    /// <summary>SMTP için en az sunucu ve gönderen adresi gerekir.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(From);

    /// <summary>Gerçek gönderim SADECE Production ortamında ve ayarlar doluyken yapılır.</summary>
    public bool ShouldUseSmtp(bool isProduction) => isProduction && IsConfigured;

    public static EmailSettings FromConfiguration(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        return new EmailSettings(
            section["Host"] ?? string.Empty,
            int.TryParse(section["Port"], out var port) ? port : 587,
            section["KullaniciAdi"] ?? string.Empty,
            section["Sifre"] ?? string.Empty,
            section["Gonderen"] ?? string.Empty,
            !bool.TryParse(section["SSL"], out var ssl) || ssl);
    }
}

/// <summary>
/// Development: e-postayı GÖNDERMEZ, klasöre .eml dosyası olarak yazar (dosya adı: tarih_saat_alici.eml).
/// .eml dosyası Outlook / Thunderbird ile açılabilir. Klasör .gitignore'dadır.
/// </summary>
public class FileEmailService(string directory, EmailSettings settings, TimeProvider? clock = null) : IEmailService
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public string Directory { get; } = directory;

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var now = _clock.GetLocalNow();
        var baseName = $"{now:yyyyMMdd_HHmmss}_{SafeFileName(message.To)}";
        var path = Path.Combine(Directory, baseName + ".eml");
        // Aynı saniyede aynı kişiye ikinci e-posta: _2, _3 ...
        for (var i = 2; File.Exists(path); i++)
            path = Path.Combine(Directory, $"{baseName}_{i}.eml");

        var from = string.IsNullOrWhiteSpace(settings.From) ? EmailSettings.FallbackFrom : settings.From;
        var eml = new StringBuilder()
            .Append("From: ").Append(from).Append("\r\n")
            .Append("To: ").Append(message.To).Append("\r\n")
            .Append("Subject: ").Append(EncodeHeader(message.Subject)).Append("\r\n")
            .Append("Date: ").Append(now.ToString("r")).Append("\r\n")
            .Append("X-Unsent: 1\r\n")
            .Append("MIME-Version: 1.0\r\n")
            .Append("Content-Type: text/plain; charset=utf-8\r\n")
            .Append("Content-Transfer-Encoding: 8bit\r\n")
            .Append("\r\n")
            .Append(message.Body.Replace("\r\n", "\n").Replace("\n", "\r\n"))
            .ToString();
        await File.WriteAllTextAsync(path, eml, new UTF8Encoding(false), cancellationToken);
    }

    // Türkçe karakterli konu başlığı (RFC 2047)
    private static string EncodeHeader(string value) =>
        $"=?utf-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes(value))}?=";

    private static string SafeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(value.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }
}

/// <summary>Production: appsettings "Eposta" ayarlarıyla gerçek SMTP gönderimi (.NET'in yerleşik SmtpClient'ı).</summary>
public class SmtpEmailService(EmailSettings settings) : IEmailService
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        // Ayar eksikse sunucuya bağlanmayı hiç denemez
        if (!settings.IsConfigured)
            throw new InvalidOperationException("SMTP ayarları eksik (Eposta:Host ve Eposta:Gonderen).");

        using var mail = new MailMessage(settings.From, message.To, message.Subject, message.Body)
        {
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8
        };
        using var client = new SmtpClient(settings.Host, settings.Port) { EnableSsl = settings.UseSsl };
        if (!string.IsNullOrEmpty(settings.UserName))
            client.Credentials = new NetworkCredential(settings.UserName, settings.Password);
        await client.SendMailAsync(mail, cancellationToken);
    }
}
