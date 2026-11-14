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
- Soru dosyası okuma (Görev 26): PDF → PdfPig (Apache-2.0, tek küçük okuma paketi) · Word .docx → DocumentFormat.OpenXml (ClosedXML ile zaten gelir)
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
- Optik dosyası sütunları kodda sabit değil, Dekanlığın tanımladığı optik şablonlarından (`OptikTemplate` + sürüm `OptikFormSetting`) okunur.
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
- **Raporlar:** PDF + Excel + Word (bu yüzden Dönem Analiz Raporu Excel'i ZORUNLU; PDF ve Word Görev 29).
- **Sürümleme, yedekleme ve geri alma** desteklenir.
- **Güvenlik:** tahmin edilebilir varsayılan şifre yasak (Görev 21-B ile karşılandı).
- **9 kabul kriteri:** aşağıdaki "Kabul Kriterleri" bölümü.

### Kabul Kriterleri (Yönerge Bölüm 8, metin aynen)
"Teslimde aşağıdakiler gösterilmelidir (testlerde mümkün olduğunca gerçek öğrenci verisi yerine sentetik örnek veri kullanılır):"

Durum: ✅ var · 🟡 kısmi · ❌ yok (14-11-2026, Görev 27 sonrası koda bakılarak doğrulandı).

Özet: ✅ 1, 2, 3, 4, 5 (demo sağlayıcıyla), 6 · 🟡 7 (optik sürümleme ✅; analiz raporu yansıması kontrol edilmeli), 9 (PDF/Word → Görev 29) · ❌ 8 (→ Görev 28).

| # | Kriter (yönerge metni) | Durum | Mevcut durum (kod) | Görev |
|---|---|---|---|---|
| 1 | Öğretim elemanı başkasının dersine, bölüm başkanı başka bölümlere erişemez. | ✅ | Sunucuda `CourseService.GetCourseForUserAsync` + `DepartmentScope.HeadedDepartmentAsync`; başka bölümün kullanıcısı/şifre talebi de kapalı. Görev 23-D: bölüm başkanı kendi bölümünde de eğitmeni olmadığı derste sadece görüntüler (`GetCourseForEditAsync` / `GetExamForEditAsync` dersin eğitmeni değilse Forbidden; yardımcıyı sadece sorumlu atar); testle doğrulandı. | 21-A, 23-D |
| 2 | Yardımcı öğretim elemanı atanabilir ve yetkisi kaldırılabilir. | ✅ | `CourseInstructor.Role` (Sorumlu/Yardimci), Yardımcı Ekle/Kaldır; yardımcı başka yardımcı atayamaz; kapalı dönemde atama yok. Atama/kaldırma işlem kaydına yazılıyor (`AuditAction.AssistantAssigned/AssistantRemoved`, Yönerge 6) ✅. Yardımcının not değişikliği kendi adıyla not geçmişine yazılıyor ✅. | 21-B, 22 |
| 3 | Bologna değişiklikleri eski kayıtları bozmaz. | ✅ | Görev 24: Bologna aktarımı (deneme sağlayıcı, sadece onaylanan değişiklikler) + ÖÇ sürümleme (`OutcomeStore`). Metin değişince eski ÖÇ kaydı emekli edilir, aynı kodla yeni sürüm açılır; çıkarılan ÖÇ emekli edilir (silinmez). Tamamlanmış sınav bağlantıları eski sürümde kalır, taslak sınavınkiler yeni sürüme taşınır. Bologna güncellemesinden önce ve sonra: 2025-2026 Bahar Bulut Bilişim ÖÇ1 %88,2 · ÖÇ2 %88,2 · ÖÇ3 %86,8, Dönem Değerlendirme 63,20; aktif dönemde tamamlanmış sınavların ÖÇ sonuçları ve analiz raporu AYNI (testle doğrulandı). Gerçek Bologna API'si yok (danışmana soruldu). | 24 |
| 4 | Farklı kitapçıklar doğru puanlanır; boş, çift işaretli ve hatalı numaralı optik kayıtlar yönetilebilir. | ✅ | Kitapçık: `BookletQuestionMap` ✅. Boş / çift / geçersiz (Görev 25-A): şablonun boş karakterleri (boşluk + `-`) ve çift karakteri (`*`), kural tek yerde `OptikMarks`; Doğru/Yanlış/Boş/Çift/Geçersiz, çift ve geçersiz 0 puan; Adım 4 uyarı kutusu + liste, Soru Analizi ve Excel'de Çift sütunu (test: `optik-cift-isaret-ornek.txt`) ✅. Hatalı numara: Adım 3 öneri + manuel eşleştirme ✅. | 25 |
| 5 | Yapay zekânın yanlış ayrıştırdığı cevap anahtarı düzeltilebilir. | ✅ | Görev 26: Adım 2 "Soru dosyasından (Yapay Zekâ)" (`AiAnswerKeyService`, `IAiService` + `DemoAiService`). Öneri tabloda düzeltilir, "Anahtarı Onayla" ile kaydedilir; onaysız kesinleşmez, okunamayan soru uydurulmaz (doldurulmadan onaylanamaz). Düzeltmeler "AI: D → Öğretim elemanı: C" olarak `BookletQuestion`'da ve işlem kaydında; model ve sürüm `AiRequestLog`'da; metin kimliksizleştirilir. Örnek: `SampleFiles/AI/soru-kitapcigi-A.pdf` (S7 okunamadı, S14 düşük güven; onay sonrası Ahmet 72, ortalama 62,74 — testle doğrulandı). Gerçek sağlayıcı ~28-11-2026 (aynı arayüz). | 26 |
| 6 | Bir soru birden fazla öğrenme çıktısıyla ilişkilendirilebilir. | ✅ | `OutcomeQuestion` benzersiz indeksi (ExamId, LearningOutcomeId, QuestionNo) → bir soru birden çok ÖÇ'ye bağlanabilir; karma sınavda ÇS ve açık uçlu sorular aynı matriste (Görev 23-B). Görev 27 (Yönerge §4): her ilişkide rol (Birincil/İkincil), ağırlık (%), gerekçe ve kaynak (Yapay zekâ / Öğretim elemanı); soru başına ağırlık toplamı 100, en fazla bir birincil (`OutcomeWeights`); ÖÇ puanı ağırlıklı → çift sayım yok (`OutcomeAnalysis`); yapay zekâ önerisi Kabul / Düzenle / Sil (`AiOutcomeService`) — testle doğrulandı. | 14, 27 |
| 7 | Not düzeltmeleri istatistiklere doğru yansır; arşivdeki dönemler yeni ayarlardan etkilenmez. | 🟡 | Bonus/itiraz/proje `ScoreRow.DisplayScore` üzerinden `StatisticsService`'e yansıyor ✅. Notlandırma kuralı dönem bazında, kapalı dönemde değiştirilemez ✅. Değerlendirme planı (varsayılan: dönemin kuralında; derse özel: dersin kendisinde, ders döneme bağlı) dönem bazında saklanır; kapalı dönemde ne varsayılan ne derse özel plan değişir; aktif dönemin varsayılan planı değişince geçmiş dönemin Dönem Değerlendirmesi aynı kalır (demo 63,20 / %82,5) — testle doğrulandı ✅ (Görev 23-A). Bonus düzeltmesi Dönem Değerlendirme'ye yansıyor (test) ✅. Not değişiklik geçmişi (eski/yeni/nihai, kullanıcı, tarih, zorunlu gerekçe) + tekil değişikliği geri alma; geri alma sonrası DisplayScore ve istatistikler testle doğrulandı ✅ (Görev 22-B). Öğrenme çıktıları sürümlenir; kapalı dönem ve tamamlanmış sınavların ÖÇ sonuçları Bologna/elle değişiklikten etkilenmez (test) ✅ (Görev 24). Optik şablonları sürümlenir (Görev 25-C, `OptikTemplateStore`): tamamlanmış sınav ve kapalı dönem eski sürümde kalır, puanları değişmez (test) ✅. Analiz raporu için yansıma: kontrol edilmeli. | 22, 23-A, 24, 25 |
| 8 | Yapay zekâ önerileri gerçek sayısal analizlerle tutarlıdır. | ❌ | AI önerisi yok. | 28 |
| 9 | İndirilen raporlardaki değerler ekrandakilerle aynıdır. | 🟡 | OBİS notlu Excel (`/sinav/{id}/excel`) ve Dönem Analiz Raporu Excel (`/dersler/{id}/donem-analiz/excel`) var; Dönem Analiz Excel ekrandaki ile AYNI `TermAnalysis` nesnesinden yazılır ve hücre değerleri testle ekranla karşılaştırıldı ✅ (Görev 23-C). Sınav Analiz Raporu (`/sinav/{id}/analiz`) sadece ekranda; PDF (QuestPDF paketi henüz eklenmedi) ve Word yok. Sınav analizi Excel ↔ ekran eşitliği: kontrol edilmeli. | 29 |

## Hocanın ilk istekleri (yönergeden önce; çelişirse yönerge geçerli)
- E-posta + şifre girişi, ilk girişte şifre değişimi, şifre sıfırlama talepleri.
- Akademik dönemler; geçmiş notlar ve analizler saklanır.
- Ders içinde Vize/Final/Bütünleme + Dönem Değerlendirme (en az 2 sınav sonra). (Görev 23-A ile yönergeye göre genişletildi: plandaki tüm bileşenler tamamlanınca açılır.)
- Çoktan seçmeli (optik) ve açık uçlu (soru bazlı puan) sınav.
- 5 adımlı sihirbaz: Dosya Yükleme → Cevap Anahtarı (çoklu kitapçık, iptal soru) → Veri Eşleştirme (hatalı numara önerisi) → Not Düzenleme (bonus, proje notu) → Öğrenme Çıktıları (kitapçık soru eşleştirme).
- Analiz raporu, resmi Excel formu (TF-BM-SBA-01/02), OBİS için notlu Excel, PDF.
- Yapay zeka: soru ↔ öğrenme çıktısı eşleştirme ve sınav değerlendirme yorumu.

## Teknoloji notu
Hocanın zorunlu tuttuğu tek teknoloji ASP.NET'tir. Blazor, MudBlazor, EF Core, SQLite ve diğer tüm kütüphaneler bizim seçimimizdir; açıklamalarda BİZİM EKLEME olarak etiketlenmelidir.

## Yetkiler (Görev 21 ve 23-D sonrası)
Bölüm başkanı ve Dekanlık, eğitmeni (sorumlu/yardımcı) OLMADIKLARI derste SADECE GÖRÜNTÜLER (Yönerge Bölüm 2: başkan "izler"). Başkan kendi dersinde (sorumlu) öğretim elemanı gibi her şeyi yapar. Dekanlık ders sayfalarını kullanmaz; not geçmişini İşlem Kayıtları'ndan salt okunur görür.

| İşlem | Dekanlık (Admin) | Bölüm Başkanı | Öğretim Elemanı | Yardımcı (ders bazında) |
|---|---|---|---|---|
| Bölümler, başkan atama | ✔ | — | — | — |
| Dönem ekleme / Aktif Yap | ✔ | — | — | — |
| Dönem listesi, Dersleri Aktar | tüm bölümler | kendi bölümü | — | — |
| Optik şablonları, Notlandırma Kuralları (varsayılan değerlendirme planı dahil) | düzenler | sadece görür (kilitli) | — (sihirbazda aktif şablonu seçer) | — (sihirbazda seçer) |
| Derse özel değerlendirme planı (BELİRSİZ, bizim yorumumuz) | — | görür (kendi dersinde değiştirir) | dersin SORUMLUSU ise değiştirir | sadece görür |
| Kullanıcılar, şifre talepleri | tüm bölümler | kendi bölümü (Dekanlık ve başkan hariç) | — | — |
| Derse sorumlu eğitmen atama | tüm dersler | kendi bölümü | — | — |
| Bologna'dan Dersleri Getir (karşılaştırma / uygulama, aktif dönem) | tüm bölümler, sadece görür | kendi bölümü, onayla uygular | — | — |
| Yardımcı ekle / kaldır | — | — (kendi dersinde: evet) | dersin sorumlusu ise | ✘ |
| Sınav oluşturma, puanlama, eşleştirme, düzenleme, silme | — | — (kendi dersinde: evet) | kendi dersleri | o ders + dönem |
| Sınav görüntüleme: kartlar, analiz raporu, OBİS Excel, Dönem Değerlendirme, plan | — | kendi bölümü (salt okunur) | kendi dersleri | o ders + dönem |
| Not Değişiklik Geçmişi (görme) | tüm sınavlar (salt okunur) | kendi bölümü | kendi dersleri | o ders + dönem |
| Dönem Analiz Raporu (görme, Excel, yazdır; Dönem Değerlendirme açıkken) | — | kendi bölümü (salt okunur) | kendi dersleri | o ders + dönem |
| Not değişikliğini geri alma | — | — (kendi dersinde: evet) | kendi dersleri | o ders + dönem |
| İşlem Kayıtları, Hata Kayıtları | ✔ | — | — | — |

## Demo Hesapları
Şifre: SADECE Development ortamında `appsettings.Development.json` → `Demo:Sifre` = `Sds12345*` (ilk girişte şifre değişimi zorunlu). Production'da sabit şifre yoktur: hesaplar rastgele geçici şifre alır, sadece ilk Dekanlık hesabının şifresi konsola bir kez yazılır.
Dönem: 2026-2027 Güz. Geçmiş (kapalı) dönemler: 2025-2026 Bahar ve 2024-2025 Güz (Görev 23-C; Bulut Bilişim iki dönemde de var, saydogan@ verir). Fakülte: Teknoloji Fakültesi.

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
- Görev 22-C (5b76af5): İşlem Kayıtları'nda not değişikliği satırlarına açıklamadan ayrı, belirgin "Not Geçmişi" butonu (ikon + primary renk) → /sinav/{id}/not-gecmisi (tarayıcı testi düzeltmesi).
- 13-11-2026: Görev 23-A (2602275): Ders değerlendirme planı. Bileşenler: Ara Sınav (enum adı `Vize`), Final, Bütünleme, Proje, Ödev, Uygulama, Kısa Sınav (`ExamType`, yeni değerler sona eklendi) + `Exam.Sequence` (Kısa Sınav 1, 2). Varsayılan plan Notlandırma Kuralları'nda (`DefaultPlanItem`, GradingRule'a bağlı; eski Vize/Final sütunları migration'da plan satırına taşındı), derse özel plan (`CoursePlanItem`), ders sayfasında "Değerlendirme Planı" bölümü (Derse özel plan oluştur / Planı Düzenle / Varsayılana dön, `AssessmentPlanDialog` + `AssessmentPlanEditor`), kartlar plana göre, Dönem Değerlendirme plana göre (her satır bir sütun). Açık uçlu soru adımında "Tek soru (toplam puan)" kısayolu. Kurallar tek yerde: `AssessmentPlans` (saf), servis: `AssessmentPlanService`. Migration: AddAssessmentPlans. Demo: Veri Bilimi derse özel plan (Ara Sınav 30, Kısa Sınav 1 10, Proje 20, Final 40), Devre Analizi Final 100. Test sayısı: 572.
- Görev 23-D (ec905a5): Bölüm başkanı (ve Dekanlık) eğitmeni olmadığı derste salt okunur: `CourseService.GetCourseForEditAsync` / `ExamService.GetExamForEditAsync` dersin sorumlu/yardımcısı değilse Forbidden; `CanManageAssistantsAsync` sadece sorumlu; not geçmişinde Geri Al sadece eğitmen. Ders sayfasında "Bu dersin eğitmeni değilsiniz…" bilgisi, giriş/düzenleme/silme/yardımcı butonları gizli ("Eğitmenleri Düzenle" kalır); sihirbaz URL ile açılırsa salt okunur görünüm. /sifre-degistir: giriş yapmamış istek (GET/POST) Program.cs ara katmanında /giris'e yönlenir (önceden POST 500 veriyordu). Test projesine `Microsoft.AspNetCore.Mvc.Testing` (entegrasyon testi, ortam "Testing", geçici veritabanı). Test sayısı: 581.
- Görev 23-B (194ce3a): Karma sınav türü (`ExamFormat.Karma`, Yönerge Bölüm 1 ve Bölüm 3 madde 1). Yeni Sınav Girişi'nde "Karma (Çoktan Seçmeli + Açık Uçlu)". Sihirbaz 6 adım: Dosya Yükleme → Cevap Anahtarı ve Sorular (ÇS anahtarı + Açık Uçlu Sorular) → Veri Eşleştirme → Açık Uçlu Notlar → Not Düzenleme → Öğrenme Çıktıları. Mevcut kod yeniden kullanıldı (ÇS sihirbazı, `OpenEndedExamService`, `StepGradeEntry`, şablon/Excel'den yükle, Adım 4, not geçmişi, OBİS, Dönem Değerlendirme). Kurallar tek yerde: `MixedExam`; puan hesabı tek yerde: `ScoringService.RescoreAsync`. Adım 4 ve analiz raporunda "ÇS Puanı" / "Açık Uçlu Puanı", iki soru analizi, "Bölüm Özetleri". Migration: AddMixedExam (`Exam.MultipleChoiceMaxScore`, boş bırakılabilir; mevcut veriler etkilenmez). Örnek: SampleFiles/karma-acik-uclu-ornek.xlsx (README'de beklenen değerler). Test sayısı: 600.
- 13-11-2026: Görev 23-C (fd8606d; düzeltme 059dbfd: ÖÇ etiketi ve karşılaştırma Excel harf hücreleri): Dönem Analiz Raporu (`/dersler/{id}/donem-analiz`; Dönem Değerlendirme sayfasında ve ders kartında "Dönem Analiz Raporu" butonu) + önceki dönemlerle karşılaştırma + Excel (`/dersler/{id}/donem-analiz/excel`, dosya `DonemAnaliz_{DersKodu}_{Yil}_{Donem}.xlsx`, 5 sayfa: Özet, Harf Dağılımı, Bileşenler, Öğrenme Çıktıları, Karşılaştırma; her sayfada aynı üst bilgi) + Yazdır. `TermAnalysisService` (hesap yazmaz: `TermEvaluationService`, `IStatisticsService`, `ILearningOutcomeService` sonuçlarını birleştirir), `TermAnalysisExcel` (ClosedXML). Migration YOK (yeni işlem türü `TermAnalysisExcelDownloaded` metin olarak saklanır). Demo: 2024-2025 Güz Bulut Bilişim (örnek dosyalar ters sırada; ÖÇ3 metni farklı). Test sayısı: 615 (23-C-fix).
  - **Demo beklenen değerleri (2025-2026 Bahar Bulut Bilişim; ayrıntı SampleFiles/README.md):** 40 öğrenci, giren 39, ortalama 63,20, medyan 64,00, std 17,75, en düşük 0,00, en yüksek 92,80, geçme %82,5. Harf: AA 2 · BA 4 · BB 6 · CB 6 · CC 7 · DC 8 · FF 7. Bileşen: Ara Sınav 38/40 ort. 62,74 geçme %92,1; Final 38/40 ort. 69,05 geçme %92,1. ÖÇ1 %88,2 · ÖÇ2 %88,2 · ÖÇ3 %86,8.
  - **2024-2025 Güz:** ortalama 62,00, geçme %85,0, AA 1 · BA 3 · BB 5 · CB 7 · CC 8 · DC 10 · FF 6; Ahmet Yılmaz 88 / 72 → 78,40. ÖÇ3 "Metni değişti". Mevcut veritabanında görmek için `DemoVerisiniSifirla` (seed sadece boş veritabanında çalışır).
- 13-11-2026: Görev 24-A (1cf3dda): Bologna aktarımı. `IBolognaService` + `DemoBolognaService` (SampleFiles/Bologna: `bologna-2026-guz.json` demo derslerle uyumlu; `bologna-2026-guz-guncel.json`: Büyük Veri Analitiği adı değişti, Veri Bilimi AKTS 5→6, Bulut Bilişim ÖÇ3 metni değişti + ÖÇ4 eklendi, yeni ders 3301785 Derin Öğrenme). Sağlayıcı appsettings `Bologna:Saglayici` (şimdilik `Demo`; varsayılan dosya `Bologna:DemoDosya`). `/yonetim/bologna` "Bologna'dan Dersleri Getir" (`BolognaImportService`): karşılaştırma (yeni ders; değişen ders alan alan eski → yeni; ÖÇ eklenen / çıkarılan / metni değişen / Bologna'ya bağlanacak; değişmeyen sayısı), getirince hiçbir şey kaydedilmez, satır bazında onay kutusu + onay penceresi, sadece seçilenler uygulanır (sunucu karşılaştırmayı yeniden yapar; seçilen satır artık yoksa hiçbir şey uygulanmaz), işlem kaydı `BolognaImported`. Development'ta kaynak dosya seçimi (BİZİM EKLEME, üretimde görünmez). Course: `CurriculumSemester`, `Credit`, `Ects` (boş olabilir); LearningOutcome: `Code` (ÖÇ1…, kalıcı; silinen kod tekrar verilmez), `Source` (Bologna/Manuel). Ders sayfasında Yarıyıl · Kredi · AKTS (ZORUNLU) + "ÖÇ kaynağı" etiketi. Migration: AddBolognaCourseFields (mevcut ÖÇ'lere sırayla ÖÇ1.. kodu). Test sayısı: 632.
- Görev 24-B (1e9ef68): ÖÇ sürümleme (`LearningOutcome.Version`, `CreatedAt`, `RetiredAt`; kurallar tek yerde `OutcomeStore`). Adım 5'te eski sürüm "eski sürüm" etiketiyle (sadece ona bağlı tamamlanmış sınavda) görünür, değiştirilemez. Dönem Analiz Raporu ÖÇ satırları sürüm bazında ("ÖÇ3 (s1)" eski sürüm, "ÖÇ3 (s2)"); "Değişen Çıktı Tanımları" ÖÇ KODUNA göre eşleşir, sürüm farkı "ÖÇ3 (s1 → s2)". Dersleri Aktar sadece güncel sürümleri kod/sürüm/kaynakla kopyalar. Migration: AddOutcomeVersioning. Test sayısı: 641.
- **13-11-2026 gün sonu:** Bugün tamamlananlar (commit sırasıyla): 22-0 (f54d9a4: yönerge tam metni + kabul kriterleri), 22-A (9ae4d98), 22-B (69c4968), 22-C (5b76af5), 23-A (2602275), 23-D (ec905a5), 23-B (194ce3a), 23-C (fd8606d) + 23-C-fix (059dbfd), 24-A (1cf3dda), 24-B (1e9ef68). Test sayısı: **641**.
  - **Tarayıcı testinde doğrulanan demo değerleri (SampleFiles/README.md ile tutarlı):**
    - Karma sınav: Ahmet Yılmaz **76,2** (ÇS 43,2 + açık uçlu 33); Sınavı Düzenle'de A anahtarı 2. soru B → A sonrası **78,6** (ÇS 45,6).
    - Dönem Analiz Raporu (2025-2026 Bahar Bulut Bilişim): ortalama **63,20**, geçme **%82,5**; karşılaştırmada 2024-2025 Güz ortalama **62,00**.
    - Bologna'dan Dersleri Getir (Yeni ders / Değişen ders / ÖÇ değişikliği): `bologna-2026-guz.json` **0 / 3 / 10** → uygulandıktan sonra `bologna-2026-guz-guncel.json` **1 / 2 / 2**.
- 14-11-2026: Görev 25-A (ff31ffc): Optik çift işaret / geçersiz karakter. Şablon alanları "Boş işaret karakterleri" (boşluk + `-`) ve "Çift işaret karakteri" (`*`); kural tek yerde `OptikMarks` (okurken standart karaktere çevrilir: boş ' ', çift '*'; puanlama sadece standart karaktere bakar). Soru durumu Doğru/Yanlış/Boş/Çift/Geçersiz; çift ve geçersiz 0 puan ("Birden fazla şıkkı doğru kabul et" değiştirmez). `ExamScore.DoubleCount/InvalidCount`. Adım 4: uyarı kutusu "X öğrencide Y çift işaret, Z geçersiz işaret" + açılır liste (`ScoringService.GetMarkIssuesAsync`), not tablosunda Çift (+Geçersiz). Soru Analizi'nde Çift (+Geçersiz) sütunu + Soru Analizi Excel (`/sinav/{id}/soru-analizi/excel`, `QuestionAnalysisExcel`; BİZİM EKLEME: önceden bu tablonun Excel'i yoktu). Analiz raporu öğrenci tablosunda "Çift işaret"/"Geçersiz". Örnek: `optik-cift-isaret-ornek.txt`. ScoringTests/QuestionAnalysisTests'te eski "`*` = boş" varsayımı boşluğa çevrildi. Migration: AddOptikDoubleMarks.
- Görev 25-B/C (69f7611): Optik Şablonlar (`/yonetim/optik-ayarlari`): `OptikTemplate` (ad, aktif, varsayılan) + sürüm (`OptikFormSetting.OptikTemplateId/Version/CreatedAt/RetiredAt`). Liste: sürüm no, kullanan sınav sayısı, düzen özeti; Yeni, Kopyala, Düzenle, Pasif Yap/Aktif Yap, Varsayılan Yap (Dekanlık; başkan görüntüler); düzenleyicide örnek dosya önizlemesi (3 örnek dosyadan seçilir). Sihirbaz Adım 1: şablon seçimi (varsayılan seçili) + seçilen şablonla önizleme ve okuma. `Exam.OptikFormSettingId` = sınavın SÜRÜMÜ; sınav sayfasında "Optik şablon: Ad (Sürüm n)". Sürüm kuralı tek yerde `OptikTemplateStore`. Seed: "Standart Form" (eski tek ayar kaydı, varsayılan) + "Alternatif Form"; optik yüklenmiş eski sınavlar Standart Form Sürüm 1'e bağlanır (açılışta, `EnsureSeedAsync`). İşlem kaydı: `OptikTemplateCreated`, `OptikSettingsChanged` (düzenleme), `OptikTemplateVersionCreated`, `OptikTemplateDeactivated/Activated`, `OptikTemplateDefaultChanged`. Örnek: `optik-alternatif-ornek.txt`. Migration: AddOptikTemplates. Test sayısı: **674**.
  - **Demo beklenen değerleri (SampleFiles/README.md):** `optik-cift-isaret-ornek.txt` → "4 öğrencide 4 çift işaret, 1 geçersiz işaret"; Mehmet Çelik 56 → 48, Fatma Şahin 88 → 84, Mustafa Öztürk 60 → 56, Zeynep Kaya 56 → 52; ortalama 62,74 → 62,21. `optik-alternatif-ornek.txt` + Alternatif Form = `optik-ornek.txt` ile aynı (Ahmet 72, Ayşe 52, ortalama 62,74).
- 14-11-2026: Görev 26 (ae0ec42, 9f5d36a, 3886fa8): AI-1 cevap anahtarı ayrıştırma. `IAiService` + `DemoAiService` ("demo-ayristirici" 1.0, `Ai:Provider`), `Anonymizer` / `AnonymizationService`, `AiRequestLog` + /yonetim/yapay-zeka-kayitlari (Dekanlık). Adım 1 "Soru dosyaları" (`QuestionFilesPanel`, `QuestionFileService`, `QuestionTextExtractor`: PdfPig + OpenXml), Adım 2 "Soru dosyasından (Yapay Zekâ)" (`AiAnswerKeyPanel`, `AiAnswerKeyService`), `BookletQuestion` (soru metni, seçenekler, AI önerisi, onay). Migration: AddAiRequestLogs, AddQuestionFilesAndBookletQuestions. Paket: PdfPig 0.1.16. Örnek: SampleFiles/AI/soru-kitapcigi-A.pdf/.docx. Test sayısı: 714.
- 14-11-2026: Görev 27 (d3eadfc, 0425fe9, bff6cde): AI-2 soru ↔ çıktı eşleştirme + genişletilmiş ÖÇ analizi. 27-A: `OutcomeQuestion` Role / WeightPercent / Rationale / Source, kurallar `OutcomeWeights`; Adım 5 matrisinde B70/İ30 + "Rol, ağırlık ve gerekçe" tablosu; `SaveLinksAsync`. 27-B: `IAiService.SuggestOutcomesAsync` + `DemoOutcomeMatcher` ("demo-eslestirici" 1.0), `AiOutcomeService`, `OutcomeSuggestion`, Adım 5 `AiOutcomePanel` (Kabul / Düzenle / Sil, Tümünü Kabul Et, Seçilenleri Uygula), işlem kaydı `OutcomeSuggestionsApplied`. 27-C: `OutcomeAnalysis` (tek hesap), `GradingRule.OutcomeThresholdPercent` (Notlandırma Kuralları, varsayılan %50), sınav analiz sayfasında geçici eşik, "Nasıl hesaplandı?" (`OutcomeCalculationDetails`), Dönem Analiz Excel yeni sütunlar + ayrıntı tablosu, `Exam.CompletedAt`. Migration: AddOutcomeLinkWeights, AddOutcomeSuggestions, AddOutcomeThresholdAndExamCompletedAt. Örnek: soru-kitapcigi-A S8/S12/S23 metni (cevaplar aynı). Test sayısı: 753.
- Bilinen sorun: Windows Smart App Control bazen Sds.Tests\bin içindeki Sds.Web.dll dosyasını engelliyor (FileLoadException 0x800711C7); kodla ilgili değil.

## Önemli kurallar / kararlar
- Soru başarısı ve çıktı başarısı tek fonksiyondan hesaplanır: `LearningOutcomeService.ResultForAQuestion`. ÖÇ başarısı (ağırlıklı, eşikli) tek yerde: `OutcomeAnalysis.Calculate` (Görev 27; Sınav Başarı Analiz Raporu, Dönem Analiz Raporu ve Excel aynı sonucu kullanır).
- Şifre doğrulaması tek yerde: `AuthService.IsPasswordCorrect`.
- Sınavı/dersi değiştiren her işlem `GetExamForEditAsync` / `GetCourseForEditAsync` kontrolünden geçer (yetki + kapalı dönem). Tüm ders/sınav yetkisi `CourseService.GetCourseForUserAsync` içinde.
- Bölüm başkanlığı cookie'deki rolden değil, veritabanından okunur: `DepartmentScope.HeadedDepartmentAsync` (`Department.HeadUserId`). Başkan değişince eski başkan hemen yetkisini kaybeder (menü bir sonraki girişte güncellenir).
- **Görüntüleme ≠ düzenleme (Görev 23-D):** `GetCourseForUserAsync` / `GetExamForUserAsync` = görüntüleme (eğitmen + bölüm başkanı kendi bölümü). `GetCourseForEditAsync` / `GetExamForEditAsync` = değişiklik: SADECE dersin sorumlu veya yardımcı eğitmeni + açık dönem (kural tek yerde: `CourseService.EditAccess`, arayüzde `CourseService.CanEdit`). Değişiklik yapan her servis ForEdit kullanır; yeni servis yazarken görüntüleme kontrolüyle değişiklik YAPILMAZ.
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
- Not geçmişini görme: sınavın sorumlu ve yardımcı eğitmeni, bölüm başkanı (kendi bölümü, salt okunur) ve Dekanlık (tüm sınavlar, sadece görüntüleme; İşlem Kayıtları'ndaki "Geçmiş" bağlantısı). Geri alma: sınavı düzenleyebilen kullanıcı (`GetExamForEditAsync` = dersin sorumlu/yardımcı eğitmeni, açık dönem). Not geçmişi sınav silinince silinir; silme işleminin kendisi işlem kaydında kalır.
- **Değerlendirme planı (Görev 23-A):** Kurallar `AssessmentPlans` içinde (arayüz ve sunucu aynı `Validate`). Plan = bileşen + sıra no + ağırlık; toplam %100, ağırlık 1–100, aynı bileşen + sıra no bir kez, en fazla bir Final, Bütünleme plana EKLENEMEZ. Plan Final içeriyorsa Bütünleme kartı vardır ve Final'in yerine aynı ağırlıkla geçer (puanı varsa düşük olsa bile); Final yoksa Bütünleme kartı ve sınavı yok.
  - Dersin planı = derse özel satırlar varsa onlar, yoksa dersin döneminin varsayılan planı (`AssessmentPlanService.GetEffectivePlanAsync`). Plan dönem bazında saklanır (ders döneme bağlı; varsayılan plan dönemin kuralında) → arşiv etkilenmez.
  - Sınav sadece plandaki bir yere (bileşen + sıra no) girilir; sunucuda `CreateExamAsync` → `NotInPlan`. Sınavı olan satırı silen plan değişikliği (derse özel kaydet, Varsayılana dön, Dekanlık'ın varsayılan plan değişikliği) reddedilir: "Bu bileşenin sınavı var; önce sınavı silin."
  - **BELİRSİZ (bizim yorumumuz):** derse özel planı sadece dersin SORUMLU öğretim elemanı değiştirir; yardımcı ve bölüm başkanı (sorumlusu değilse) sadece görür. Hoca farklı isterse `AssessmentPlanService.ChangeAsync` içindeki sorumlu kontrolü değişir.
  - Her derse özel plan değişikliği işlem kaydına: `AuditAction.AssessmentPlanChanged`, "Değerlendirme planı değişti: ders: eski (varsayılan/derse özel) → yeni". Varsayılan plan değişikliği `GradingRuleChanged` ile.
  - Dönem Değerlendirme: Ortalama = Σ(puan × ağırlık)/100, 2 ondalığa kesilir; Girmedi = 0 ("G"); kart, plandaki tüm satırların sınavı Tamamlandı olunca açılır (Final için Final veya Büt); kapalıyken eksik bileşenleri yazar.
  - Etiket: "Ara Sınav" (eski "Vize"). **"Vize → Ara Sınav" ad değişikliği BİZİM EKLEME** (enum adı `Vize` kaldı). Kısa Sınav ve Ödev her zaman numaralı ("Kısa Sınav 1"); diğerleri sadece 2. satırdan itibaren ("Ara Sınav 2") — `ExamLabels.ExamName`. Dosya adlarında `ExamLabels.FileKey` (eski adlar Vize/Final/Butunleme aynı).
  - Ders aktarımında (Dersleri Aktar) derse özel plan kopyalanmaz; yeni dönemde ders varsayılan planla başlar.
- **Karma sınav (Görev 23-B) — BELİRSİZ, bizim yorumumuz (danışmana soruldu):** Kurallar `MixedExam` içinde (tek yer).
  - Her plan bileşeni için karma seçilebilir. Maksimum Puan = ÇS bölüm puanı (`Exam.MultipleChoiceMaxScore`, varsayılan 60; cevap anahtarı ayarındaki puan alanı) + açık uçlu soru puanları toplamı (sunucuda `MixedExam.ValidateParts`). ÇS soru puanları mevcut "Puanları Dinamik Dağıt"/manuel mantığıyla ÇS bölüm puanına göre dağıtılır.
  - Numaralama: ÇS soruları optik sırasıyla 1..N (A kitapçığı); açık uçlu sorular N+1'den (`ExamQuestion.QuestionNo` = 26, 27, 28; şablon başlıkları S26…). Kitapçık eşleştirmesi sadece ÇS bölümü için. Taslakta optik yeniden yüklenip N değişirse açık uçlu sorular/puanlar/ÖÇ ilişkileri kaydırılır (`RenumberOpenQuestionsAsync`).
  - Ham puan = ÇS puanı (tavan: ÇS bölüm puanı) + açık uçlu soru puanları (`MixedExam.RawScore`). `ExamScore.RawScore`'a yazılır; bonus/manuel/proje/not geçmişi/istatistik/OBİS/Dönem Değerlendirme değişmeden çalışır. ÇS Puanı = ham − açık uçlu (okunurken).
  - Katılım: optik kaydı VEYA en az bir açık uçlu puanı → girdi; eksik bölüm 0 + Adım 4'te uyarı ("Optik kaydı yok" / "Açık uçlu puanı yok"); ikisi de yoksa Girmedi. Karma not girişinde "Girmedi" sütunu yok.
  - Tamamlandı sonrası: anahtar/iptal/eşleştirme = toplu (geri alınamaz), açık uçlu soru puanı = tekil (geri alınabilir); geri alma karmada `ScoringService.RescoreAsync` ile ham puanı yeniden hesaplar.
  - ÖÇ: matris ÇS + açık uçlu tüm sorular (`OutcomeMatrixState.OpenFrom`); başarı `LearningOutcomeService.CalculateMixedOutcomeSuccess` (ÇS: ResultForAQuestion, açık uçlu: girilen puan; optiksiz girenin ÇS soruları 0; eşik %50).
- **Dönem Analiz Raporu (Görev 23-C) — BELİRSİZ, bizim yorumumuz:**
  - Sadece Dönem Değerlendirme açıkken (plandaki tüm bileşenler tamamlanınca) açılır; değilse eksik bileşenler yazılır. Yetki = `GetCourseForUserAsync` (görüntüleme; Dekanlık yok).
  - Özet sayıları `TermEvaluationService` ile aynı fonksiyonlardan (`ClassAverage`, `SuccessRate` = FF olmayan); "değerlendirmeye giren" = planın en az bir sınavına girmiş. Bileşen özeti: ortalama/geçme oranı (≥50) `IStatisticsService` ile Adım 4 puanlarından (`DisplayScore`); Bütünleme sınavı varsa kendi satırı ("Final yerine").
  - Öğrenme çıktısı (dönem): dönemdeki tüm tamamlanmış sınavlarda `GetOutcomeSuccessAsync` sonuçları (başarılı / ölçülen öğrenci) TOPLANIR; hiç bağlı soru yoksa "Ölçülmedi / Yetersiz veri".
  - Karşılaştırma: aynı ders KODU + aynı BÖLÜM, daha eski dönemler (öğretim yılı, sonra Güz < Bahar < Yaz); aynı dönemde birden çok kayıt varsa aynı öğretim türü önce. Kullanıcının GÖRÜNTÜLEME yetkisi olmayan önceki dönem kaydı (başka hocanın dersi) gösterilmez, sadece "N önceki dönem kaydı… gösterilmedi" notu çıkar (bölüm başkanı hepsini görür). Dönem Değerlendirmesi açılmamış dönem "Tamamlanmadı".
  - Değişen çıktı tanımları (Görev 24-B): ÖÇ'ler KODLA eşleşir (ÖÇ3 ↔ ÖÇ3; sıra no değil), iki dönemin GÜNCEL sürümleri kıyaslanır; ÖÇ'si olan en yakın önceki dönemle (eklendi / çıkarıldı / metni değişti; boşluk farkı yok sayılır; sürüm farklıysa "ÖÇ3 (s1 → s2)"). Tek yer: `TermAnalysisService.CompareOutcomes`.
  - ÖÇ satırları sürüm bazındadır: güncel çıktılar + bu dönemde tamamlanmış bir sınavda ölçülmüş eski sürümler ("eski sürüm"); farklı sürümler birleştirilmez.
- **Bologna aktarımı (Görev 24-A):** Yetki sunucuda (`BolognaImportService`): uygulama SADECE Bölüm Başkanı, kendi bölümü (`DepartmentScope.HeadedDepartmentAsync`), aktif dönem. Dekanlık her bölümü görüntüler, uygulayamaz; öğretim elemanı göremez. Ders kodla, ÖÇ ders içinde kodla eşleşir. Yeni ders öğretim elemanı olmadan, Normal öğretim, sınıf = yarıyıldan (7 → 4. sınıf) oluşturulur; başkan sonra eğitmen atar. Bologna'da olmayan yerel dersler değiştirilmez (sadece listelenir). Başka bölümde aynı kodlu ders varsa yeni ders önerilmez (uyarı). Metni aynı ama elle girilmiş ÖÇ "Bologna'ya bağlanacak" satırıdır (sadece kaynak işaretlenir, sürüm değişmez). Tüm uygulama tek işlemde + işlem kaydı (kaç ders, kaç ÖÇ, kim). Gerçek API gelince sadece `IBolognaService` uygulayan yeni sınıf + `Program.cs`'te yeni dal + `Bologna:Saglayici` ayarı.
- **ÖÇ sürümleme kuralı (Görev 24-B) — tek yer `OutcomeStore`:** ÖÇ kaydı hiç değiştirilmez/silinmez. Metin değişince (Bologna veya Adım 5'te elle; boşluk farkı değişiklik değildir) eski kayıt emekli edilir (`RetiredAt`), aynı kodla `Version+1` yeni kayıt açılır. Çıkarılan/silinen ÖÇ emekli edilir. TAMAMLANMIŞ sınavların `OutcomeQuestion` bağlantıları eski sürümde kalır (eski analiz, Dönem Değerlendirme, Dönem Analiz Raporu, kapalı dönem aynı). TASLAK sınavların bağlantıları yeni sürüme taşınır; çıkarılan ÖÇ'nin taslak bağlantısı kaldırılır ve kullanıcıya bildirilir. Bir sınavın ÖÇ listesi = dersin güncel ÖÇ'leri + o sınavın bağlı olduğu eski sürümler; eski sürüm başka sınava bağlanamaz ve düzenlenemez. Kod etiketi: 1. sürüm "ÖÇ3", sonrası veya eski sürüm "ÖÇ3 (s2)" (`OutcomeCodes.Label`). Elle eklenen yeni ÖÇ kodu = dersteki en büyük numara + 1 (eski sürümler dahil).
- **Optik işaretler (Görev 25-A) — tek yer `OptikMarks`:** Boşluk her zaman boş; şablonun boş karakterleri → boş, çift karakteri → çift; A–E dışı → geçersiz. Yüklemede standart karaktere çevrilip saklanır (' ' boş, '*' çift; ham '*' şablonun çift karakteri değilse '?' = geçersiz) → şablon sonradan değişse de yüklenmiş sınavın sonucu değişmez. Çift ve geçersiz 0 puan; Boş/Yanlış sayılarına girmez. Puanlama, soru analizi, çıktı başarısı (`LearningOutcomeService.StatusOf`) ve uyarı listesi aynı kuralı kullanır.
- **Optik şablon sürümleme (Görev 25-C) — tek yer `OptikTemplateStore` (ÖÇ'deki `OutcomeStore` ile aynı yaklaşım):** Sürüm TAMAMLANMIŞ bir sınavda veya KAPALI dönemdeki bir sınavda kullanılmışsa değiştirilmez: emekli edilir (`RetiredAt`), `Version+1` açılır; açık dönemdeki TASLAK sınavlar yeni sürüme taşınır. Kullanılmamış sürüm yerinde güncellenir; sadece ad değişikliği sürüm açmaz. Şablon ve sürümler silinmez; şablon pasif yapılır (varsayılan pasif yapılamaz, pasif varsayılan yapılamaz, pasif şablon sihirbazda seçilemez). Ham optik dosyası saklanmadığı için dosyası YÜKLENMİŞ sınav (taslak dahil) eski sürümde kalır ve sürümü kilitler (etiket = verinin okunduğu sürüm; Görev 25-E); sadece dosyası hiç yüklenmemiş açık dönem taslakları yeni sürüme geçer. Yeni sürümle okumak için dosya yeniden yüklenir. Şablon uyumu (Görev 25-E, `OptikParser.RowProblem`/`IsTemplateMismatch`): öğrenci no rakam değilse veya F alanı F değilse satır uyarısı (anahtar satırları hariç); satırların yarısından fazlası hatalıysa "Seçilen şablon bu dosyaya uymuyor olabilir" (önizleme ve yükleme). Sınav raporu Genel Bilgiler'inde "Optik Şablon" satırı. **BELİRSİZ (bizim yorumumuz):** kapalı dönemdeki taslak da eski sürümde kalır; "Kullanan sınav sayısı" şablonun tüm sürümlerini sayar.
- AI: hocanın API anahtarı ~28-11-2026'da gelecek; o zamana kadar `IAiService` + `DemoAiService` (appsettings `Ai:Provider` = `Demo`). Gerçek sağlayıcı = yeni sınıf + Program.cs'te yeni dal + ayar; kimliksizleştirme, kayıt ve onay değişmez.
- **Yapay zekâ ile cevap anahtarı (Görev 26) — tek yer `AiAnswerKeyService`:**
  - Akış: Adım 1'de kitapçık başına isteğe bağlı soru dosyası (`ExamQuestionFile`, PDF/.docx ≤ 10 MB, metin yüklemede çıkarılır, görsel `[GÖRSEL]`) → Adım 2 "Soru dosyasından (Yapay Zekâ)" → kimliksizleştirilmiş metin kullanıcıya gösterilir ("Gönder ve Ayrıştır" onayı) → öneri `BookletQuestion` TASLAĞI → öğretim elemanı düzeltir → "Anahtarı Onayla" = `AnswerKeyService.SaveBookletAsync` (aynı doğrulama, tamamlanmış sınavda gerekçe + yeniden puanlama).
  - Onaysız kesinleşmez: taslakta `AnswerKeyItem` yazılmaz, kitapçık kaydedilmiş sayılmaz. Okunamayan soru (`AiParseStatus.Okunamadi`) cevabı HER ZAMAN boş (`AiAnswerKeyService.Normalize` sağlayıcıdan bağımsız zorlar; dosyada olmayan soru da Okunamadı); doldurulmadan onaylanamaz (sunucuda). Düşük güven: öneri var, kontrol önerilir.
  - Kimliksizleştirme tek yer `Anonymizer`: e-posta → `[E-POSTA]`, 9 haneli sayı → `[NUMARA]`, sistemdeki kullanıcı (ad+soyad), öğrenci ve sınıf listesi adları → `[AD SOYAD]` (Türkçe büyük/küçük harf duyarsız; tek kelimelik adlar kullanılmaz). Metin her istekte SUNUCUDA yeniden maskelenir (istemciden metin alınmaz).
  - Kayıt: her istek `AiRequestLog` (kullanıcı, sınav, amaç, sağlayıcı, model, sürüm, kimliksizleştirildi, maskelenen öğe, süre, durum; gönderilen metin SAKLANMAZ) + `AuditLog` (`AiRequestSent`, `AnswerKeyApprovedFromAi`, `QuestionFile*`). Dekanlık: `/yonetim/yapay-zeka-kayitlari` (salt okunur).
  - Düzeltme kaydı (Kabul Kriteri 5): `BookletQuestion.AiAnswer` (değişmez) + `ApprovedAnswer`; etiket "S14 AI: D → Öğretim elemanı: C" (`AiAnswerKeyService.CorrectionLabels`), puan için "AI puan: 4 → Öğretim elemanı: 5". Kaydedilmiş kitapçıkta bilgi kutusunda listelenir. Onaydan sonra elle Düzenle → onaylanan değer güncellenir (AI önerisi aynı kalır); Sıfırla / optik yeniden yükleme → onaylar kalkar (taslağa döner, soru metinleri kalır); soru dosyası değişir/silinirse ONAYLANMAMIŞ taslak silinir.
  - Karma: sadece ÇS bölümü (1..`QuestionCount`), fazla sorular uyarıyla alınmaz. Soru metinleri ve seçenekler `BookletQuestion`'da (Görev 27/30 için).
  - **BELİRSİZ (bizim yorumumuz):** soru dosyasında doğru cevap "Cevap: X" satırıyla yazılı (öğretim elemanı nüshası); demo ayrıştırıcı bu biçimi bekler. Tamamlanmış sınavda soru dosyası değiştirilemez (optik gibi). Gönderimden önce kullanıcıya kimliksizleştirilmiş metni gösterip onay almak bizim eklememizdir.

- **Soru–çıktı eşleştirme ve ÖÇ analizi (Görev 27):**
  - Kurallar tek yer `OutcomeWeights`: soru başına ağırlık toplamı %100 (1–100 tam sayı), en fazla bir Birincil, tek çıktı → Birincil %100; varsayılan Birincil %70 / İkincil(ler) %30'u paylaşır (birincil yoksa eşit). Arayüz ve sunucu aynı `Validate`. Migration: tek çıktılı eski soru Birincil %100; çok çıktılı eski soru eşit dağıtılır, hepsi İkincil (**BELİRSİZ**, bizim yorumumuz: hangisinin birincil olduğu bilinmiyor).
  - Kaynak sunucuda belirlenir: yapay zekâ önerisi değiştirilmeden kabul → "Yapay zekâ"; rol/ağırlık/gerekçe değişince → "Öğretim elemanı".
  - Yapay zekâ önerisi (`AiOutcomeService`, Görev 26 ile aynı akış): girdi `BookletQuestion` (A kitapçığı, ÇS bölümü; metin yoksa düğme açıklamayla pasif) + dersin GÜNCEL ÖÇ'leri (etiketle gider, veritabanı kimliği gitmez); her parça ayrı kimliksizleştirilir, kullanıcı onaylayınca gönderilir; `AiRequestLog` amaç "Soru–çıktı eşleştirme". Sonuç `OutcomeSuggestion` TASLAĞI; `OutcomeQuestion` sadece Kabul / Düzenle ile yazılır (toplu karar tek işlemde; bir satır hatalıysa hiçbiri yazılmaz). Düzenlenen satır "S2 AI: ÖÇ1 Birincil %70 + ÖÇ3 İkincil %30 → Öğretim elemanı: ÖÇ1 Birincil %100". Yeniden öneri eski önerileri siler (kararlar işlem kaydında).
  - Demo eşleştirici (`DemoOutcomeMatcher`): soru metni + DOĞRU seçenek (yanlış seçenekler alınmaz) ile ÖÇ metni arasında ortak kök (ilk 5 harf, yaygın kelimeler hariç); kök ağırlığı 1 / (o kökü içeren ÖÇ sayısı); en yüksek ≥ 1 → Birincil, ikinci ≥ 1 → İkincil; eşitlik veya ortak kavram yoksa öneri yok.
  - ÖÇ hesabı tek yer `OutcomeAnalysis.Calculate`: ÖÇ puanı = Σ (alınan × ağırlık) / Σ (soru puanı × ağırlık) (öğrencinin değerlendirilen soruları; iptal hariç); ÖÇ puanı ≥ eşik → başarılı. Tek çıktılı soruda sonuç Görev 27 öncesiyle aynı.
  - Eşik: `GradingRule.OutcomeThresholdPercent` (Notlandırma Kuralları, dönem bazında, Dekanlık; varsayılan %50; kapalı dönemde değişmez). Sınav analiz sayfasında geçici eşik (kaydedilmez). Raporlar kullanılan eşiği yazar.
  - Durum: sorusu yok → "Ölçülmedi"; ölçülen öğrenci < 5 (`OutcomeAnalysis.MinStudents`, **BİZİM EKLEME**) → "Yetersiz veri"; değilse "Ölçüldü". Dönem raporunda ölçüm sayısı = sınavlardaki öğrenci ölçümlerinin toplamı.
  - Sınav analiz raporunda "Ölçülmedi" satırı sadece sınav İLK tamamlandığında (`Exam.CompletedAt`) var olan ve başka sürümü bu sınavda ölçülmemiş çıktılar için; Görev 27'den önce tamamlanan sınavda (CompletedAt boş) sadece ölçülen çıktılar → sonradan eklenen ÖÇ eski raporu değiştirmez (Kabul Kriteri 3).

## Sınıflandırma düzeltmeleri (13-11-2026)
Açıklamalardaki "Hoca bunu istedi mi?" sorusu için:
- "Vize → Ara Sınav" adı: **BİZİM EKLEME**.
- Dönem Analiz Raporu Excel'i: **ZORUNLU** (Yönerge: raporlar PDF + Excel + Word).
- Ders sayfasındaki Yarıyıl · Kredi · AKTS etiketi: **ZORUNLU**.

## Kalan görevler (bu sırayla)
(22-A/B/C, 23-A/B/C/D, 24-A/B, 25-A/B/C/D/E/F, 26, 27 tamamlandı.)
1. Görev 28: AI-3 iyileştirme önerileri + MÜDEK (kriter 8).
2. Görev 29: Raporlar PDF/Excel/Word + resmi form TF-BM-SBA-01/02 (kriter 9).
3. Görev 30: Soru bankası + yedekleme.
4. AI sağlayıcı bağlama (~28-11-2026): gerçek sağlayıcı `IAiService` arkasına (`ParseAnswerKeyAsync` + `SuggestOutcomesAsync`).
5. Faz 4: son kontroller (açık notlar dahil) ve teslim hazırlığı.

## Açık notlar
- Pasifleştirilen kullanıcının açık oturumu çıkış yapana kadar sürüyor (Faz 4'te bakılacak).

## Danışmana sorulacaklar (açık sorular)
- **Bologna API/dosya formatı?** Gerçek Bologna sistemine API ile mi bağlanılacak, yoksa dışa aktarılan bir dosya mı kullanılacak (biçimi)? Ders alanları (yarıyıl, kredi, AKTS) ve ÖÇ kodları (ÖÇ1…) nasıl geliyor? Şu an `DemoBolognaService` bizim önerdiğimiz sentetik JSON biçimini okuyor.
- **Optik okuyucu çıktısı:** Gerçek okuyucu çift işareti hangi karakterle yazıyor (`*`?) ve boş için `-` / boşluk dışında karakter kullanıyor mu? Çift işaret 0 puan + ayrı sütun yorumu doğru mu? (Şu an şablondan ayarlanabiliyor; varsayılan boşluk/`-` ve `*`.)
- **Karma dosya formatı:** Karma sınavda açık uçlu puanlar ayrı bir Excel'den (OGRENCINO, ADSOYAD, S26…) mi gelmeli, yoksa optik/OBİS tarafında tek bir dosya formatı var mı?
- Karma puan bölümü: Maksimum Puan = ÇS bölümü + açık uçlu toplamı (örn. 60 + 40) yorumu doğru mu? Soru numaraları N+1'den devam etmeli mi?
- Karma katılım: optik VEYA açık uçlu puanı olan "girdi" (eksik bölüm 0) kuralı uygun mu?
- Derse özel değerlendirme planını yardımcı / bölüm başkanı da değiştirebilmeli mi (şu an sadece sorumlu)?
- Yönerge tam metni Docs/Yonerge.md'de; 9 kabul kriteri ve durumları yukarıdaki "Kabul Kriterleri" tablosunda (her görev sonunda güncellenmeli).
