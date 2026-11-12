namespace Sds.Web.Services;

public enum TemporaryPasswordMailStatus
{
    /// <summary>"E-posta ile de gönder" kutucuğu kapalı: gönderim denenmedi.</summary>
    NotRequested,
    Sent,
    /// <summary>Gönderilemedi; şifre işlemi geri alınmaz, şifre kullanıcıya elle iletilir.</summary>
    Failed
}

/// <summary>
/// Geçici şifreyi kullanıcının e-posta adresine gönderir (pencerede bir kez gösterilmesine EK olarak).
/// Şifre loglara ve konsola YAZILMAZ; hata günlüğünde sadece alıcı adresi bulunur.
/// </summary>
public class TemporaryPasswordMailer(IEmailService email, ILogger<TemporaryPasswordMailer> logger)
{
    public const string Subject = "Sınav Değerlendirme Sistemi - Geçici Şifre";

    public async Task<TemporaryPasswordMailStatus> SendAsync(bool requested, string toEmail, string fullName,
        string temporaryPassword, string systemUrl, CancellationToken cancellationToken = default)
    {
        if (!requested)
            return TemporaryPasswordMailStatus.NotRequested;

        try
        {
            await email.SendAsync(new EmailMessage(toEmail, Subject, BuildBody(fullName, temporaryPassword, systemUrl)), cancellationToken);
            return TemporaryPasswordMailStatus.Sent;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // İstisna mesajı şifre içermez; e-postanın gövdesi asla loglanmaz
            logger.LogWarning("Geçici şifre e-postası gönderilemedi. Alıcı: {To}. Hata türü: {ErrorType}", toEmail, ex.GetType().Name);
            return TemporaryPasswordMailStatus.Failed;
        }
    }

    public static string BuildBody(string fullName, string temporaryPassword, string systemUrl) =>
        $"""
        Sayın {fullName},

        Sınav Değerlendirme Sistemi (SDS) için geçici şifreniz:

            {temporaryPassword}

        İlk girişte şifrenizi değiştirmeniz zorunludur.
        Sistem adresi: {systemUrl}

        Bu e-postayı siz talep etmediyseniz bölüm başkanınıza veya Dekanlığa bildirin.
        Selçuk Üniversitesi - Sınav Değerlendirme Sistemi
        """;
}
