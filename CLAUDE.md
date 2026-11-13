# SDS — Sınav Değerlendirme Sistemi

Selçuk Üniversitesi geneli için Sınav Değerlendirme Sistemi projesi (Teknoloji Fakültesi Bilgisayar Mühendisliği bitirme/ödev projesi olarak geliştiriliyor).
Teslim: 9 Aralık 2026 · Hedef: 25 Kasım 2026 · Vize demosu: 30 Ekim 2026.

## Öğrenci hakkında (ÇOK ÖNEMLİ)
- Bu benim ilk tam projem. Asıl alanım Flutter/Android; C# ve web konusunda yeniyim.
- Her adımdan sonra ARAPÇA, kısa ve anlaşılır şekilde şu 4 başlıkla açıkla:
  1. Ne yaptık?
  2. Neden yaptık?
  3. Hoca bunu istedi mi? (ZORUNLU / ÖNERİ / BİZİM EKLEME)
  4. Hoca sorarsa ne söylemeliyim? (Türkçe tek cümle)
- Mümkünse Flutter ile karşılaştırarak anlat.
- Teknik terimleri `code` formatında yaz.
- Anlamadığım kodu projeye ekleme; büyük değişiklikten önce planı söyle.

## Teknoloji (DEĞİŞTİRME)
- .NET 10, ASP.NET Core, Blazor Web App (Interactive Server)
- UI: MudBlazor · Veritabanı: EF Core + SQLite (Code First)
- Excel: ClosedXML · PDF: QuestPDF · Test: xUnit · Git + GitHub
- Kimlik: Cookie Authentication + PasswordHasher (ASP.NET Identity KULLANMA)
- Yapay zeka: IAiService arayüzü arkasında (sağlayıcı henüz belli değil)

## Klasör düzeni
- Sds.Web/Components/Pages/ → ekranlar, alt klasörlere ayrılmış (Auth, Courses, Exams, Analysis, Admin)
- Sds.Web/Components/Shared/ → tekrar kullanılan bileşenler
- Sds.Web/Data/Entities/ → veritabanı sınıfları
- Sds.Web/Data/AppDbContext.cs, Data/SeedData.cs
- Sds.Web/Services/ → tüm iş mantığı (hesaplama sayfalarda YOK)
- Sds.Web/SampleFiles/ → sahte optik .txt ve Excel dosyaları
- Sds.Web/App_Data/GidenEpostalar/ → Development'ta "gönderilen" e-postalar (.eml, git'e girmez)
- Sds.Tests/ → xUnit testleri

## Kod kuralları
- Arayüz metinleri Türkçe; kod (sınıf, metot, değişken) İngilizce.
- Sayfalar sadece servis çağırır; hesaplama Services/ içinde.
- Her sınav/not işleminde kullanıcının o derste eğitmen (sorumlu veya yardımcı) ya da dersin bölümünün başkanı olduğu SUNUCUDA kontrol edilir. Menüyü gizlemek yetki kontrolü sayılmaz.
- Optik dosyası sütunları kodda sabit değil, OptikFormSetting tablosundan okunur.
- Türkçe karakterler için dosya kodlaması kontrol edilir (UTF-8, gerekirse Windows-1254).
- Gerçek kişisel veri yok; sadece sahte deneme verisi.
- Her çalışan adımdan sonra anlamlı Türkçe mesajla commit.

## Yönerge özeti (12-11-2026, ZORUNLU)
**Tam metin: [Docs/Yonerge.md](Docs/Yonerge.md)** (içeriği değiştirilmez).

Hoca 12-11-2026'da resmi yönerge gönderdi: **"Sınav Başarısı Analiz ve Değerlendirme Sistemi — Yazılım Geliştirme ve Sistem Gereksinimleri Yönergesi"**. Yönergedeki her madde ZORUNLUDUR ve aşağıdaki eski isteklerle çelişirse **yönerge önce gelir**. Ayrıntı gerektiğinde yönerge metninin kendisine bakılır.
- **Roller:** Dekanlık (fakülte geneli ayarlar, bölümler, dönemler), Bölüm Başkanı (sadece kendi bölümü), Öğretim Elemanı (sadece kendi dersleri), Yardımcı Öğretim Elemanı (ders + dönem bazında, global rol değil).
- **Bologna aktarımı:** dersler / öğrenme çıktıları Bologna sisteminden aktarılır (şimdilik sahte sağlayıcı); öğrenme çıktıları sürümlenir.
- **Sınav bileşenleri:** ara sınav, final, bütünleme, proje, ödev, uygulama, kısa sınav; ağırlıklar ders bazında. Karma sınav (çoktan seçmeli + açık uçlu aynı sınavda).
- **Yapay zeka:** cevap anahtarı ayrıştırma; soru ↔ öğrenme çıktısı eşleştirme (birincil / ikincil); iyileştirme önerileri. AI SADECE ÖNERİ yapar, son kararı kullanıcı verir. Kullanılan model ve sürüm kaydedilir. AI'ya giden veri kimliksizleştirilir (öğrenci adı/numarası gitmez).
- **Not değişiklikleri:** her değişiklikte eski değer, yeni değer, kullanıcı, tarih ve gerekçe (zorunlu) saklanır (Görev 22-B ile karşılandı: GradeChangeLog).
- **Kayıtlar:** denetim kaydı (kim, ne zaman, ne yaptı) ve hata kaydı (Görev 22-A ile karşılandı: AuditLog, ErrorLog).
- **Raporlar:** PDF + Excel + Word.
- **Sürümleme, yedekleme ve geri alma** desteklenir.
- **Güvenlik:** tahmin edilebilir varsayılan şifre yasak (Görev 21-B ile karşılandı).
- **9 kabul kriteri:** aşağıdaki "Kabul Kriterleri" bölümü.

### Kabul Kriterleri (Yönerge Bölüm 8, metin aynen)
"Teslimde aşağıdakiler gösterilmelidir (testlerde mümkün olduğunca gerçek öğrenci verisi yerine sentetik örnek veri kullanılır):"

Durum: ✅ var · 🟡 kısmi · ❌ yok (13-11-2026 itibarıyla koda bakılarak).

| # | Kriter (yönerge metni) | Durum | Mevcut durum (kod) | Görev |
|---|---|---|---|---|
| 1 | Öğretim elemanı başkasının dersine, bölüm başkanı başka bölümlere erişemez. | ✅ | Sunucuda `CourseService.GetCourseForUserAsync` + `DepartmentScope.HeadedDepartmentAsync`; başka bölümün kullanıcısı/şifre talebi de kapalı. | 21-A |
| 2 | Yardımcı öğretim elemanı atanabilir ve yetkisi kaldırılabilir. | ✅ | `CourseInstructor.Role` (Sorumlu/Yardimci), Yardımcı Ekle/Kaldır; yardımcı başka yardımcı atayamaz; kapalı dönemde atama yok. Atama/kaldırma işlem kaydına yazılıyor (`AuditAction.AssistantAssigned/AssistantRemoved`, Yönerge 6) ✅. Yardımcının not değişikliği kendi adıyla not geçmişine yazılıyor ✅. | 21-B, 22 |
| 3 | Bologna değişiklikleri eski kayıtları bozmaz. | ❌ | Bologna aktarımı yok. `LearningOutcome` ders seviyesinde ve sürümsüz: metni değişince geçmiş sınavların ÖÇ raporu da değişir. | 24 |
| 4 | Farklı kitapçıklar doğru puanlanır; boş, çift işaretli ve hatalı numaralı optik kayıtlar yönetilebilir. | 🟡 | Kitapçık: `BookletQuestionMap` ✅. Boş: boşluk/`*` boş sayılır (`ScoringService`) ✅. Hatalı numara: Adım 3 öneri + manuel eşleştirme ✅. Çift işaret: ayrı işlenmiyor (`*` boş sayılıyor) ❌. | 25 |
| 5 | Yapay zekânın yanlış ayrıştırdığı cevap anahtarı düzeltilebilir. | 🟡 | Cevap anahtarı elle girilip düzenlenebiliyor (`AnswerKeyService`); AI ayrıştırma ve `IAiService` henüz yok. | 26 |
| 6 | Bir soru birden fazla öğrenme çıktısıyla ilişkilendirilebilir. | ✅ | `OutcomeQuestion` benzersiz indeksi (ExamId, LearningOutcomeId, QuestionNo) → bir soru birden çok ÖÇ'ye bağlanabilir. Birincil/ikincil ve puan dağılımı / çift sayım önleme (Yönerge 4) yok. | 14 (+27) |
| 7 | Not düzeltmeleri istatistiklere doğru yansır; arşivdeki dönemler yeni ayarlardan etkilenmez. | 🟡 | Bonus/itiraz/proje `ScoreRow.DisplayScore` üzerinden `StatisticsService`'e yansıyor ✅. Notlandırma kuralı dönem bazında, kapalı dönemde değiştirilemez ✅. Not değişiklik geçmişi (eski/yeni/nihai, kullanıcı, tarih, zorunlu gerekçe) + tekil değişikliği geri alma; geri alma sonrası DisplayScore ve istatistikler testle doğrulandı ✅ (Görev 22-B). Optik ayarları ve öğrenme çıktıları sürümsüz ❌. Tüm ekranlar (analiz raporu, dönem değerlendirme) için yansıma: kontrol edilmeli. | 22, 24, 25 |
| 8 | Yapay zekâ önerileri gerçek sayısal analizlerle tutarlıdır. | ❌ | AI önerisi yok. | 28 |
| 9 | İndirilen raporlardaki değerler ekrandakilerle aynıdır. | 🟡 | Sadece OBİS notlu Excel (`/sinav/{id}/excel`) var; analiz raporu sadece ekranda. PDF (QuestPDF) ve Word yok. Excel ↔ ekran eşitliği: kontrol edilmeli. | 29 |

## Hocanın ilk istekleri (yönergeden önce; çelişirse yönerge geçerli)
- E-posta + şifre girişi, ilk girişte şifre değişimi, şifre sıfırlama talepleri.
- Akademik dönemler; geçmiş notlar ve analizler saklanır.
- Ders içinde Vize/Final/Bütünleme + Dönem Değerlendirme (en az 2 sınav sonra).
- Çoktan seçmeli (optik) ve açık uçlu (soru bazlı puan) sınav.
- 5 adımlı sihirbaz: Dosya Yükleme → Cevap Anahtarı (çoklu kitapçık, iptal soru) → Veri Eşleştirme (hatalı numara önerisi) → Not Düzenleme (bonus, proje notu) → Öğrenme Çıktıları (kitapçık soru eşleştirme).
- Analiz raporu, resmi Excel formu (TF-BM-SBA-01/02), OBİS için notlu Excel, PDF.
- Yapay zeka: soru ↔ öğrenme çıktısı eşleştirme ve sınav değerlendirme yorumu.

## Teknoloji notu
Hocanın zorunlu tuttuğu tek teknoloji ASP.NET'tir. Blazor, MudBlazor, EF Core, SQLite ve diğer tüm kütüphaneler bizim seçimimizdir; açıklamalarda BİZİM EKLEME olarak etiketlenmelidir.

## Yetkiler (Görev 21 sonrası)
| İşlem | Dekanlık (Admin) | Bölüm Başkanı | Öğretim Elemanı | Yardımcı (ders bazında) |
|---|---|---|---|---|
| Bölümler, başkan atama | ✔ | — | — | — |
| Dönem ekleme / Aktif Yap | ✔ | — | — | — |
| Dönem listesi, Dersleri Aktar | tüm bölümler | kendi bölümü | — | — |
| Optik ayarları, Notlandırma Kuralları | düzenler | sadece görür (kilitli) | — | — |
| Kullanıcılar, şifre talepleri | tüm bölümler | kendi bölümü (Dekanlık ve başkan hariç) | — | — |
| Derse sorumlu eğitmen atama | tüm dersler | kendi bölümü | — | — |
| Yardımcı ekle / kaldır | — | kendi bölümü | dersin sorumlusu ise | ✘ |
| Sınav, puanlama, eşleştirme, analiz, rapor | — | kendi bölümü | kendi dersleri | o ders + dönem |
| Not Değişiklik Geçmişi (görme) | tüm sınavlar (salt okunur) | kendi bölümü | kendi dersleri | o ders + dönem |
| Not değişikliğini geri alma | — | kendi bölümü | kendi dersleri | o ders + dönem |
| İşlem Kayıtları, Hata Kayıtları | ✔ | — | — | — |

## Demo Hesapları
Şifre: SADECE Development ortamında `appsettings.Development.json` → `Demo:Sifre` = `Sds12345*` (ilk girişte şifre değişimi zorunlu). Production'da sabit şifre yoktur: hesaplar rastgele geçici şifre alır, sadece ilk Dekanlık hesabının şifresi konsola bir kez yazılır.
Dönem: 2026-2027 Güz. Geçmiş (kapalı) dönem: 2025-2026 Bahar. Fakülte: Teknoloji Fakültesi.

E-posta biçimi: adın ilk harfi + soyadı (unvansız, küçük harf, Türkçe karakter yok). Tüm adlar hayalidir.

| E-posta | Rol | Ad Soyad | Bölüm | Verdiği ders |
|---|---|---|---|---|
| hkaplan@selcuk.edu.tr | Admin (Dekanlık) | Prof. Dr. Hüseyin Kaplan | — | — |
| myildirim@selcuk.edu.tr | BolumBaskani | Prof. Dr. Murat Yıldırım | BM | Büyük Veri Analitiği (3301778) |
| saydogan@selcuk.edu.tr | OgretimUyesi | Dr. Öğr. Üyesi Şükrü Aydoğan | BM | Bulut Bilişim (3301767) |
| ekaratas@selcuk.edu.tr | OgretimUyesi | Dr. Öğr. Üyesi Elif Karataş | BM | Veri Bilimi (3301753) |
| myalin@selcuk.edu.tr | OgretimUyesi | Arş. Gör. Mert Yalın (10009) | BM | — (yardımcı atama denemesi için) |
| akurt@selcuk.edu.tr | BolumBaskani | Prof. Dr. Ahmet Kurt (10007) | EEM | — |
| coz@selcuk.edu.tr | OgretimUyesi | Dr. Öğr. Üyesi Canan Öz (10008) | EEM | Devre Analizi (3302101, 2. sınıf) |

Bölümler: Bilgisayar Mühendisliği (BM), Elektrik-Elektronik Mühendisliği (EEM).
Öğrenciler: 40 sahte öğrenci, 233011001 – 233011040.

## İlerleme
- 29-10-2026: Görev 8 (9884676) Veri eşleştirme ve puanlama: StudentMatch, ExamScore, MatchingService, ScoringService, StepMatching.razor. Görev 9 (73b318b) Not düzenleme, istatistikler (n-1), OBİS Excel (GET /sinav/{examId}/excel), StepGrades.razor, sihirbaz CurrentStep'ten açılıyor. Faz 0 tamamlandı.
- 29-10-2026: Görev 10 Demo verisi (gerçek ders kodları, yeni e-posta biçimi) ve giriş/şifre değiştirme sayfası görünümü (iki sütunlu AuthLayout, sadece CSS).
- 31-10-2026: Optik form ayarları sayfası (c5c32ab). Ders ekleme, sadece aktif dönem (d816fe4, 68509f6). Şifre sıfırlama talepleri, demo sicil 10001–10004 (68eeeb3, 97dfc9b). Soru bazlı analiz (75e4b99). Arayüz düzeltmeleri: sınıf listesi, Türkçe `MudLocalizer`, kitapçık seçimi (d7867c1). Uygulama yeniden başlatılınca oturum sonlandırılır (c268a71). Yeni arayüz tasarımı (32a5ffe, 476fb74). DemoVerisiniSifirla, sadece Development (c681e1f). Test sayısı: 159.
- Görev 11 (fb9f1d3, düzeltme 03b183d): Adım 3 manuel eşleştirme (Seçili Kayıtları Eşleştir, Bekleyen Eşleştirmeler, Göz ardı et, Girmedi, Renk Kodları).
- Görev 12 (33c52ab): Adım 4 puan dağılımı grafiği.
- Görev 13 (71bb5c1): Adım 4 bonus, itiraz (düzeltilmiş puan), proje notu (oranlı, örn. %80 sınav – %20 proje).
- Görev 14 (63240dc): Adım 5 öğrenme çıktıları + kitapçık soru eşleştirme.
- Görev 15 (bbc1a33): İptal edilen soru (iki yöntem) + stepper, Görüntüle butonu, matris düzeltmeleri.
- Görev 16 (7daed18): Açık uçlu sınav (soru bazlı puan).
- Görev 17 (92e33b8, düzeltme f0d46bf): Sınavı Düzenle + şifreyle silme. Görev 17-B (ef81074): not girişinde Enter ile sonraki hücreye geçiş.
- Görev 18 (95ccd84, düzeltme 1d4a14f): Sınav Başarı Analiz Raporu (/sinav/{id}/analiz).
- 11-11-2026: Görev 19 (61a8ae1) Kullanıcı Yönetimi (/yonetim/kullanicilar), Dönem Yönetimi (/yonetim/donemler, Dersleri Aktar), dersin eğitmenleri, Derslerim dönem seçici, kapalı dönem salt okunur (sunucuda GetExamForEditAsync / GetCourseForEditAsync). Demo: geçmiş dönem 2025-2026 Bahar, Bulut Bilişim tamamlanmış Vize (DemoPastTermSeeder). Migration: AddUserNamesAndEmployeeNumberIndex. Test sayısı: 390.
- Görev 19-B (740d8a5): Dönem Yönetimi — öğretim yılı açılır liste, aynı döneme aktarım engeli.
- Görev 20 (7ce4d81): Notlandırma kuralları (dönem bazında Vize/Final ağırlıkları + harf aralıkları, /yonetim/notlandirma), Dönem Değerlendirme ve harf notları. Migration: AddGradingRules.
- 12-11-2026: Görev 21-A (4b92305): Fakülte/Bölüm yapısı (Faculty, Department; Course.DepartmentId zorunlu, User.DepartmentId Admin için boş), /yonetim/bolumler (bölüm ekle/düzenle, başkan ata), bölüm bazlı yetkiler, dönem/optik/notlandırma düzenleme Dekanlığa taşındı, Kullanıcılar'a Bölüm sütunu + filtre. Migration: AddFacultiesAndDepartments (mevcut veriler BM'ye).
- Görev 21-B (195bc60): Yardımcı öğretim elemanı (CourseInstructor.Role: Sorumlu/Yardimci; Yardımcı Ekle/Kaldır), rastgele geçici şifre (TemporaryPasswordGenerator, bir kez gösterim + Kopyala), AccountSettings / Hesap:VarsayilanSifre kaldırıldı, Demo:Sifre sadece Development. Migration: AddCourseInstructorRole.
- Görev 21-C (17f6641): Dönemler'de Ders Sayısı başkan için bölüm bazlı; geçici şifre e-postası (IEmailService: Development'ta App_Data/GidenEpostalar'a .eml, SMTP sadece Production + "Eposta" ayarı dolu). Test sayısı: 499.
- 13-11-2026: Görev 22-A (9ae4d98): İşlem kaydı (AuditLog, `IAuditService` tek yer; giriş/çıkış, şifre, kullanıcı, bölüm, dönem, ders eğitmeni, yardımcı, notlandırma, optik, sınav oluştur/tamamla/düzenle/sil, OBİS Excel) + hata kaydı (ErrorLog; HTTP: `ErrorLogExceptionHandler` + /Error, Blazor: `SdsErrorBoundary` MainLayout'ta). /yonetim/islem-kayitlari ve /yonetim/hata-kayitlari (sadece Dekanlık). Migration: AddAuditAndErrorLogs. Test sayısı: 525.
- Görev 22-B (69c4968): Not değişikliği geçmişi (GradeChangeLog, `IGradeHistoryService` tek yer: BeginAsync → işlem → CompleteAsync), zorunlu gerekçe (sunucuda), "Değişiklik Gerekçesi" penceresi (`ChangeReasonDialog`), Adım 4'te geçmiş ikonu + Not Geçmişi penceresi, /sinav/{id}/not-gecmisi (ders kartı ⋮ → Not Değişiklik Geçmişi, Geri Al), İşlem Kayıtları'ndan Geçmiş bağlantısı. Migration: AddGradeChangeLogs. Test sayısı: 549.
- Görev 22-C: İşlem Kayıtları'nda not değişikliği satırlarına açıklamadan ayrı, belirgin "Not Geçmişi" butonu (ikon + primary renk) → /sinav/{id}/not-gecmisi (tarayıcı testi düzeltmesi).
- Bilinen sorun: Windows Smart App Control bazen Sds.Tests\bin içindeki Sds.Web.dll dosyasını engelliyor (FileLoadException 0x800711C7); kodla ilgili değil.

## Önemli kurallar / kararlar
- Soru başarısı ve çıktı başarısı tek fonksiyondan hesaplanır: `LearningOutcomeService.ResultForAQuestion`.
- Şifre doğrulaması tek yerde: `AuthService.IsPasswordCorrect`.
- Sınavı/dersi değiştiren her işlem `GetExamForEditAsync` / `GetCourseForEditAsync` kontrolünden geçer (yetki + kapalı dönem). Tüm ders/sınav yetkisi `CourseService.GetCourseForUserAsync` içinde.
- Bölüm başkanlığı cookie'deki rolden değil, veritabanından okunur: `DepartmentScope.HeadedDepartmentAsync` (`Department.HeadUserId`). Başkan değişince eski başkan hemen yetkisini kaybeder (menü bir sonraki girişte güncellenir).
- Bölüm Başkanı rolü sadece /yonetim/bolumler'den verilir (kullanıcı formundan verilemez); bölüm başkanı pasifleştirilemez, rolü/bölümü formdan değişmez. Bir bölümün tek başkanı olur.
- Yardımcılık ders + dönem bazındadır; ders aktarımında yardımcılar kopyalanmaz. Kapalı dönemde yardımcı eklenemez/kaldırılamaz.
- Varsayılan şifre YOK: yeni kullanıcı, Şifreyi Sıfırla ve Şifremi Unuttum onayı `TemporaryPasswordGenerator` ile rastgele geçici şifre üretir (en az 12 karakter, karışan 0/O/1/l/I yok), sadece bir kez gösterilir, veritabanında sadece hash. Şifre loglara/konsola yazılmaz.
- Gerçek e-posta sadece Production + SMTP ayarı doluyken gider; Development'ta asla (demo adresleri gerçek alan adında).
- Örnek dosyada doğru kitapçık eşleştirmesi: B = A + 3 (A23→1, A24→2, A25→3).
- Kullanıcılar silinmez, pasifleştirilir; dönemler ve bölümler silinmez.
- İşlem kaydı tek yerden yazılır: `IAuditService.LogAsync` (servislerde, işlem başarıyla kaydedildikten SONRA). Şifre, geçici şifre ve hash ASLA kayda yazılmaz. Kayıtlar silinmez/değiştirilmez; kullanıcı adı kayıt anında kopyalanır. İşlem ve hata kayıtlarını sadece Dekanlık görür (sayfada `[Authorize(Roles=Admin)]` + serviste `AuditService.CanView`).
- Hata kaydı kendi veritabanı bağlantısıyla yazılır (`ErrorLogService`, singleton) ve asla exception fırlatmaz; kullanıcı sadece genel Türkçe mesajı görür.
- **Not değişikliği kuralı (bizim yorumumuz, Görev 22-B):** Sınav ilk kez girilirken (Taslak) yapılan girişler "değişiklik" sayılmaz, gerekçe istenmez, geçmiş yazılmaz. Sınav Tamamlandı olduktan sonra (Sınavı Düzenle) yapılan HER not değişikliğinde gerekçe ZORUNLUDUR (en az 5 karakter; arayüzde Kaydet pasif, sunucuda `GradeHistoryService.ValidateReason` ile reddedilir).
  - Tekil değişiklik (bonus, manuel puan, açık uçlu soru puanı): Kaydet → "Değişiklik Gerekçesi" penceresi, değişen satırlar eski → yeni listelenir; değişen her öğrenci × alan için bir satır.
  - Toplu yeniden puanlama (cevap anahtarı, iptal, eşleştirme, proje notu dosyası): tek gerekçe; sadece nihai puanı (DisplayScore) değişen HER öğrenci için ayrı satır, aynı `OperationGroupId` ile.
  - Değişiklik yoksa satır yazılmaz. Her değişiklik ayrıca işlem kaydına özet yazılır ("Vize: 3 öğrencinin notu değişti"). Kapalı dönemde değişiklik ve geri alma engelli.
  - Tamamlanmış sınavda Adım 3 "İleri" yeniden puanlama yapmaz (puanlar her eşleştirme değişikliğinde gerekçeyle zaten yeniden hesaplanır).
- **Geri alma kuralı (Görev 22-B):** Not Değişiklik Geçmişi'nde sadece TEKİL satırlar (bonus, manuel puan, soru puanı) geri alınabilir; gerekçe zorunlu; alan eski değere döner, puan ve istatistikler okunurken yeniden hesaplanır; geri alma yeni bir satırdır (`RevertedLogId` dolu) + işlem kaydı. Alan hâlâ o kaydın YeniDeger'ine eşit değilse geri alınamaz ("Bu değer sonradan tekrar değişti"). Toplu yeniden puanlama satırları (cevap anahtarı, iptal, eşleştirme, proje dosyası) geri alınamaz — Sınavı Düzenle ile tekrar değiştirilir. Geri alma satırı ve zaten geri alınmış satır tekrar geri alınamaz.
- Not geçmişini görme: sınavın sorumlu ve yardımcı eğitmeni, bölüm başkanı (kendi bölümü) ve Dekanlık (tüm sınavlar, sadece görüntüleme; İşlem Kayıtları'ndaki "Geçmiş" bağlantısı). Geri alma: sınavı düzenleyebilen kullanıcı (`GetExamForEditAsync`). Not geçmişi sınav silinince silinir; silme işleminin kendisi işlem kaydında kalır.
- AI: hocanın API anahtarı ~10 gün sonra gelecek (yaklaşık 21-11-2026); o zamana kadar `IAiService` + geçici sağlayıcı ile ilerlenir.

## Kalan görevler (bu sırayla)
1. Görev 23: Ders değerlendirme planı (tüm bileşenler, ders bazında ağırlık) + karma sınav + Dönem Analiz Raporu + önceki dönemlerle karşılaştırma.
2. Görev 24: Bologna aktarımı (sahte sağlayıcı) + öğrenme çıktısı sürümleme.
3. Görev 25: Optik çift işaret + çoklu şablon.
4. Görev 26: AI-1 cevap anahtarı ayrıştırma.
5. Görev 27: AI-2 soru ↔ çıktı eşleştirme (birincil/ikincil) + genişletilmiş ÖÇ analizi.
6. Görev 28: AI-3 iyileştirme önerileri + MÜDEK.
7. Görev 29: Raporlar PDF/Excel/Word + resmi form TF-BM-SBA-01/02.
8. Görev 30: Soru bankası + yedekleme.

## Açık notlar
- Pasifleştirilen kullanıcının açık oturumu çıkış yapana kadar sürüyor (Faz 4'te bakılacak).
- Yönerge tam metni Docs/Yonerge.md'de; 9 kabul kriteri ve durumları yukarıdaki "Kabul Kriterleri" tablosunda (her görev sonunda güncellenmeli).
