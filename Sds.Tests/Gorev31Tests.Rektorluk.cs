using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Görev 31-D — Şifre Talepleri e-posta seçeneği (Not 8) ve atanmış Dekanlık hesabının pasifleştirilmesi (Not 4).</summary>
public sealed partial class Gorev31Tests
{
    private sealed class RecordingEmail : IEmailService
    {
        public List<EmailMessage> Sent { get; } = [];

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    // ---------- D14 (Not 8): şifre talebi onayında "Yeni geçici şifreyi e-posta adresine de gönder" ----------

    [Theory]
    [InlineData(UserRole.BolumBaskani)]
    [InlineData(UserRole.Admin)]
    public async Task Approved_reset_password_can_also_be_emailed_but_never_logged(UserRole actorRole)
    {
        var resets = new PasswordResetService(_db);
        // Görev 37 (Madde 2): Dekanlık sadece bölüm başkanının talebini onaylar (önce öğretim elemanınınkini de)
        var requester = actorRole == UserRole.Admin ? _bmHead : _bmInstructor;
        await resets.CreateRequestAsync(requester.Email);
        var request = await _db.PasswordResetRequests.AsNoTracking().SingleAsync();
        var actor = actorRole == UserRole.Admin ? _hkaplan.Id : _bmHead.Id;

        var approved = await resets.ApproveAsync(request.Id, actor, actorRole);
        Assert.True(approved.Ok);
        var email = new RecordingEmail();
        var mailer = new TemporaryPasswordMailer(email, NullLogger<TemporaryPasswordMailer>.Instance);
        // Kutucuk kapalı → gönderilmez; açık → kullanıcının adresine geçici şifreyle gider
        Assert.Equal(TemporaryPasswordMailStatus.NotRequested, await mailer.SendAsync(false, requester.Email, "kullanici", approved.TemporaryPassword!, "http://localhost/"));
        Assert.Equal(TemporaryPasswordMailStatus.Sent, await mailer.SendAsync(true, requester.Email, "kullanici", approved.TemporaryPassword!, "http://localhost/"));
        var sent = Assert.Single(email.Sent);
        Assert.Equal(requester.Email, sent.To);
        Assert.Contains(approved.TemporaryPassword!, sent.Body);
        // Şifre işlem kaydına yazılmaz
        Assert.DoesNotContain(await _db.AuditLogs.AsNoTracking().Select(a => a.Description).ToListAsync(), d => d.Contains(approved.TemporaryPassword!));
        // Başka bölümün başkanı bu talebi onaylayamaz (sunucuda)
        await resets.CreateRequestAsync(_bmAssistant.Email);
        var other = await _db.PasswordResetRequests.AsNoTracking().SingleAsync(r => r.UserId == _bmAssistant.Id);
        Assert.False((await resets.ApproveAsync(other.Id, _eemHead.Id, UserRole.BolumBaskani)).Ok);
    }

    // ---------- D15 (Not 4): fakülteye atanmış Dekanlık hesabını pasifleştirme ----------

    [Fact]
    public async Task Deactivating_assigned_dean_leaves_faculty_without_dean()
    {
        var row = (await Users.GetUsersAsync(null, _rector.Id, UserRole.Rektorluk))!.Single(u => u.Id == _hkaplan.Id);
        Assert.Equal("Teknoloji Fakültesi", row.DeanOfFaculty);   // onay metni: "Bu hesap Teknoloji Fakültesi'nin dekanlık hesabı; …"

        var result = await Users.SetActiveAsync(_hkaplan.Id, false, _rector.Id, UserRole.Rektorluk);
        Assert.True(result.Ok, result.Message);
        Assert.Null((await _db.Faculties.AsNoTracking().SingleAsync(f => f.Id == _tech.Id)).DeanUserId);
        Assert.False((await _db.Users.AsNoTracking().SingleAsync(u => u.Id == _hkaplan.Id)).IsActive);
        Assert.Contains(await _db.AuditLogs.AsNoTracking().Select(a => a.Description).ToListAsync(),
            d => d.StartsWith("Teknoloji Fakültesi Dekanlık hesabı kaldırıldı"));
        // Eski hesabın fakülte yetkisi kalmadı; diğer fakülte etkilenmez
        Assert.False((await FacultyScope.DeanAsync(_db, _hkaplan.Id, UserRole.Admin)).Allowed);
        Assert.Equal(_ftekin.Id, (await _db.Faculties.AsNoTracking().SingleAsync(f => f.Id == _arch.Id)).DeanUserId);
        // Tekrar aktifleştirmek fakülteye otomatik atamaz (Fakülteler sayfasından atanır)
        Assert.True((await Users.SetActiveAsync(_hkaplan.Id, true, _rector.Id, UserRole.Rektorluk)).Ok);
        Assert.Null((await _db.Faculties.AsNoTracking().SingleAsync(f => f.Id == _tech.Id)).DeanUserId);
    }
}
