using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Geçici şifre e-postası (Görev 21-C): Development'ta dosyaya yazılır, gerçek gönderim sadece Production + SMTP ayarı.</summary>
public sealed class EmailTests : IDisposable
{
    private const string Password = "Ab3$kmnPQr7x!Z";
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "sds-eposta-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    /// <summary>Gönderilen mesajları sayan sahte servis.</summary>
    private sealed class RecordingEmailService(bool fail = false) : IEmailService
    {
        public List<EmailMessage> Sent { get; } = [];

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            if (fail)
                throw new IOException("SMTP sunucusuna bağlanılamadı.");
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static TemporaryPasswordMailer Mailer(IEmailService service) =>
        new(service, NullLogger<TemporaryPasswordMailer>.Instance);

    // ---------- Development: dosyaya yazma ----------

    [Fact]
    public async Task Development_service_writes_eml_file_named_date_time_recipient()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 11, 12, 14, 30, 5, TimeSpan.Zero));
        var service = new FileEmailService(_directory, EmailSettings.Empty, clock);

        await Mailer(service).SendAsync(true, "saydogan@selcuk.edu.tr", "Dr. Öğr. Üyesi Şükrü Aydoğan", Password, "https://sds.test/");

        var file = Assert.Single(Directory.GetFiles(_directory));
        Assert.Equal("20261112_143005_saydogan@selcuk.edu.tr.eml", Path.GetFileName(file));
        var content = await File.ReadAllTextAsync(file);
        Assert.Contains("To: saydogan@selcuk.edu.tr", content);
        Assert.Contains(Password, content);
        Assert.Contains("İlk girişte şifrenizi değiştirmeniz zorunludur.", content);
        Assert.Contains("https://sds.test/", content);
        Assert.Contains("Şükrü Aydoğan", content);
    }

    [Fact]
    public async Task Second_mail_in_same_second_does_not_overwrite()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 11, 12, 14, 30, 5, TimeSpan.Zero));
        var service = new FileEmailService(_directory, EmailSettings.Empty, clock);

        await service.SendAsync(new EmailMessage("coz@selcuk.edu.tr", "Konu", "1"));
        await service.SendAsync(new EmailMessage("coz@selcuk.edu.tr", "Konu", "2"));

        Assert.Equal(2, Directory.GetFiles(_directory).Length);
    }

    // ---------- Kutucuk ----------

    [Fact]
    public async Task Unchecked_option_sends_nothing()
    {
        var service = new RecordingEmailService();

        var status = await Mailer(service).SendAsync(false, "saydogan@selcuk.edu.tr", "Hoca", Password, "https://sds.test/");

        Assert.Equal(TemporaryPasswordMailStatus.NotRequested, status);
        Assert.Empty(service.Sent);
    }

    [Fact]
    public async Task Checked_option_sends_turkish_mail_to_user()
    {
        var service = new RecordingEmailService();

        var status = await Mailer(service).SendAsync(true, "coz@selcuk.edu.tr", "Dr. Öğr. Üyesi Canan Öz", Password, "https://sds.test/");

        Assert.Equal(TemporaryPasswordMailStatus.Sent, status);
        var mail = Assert.Single(service.Sent);
        Assert.Equal("coz@selcuk.edu.tr", mail.To);
        Assert.Equal(TemporaryPasswordMailer.Subject, mail.Subject);
        Assert.Contains(Password, mail.Body);
    }

    [Fact]
    public async Task Send_failure_is_reported_not_thrown()
    {
        var status = await Mailer(new RecordingEmailService(fail: true))
            .SendAsync(true, "coz@selcuk.edu.tr", "Hoca", Password, "https://sds.test/");

        Assert.Equal(TemporaryPasswordMailStatus.Failed, status);
    }

    // ---------- SMTP seçimi ----------

    private static EmailSettings Read(Dictionary<string, string?> values) =>
        EmailSettings.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection(values).Build());

    [Fact]
    public void Empty_smtp_settings_never_use_real_sending()
    {
        var empty = Read(new() { ["Eposta:Host"] = "", ["Eposta:Gonderen"] = "" });

        Assert.False(empty.IsConfigured);
        Assert.False(empty.ShouldUseSmtp(isProduction: true));
        Assert.False(empty.ShouldUseSmtp(isProduction: false));
    }

    [Fact]
    public void Smtp_is_used_only_in_production_with_settings()
    {
        var settings = Read(new()
        {
            ["Eposta:Host"] = "smtp.ornek.edu.tr", ["Eposta:Port"] = "465", ["Eposta:KullaniciAdi"] = "sds",
            ["Eposta:Sifre"] = "gizli", ["Eposta:Gonderen"] = "sds@ornek.edu.tr", ["Eposta:SSL"] = "false"
        });

        Assert.Equal(("smtp.ornek.edu.tr", 465, "sds", "sds@ornek.edu.tr", false),
            (settings.Host, settings.Port, settings.UserName, settings.From, settings.UseSsl));
        Assert.True(settings.ShouldUseSmtp(isProduction: true));
        // Development'ta ayarlar dolu olsa bile gerçek gönderim yok (demo adresleri gerçek alan adında)
        Assert.False(settings.ShouldUseSmtp(isProduction: false));
    }

    [Fact]
    public async Task Smtp_service_without_settings_does_not_try_to_connect()
    {
        var smtp = new SmtpEmailService(EmailSettings.Empty);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            smtp.SendAsync(new EmailMessage("coz@selcuk.edu.tr", "Konu", "Gövde")));
    }
}
