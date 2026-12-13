# SDS — Sınav Değerlendirme Sistemi

Selçuk Üniversitesi için sınav değerlendirme sistemi (ASP.NET Core / Blazor Web App, .NET 10, SQLite).
Geliştirme notları ve kurallar: [CLAUDE.md](CLAUDE.md) · örnek dosyalar ve sunum senaryosu: [Sds.Web/SampleFiles/README.md](Sds.Web/SampleFiles/README.md).

## Geliştirme (Development)

```powershell
dotnet run --project Sds.Web
```

Development'ta her açılışta veritabanı silinir ve demo verisi yeniden kurulur (`DemoVerisiniSifirla`, sadece Development).
Demo hesaplarının şifresi `appsettings.Development.json` → `Demo:Sifre`.

## Production kurulumu (Görev 45, teslim maddeleri T6 ve T7)

### Ne olur?

- Veritabanı **hiçbir açılışta silinmez**. Migration'lar her açılışta otomatik uygulanır.
- Veritabanı boşsa (ilk açılış) **sadece temel yapı** kurulur: Selçuk Üniversitesi · Teknoloji Fakültesi · Bilgisayar Mühendisliği (BM) ·
  aktif dönem **2026-2027 Güz** · varsayılan optik şablon **Fakülte Formu (2026)** · varsayılan notlandırma kuralı
  (Ara Sınav %40 + Final %60, AA 88 … FF). Öğrenci, ders, sınav ve not **yoktur**.
- Her rol için bir **başlangıç hesabı** oluşturulur (aşağıda). Hesaplar zaten varsa tekrar oluşturulmaz.
- Demo verisi **yüklenmez** (isteğe bağlı açılabilir, aşağıda).

### Ayarlar

Hepsi `appsettings.json`'a veya ortam değişkenine yazılabilir. Ortam değişkeninde `:` yerine `__` (iki alt çizgi) kullanılır.

| Ayar | Ortam değişkeni | Varsayılan | Açıklama |
|---|---|---|---|
| — | `ASPNETCORE_ENVIRONMENT` | `Production` | `Production` olmalı (Development veritabanını her açılışta siler). |
| — | `ASPNETCORE_URLS` | `http://localhost:5000` | Dinlenecek adres, ör. `http://0.0.0.0:8080`. |
| `Sds:VeriKlasoru` | `Sds__VeriKlasoru` | (yok → uygulama klasörü) | **Kalıcı veri klasörü** (kalıcı disk). İçine: `sds.db` (veritabanı), `Backups/` (yedekler), `Anahtarlar/` (DataProtection anahtarları — yapay zekâ API anahtarı bunlarla şifreli), `GidenEpostalar/` (SMTP yoksa e-postalar). |
| `Sds:VeritabaniDosyasi` | `Sds__VeritabaniDosyasi` | `{VeriKlasoru}/sds.db` | Veritabanı dosyası ayrı bir yerde olacaksa. |
| `Yedekleme:Klasor` | `Yedekleme__Klasor` | `{VeriKlasoru}/Backups` | Yedek klasörü (göreli yol veri klasörüne göre). |
| `Yedekleme:OtomatikYedek` | `Yedekleme__OtomatikYedek` | `true` | Açılışta günde bir otomatik yedek (en yeni 10 tanesi kalır). |
| `Sds:AnahtarKlasoru` | `Sds__AnahtarKlasoru` | `{VeriKlasoru}/Anahtarlar` | DataProtection anahtar halkası. **Silinirse kayıtlı yapay zekâ API anahtarı çözülemez** (Rektörlük yeniden girer). |
| `Sds:BaslangicSifresi` | `Sds__BaslangicSifresi` | (yok) | Başlangıç hesaplarının **ortak geçici şifresi**. Şifre kuralına uymalı (en az 8 karakter, büyük + küçük harf, rakam, özel karakter). Verilmezse her hesaba **ayrı rastgele** şifre üretilir ve **sadece ilk açılışta** sunucu konsoluna (log) bir kez yazılır. Bu değeri git'e veya `appsettings.json`'a yazmayın; ortam değişkeni / sunucunun gizli ayarı olarak verin. |
| `Sds:DemoVerisiYukle` | `Sds__DemoVerisiYukle` | `false` (Production) | `true` → demo verisi (dersler, 40 sahte öğrenci, geçmiş dönem sınavları) **sadece veritabanı boşken bir kez** yüklenir; sonra sıfırlanmaz. Hocanın canlı sitede denemesi için. |
| `Eposta:*` | `Eposta__Host` … | boş | SMTP (geçici şifre e-postaları). Boşsa e-postalar `GidenEpostalar/` klasörüne `.eml` olarak yazılır. |

`ConnectionStrings:DefaultConnection` de hâlâ kullanılabilir; `Sds:VeriKlasoru` veya `Sds:VeritabaniDosyasi` verilirse onlar önce gelir.
Yapay zekâ sağlayıcısı ve API anahtarı ayar dosyasına yazılmaz: Rektörlük → Yapay Zekâ Ayarları ekranından girilir (veritabanında şifreli).

### Başlangıç hesapları

| Rol | E-posta | Not |
|---|---|---|
| Rektörlük (Üniversite Yönetimi) | rektorluk@selcuk.edu.tr | Fakülteler, Dekanlık hesapları, yedekleme, yapay zekâ ayarları |
| Dekanlık | hornek@selcuk.edu.tr | Teknoloji Fakültesi'nin Dekanlık hesabı; ders verdiği bölüm BM |
| Bölüm Başkanı | fbasciftci@selcuk.edu.tr | Bilgisayar Mühendisliği bölüm başkanı |
| Öğretim Elemanı | oinan@selcuk.edu.tr | — |
| Yardımcı Öğretim Elemanı | zacar@selcuk.edu.tr | Hesap "Öğretim Elemanı" rolündedir; yardımcılık ders + dönem bazındadır (dersin sorumlusu "Yardımcı Ekle" ile atar). |

Şifreler bu dosyada, kodda ve git'te **yoktur**.

### İlk giriş adımları

1. Kalıcı klasörü belirleyin ve (isteğe bağlı) ortak geçici şifreyi ortam değişkeni olarak verin.
2. Uygulamayı ilk kez başlatın. Konsolda (log) şu satırlar bir kez görünür:
   `Başlangıç hesabı oluşturuldu (Dekanlık): hornek@selcuk.edu.tr · geçici şifre (bir kez gösterilir): …`
   (`Sds:BaslangicSifresi` verildiyse şifre yazılmaz: "ayardaki ortak şifre").
3. Rastgele şifreleri güvenli bir yere not edin; log'u paylaşmayın. Sonraki açılışlarda bu satırlar tekrar yazılmaz.
4. Her hesap ilk girişte **şifresini değiştirmek zorundadır** (yeni şifre kuralı ekranda listelenir); değiştirmeden hiçbir sayfa açılmaz.
5. Önerilen sıra: Rektörlük (yedekleme, yapay zekâ ayarı) → Dekanlık (notlandırma kuralı, optik şablon, kullanıcılar) →
   Bölüm Başkanı (Bologna'dan dersleri getir, eğitmen ata) → Öğretim Elemanı (sınav girişi).
6. Şifre unutulursa: "Şifremi Unuttum" talebi üst yetkiliye gider (Öğretim Elemanı → Bölüm Başkanı → Dekanlık → Rektörlük).

### Yerelde Production denemesi (PowerShell)

```powershell
dotnet publish Sds.Web -c Release -o C:\sds-yayin
$env:ASPNETCORE_ENVIRONMENT = "Production"
$env:ASPNETCORE_URLS = "http://localhost:5089"
$env:Sds__VeriKlasoru = "C:\sds-veri"
# İsteğe bağlı: $env:Sds__BaslangicSifresi = "<kurala uygun geçici şifre>"
# İsteğe bağlı: $env:Sds__DemoVerisiYukle = "true"
cd C:\sds-yayin
dotnet Sds.Web.dll
```

`dotnet run` yerine yayınlanmış çıktı kullanılır (`launchSettings.json` ortamı Development'a çeker; MudBlazor dosyaları yayın çıktısında).
`appsettings.Development.json` yayına girer ama Production'da okunmaz. Yerel `Backups/` ve `App_Data/` yayına girmez.
