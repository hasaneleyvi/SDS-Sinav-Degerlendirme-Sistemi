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
- Sds.Tests/ → xUnit testleri

## Kod kuralları
- Arayüz metinleri Türkçe; kod (sınıf, metot, değişken) İngilizce.
- Sayfalar sadece servis çağırır; hesaplama Services/ içinde.
- Her sınav/not işleminde kullanıcının o derste eğitmen olduğu SUNUCUDA kontrol edilir.
- Optik dosyası sütunları kodda sabit değil, OptikFormSetting tablosundan okunur.
- Türkçe karakterler için dosya kodlaması kontrol edilir (UTF-8, gerekirse Windows-1254).
- Gerçek kişisel veri yok; sadece sahte deneme verisi.
- Her çalışan adımdan sonra anlamlı Türkçe mesajla commit.

## Hocanın temel istekleri (özet)
- 3 rol: Admin (dekanlık), Admin+Öğretim Üyesi (bölüm başkanı), Öğretim Üyesi.
- E-posta + şifre girişi, ilk girişte şifre değişimi, şifre sıfırlama talepleri.
- Akademik dönemler; geçmiş notlar ve analizler saklanır.
- Ders içinde Vize/Final/Bütünleme + Dönem Değerlendirme (en az 2 sınav sonra).
- Çoktan seçmeli (optik) ve açık uçlu (soru bazlı puan) sınav.
- 5 adımlı sihirbaz: Dosya Yükleme → Cevap Anahtarı (çoklu kitapçık, iptal soru) → Veri Eşleştirme (hatalı numara önerisi) → Not Düzenleme (bonus, proje notu) → Öğrenme Çıktıları (kitapçık soru eşleştirme).
- Analiz raporu, resmi Excel formu (TF-BM-SBA-01/02), OBİS için notlu Excel, PDF.
- Yapay zeka: soru ↔ öğrenme çıktısı eşleştirme ve sınav değerlendirme yorumu.

## Teknoloji notu
Hocanın zorunlu tuttuğu tek teknoloji ASP.NET'tir. Blazor, MudBlazor, EF Core, SQLite ve diğer tüm kütüphaneler bizim seçimimizdir; açıklamalarda BİZİM EKLEME olarak etiketlenmelidir.

## Demo Hesapları
Hepsinin şifresi: `Sds12345*` (ilk girişte şifre değişimi zorunlu). Dönem: 2026-2027 Güz. Geçmiş (kapalı) dönem: 2025-2026 Bahar.

E-posta biçimi: adın ilk harfi + soyadı (unvansız, küçük harf, Türkçe karakter yok). Tüm adlar hayalidir.

| E-posta | Rol | Ad Soyad | Verdiği ders |
|---|---|---|---|
| hkaplan@selcuk.edu.tr | Admin (dekan) | Prof. Dr. Hüseyin Kaplan | — |
| myildirim@selcuk.edu.tr | BolumBaskani | Prof. Dr. Murat Yıldırım | Büyük Veri Analitiği (3301778) |
| saydogan@selcuk.edu.tr | OgretimUyesi | Dr. Öğr. Üyesi Şükrü Aydoğan | Bulut Bilişim (3301767) |
| ekaratas@selcuk.edu.tr | OgretimUyesi | Dr. Öğr. Üyesi Elif Karataş | Veri Bilimi (3301753) |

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
- 11-11-2026: Görev 19 (61a8ae1, tarayıcı testi devam ediyor) Kullanıcı Yönetimi (/yonetim/kullanicilar), Dönem Yönetimi (/yonetim/donemler, Dersleri Aktar), dersin eğitmenleri, Derslerim dönem seçici, kapalı dönem salt okunur (sunucuda GetExamForEditAsync / GetCourseForEditAsync). Demo: geçmiş dönem 2025-2026 Bahar, Bulut Bilişim tamamlanmış Vize (DemoPastTermSeeder). Varsayılan şifre appsettings "Hesap:VarsayilanSifre". Migration: AddUserNamesAndEmployeeNumberIndex. Test sayısı: 390.
- Bilinen sorun: Windows Smart App Control bazen Sds.Tests\bin içindeki Sds.Web.dll dosyasını engelliyor (FileLoadException 0x800711C7); kodla ilgili değil.

## Önemli kurallar / kararlar
- Soru başarısı ve çıktı başarısı tek fonksiyondan hesaplanır: `LearningOutcomeService.ResultForAQuestion`.
- Şifre doğrulaması tek yerde: `AuthService.VerifyPassword`.
- Sınavı/dersi değiştiren her işlem `GetExamForEditAsync` / `GetCourseForEditAsync` kontrolünden geçer (yetki + kapalı dönem).
- Örnek dosyada doğru kitapçık eşleştirmesi: B = A + 3 (A23→1, A24→2, A25→3).
- Kullanıcılar silinmez, pasifleştirilir; dönemler silinmez.
- AI: hocanın API anahtarı ~10 gün sonra gelecek (yaklaşık 21-11-2026); o zamana kadar `IAiService` + geçici sağlayıcı ile ilerlenir.

## Kalan görevler (bu sırayla)
1. Görev 20: Değerlendirme kuralları + dönem değerlendirmesi + harf notları.
2. Görev 21: Dönem Analiz Raporu + işlem kaydı.
3. Görev 24: Resmi Excel formu TF-BM-SBA-01/02.
4. Görev 25: PDF + dönem Excel.
5. Görev 22: `IAiService` + geçici sağlayıcı + soru ↔ çıktı eşleştirme.
6. Görev 23: AI "Sınavın Değerlendirmesi".
7. Sonra Faz 4.

## Açık notlar
- Pasifleştirilen kullanıcının açık oturumu çıkış yapana kadar sürüyor (Faz 4'te bakılacak).
