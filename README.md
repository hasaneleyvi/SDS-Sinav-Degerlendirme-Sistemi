# SDS — Sınav Değerlendirme Sistemi

Sınav sonuçlarını (optik okuyucu, açık uçlu ve karma sınavlar) puanlayan, soru ve öğrenme çıktısı (ÖÇ) bazında analiz eden,
MÜDEK sürekli iyileştirme sürecini destekleyen ve resmi raporları PDF / Excel / Word olarak üreten web uygulaması.

- **Kurum:** Selçuk Üniversitesi · Teknoloji Fakültesi · Bilgisayar Mühendisliği
- **Danışman:** Doç. Dr. İlkay ÇINAR
- **Canlı sürüm — ana sistem (temiz kurulum):** https://sds-sinav-degerlendirme.onrender.com — sadece fakülte/bölüm, aktif dönem ve 5 başlangıç hesabı; demo ders / sınav / öğrenci yok.
- **Canlı sürüm — demo / test ortamı:** https://sds-demo.onrender.com — sunum verisi (geçmiş dönemler, 40 sahte öğrenci, örnek sınavlar). Adres Render'ın verdiği ada göre değişebilir (servis adı alınmışsa sonuna ek gelir); panelden kontrol edin.

## Teknolojiler

- .NET 10 · ASP.NET Core · Blazor Web App (Interactive Server)
- MudBlazor (arayüz) · EF Core + SQLite (Code First)
- ClosedXML (Excel) · QuestPDF (PDF) · DocumentFormat.OpenXml (Word) · PdfPig (soru dosyası okuma)
- Cookie Authentication + PasswordHasher · xUnit (testler)
- Yapay zekâ: `IAiService` arayüzü (Demo sağlayıcı veya Claude; sadece öneri yapar, karar kullanıcıda)

## Roller

| Rol | Kapsam |
|---|---|
| Rektörlük (Üniversite Yönetimi) | Fakülteler, Dekanlık hesapları, yedekleme, yapay zekâ ayarları |
| Dekanlık | Kendi fakültesi: bölümler, dönemler, optik şablonlar, notlandırma kuralları, kullanıcılar, raporlar |
| Bölüm Başkanı | Kendi bölümü: Bologna aktarımı, eğitmen atama, değerlendirme durumu, bölüm raporu |
| Öğretim Elemanı | Kendi dersleri: sınav girişi, puanlama, analiz, raporlar |
| Yardımcı Öğretim Elemanı | Ders + dönem bazında atanır; o derste sınav işlemleri |

Tüm yetki kontrolleri sunucuda yapılır.

## Ana özellikler

- Sınav girişi sihirbazı: dosya yükleme → cevap anahtarı (çoklu kitapçık, iptal soru) → veri eşleştirme (hatalı numara önerisi) → not düzenleme (bonus, proje) → öğrenme çıktıları
- Optik şablonlar ve sürümleme; boş / çift / geçersiz işaret yönetimi; kitapçıklar arası soru ve şık eşlemesi
- Değerlendirme planı (Ara Sınav, Final, Bütünleme, Proje, Ödev, Uygulama, Kısa Sınav), Dönem Değerlendirme ve harf notları
- Sınav Başarı Analiz Raporu, Dönem Analiz Raporu, Bölüm ve Fakülte raporları — PDF, Excel, Word (TF-BM-SBA-01/02)
- Bologna aktarımı ve sürümlenen öğrenme çıktıları; soru ↔ ÖÇ eşleştirme (birincil / ikincil, ağırlıklı)
- Yapay zekâ: cevap anahtarı ayrıştırma, ÖÇ eşleştirme önerisi, iyileştirme önerileri (kimliksizleştirilmiş veri, model kaydı)
- Not değişiklik geçmişi (zorunlu gerekçe, geri alma), işlem ve hata kayıtları
- Soru bankası, örnek kâğıtlar, Sürekli İyileştirme (MÜDEK), yedekleme / geri yükleme
- OBİS için notlu Excel

## Yerelde çalıştırma

Gereken: .NET 10 SDK.

```powershell
dotnet run --project Sds.Web        # uygulama (Development)
dotnet test                         # tüm testler (xUnit)
```

Development'ta her açılışta veritabanı silinir ve demo verisi (40 sahte öğrenci, geçmiş dönem sınavları) yeniden kurulur
(`DemoVerisiniSifirla`, sadece Development). Demo hesaplarının şifresi `appsettings.Development.json` → `Demo:Sifre`
(sadece yerel geliştirme için; ilk girişte değiştirilmesi zorunludur).

### Demo hesapları

| Rol | E-posta |
|---|---|
| Rektörlük | rektorluk@selcuk.edu.tr |
| Dekanlık | hornek@selcuk.edu.tr |
| Bölüm Başkanı (BM) | fbasciftci@selcuk.edu.tr |
| Öğretim Elemanı | oinan@selcuk.edu.tr |
| Yardımcı Öğretim Elemanı | zacar@selcuk.edu.tr |

Öğrenci verileri tamamen sentetiktir (KVKK).

## Örnek dosyalar

[Sds.Web/SampleFiles/](Sds.Web/SampleFiles/README.md) — her dosyanın hangi kabul kriterini gösterdiği ve beklenen değerler README'sinde:

- `Hoca/` — gerçek biçimde optik çıktı ve sınıf listesi
- `Demo-Veri/` — demo veritabanının kaynağı
- `Ozel-Durumlar/` — çift işaret, karma, açık uçlu, proje, üç kitapçık
- `Yapay-Zeka/` — soru kitapçığı (PDF / Word)
- `Bologna/` — sentetik Bologna aktarım dosyaları

Geliştirme notları ve kurallar: [CLAUDE.md](CLAUDE.md).

## Canlı sürüm (Render.com, Görev 47 — teslim maddesi T2)

Adresler yukarıdaki **Canlı sürüm** satırlarına yazılır. Ücretsiz planda veri kalıcı değildir (aşağıda "Sağlık kontrolü ve ücretsiz barındırma").

**Görev 51-D (teslim maddesi A-T6: canlı sistemde gereksiz demo kullanıcı / deneme dersi olmamalı, test verisi ayrı ortamda):**
`render.yaml` (Blueprint "sds") iki servis tanımlar; ikisi de aynı depo, aynı `Dockerfile`, ücretsiz plan, Frankfurt:

| Servis | `Sds__DemoVerisiYukle` | Ne kurulur (boş veritabanında) |
|---|---|---|
| `sds-sinav-degerlendirme` (ana sistem) | `false` | Teknoloji Fakültesi · Bilgisayar Mühendisliği · aktif dönem 2026-2027 Güz · notlandırma kuralı · optik şablon Fakülte Formu (2026) · 5 başlangıç hesabı. Ders, sınav, öğrenci **yok**. |
| `sds-demo` (demo / test) | `true` | Development demosuyla aynı veri (3 dönem, Bulut Bilişim geçmiş sınavları, 40 sahte öğrenci, 63,20 …). |

İmajın (`Dockerfile`) varsayılanı **temiz kurulumdur** (Production varsayılanı; Görev 48'de eklenen `Sds__DemoVerisiYukle=true` satırı kaldırıldı).
Servis Blueprint'siz açılırsa demo için panelde `Sds__DemoVerisiYukle=true` elle verilmelidir.

1. [render.com](https://render.com)'da GitHub hesabıyla oturum açın, depoya erişim izni verin.
2. **New → Blueprint** → bu depo (`master`) → Render kökteki `render.yaml`'ı okur (iki servis, Docker, ücretsiz plan, `/saglik`).
3. İstenince her servis için `Sds__BaslangicSifresi` değerini girin (şifre kuralına uygun; bu değer git'te yoktur) → **Apply**.
4. İlk derleme ~5–10 dakika sürer. Bitince `https://<servis-adı>.onrender.com/saglik` → `{"durum":"Sağlıklı"}`.
5. `/giris` → başlangıç hesaplarından biri + panelde girdiğiniz geçici şifre → ilk girişte şifre değiştirilir.

İmaj: kökteki `Dockerfile` (.NET 10 SDK ile yayın, `aspnet:10.0` çalışma imajı; Türkçe kültür `tr-TR`, `TZ=Europe/Istanbul`,
Türkçe karakterli yazı tipleri, `PORT` ortam değişkeni). Ters vekil başlıkları (Görev 51-C) kodda: `X-Forwarded-For` +
`X-Forwarded-Proto`, bilinen vekil listesi boş, zincirdeki ilk (istemci) adres → İşlem Kayıtları'nda Render'ın iç adresi (10.x.x.x)
yerine kullanıcının IP'si. Hangi kipin çalıştığı açılış günlüğünde yazar: `Açılış verisi: …`.
**Görev 48-B:** imajda Blazor betiği (`/_framework/blazor.web.js`) olmalı; yoksa açılır listeler ve düğmeler çalışmaz. `Sds.Web.csproj`'daki
`RequiresAspNetWebAssets=true` bunu garanti eder, Dockerfile betik yoksa derlemeyi durdurur. Kontrol: `https://<servis>/_framework/blazor.web.js` → 200.
Oturum sadece sunucu yeniden başlayınca (uyku / yeni sürüm) düşer; giriş sayfası bunu yazar.
Yerelde denemek için (Docker kuruluysa):

```powershell
docker build -t sds .
docker run --rm -p 8080:8080 -e Sds__BaslangicSifresi="<kurala uygun geçici şifre>" sds                               # ana sistem (temiz)
docker run --rm -p 8081:8080 -e Sds__DemoVerisiYukle=true -e Sds__BaslangicSifresi="<kurala uygun geçici şifre>" sds   # demo / test
# http://localhost:8080/saglik ve http://localhost:8080/giris
```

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

### Sağlık kontrolü ve ücretsiz barındırma (Görev 47-B)

- `GET /saglik` giriş gerektirmez; veritabanına bağlanılabiliyorsa `200 {"durum":"Sağlıklı"}`, değilse `503`. Kişisel veri veya sayı döndürmez.
- `render.yaml` (Render.com Blueprint "sds", Görev 51-D): iki ücretsiz servis, Docker, `healthCheckPath: /saglik`, `ASPNETCORE_ENVIRONMENT=Production`,
  `Sds__VeriKlasoru=/app/veri`; ana sistem `Sds__DemoVerisiYukle=false`, `sds-demo` `true`; `Sds__BaslangicSifresi` değeri **panelden** girilir (`sync: false`, dosyada yok).
- **Ücretsiz planda kalıcı disk yoktur.** Servis ~15 dakika istek gelmezse uyur; uyanınca, yeniden başlatılınca veya yeni sürüm
  yayınlanınca `/app/veri` boş başlar: veritabanı, yedekler ve yapay zekâ ayarı **sıfırlanır**, (servisin kipine göre) temiz kurulum veya
  demo verisi ve başlangıç hesapları **yeniden kurulur** (ilk girişte şifre değişimi yine zorunlu). Kalıcı kullanım için kalıcı diskli plan
  gerekir. Uyuyan servisin ilk açılışı 30–60 saniye sürebilir.
