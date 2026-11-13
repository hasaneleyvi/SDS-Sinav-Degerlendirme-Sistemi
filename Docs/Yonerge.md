# SINAV BAŞARISI ANALİZ VE DEĞERLENDİRME SİSTEMİ

## Yazılım Geliştirme ve Sistem Gereksinimleri Yönergesi

> Kaynak: Danışman (İlkay ÇINAR) tarafından 12-11-2026 tarihinde paylaşılan `Sinav_Basarisi_Analiz_Degerlendirme_Sistemi_Yonerge.docx`. Bu dosya resmi yönergenin metnidir; içeriği değiştirilmez.

Bu projede, fakülte düzeyinde kullanılacak, Bologna sistemiyle bütünleşik, yapay zekâ destekli ve denetlenebilir bir ölçme-değerlendirme platformu **sıfırdan** geliştirilecektir. **Teknoloji seçimi serbesttir** (örneğin ASP.NET Core, React, TypeScript, PostgreSQL, Docker).

## 1. Sistemin Amacı ve Kapsamı

Sistem derslerin sınav sonuçlarını merkezi olarak yönetir, öğrenme çıktılarıyla ilişkilendirir, analiz eder ve raporlar. Temel işlevler:

- Akademik dönem, bölüm, ders ve kullanıcı yetkilerinin merkezi yönetimi
- Bologna sisteminden ders ve öğrenme çıktılarının aktarılması
- Çoktan seçmeli, açık uçlu ve karma sınavların değerlendirilmesi; optik dosyaların öğrenci kayıtlarıyla eşleştirilmesi
- Yapay zekâ destekli soru–öğrenme çıktısı eşleştirmesi ve iyileştirme önerileri
- Öğrenci, soru, sınıf, ders ve öğrenme çıktısı bazlı analizler; kurumsal ve MÜDEK raporları
- Geçmiş dönemlerin arşivlenmesi ve karşılaştırılması

## 2. Kullanıcı Rolleri

| Rol | Yapabilecekleri |
|---|---|
| Dekanlık Yönetimi | Akademik yıl ve güz/bahar dönemlerini açar, kapatır, arşivler. Bölümleri tanımlar, bölüm başkanı atar. Optik form şablonunu, harf notu aralıklarını ve varsayılan sınav ağırlıklarını belirler. Fakülte/bölüm raporlarını, işlem ve hata kayıtlarını izler. |
| Bölüm Başkanlığı | “Bologna’dan Dersleri Getir” ile dersleri ve öğrenme çıktılarını aktarır; kod, ad, yarıyıl, kredi/AKTS bilgilerini kontrol eder. Derslere bir veya birden fazla öğretim elemanı atar. Kurumsal kimlik servisi yoksa hesap ve şifre sıfırlamayı yönetir. Bölüm raporlarını ve değerlendirmelerin tamamlanmasını izler. |
| Öğretim Elemanı | Kendi dersleri için sınav oluşturur; soru dosyası, optik dosya ve öğrenci listesi yükler. Cevap anahtarını elle girer veya yapay zekânın ayrıştırdığı anahtarı onaylar. **Açık uçlu sorularda her öğrenciye soru soru puan girer; sonradan değiştirdiği bir not için değişikliğin nedenini yazar.** Soru–çıktı eşleştirmelerini onaylar, analizleri inceler, rapor indirir; dersine yardımcı atar veya yetkisini kaldırır. |
| Yardımcı Öğretim Elemanı | Öğretim elemanı rolünün alt rolüdür. Atandığı ders ve dönemde sorumlu öğretim elemanıyla aynı sınav, puanlama, eşleştirme ve raporlama işlemlerini yapar. Başka yardımcı atayamaz; bölüm ve fakülte ayarlarını değiştiremez. |

**Kurallar:** Her kullanıcı yalnızca yetkili olduğu ders ve bölümlere erişir. Merkezi kural değişiklikleri yürürlük tarihi ve dönem belirtilerek sürümlenir; kesinleşmiş geçmiş sonuçlar kendiliğinden değişmez. Bologna güncellemesinde eski ve yeni bilgiler karşılaştırılır, değişiklikler onayla uygulanır. Üniversitenin kimlik ve personel servisleri yoksa kullanıcı tanımlama, öğrenci listesi ve şifre sıfırlama işlemleri sistemin kendi arayüzlerinden yapılır; bu servislerin olmaması geliştirmeyi engellemez.

## 3. Sınav Süreci

Bir sınav altı adımda işlenir:

1. **Sınav oluşturma:** Sınav türü (çoktan seçmeli, açık uçlu, karma) ve bileşeni (ara sınav, final, bütünleme, proje, ödev, uygulama, kısa sınav) seçilir; soru dosyası (PDF/Word), optik dosya (.txt) ve öğrenci listesi (.xlsx) yüklenir.
2. **Cevap anahtarı:** Elle girilir ya da yapay zekâ soru dosyasından soru numarası, metin, seçenek, cevap ve puanları ayrıştırır (görsel, denklem, kod ve tablolar mümkün olduğunca korunur). Okunamayan kısımlar uydurulmaz, kullanıcıya bildirilir; anahtar öğretim elemanı onaylamadan kesinleşmez.
3. **Veri eşleştirme:** Optik kayıtlar öğrenci numarası ve kitapçık türüne göre eşleştirilir; boş ve çift işaretler işlenir. Şüpheli eşleşmeler kullanıcı onayı olmadan birleştirilmez. Yeni optik form şablonları kod değişikliği gerektirmeden tanımlanabilir.
4. **Not düzenleme:** Ham not soru puanlarından hesaplanır; iptal soru, birden fazla doğru şık, farklı kitapçık, proje ve bonus puan desteklenir. Her değişiklikte eski/yeni değer, kullanıcı, tarih ve gerekçe saklanır.
5. **Öğrenme çıktıları:** Yapay zekâ soru–çıktı eşleştirmesini önerir, öğretim elemanı onaylar (Bölüm 4).
6. **Analiz ve değerlendirme:** İstatistikler, grafikler ve iyileştirme raporları üretilir (Bölüm 5).

Sınav ağırlıkları (bütünlemenin finalin yerine geçmesi dâhil) dersin ve üniversitenin değerlendirme esaslarına göre ayarlanabilir olmalıdır.

## 4. Yapay Zekâ Destekli Özellikler

**Soru–çıktı eşleştirmesi:** Yapay zekâ her soruyu Bologna’daki ders öğrenme çıktılarıyla eşleştirir; birincil/ikincil ilişki ve kısa gerekçe önerir (örneğin S3 → ÖÇ2 birincil, ÖÇ3 ikincil). Öğretim elemanı öneriyi kabul eder, düzenler veya siler. Bir soru birden fazla çıktıyı ölçüyorsa puan dağılımı açıkça tanımlanır ve genel başarıda çift sayım yapılmaz.

**İyileştirme önerileri:** Yapay zekâ başarı verilerine dayanarak öneri üretir (örneğin düşük başarılı konuya daha fazla süre ayırmak, örnek soru çözümünü artırmak, çok sayıda öğrencinin aynı yanlış şıkkı seçtiği sorunun ifadesini incelemek). Her öneri ilgili soru, oran ve çıktıyla gerekçelendirilir; öğretim elemanı öneriyi kabul eder, düzenler veya kendi değerlendirmesini yazar.

**Temel ilke:** Yapay zekâ yalnızca öneride bulunur, hata yapabileceği kabul edilir; notları kendiliğinden değiştirmez ve nihai karar öğretim elemanına aittir. Kullanılan model ve sürümü kaydedilir; yapay zekâya gönderilen veriler kimliksizleştirilir, onaysız kişisel veri aktarılmaz.

## 5. Analizler ve Raporlar

| Analiz | İçerik |
|---|---|
| Sınıf geneli | Ortalama, medyan, standart sapma, en düşük/en yüksek puan, katılım, başarı dağılımı, geçme oranı, harf notu dağılımı |
| Soru bazlı | Doğru/yanlış/boş oranları, şık tercihleri, açık uçlu puan dağılımı; yeterli veri varsa madde güçlük ve ayırt edicilik |
| Öğrenme çıktısı | Ölçen soru sayısı, toplam puan, başarı oranı, ilişkili öğrenci sayısı; başarının hangi sorulardan nasıl hesaplandığı görülebilir. Başarı eşikleri ayarlanabilir; hiç ölçülmeyen çıktılar “Ölçülmedi / Yetersiz veri” olarak işaretlenir. |
| Öğrenci bazlı | Cevaplar, doğru yanıtlar, puanlar ve çıktı başarısı; yüksek/orta/düşük başarıyı temsil eden örnek kâğıtlar. Toplu raporlarda öğrenci kimlikleri gizlenir. |
| Dönem sonu | Dersin değerlendirme planına göre birleşik sonuçlar (tek final veya proje ağırlıklı dersler dâhil) ve önceki dönemlerle karşılaştırma; değişen çıktı tanımları belirtilir. |

**Raporlar:** Sınav, öğrenci performansı, ders öğrenme çıktısı, dönem değerlendirme, iyileştirme, bölüm ve fakülte raporları **PDF, Excel ve Word** olarak indirilebilir. Rapor üst bilgisinde yıl, dönem, bölüm, ders, öğretim elemanı, sınav türü ve rapor tarihi bulunur; değerler ekrandakilerle aynı olmalıdır.

**Sürekli iyileştirme ve soru bankası:** Kararlaştırılan önlemler ve sonraki dönemlerdeki etkileri kaydedilir (MÜDEK); mimari ileride program çıktısı eşleştirmesine uygun olmalıdır. Tekrar kullanılan soruların geçmiş başarısı soru bankasında izlenir; erişim ve gizlilik kurallarına uyulur.

## 6. Güvenlik ve Veri Bütünlüğü

- Ders ve bölüm bazında erişim kontrolü uygulanır; kurumsal kimlik doğrulama tercih edilir.
- Şifreler açık metin tutulmaz; tahmin edilebilir varsayılan şifre kullanılmaz.
- Kritik işlemler, not değişiklikleri ve yardımcı atamaları denetim kaydına yazılır.
- Bologna çıktıları, cevap anahtarları, optik şablonlar ve not kuralları sürümlenir; arşivdeki dönemler yeni ayarlardan etkilenmez.
- KVKK ve kurum bilgi güvenliği kurallarına uyulur; yedekleme, veri kurtarma ve işlem geri alma mekanizmaları bulunur.
- Sistem ilk olarak Teknoloji Fakültesi için kurulsa da çok fakülteli kullanıma uygun tasarlanır.

## 7. Geliştirme Aşamaları

| Aşama | Geliştirilecek bileşen | Öncelik |
|---|---|---|
| 1 | Roller, yardımcı yetkisi, dönem/bölüm yönetimi | Kritik |
| 2 | Bologna aktarımı ve ders/öğretim elemanı eşleştirme | Kritik |
| 3 | Optik ve öğrenci verileri, sınav ve puanlama | Kritik |
| 4 | Soru yükleme, yapay zekâ ile cevap ayrıştırma, çıktı eşleştirme | Kritik |
| 5 | Öğrenci, soru, çıktı ve dönem analizleri | Kritik |
| 6 | Yapay zekâ destekli değerlendirme ve iyileştirme raporları | Kritik |
| 7 | Karşılaştırma, arşiv, entegrasyon ve ek raporlar | Yüksek |

Öncelikler geliştirme sırasını gösterir; teslim kapsamını azaltmaz.

## 8. Kabul Kriterleri

Teslimde aşağıdakiler gösterilmelidir (testlerde mümkün olduğunca gerçek öğrenci verisi yerine sentetik örnek veri kullanılır):

1. Öğretim elemanı başkasının dersine, bölüm başkanı başka bölümlere erişemez.
2. Yardımcı öğretim elemanı atanabilir ve yetkisi kaldırılabilir.
3. Bologna değişiklikleri eski kayıtları bozmaz.
4. Farklı kitapçıklar doğru puanlanır; boş, çift işaretli ve hatalı numaralı optik kayıtlar yönetilebilir.
5. Yapay zekânın yanlış ayrıştırdığı cevap anahtarı düzeltilebilir.
6. Bir soru birden fazla öğrenme çıktısıyla ilişkilendirilebilir.
7. Not düzeltmeleri istatistiklere doğru yansır; arşivdeki dönemler yeni ayarlardan etkilenmez.
8. Yapay zekâ önerileri gerçek sayısal analizlerle tutarlıdır.
9. İndirilen raporlardaki değerler ekrandakilerle aynıdır.
