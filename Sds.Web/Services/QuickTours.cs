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
/// Görev 33 — Hızlı Tur (ÖNERİ, hoca sözlü: "Hızlı tur yaparsanız kullanım raporuna gerek yok"). TEK yer:
/// tur anahtarı (rol/görünüm), adımlar ve "görüldü" kaydı. Tur sadece tanıtımdır; yetki her zaman sunucuda ayrıca kontrol edilir.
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
    private const string Help = "[data-tour='help']";

    public static IReadOnlyList<TourStep> Steps(string key) => key switch
    {
        Rectorate =>
        [
            new("Hoş geldiniz", "Bu kısa tur Rektörlük ekranlarını tanıtır. Turu üst çubuktaki Hızlı Tur düğmesiyle istediğiniz zaman tekrar açabilirsiniz.", Help, "Üst çubuk: Hızlı Tur"),
            new("Fakülteler", "Fakülte ekler, adını düzenler ve her fakülteye bir Dekanlık hesabı atarsınız.", Nav("/yonetim/fakulteler"), "Menü: Fakülteler"),
            new("Dekanlık Hesapları", "Dekanlık hesaplarını oluşturur, düzenler ve şifrelerini sıfırlarsınız.", Nav("/yonetim/kullanicilar"), "Menü: Dekanlık Hesapları"),
            new("Şifre Talepleri", "Dekanlık hesaplarından gelen şifre sıfırlama taleplerini burada onaylarsınız.", Nav("/yonetim/sifre-talepleri"), "Menü: Şifre Talepleri"),
            new("Fakülte Raporu", "Fakültelerin sınav başarı özetini görür, PDF, Excel veya Word olarak indirirsiniz.", Nav("/raporlar/fakulte"), "Menü: Fakülte Raporu"),
            new("Kayıtlar", "Kim, ne zaman, ne yaptı (İşlem Kayıtları) burada; fakülteye, bölüme, kullanıcıya ve işlem türüne göre süzebilirsiniz.", Nav("/yonetim/islem-kayitlari"), "Menü: İşlem Kayıtları"),
            new("Yedekleme", "Veritabanının yedeğini alır, indirir veya geri yüklersiniz. Bu işlem sadece Rektörlükte vardır.", Nav("/yonetim/yedekleme"), "Menü: Yedekleme")
        ],
        Dean =>
        [
            new("Yönetim Paneli", "Fakültenizin özeti ve bekleyen işler burada. Turu üst çubuktaki Hızlı Tur düğmesiyle tekrar açabilirsiniz.", Nav("/yonetim"), "Menü: Yönetim Paneli"),
            new("Bölümler", "Fakültenizin bölümlerini ekler ve bölüm başkanlarını atarsınız.", Nav("/yonetim/bolumler"), "Menü: Bölümler"),
            new("Kullanıcılar", "Öğretim elemanı hesaplarını oluşturur ve düzenlersiniz. Şifre talepleri ayrı menüdedir.", Nav("/yonetim/kullanicilar"), "Menü: Kullanıcılar"),
            new("Dönemler", "Akademik dönemleri ekler, aktif dönemi seçer ve dersleri yeni döneme aktarırsınız.", Nav("/yonetim/donemler"), "Menü: Dönemler"),
            new("Optik Şablonlar ve Notlandırma", "Optik form şablonlarını ve harf notu kurallarını (Notlandırma Kuralları) fakülteniz için siz belirlersiniz.", Nav("/yonetim/optik-ayarlari"), "Menü: Optik Şablonlar"),
            new("Raporlar", "Bölüm ve Fakülte raporlarını PDF, Excel veya Word olarak indirirsiniz.", Nav("/raporlar/fakulte"), "Menü: Fakülte Raporu"),
            new("Kayıtlar", "Fakültenizdeki işlemler, hatalar ve yapay zekâ istekleri kayıt altındadır.", Nav("/yonetim/islem-kayitlari"), "Menü: İşlem Kayıtları")
        ],
        DepartmentHead =>
        [
            new("Yönetim Paneli", "Bölümünüzün özeti ve bekleyen işler burada. Turu üst çubuktaki Hızlı Tur düğmesiyle tekrar açabilirsiniz.", Nav("/yonetim"), "Menü: Yönetim Paneli"),
            new("Bölüm Dersleri", "Bölümünüzün tüm dersleri. Başka hocaların derslerini sadece görüntülersiniz; \"Sizin dersiniz\" kartı sizi Derslerim'e geçirir.", Nav("/derslerim"), "Menü: Bölüm Dersleri"),
            new("Kullanıcılar", "Bölümünüzün öğretim elemanı hesaplarını ve şifre taleplerini yönetirsiniz.", Nav("/yonetim/kullanicilar"), "Menü: Kullanıcılar"),
            new("Dönemler ve Bologna", "Dersleri döneme aktarır, sorumlu eğitmen atarsınız. Ders bilgilerini Bologna Aktarımı ile güncellersiniz.", Nav("/yonetim/donemler"), "Menü: Dönemler"),
            new("Değerlendirme Durumu", "Hangi derslerin sınav değerlendirmesini tamamladığını buradan izlersiniz.", Nav("/yonetim/degerlendirme-durumu"), "Menü: Değerlendirme Durumu"),
            new("Bölüm Raporu", "Bölüm raporunu görür, PDF, Excel veya Word olarak indirirsiniz.", Nav("/raporlar/bolum"), "Menü: Bölüm Raporu"),
            new("Derslerim'e geçiş", "Kendi dersinizde çalışmak için üst çubuktaki anahtardan Derslerim'i seçin. Orada ayrı bir tur açılır.", "[data-tour='role-switch']", "Üst çubuk: Yönetim | Derslerim")
        ],
        Assistant =>
        [
            new("Derslerim", "Yardımcı olduğunuz dersler burada \"Yardımcı\" etiketiyle görünür. Turu üst çubuktaki ? ile tekrar açabilirsiniz.", Nav("/derslerim"), "Menü: Derslerim"),
            new("Yetkiniz", "Yardımcılık ders ve dönem bazındadır: sadece atandığınız dersin bu dönemki sınavlarında çalışırsınız.", "[data-tour='course-card']", "Derslerim: ders kartı"),
            new("Sınav girişi", "Sınav oluşturur, puanlar, eşleştirir ve notları düzenlersiniz. Her not değişikliğinde gerekçe yazmanız gerekir.", "[data-tour='new-exam']", "Ders sayfası: Yeni Sınav Girişi"),
            new("Sınırlar", "Değerlendirme planını değiştiremez ve başka yardımcı ekleyemezsiniz; bunları dersin sorumlusu yapar.", "[data-tour='plan']", "Ders sayfası: Değerlendirme Planı"),
            new("Analiz ve raporlar", "Tamamlanan sınavın analizini görür, raporları PDF, Excel veya Word olarak indirirsiniz.", "[data-tour='reports']", "Ders sayfası: Rapor İndir")
        ],
        _ =>
        [
            new("Derslerim", "Bu dönem verdiğiniz dersler burada. Bir ders kartına tıklayınca ders sayfası açılır.", "[data-tour='course-card']", "Menü: Derslerim → ders kartı"),
            new("Ders sayfası", "Üstte Değerlendirme Planı (ör. Vize %40, Final %60), altında her sınavın kartı ve durumu (Taslak / Tamamlandı) görünür.", "[data-tour='plan']", "Ders sayfası: Değerlendirme Planı ve sınav kartları"),
            new("Yardımcı, Soru Bankası, Rapor İndir", "Yardımcı Ekle ile derse yardımcı atarsınız. Soru Bankası önceki sınavların sorularını gösterir. Rapor İndir ile raporları PDF, Excel veya Word alırsınız.", "[data-tour='question-bank']", "Ders sayfası: üstteki butonlar"),
            new("Yeni Sınav Girişi", "Sınav kartındaki Yeni Sınav Girişi ile 5 adımlı sihirbaz açılır.", "[data-tour='new-exam']", "Ders sayfası: sınav kartı"),
            new("Sihirbazın 5 adımı", "1 Dosya Yükleme (optik + sınıf listesi) · 2 Cevap Anahtarı (kitapçıklar, iptal soru) · 3 Veri Eşleştirme (hatalı numaralar) · 4 Not Düzenleme (bonus, itiraz; gerekçe zorunlu) · 5 Öğrenme Çıktıları (kitapçık ve soru eşleştirme).", "[data-tour='wizard']", "Sınav sayfası: adımlar"),
            new("Analiz", "Sınav tamamlanınca kartın ⋮ menüsünden Analiz'i açın: istatistikler, soru analizi, öğrenme çıktısı başarısı ve öneriler.", "[data-tour='exam-menu']", "Sınav kartı: ⋮ → Analiz"),
            new("Tekrar izleme", "Turu istediğiniz zaman üst çubuktaki Hızlı Tur düğmesiyle tekrar açabilirsiniz.", Help, "Üst çubuk: Hızlı Tur")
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
