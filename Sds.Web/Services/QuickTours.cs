using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Hızlı Tur'un bir adımı. <see cref="Target"/> = vurgulanacak öğenin CSS seçicisi (menü öğesi veya data-tour);
/// öğe o sayfada yoksa adım ekranın ortasında gösterilir ve <see cref="Where"/> ("Menü: Fakülteler") yazılır.
/// </summary>
public record TourStep(string Title, string Text, string? Target, string Where);

/// <summary>
/// Görev 33, 44-A — Hızlı Tur (hoca sözlü: "ilk girişte, her rol farklı"). TEK yer: tur anahtarı (rol/görünüm), adımlar,
/// "görüldü" kaydı ve otomatik açma kuralı. Tur sadece tanıtımdır; yetki her zaman sunucuda ayrıca kontrol edilir.
/// </summary>
public static class QuickTours
{
    public const string Rectorate = "Rektorluk";
    public const string Dean = "Dekanlik";
    public const string DepartmentHead = "BolumBaskani";
    public const string Instructor = "OgretimUyesi";
    public const string Assistant = "Yardimci";

    public static readonly IReadOnlyList<string> AllKeys = [Rectorate, Dean, DepartmentHead, Instructor, Assistant];

    /// <summary>
    /// Tur anahtarı seçili GÖRÜNÜME göre (Bölüm Başkanı Yönetim ≠ Derslerim). Öğretim Elemanı görünümünde kullanıcı
    /// hiçbir dersin sorumlusu değil ama en az bir derste yardımcı ise Yardımcı turu.
    /// </summary>
    public static string KeyFor(UserRole activeView, bool assistantOnly) => activeView switch
    {
        UserRole.Rektorluk => Rectorate,
        UserRole.Admin => Dean,
        UserRole.BolumBaskani => DepartmentHead,
        _ => assistantOnly ? Assistant : Instructor
    };

    public static string Title(string key) => key switch
    {
        Rectorate => "Rektörlük",
        Dean => "Dekanlık",
        DepartmentHead => "Bölüm Başkanlığı",
        Assistant => "Yardımcı Öğretim Elemanı",
        _ => "Öğretim Elemanı"
    };

    // Menü öğesi seçicisi (MainLayout'taki MudNavLink'ler)
    private static string Nav(string href) => $".sds-drawer a[href='{href}']";

    private const string Reopen = " Turu üst çubuktaki ? düğmesiyle tekrar açabilirsiniz.";

    // Görev 44-A: rol başına 6–8 kısa adım; menü ve ekran adları bugünkü arayüzle aynı
    public static IReadOnlyList<TourStep> Steps(string key) => key switch
    {
        Rectorate =>
        [
            new("Hoş geldiniz", "Rektörlük, fakülteleri ve sistem ayarlarını yönetir; ders, sınav ve not ekranları yoktur." + Reopen, Nav("/rektorluk"), "Menü: Rektörlük Paneli"),
            new("Fakülteler ve dekan yardımcıları", "Fakülte ekler, Dekanlık hesabını atarsınız. Dekan yardımcısı da ekleyebilirsiniz; yetkisi Dekanlıkla aynıdır.", Nav("/yonetim/fakulteler"), "Menü: Fakülteler"),
            new("Dekanlık hesapları", "Dekanlık hesaplarını oluşturur, düzenler ve şifrelerini sıfırlarsınız. Onların talepleri Şifre Talepleri menüsündedir.", Nav("/yonetim/kullanicilar"), "Menü: Dekanlık Hesapları"),
            new("Yapay Zekâ Ayarları", "Sağlayıcıyı (Demo veya Claude), modeli ve API anahtarını seçersiniz. Anahtar şifreli saklanır; bağlantıyı test edebilirsiniz.", Nav("/yonetim/yapay-zeka-ayarlari"), "Menü: Yapay Zekâ Ayarları"),
            new("İşlem Kayıtları", "Kim, ne zaman, ne yaptı burada. Süzebilir ve Excel olarak indirebilirsiniz.", Nav("/yonetim/islem-kayitlari"), "Menü: İşlem Kayıtları"),
            new("Yedekleme", "Veritabanının yedeğini alır, indirir veya geri yüklersiniz. Bu işlem sadece Rektörlükte vardır.", Nav("/yonetim/yedekleme"), "Menü: Yedekleme")
        ],
        Dean =>
        [
            new("Hoş geldiniz", "Burada fakültenizi yönetirsiniz. Ders de veriyorsanız üstteki anahtardan Derslerim'e geçersiniz." + Reopen, Nav("/yonetim"), "Menü: Yönetim Paneli"),
            new("Bölümler ve kullanıcılar", "Bölüm ekler, başkan atar, öğretim elemanı hesaplarını açarsınız. Bölüm başkanlarının şifre talepleri size gelir.", Nav("/yonetim/bolumler"), "Menü: Bölümler"),
            new("Dönemler", "Dönem ekler, aktif dönemi seçer, dersleri yeni döneme aktarır ve sorumlu öğretim elemanı atarsınız.", Nav("/yonetim/donemler"), "Menü: Dönemler"),
            new("Optik Şablonlar", "Fakültenizin optik form düzenini kod değiştirmeden tanımlarsınız.", Nav("/yonetim/optik-ayarlari"), "Menü: Optik Şablonlar"),
            new("Notlandırma Kuralları", "Harf aralıklarını ve varsayılan Ara Sınav / Final ağırlıklarını belirlersiniz. Bütünleme, Final'in yerine geçer.", Nav("/yonetim/notlandirma"), "Menü: Notlandırma Kuralları"),
            new("Raporlar", "Bölüm ve Fakülte raporlarını indirirsiniz. Sadece Bölüm Başkanlığına gönderilmiş dersler sayılır.", Nav("/raporlar/fakulte"), "Menü: Fakülte Raporu"),
            new("Kayıtlar", "Fakültenizin işlem, hata ve yapay zekâ kayıtları menüdedir.", Nav("/yonetim/islem-kayitlari"), "Menü: İşlem Kayıtları")
        ],
        DepartmentHead =>
        [
            new("Hoş geldiniz", "Bölümünüzün özeti ve bekleyen işler Yönetim Paneli'ndedir." + Reopen, Nav("/yonetim"), "Menü: Yönetim Paneli"),
            new("Bölüm Dersleri", "Başka hocaların dersini sadece görüntülersiniz. Gönderilen raporları ders sayfasında inceler, gerekirse Revizyon İste dersiniz.", Nav("/derslerim"), "Menü: Bölüm Dersleri"),
            new("Kullanıcılar", "Bölümünüzün öğretim elemanı hesaplarını ve şifre taleplerini yönetirsiniz.", Nav("/yonetim/kullanicilar"), "Menü: Kullanıcılar"),
            new("Dönemler ve Bologna", "Dönemler'de dersleri aktarır, eğitmen atarsınız. Bologna Aktarımı ile ders bilgilerini onaylayarak güncellersiniz.", Nav("/yonetim/bologna"), "Menü: Bologna Aktarımı"),
            new("Değerlendirme Durumu", "Hangi derste hangi sınavın tamamlandığını izlersiniz.", Nav("/yonetim/degerlendirme-durumu"), "Menü: Değerlendirme Durumu"),
            new("Bölüm Raporu", "Gönderilmiş derslerin özetini görür, PDF, Excel veya Word olarak indirirsiniz.", Nav("/raporlar/bolum"), "Menü: Bölüm Raporu"),
            new("İşlem Kayıtları", "Bölümünüzde yapılan işlemleri görür, Excel olarak indirirsiniz.", Nav("/yonetim/islem-kayitlari"), "Menü: İşlem Kayıtları"),
            new("Derslerim'e geçiş", "Kendi dersinizde çalışmak için üstteki anahtardan Derslerim'i seçin.", "[data-tour='role-switch']", "Üst çubuk: Yönetim | Derslerim")
        ],
        Assistant =>
        [
            new("Derslerim", "Yardımcı olduğunuz dersler \"Yardımcı\" etiketiyle görünür." + Reopen, Nav("/derslerim"), "Menü: Derslerim"),
            new("Sınav girişi", "Sadece atandığınız dersin o dönemki sınavlarını girer ve puanlarsınız. Elle not değişikliğinde gerekçe zorunludur.", "[data-tour='new-exam']", "Ders sayfası: Yeni Sınav Girişi"),
            new("Kitapçık ve şık eşleştirmesi", "Adım 5'te B, C kitapçıklarının soruları ve şıkları A ile eşleştirilir. Yapay zekâ önerebilir; Kaydet ile onaylarsınız.", "[data-tour='wizard']", "Sınav sayfası: Öğrenme Çıktıları adımı"),
            new("Analiz ve değerlendirme", "⋮ → Analiz: istatistikler, renkli Örnek Kâğıtlar raporu ve Sınavın Genel Değerlendirmesi.", "[data-tour='exam-menu']", "Sınav kartı: ⋮ → Analiz"),
            new("Raporu gönderme", "Dönem Değerlendirme açılınca raporları Bölüm Başkanlığına gönderebilirsiniz.", "[data-tour='submission']", "Ders sayfası: Raporların Bölüm Başkanlığına Gönderimi"),
            new("Sınırlar", "Değerlendirme planını değiştiremez ve yardımcı ekleyemezsiniz; bunları dersin sorumlusu yapar.", "[data-tour='plan']", "Ders sayfası: Değerlendirme Planı")
        ],
        _ =>
        [
            new("Derslerim", "Bu dönem verdiğiniz dersler burada. Karta tıklayınca ders sayfası açılır." + Reopen, "[data-tour='course-card']", "Menü: Derslerim → ders kartı"),
            new("Değerlendirme Planı", "Ara Sınav, Final ve Bütünleme (Final'in yerine geçer). Dersin sorumlusu derse özel planla kısa sınav, ödev, proje ekleyebilir.", "[data-tour='plan']", "Ders sayfası: Değerlendirme Planı"),
            new("Sınav girişi", "Yeni Sınav Girişi sihirbazı açar: dosyalar, cevap anahtarı, eşleştirme, notlar ve öğrenme çıktıları.", "[data-tour='new-exam']", "Ders sayfası: sınav kartı"),
            new("Kitapçık ve şık eşleştirmesi", "Adım 5'te B, C kitapçıklarının soruları ve şıkları A ile eşleştirilir. Yapay zekâ önerebilir; Kaydet ile onaylarsınız.", "[data-tour='wizard']", "Sınav sayfası: Öğrenme Çıktıları adımı"),
            new("Analiz ve değerlendirme", "⋮ → Analiz: istatistikler, renkli Örnek Kâğıtlar raporu ve Sınavın Genel Değerlendirmesi (yapay zekâ taslağını siz düzenlersiniz).", "[data-tour='exam-menu']", "Sınav kartı: ⋮ → Analiz"),
            new("Ders araçları", "Yardımcı Ekle, Soru Bankası, Sürekli İyileştirme ve Rapor İndir ders sayfasının üst kısmındadır.", "[data-tour='question-bank']", "Ders sayfası: üstteki butonlar"),
            new("Raporu Bölüm Başkanlığına gönderme", "Dönem Değerlendirme açılınca raporları gönderin. Revizyon istenirse düzeltip yeniden gönderirsiniz.", "[data-tour='submission']", "Ders sayfası: Raporların Bölüm Başkanlığına Gönderimi")
        ]
    };
}

/// <summary>
/// Hızlı Tur "görüldü" kaydı (kullanıcı + tur anahtarı; veritabanında). Bileşen her çağrıda kendi kapsamını (scope) açar,
/// böylece sayfanın DbContext'iyle aynı anda çalışmaz.
/// </summary>
public class QuickTourStore(AppDbContext db)
{
    /// <summary>Kullanıcının seçili görünümüne göre tur anahtarı (Yardımcı: sorumlusu olduğu ders yok, yardımcı olduğu ders var).</summary>
    public async Task<string> KeyForAsync(int userId, UserRole activeView)
    {
        var assistantOnly = false;
        if (activeView == UserRole.OgretimUyesi)
        {
            var roles = await db.CourseInstructors.AsNoTracking()
                .Where(ci => ci.UserId == userId)
                .Select(ci => ci.Role).Distinct().ToListAsync();
            assistantOnly = roles.Contains(InstructorRole.Yardimci) && !roles.Contains(InstructorRole.Sorumlu);
        }
        return QuickTours.KeyFor(activeView, assistantOnly);
    }

    /// <summary>
    /// Tur şimdi KENDİLİĞİNDEN açılmalıysa anahtarı, değilse null: giriş yapılmış, zorunlu şifre değişimi bitmiş ve bu tur
    /// (rol/görünüm) henüz Atla / Bitir ile kapatılmamış olmalı.
    /// </summary>
    public async Task<string?> AutoStartKeyAsync(ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true || user.MustChangePassword())
            return null;
        var userId = user.GetUserId();
        var key = await KeyForAsync(userId, user.GetActiveRole());
        return await IsSeenAsync(userId, key) ? null : key;
    }

    public Task<bool> IsSeenAsync(int userId, string key) =>
        db.UserTourViews.AsNoTracking().AnyAsync(v => v.UserId == userId && v.TourKey == key);

    /// <summary>Tur bitince veya atlanınca çağrılır; aynı tur ikinci kez kaydedilmez.</summary>
    public async Task MarkSeenAsync(int userId, string key)
    {
        if (!QuickTours.AllKeys.Contains(key) || await IsSeenAsync(userId, key))
            return;
        db.UserTourViews.Add(new UserTourView { UserId = userId, TourKey = key, SeenAt = DateTime.UtcNow });
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Aynı anda iki sekmeden bitirildi: benzersiz indeks ikinciyi reddeder, kayıt zaten var
            db.ChangeTracker.Clear();
        }
    }
}
