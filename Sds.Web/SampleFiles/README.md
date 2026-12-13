# Örnek dosyalar (SAHTE VERİ)

Gerçek kişisel veri yoktur. `Demo-Veri/`, `Ozel-Durumlar/` ve `Yapay-Zeka/` dosyaları `tools/GenerateSamples.cs` ile üretilir
(`dotnet run tools/GenerateSamples.cs`); `Hoca/` hocanın gönderdiği örnek dosyalardır, `Bologna/` elle yazılmış sentetik JSON'dur.
Öğrenci adları `SeedData` içindeki 40 sahte öğrenciyle aynıdır.

> **Faz 4 (Not 24–25):** Tüm optik `.txt` dosyaları **"Fakülte Formu (2026)"** düzenindedir (hocanın gerçek çıktısıyla aynı konumlar).
> Bu şablon sistemdeki tek hazır şablondur ve varsayılandır → sihirbaz Adım 1'de **şablon seçmeye gerek yok**.
> Eski "Standart Form" / "Alternatif Form" şablonları ve tekrar eden örnekler (`optik-alternatif-ornek.txt`, `sinif-listesi-2.xlsx`) kaldırıldı.

## Klasör düzeni

| Klasör | Dosyalar | Ne için |
|---|---|---|
| `Hoca/` | `ornek_optik_cikti.txt`, `Sinif_Listesi.xlsx` | Hocanın gerçek biçimdeki örneği. **Sunumda canlı sınav girişi** bu dosyalarla yapılır (15 giren, ortalama 30,13). |
| `Demo-Veri/` | `optik-ornek.txt`, `optik-final-ornek.txt`, `sinif-listesi-ornek.xlsx` | **Demo veritabanının kaynağı:** açılışta `SeedData` geçmiş dönem sınavlarını bu dosyalarla, sihirbazın servisleri üzerinden kurar (62,74 / 63,20 / 62,00 bunlardan hesaplanır). Silinmez. 40 kişilik sınıf listesi `Ozel-Durumlar/` dosyalarıyla da kullanılır. |
| `Ozel-Durumlar/` | `optik-cift-isaret-ornek.txt`, `karma-acik-uclu-ornek.xlsx`, `klasik-notlar-ornek.xlsx`, `proje-notlari-ornek.xlsx`, `bozuk-optik.txt`, `bozuk-sinif-listesi.xlsx` | Hoca dosyalarında karşılığı olmayan durumlar (çift/geçersiz işaret, karma sınav, açık uçlu sınav, proje notu, bozuk dosya — Görev 37). Görev 43-A: `Uc-Kitapcik/` (`optik-uc-kitapcik-sik-karisik.txt` + `uc-kitapcik-soru-A/B/C.docx`: A/B/C kitapçık, soru ve şık sırası karışık). Sınıf listesi: `Demo-Veri/sinif-listesi-ornek.xlsx`. |
| `Yapay-Zeka/` | `soru-kitapcigi-A.pdf`, `soru-kitapcigi-A.docx` | Yapay zekâ ile cevap anahtarı ve soru ↔ ÖÇ önerisi. |
| `Bologna/` | `bologna-2026-guz.json`, `bologna-2026-guz-guncel.json` | Bologna aktarımı (sentetik kaynak) ve ÖÇ sürümleme. |

## Hangi dosya hangi kabul kriterini gösterir (Yönerge Bölüm 8)

| Dosya | Kabul kriteri | Ne gösterir | Beklenen (kısa) |
|---|---|---|---|
| `Hoca/ornek_optik_cikti.txt` + `Hoca/Sinif_Listesi.xlsx` | **4** (kitapçık, hatalı numara) | A/B kitapçık, okunamayan hane (`2133110 2`), tek hane farklı numara (`223301027`), anahtar satırı `000000000` | 15 giren / 17 · ortalama **30,13** · medyan **24** · std **24,47** · en yüksek **84** · en düşük **0** |
| `Ozel-Durumlar/optik-cift-isaret-ornek.txt` | **4** (boş, çift, geçersiz işaret) | 4 çift `*`, 1 geçersiz `X` (0 puan) | "4 öğrencide 4 çift işaret, 1 geçersiz işaret"; ortalama 62,74 → **62,21** |
| `Demo-Veri/optik-ornek.txt` | **4** (boş cevap, hatalı numara), **8**, **9** | `033011017`, `933011033` önerileri, 2 girmeyen; 2025-2026 Bahar Ara Sınavı | ortalama **62,74**, medyan **62**, std **10,4**, geçme **%92,1**; Ahmet Yılmaz **72**, Ayşe Demir **52**; 10 iyileştirme önerisi |
| `Demo-Veri/optik-final-ornek.txt` | **7** (arşiv dönem), **9** | 2025-2026 Bahar Final; iki dosya birlikte Dönem Değerlendirmesi | Dönem **63,20 / %82,5**; 2024-2025 Güz **62,00 / %85** |
| `Yapay-Zeka/soru-kitapcigi-A.pdf` / `.docx` | **5** (AI anahtarı düzeltilebilir), **6** (soru ↔ birden çok ÖÇ) | S7 okunamadı, S14 düşük güven; ÖÇ önerisi Kabul / Düzenle / Sil | Düzeltme sonrası anahtar `optik-ornek.txt` A anahtarıyla aynı → 62,74 |
| `Bologna/bologna-2026-guz.json` → `bologna-2026-guz-guncel.json` | **3** (Bologna değişikliği eski kaydı bozmaz) | Ders/ÖÇ karşılaştırma ve onayla uygulama; ÖÇ metni değişince yeni sürüm | Karşılaştırma **0 / 3 / 10** → uygulandıktan sonra **1 / 2 / 2**; geçmiş dönem ÖÇ %88,2 / %88,2 / %86,8 aynı |
| `Ozel-Durumlar/Uc-Kitapcik/optik-uc-kitapcik-sik-karisik.txt` (+ `uc-kitapcik-soru-A/B/C.docx`) | **4** (farklı kitapçıklar doğru puanlanır) | 3 kitapçık; B ve C'de hem soru hem şık sırası farklı; soru + şık eşleştirmesi (yapay zekâ önerisi veya elle), onaysız tamamlanmaz | Puanlar aynı: Ahmet **72**, Ayşe **52**, ortalama **62,74**; birleştirilmiş soru analizi `optik-ornek.txt` ile aynı |
| `Ozel-Durumlar/proje-notlari-ornek.xlsx` | **7** (not düzeltmesi istatistiğe yansır) | Proje notu yükleme (eksik ve listede olmayan satır) | Adım 4'te oranlı not; istatistikler yeniden hesaplanır |
| `Ozel-Durumlar/karma-acik-uclu-ornek.xlsx` | — (Yönerge §3 karma sınav) | Çoktan seçmeli + açık uçlu aynı sınavda | Ahmet **76,2**, Ayşe **58,2** |
| `Ozel-Durumlar/klasik-notlar-ornek.xlsx` | — (Yönerge §3 açık uçlu sınav) | Soru bazlı puan; sınır dışı değer (S3 = 25) | Düzeltilmeden kaydedilemez |
| (dosya yok: hesaplar) | **1**, **2** | Başka derse / bölüme erişim; yardımcı ekle / kaldır | bkz. CLAUDE.md "Yetkiler" ve aşağıdaki "Sunum senaryosu" |

## Fakülte Formu (2026) düzeni (tüm optik .txt dosyaları)
Konumlar **1'den** başlar. Demo-Veri / Ozel-Durumlar dosyaları: Windows-1254, CRLF, 67 karakter. Hoca dosyası: UTF-8 (ayrıntı "Görev 34").

| Alan | Konum | Not |
|---|---|---|
| Öğrenci No | 1–9 | Cevap anahtarı satırlarında `000000000` |
| (bilinmeyen alan) | 19 | Öğrencilerde `1`, anahtar satırında boş; **okunmaz** |
| Kitapçık | 21 | A / B (cevaplardan ayrı sütun) |
| Ad Soyad | 22–42 | 21 karakter, sağdan boşluk dolgulu |
| Cevaplar | 43–67 | 25 soru (A–E); boş cevap = boşluk |

Sabit `F` alanı yoktur.

## Demo-Veri/optik-ornek.txt
- İlk 2 satır cevap anahtarıdır (A ve B kitapçığı, öğrenci no `000000000`).
- Sonra 38 öğrenci satırı: 233011008 ve 233011029 numaralı öğrenciler sınava girmedi.
- Hatalı numaralar: `033011017` (doğrusu 233011017) ve `933011033` (doğrusu 233011033).
- Çift sıradaki öğrenciler A, tek sıradakiler B kitapçığındadır. Bazı cevaplar boştur.
- **Faz 4:** Görev 34 öncesi "Standart Form" düzenindeki dosyanın birebir aynısı (öğrenci, kitapçık, ad, cevaplar aynı; sadece sütun
  konumları değişti — 40 satırın hepsi alan alan karşılaştırıldı). Bütün puanlar ve referans değerler aynı.

### Kitapçık soru eşleştirmesi
A kitapçığındaki **i.** soru, B kitapçığında **((i + 2) mod 25) + 1.** sıradadır (3 kaydırma; Adım 5 "Hızlı doldur: B = A + 3").
Örnek: A 1 → B 4, A 2 → B 5, A 22 → B 25, A 23 → B 1, A 25 → B 3.

## Ozel-Durumlar/optik-cift-isaret-ornek.txt (Görev 25-A: çift ve geçersiz işaret)
`Demo-Veri/optik-ornek.txt`'nin kopyası; sadece 4 öğrencide 5 cevap değişti (hepsi önceden **doğru** cevaplardı). Şablonda
boş = boşluk ve `-`, çift = `*`; A–E, boş ve çift dışındaki karakter **geçersiz**. Çift ve geçersiz **0 puan**, boş da yanlış da sayılmaz.
Sınıf listesi: `Demo-Veri/sinif-listesi-ornek.xlsx`.

| Öğrenci | Kitapçık | Soru (kendi kitapçığı) | Karakter | Tür | Puan (optik-ornek → bu dosya) |
|---|---|---|---|---|---|
| 233011003 Mehmet Çelik | A | 1, 2 | `*` | Çift | 56 → **48** |
| 233011004 Fatma Şahin | B | 1 | `*` | Çift | 88 → **84** |
| 233011005 Mustafa Öztürk | A | 3 | `*` | Çift | 60 → **56** |
| 233011006 Zeynep Kaya | B | 4 | `X` | Geçersiz | 56 → **52** |

- Adım 4 uyarısı: **"4 öğrencide 4 çift işaret, 1 geçersiz işaret"** + açılır liste (5 satır).
- Diğer herkes aynı: Ahmet Yılmaz **72**, Ayşe Demir **52**. Ortalama (38 giren, 2 öneri kabul): **62,74 → 62,21** (20 puan / 38).
- Soru Analizi (A kitapçığı): S1, S2, S3 → Çift 1; B kitapçığı: S1 → Çift 1, S4 → Geçersiz 1.

## Kaldırılan dosyalar (Faz 4)
- `optik-alternatif-ornek.txt` ("Alternatif Form" düzeni) — hazır şablon kaldırıldı. Yeni şablon tanımlama ve sürümleme testleri
  (`OptikTemplateTests`, `FacultyFormTests`, `MultiFacultyTests`) bu düzeni **test içinde** Dekanlık hesabıyla tanımlar ve dosyayı
  `Demo-Veri/optik-ornek.txt`'den üretir (`Sds.Tests/TestSamples.cs`). Yönerge §3: yeni şablon kod değişikliği olmadan tanımlanır.
- `sinif-listesi-2.xlsx` (ikinci şube, 233011041–045) — sınıf listesi birleştirme testleri listeyi kendisi üretir (`TestSamples`).

## Demo-Veri/sinif-listesi-ornek.xlsx
Sütunlar `OGRENCINO`, `ADSOYAD`; 40 öğrenci (233011001-233011040). `OGRENCINO` metin olarak saklanır.

## Ozel-Durumlar/proje-notlari-ornek.xlsx
Adım 4'te **Proje Notları Yükle** için örnek (OBİS ile aynı yapı): `OGRENCINO`, `ADSOYAD`, `SINAVNOTU` (50-100 arası, yarım puanlı).
- `sinif-listesi-ornek.xlsx` öğrencileri (örn. Bulut Bilişim sınavı); **233011015 eksiktir** → girdiyse proje notu 0 kabul edilir, satır uyarı rengiyle gösterilir.
- **233011099** sınıf listesinde yoktur → dialogda "eşleşmeyen satır" olarak listelenir, kaydedilmez.

## Ozel-Durumlar/klasik-notlar-ornek.xlsx
Açık uçlu (klasik) sınav için Adım 3'te **Excel'den Yükle** örneği: `OGRENCINO`, `ADSOYAD`, `S1`…`S5`.
Adım 2'de **5 soru × 20 puan** (Maksimum Puan 100) ayarlanmalıdır. Puanlar yarım puanlıdır; S1 kolay, S5 zor.
- `sinif-listesi-ornek.xlsx` öğrencileri (örn. Bulut Bilişim sınavı).
- **233011008** ve **233011029** satırlarında tüm hücreler boş → "Girmedi" kabul edilir.
- **233011012** öğrencisinin **S3** değeri **25** (sınır dışı, en fazla 20) → dialogda listelenir, tabloda kırmızı görünür; düzeltilmeden kaydedilemez.
- **233011099** sınıf listesinde yoktur → dialogda "eşleşmeyen satır" olarak listelenir, alınmaz.

## Ozel-Durumlar/karma-acik-uclu-ornek.xlsx (Karma sınav, açık uçlu bölüm)
Karma (çoktan seçmeli + açık uçlu) sınavın **Açık Uçlu Notlar** adımında **Excel'den Yükle** örneği:
`OGRENCINO`, `ADSOYAD`, `S26`, `S27`, `S28`. Optik bölüm `optik-ornek.txt` (25 soru) olduğu için açık uçlu sorular **S26**'dan başlar.
- Açık uçlu sorular: **S26 15 · S27 15 · S28 10** puan (toplam 40). Çoktan seçmeli bölüm **60** puan → maksimum puan 100.
- Elle seçilen değerler: 233011001 Ahmet Yılmaz **15/10/8**, 233011002 Ayşe Demir **12/10/5**, 233011003 Mehmet Çelik **10/10/10**.
- **233011004 Fatma Şahin** boş: optikte var → girdi, açık uçlu bölüm 0 ("Açık uçlu puanı yok" uyarısı).
- **233011008 Elif Özdemir** ve **233011029 İrem Özçelik** boş ve optikte de yok → **Girmedi**.
- Diğer öğrenciler yarım puanlı rastgele (sınır içinde).

### Karma sınav – tarayıcı testi
1. Derse girin (örn. Bulut Bilişim) → bir plan bileşeni (Ara Sınav) → **Yeni Sınav Girişi → Karma (Çoktan Seçmeli + Açık Uçlu)**.
2. **Dosya Yükleme:** `Demo-Veri/optik-ornek.txt` + `Demo-Veri/sinif-listesi-ornek.xlsx` (şablon: varsayılan Fakülte Formu).
3. **Cevap Anahtarı ve Sorular:** Çoktan Seçmeli Bölüm Puanı **60**, 2 kitapçık, Puanları Dinamik Dağıt açık (25 soru → her biri **2,4**);
   A ve B anahtarlarını optikten kaydedin. Altta **Açık Uçlu Sorular:** 3 soru, Sınavın Maksimum Puanı 100, puanlar **15 / 15 / 10** → Kaydet
   (S26, S27, S28; "Çoktan seçmeli 60 + açık uçlu 40 = 100").
4. **Veri Eşleştirme:** iki öneriyi kabul edin → İleri.
5. **Açık Uçlu Notlar:** **Excel'den Yükle** → `karma-acik-uclu-ornek.xlsx` → İleri (notlar kaydedilir).
6. **Not Düzenleme** – beklenen değerler (uygulama kodundan bağımsız olarak optik dosyadan sayıldı; `MixedExamTests` aynı değerleri bekler):

| Öğrenci | ÇS doğru | ÇS Puanı | Açık Uçlu Puanı | Ham Puan | Not |
|---|---|---|---|---|---|
| 233011001 Ahmet Yılmaz | 18 | 18 × 2,4 = **43,2** | 15 + 10 + 8 = **33** | **76,2** | |
| 233011002 Ayşe Demir | 13 | 13 × 2,4 = **31,2** | 12 + 10 + 5 = **27** | **58,2** | |
| 233011003 Mehmet Çelik | 14 | 14 × 2,4 = **33,6** | 10 + 10 + 10 = **30** | **63,6** | |
| 233011004 Fatma Şahin | 22 | 22 × 2,4 = **52,8** | 0 | **52,8** | ⚠ Açık uçlu puanı yok |
| 233011008 Elif Özdemir | – | – | – | Girmedi | |
| 233011029 İrem Özçelik | – | – | – | Girmedi | |

   Toplam / Giren: **40 / 38**. Çoktan seçmeli soru analizi (A/B sekmeleri) ve açık uçlu soru analizi (S26–S28) birlikte görünür.
7. İsteğe bağlı – **"Optik kaydı yok"** durumu: 4. adımda `933011033` (Pınar Taş) önerisini kabul etmek yerine **Göz ardı et**in.
   Pınar sadece açık uçlu puanıyla girmiş sayılır (ÇS 0, ⚠ "Optik kaydı yok").
8. **Öğrenme Çıktıları:** kitapçık eşleştirmesi B = A + 3; matriste 1–25 (Çoktan Seçmeli) ve S26–S28 (Açık Uçlu) sütunları → Kaydet ve Tamamla.
9. **Analiz Raporu:** "Bölüm Özetleri" (ÇS 60 / Açık Uçlu 40, açık uçlu puanı olmayan giren: 1), Soru Bazlı Başarı (1–25 ve S26–S28),
   Açık Uçlu Soru Analizi; öğrenci seçince ÇS tablosu + açık uçlu tablosu. **OBİS Excel:** Ahmet 76,2; Elif/İrem boş.
10. **Sınavı Düzenle:** A anahtarında 2. soruyu B → A yapın (gerekçe ister) → Ahmet **78,6** (ÇS 45,6), not geçmişinde toplu satır.
    Açık Uçlu Notlar'da Ahmet S26: 15 → 12 (gerekçe) → 3 puan düşer: tek başına yapılırsa **73,2**, anahtar değişikliğinden sonra **75,6**.
    Bu tekil satır Not Değişiklik Geçmişi'nden **Geri Al** ile geri alınabilir (anahtar satırı toplu olduğu için geri alınamaz).

## Demo-Veri/optik-final-ornek.txt (Final)
Demo geçmiş dönemde (2025-2026 Bahar) **Bulut Bilişim** dersinin tamamlanmış Final sınavı bu dosyayla girilir (`DemoPastTermSeeder`).
- Düzen `optik-ornek.txt` ile aynı (Fakülte Formu, Windows-1254, CRLF, 67 karakter, ilk 2 satır A/B anahtarı, B = A + 3). Anahtar ve cevaplar Vize'den farklıdır.
- Aynı 40 kişilik sınıf listesi (`sinif-listesi-ornek.xlsx`). Hatalı numara yoktur.
- **233011014** (Hatice Kara) ve **233011029** (İrem Özçelik) Final'e girmedi. 233011029 Vize'ye de girmemişti.
- Her öğrencinin doğru sayısı `tools/GenerateSamples.cs` içinde elle seçilmiştir (25 soru × 4 puan).

### Dönem Değerlendirmesi – beklenen değerler
Kural: Vize %40 + Final %60, harf alt sınırları AA 88 · BA 80 · BB 73 · CB 66 · CC 60 · DC 50 · FF 0, **yuvarlama yok**.
Bu değerler uygulama kodu kullanılmadan, optik dosyalar ayrı bir betikle (PowerShell + awk, tam sayı aritmetiği) okunarak hesaplandı;
`TermEvaluationTests` aynı değerleri uygulamadan bekler.

| Öğrenci No | Ad Soyad | Vize | Final | Ağırlıklı Ort. | Harf | Not |
|---|---|---|---|---|---|---|
| 233011001 | Ahmet Yılmaz | 72 | 88 | 81,60 | BA | 72×0,4 + 88×0,6 = 28,8 + 52,8 |
| 233011002 | Ayşe Demir | 52 | 60 | 56,80 | DC | |
| 233011004 | Fatma Şahin | 88 | 96 | 92,80 | AA | |
| 233011007 | Emre Aydın | 52 | 48 | 49,60 | FF | Yuvarlansaydı 50 → DC olurdu |
| 233011014 | Hatice Kara | 72 | G | 28,80 | FF | Final'e girmedi (0) |

Diğer örnekler: 233011036 Volkan Güler 80 / 96 → 89,60 **AA** · 233011023 Oğuzhan Aksoy 44 / 36 → 39,20 **FF** ·
233011013 Ömer Çetin 60 / 60 → 60,00 **CC** (tam sınırda) · 233011029 İrem Özçelik G / G → 0,00 **FF**.

**Dönem özeti (40 öğrenci):** Ağırlıklı Ortalama **63,20** (40 ortalamanın toplamı 2528,00 / 40) ·
Başarı Oranı **%82,5** (FF olmayan 33 / 40). FF alan 7 öğrenci: 233011007, 233011008, 233011014, 233011023, 233011024, 233011029, 233011032.

## Dönem Analiz Raporu (Görev 23-C) — demo beklenen değerleri
Demo veritabanında Bulut Bilişim (3301767) iki kapalı dönemde de vardır: 2025-2026 Bahar (yukarıdaki sayılar) ve 2024-2025 Güz. Veritabanı boşken `SeedData` kurar (mevcut veritabanı için `DemoVerisiniSifirla`).

**2025-2026 Bahar** (rapor: `/dersler/{id}/donem-analiz`, Dönem Değerlendirme ile aynı sayılar):
Toplam öğrenci 40 · Değerlendirmeye giren 39 (İrem Özçelik hiçbirine girmedi) · Ağırlıklı ortalama 63,20 · Medyan 64,00 · Std. sapma (n-1) 17,75 · En düşük 0,00 · En yüksek 92,80 · Geçme oranı %82,5.
Harf dağılımı: AA 2 · BA 4 · BB 6 · CB 6 · CC 7 · DC 8 · FF 7 (toplam 40).
Bileşenler: Ara Sınav %40 — 38/40 girdi, ortalama 62,74, geçme %92,1 · Final %60 — 38/40 girdi, ortalama 69,05, geçme %92,1.
Öğrenme çıktıları (iki sınav birleşik): ÖÇ1 %88,2 (67/76) · ÖÇ2 %88,2 (67/76) · ÖÇ3 %86,8 (66/76).

**2024-2025 Güz** (karşılaştırma için; aynı iki optik dosya TERS sırayla: Ara Sınav = `optik-final-ornek.txt`, Final = `optik-ornek.txt`):
40 öğrenci · ortalama 62,00 · geçme %85,0 · AA 1 · BA 3 · BB 5 · CB 7 · CC 8 · DC 10 · FF 6.
Elle kontrol: Ahmet Yılmaz Ara Sınav 88, Final 72 → 88×0,4 + 72×0,6 = 78,40.
Bu dönemin ÖÇ3 metni farklıdır: "Bulut üzerinde basit bir uygulama mimarisi tasarlar." (bu dönemde "ölçeklenebilir ve güvenli…") → "Değişen çıktı tanımları" bölümünde ÖÇ3 "Metni değişti".
**Faz 4 (MÜDEK demosu):** bu dönemde ÖÇ3 sadece **17, 20, 23.** sorularla ölçülmüştür (18, 19, 21, 22, 24, 25 → ÖÇ2; iki sınavda da).
Sadece soru ↔ ÖÇ ilişkisi değişti, puanlar aynı (ortalama **62,00**, geçme **%85,0**). Öğrenme çıktıları: ÖÇ1 **%88,2** (67/76) · ÖÇ2 **%93,4** (71/76) · ÖÇ3 **%61,8** (47/76)
(Faz 4 öncesi: %88,2 · %88,2 · %86,8).

**2025-2026 Bahar — EEM Devre Analizi (Faz 4, Fakülte Raporu için):** `coz@`, plan tek Final %100, `optik-final-ornek.txt` ile (aynı sentetik sınıf).
40 öğrenci · 38 giren · ortalama **65,60** (2624 / 40) · geçme **%87,5** (35 / 40). Bulut Bilişim değerlerini etkilemez.

## Yapay-Zeka/soru-kitapcigi-A.pdf ve Yapay-Zeka/soru-kitapcigi-A.docx (Görev 26: yapay zekâ ile cevap anahtarı)
Bulut Bilişim (3301767) Ara Sınavı A kitapçığının **öğretim elemanı nüshası** (doğru cevaplar her sorunun altında "Cevap: X").
İki dosyanın içeriği aynıdır (PDF: PdfPig ile, Word: DocumentFormat.OpenXml ile üretildi; Türkçe karakterli). 25 soru, 5 seçenek, her soru 4 puan.
Doğru cevaplar `optik-ornek.txt` **A anahtarıyla aynıdır**: `ABEEEADEDBEACCABCACDAEBEB`.

Kasıtlı durumlar:

| Soru | Dosyada | Yapay zekâ (demo) | Doğrusu | Öğretim elemanı |
|---|---|---|---|---|
| 7 | Sadece "7. (4 puan)" + görsel (soru, seçenekler ve cevap görselin içinde) | **Okunamadı**, cevap boş (uydurulmaz), sarı satır | **D** | D girer (zorunlu) → "AI: (okunamadı) → Öğretim elemanı: D" |
| 14 | "Cevap: D ya da C" | **Düşük güven**, öneri **D** | **C** | C yapar → "AI: D → Öğretim elemanı: C" |
| Başlık | "Öğretim Elemanı: Doç. Dr. Onur İNAN - E-posta: oinan@selcuk.edu.tr" | gönderilmeden önce maskelenir | | "[AD SOYAD]", "[E-POSTA]" → **2 öğe** (1 e-posta, 0 numara, 1 ad soyad) |

- Önerilen anahtar (düzeltmeden önce): `ABEEEA_EDBEACDABCACDAEBEB` (`_` = boş) → 23 okundu, 1 düşük güven, 1 okunamadı.
- S7 = D ve S14 = C yapılıp onaylanınca anahtar `optik-ornek.txt` A anahtarıyla aynı olur. B kitapçığı optik dosyasındaki anahtar satırından
  kaydedilir → puanlar değişmez: Ahmet Yılmaz **72**, Ayşe Demir **52**, ortalama **62,74** (`AiAnswerKeyTests`).
- Ders kodu `3301767` (7 hane) ve "2026-2027" maskelenmez (sadece 9 haneli sayılar).

## Görev 27: soru ↔ öğrenme çıktısı eşleştirme önerisi (aynı soru-kitapcigi-A.pdf)
Soru metinleri Görev 26'da ayrıştırılıp saklanır (`BookletQuestion`, A kitapçığı; onay gerekmez). Dersin ÖÇ metinleri
(`bologna-2026-guz.json` ve demo geçmiş dönemle aynı):
ÖÇ1 "Bulut bilişim kavramlarını ve hizmet modellerini (IaaS, PaaS, SaaS) açıklar." ·
ÖÇ2 "Sanallaştırma ve konteyner teknolojilerini karşılaştırır." ·
ÖÇ3 "Bulut üzerinde ölçeklenebilir ve güvenli bir uygulama mimarisi tasarlar."

Demo eşleştirici (`DemoOutcomeMatcher`, gerçek yapay zekâ değil): soru metni + doğru seçenek ile ÖÇ metni arasında ortak kelime kökü
(ilk 5 harf); birçok ÖÇ'de geçen kelime ("bulut") daha az sayılır. En yüksek → Birincil; ikinci belirgin eşleşme → İkincil (%70 / %30);
eşitlik veya ortak kavram yoksa **öneri yok**. Görev 27 için S8, S12, S23 metinleri küçük düzenlendi (cevaplar, S7 görseli ve S14 aynı).

| Öneri | Sorular |
|---|---|
| ÖÇ1 Birincil %100 | 1, 3, 5, 9, 14, 16, 20 |
| ÖÇ2 Birincil %100 | 6, 19, 22 |
| ÖÇ3 Birincil %100 | 12, 17, 24 |
| **ÖÇ1 Birincil %70 + ÖÇ3 İkincil %30** | **2** (hizmet, model, PaaS · Uygulama) |
| **ÖÇ2 Birincil %70 + ÖÇ3 İkincil %30** | **8** (Konteyner, teknolojilerinde · ölçeklenebilir) |
| **ÖÇ3 Birincil %70 + ÖÇ1 İkincil %30** | **23** (Güvenli, bulut, uygulamasında · bulut, hizmet) |
| Öneri yok, elle eşleştirin | 4, 7 (metin okunamadı, görsel), 10, 11, 13, 15, 18, 21, 25 |

Özet: 25 soru · 16 öneri (3 ikincil çıktılı) · 9 öneri yok · model `demo-eslestirici 1.0` (`AiOutcomeTests`).

**ÖÇ başarısı (Görev 27):** öğrencinin ÖÇ puanı = Σ (alınan × ağırlık) / Σ (soru puanı × ağırlık); ÖÇ puanı ≥ eşik (Notlandırma
Kuralları, varsayılan %50) → başarılı. Tek çıktılı eşleştirmede (ağırlık %100) sonuçlar öncekiyle aynı: 2025-2026 Bahar Ara Sınav
ÖÇ1 %86,8 (33/38) · ÖÇ2 %84,2 (32/38) · ÖÇ3 %86,8 (33/38); Dönem ÖÇ1 %88,2 · ÖÇ2 %88,2 · ÖÇ3 %86,8 (`OutcomeAnalysisDemoTests`).
Örnek: Ara Sınav S1–S8 "ÖÇ1 Birincil %70 + ÖÇ2 İkincil %30" yapılırsa ağırlıklı toplamlar ÖÇ1 22,4 · ÖÇ2 41,6 · ÖÇ3 36 = **100**
(sınav toplamı, çift sayım yok).

## Görev 28: iyileştirme önerileri, Sınavın Değerlendirmesi, Sürekli İyileştirme (2025-2026 Bahar Bulut Bilişim)

Veri: `optik-ornek.txt` ile girilen Ara Sınav (38 giren, ortalama 62,74). Yapay zekâya SADECE toplu istatistik gider.

### Madde güçlük ve ayırt edicilik (analiz raporundaki yeni tablo)
Ayırt edicilik D = üst %27 grubun başarısı − alt %27 grubun başarısı (38 öğrenci → grup 10 öğrenci). Zayıf: D < 0,20.
D < 0,20 olan sorular: S2 −0,10 · S9 0,00 · S13 −0,20 · S19 −0,10 · S21 0,10 · S24 0,10.

### Demo öneri kuralları (`ImprovementRules`, eşikler ayar sabiti)
| Kural | Eşik | Öncelik |
|---|---|---|
| ÖÇ başarı oranı (başarılı/ölçülen) < hedef → "çıktıya daha fazla süre, örnek soru" | %70 | < %50 Yüksek, değilse Orta |
| Soru başarısı < eşik → "konu tekrarı / örnek çözüm" | %40 (Yüksek), %50 (Orta) | |
| En çok seçilen yanlış şık ≥ eşik veya ≥ doğru şık oranı → "soru ifadesi / çeldirici" | %20 | doğru şık kadar seçildiyse Yüksek, değilse Orta |
| Ayırt edicilik < eşik → "soruyu gözden geçirin" | 0,20 | negatifse Yüksek, değilse Orta |

### Ara Sınav için beklenen öneriler ("Öneri Üret" sonrası, sırasıyla)
| # | Öncelik | Tür | Kanıt (ekrandaki tablolarla aynı) |
|---|---|---|---|
| 1 | Yüksek | Ayırt edicilik | S2: D = −0,10, başarı %47,4 (ÖÇ1) |
| 2 | Yüksek | Ayırt edicilik | S13: D = −0,20, başarı %68,4 (ÖÇ2) |
| 3 | Yüksek | Ayırt edicilik | S19: D = −0,10, başarı %73,7 (ÖÇ3) |
| 4 | Orta | Soru başarısı | S2: %47,4 < %50 (ÖÇ1) |
| 5 | Orta | Çeldirici | S9: yanlış B %23,7 (doğru D %60,5), eşik %20 (ÖÇ2) |
| 6 | Orta | Ayırt edicilik | S9: D = 0,00, başarı %60,5 |
| 7 | Orta | Ayırt edicilik | S21: D = 0,10, başarı %55,3 |
| 8 | Orta | Ayırt edicilik | S24: D = 0,10, başarı %68,4 |
| 9 | Orta | Tekrarlanan soru başarısı düştü (Görev 32) | S4: önceki %81,6 → bu sınav %65,8, düşüş 15,8 puan, eşik 10 puan (ÖÇ1) |
| 10 | Orta | Tekrarlanan soru başarısı düştü (Görev 32) | S12: önceki %65,8 → bu sınav %50, düşüş 15,8 puan, eşik 10 puan (ÖÇ2) |

9–10 sadece soru bankası metinleri olan demoda (Görev 30-A) çıkar; bankasız sınavda 8 öneri (testteki gibi).

ÖÇ önerisi yok: ÖÇ1 %86,8 · ÖÇ2 %84,2 · ÖÇ3 %86,8 (hepsi %70 hedefinin üstünde). Hiçbir not değişmez (ortalama 62,74 kalır).

### Sürekli İyileştirme — demo eylem
2024-2025 Güz'de kararlaştırılan, 2025-2026 Bahar'da uygulanan ÖÇ3 eylemi (durum: Uygulandı).
Sorular: **17, 20, 23**. Etki (Faz 4): önce **%61,8** (47/76 öğrenci ölçümü, 2024-2025 Güz) → sonra **%86,8** (66/76, 2025-2026 Bahar), fark **+25,0**.
Faz 4 öncesi fark 0'dı (iki dönem aynı dosyaları ters sırayla kullanıyor); sadece 2024-2025 Güz'ün soru ↔ ÖÇ ilişkisi değiştirildi
(ÖÇ3 = 17, 20, 23), puanlar ve 62,00 / %85 aynı.
Ekranda ayrıca "ÖÇ3 tanımı değişti: "Bulut üzerinde basit bir uygulama mimarisi tasarlar." → "Bulut üzerinde ölçeklenebilir ve güvenli bir uygulama mimarisi tasarlar."" notu görünür.

## Görev 29: Raporlar (PDF + Excel + Word) — demo beklenen değerleri
Yeni örnek dosya yok; raporlar mevcut demo verisinden üretilir. Her rapor tek bir ortak modelden (PDF, Excel, Word) yazılır, değerler ekrandakiyle aynıdır (Kabul Kriteri 9).
Dosya adı: `SDS_<RaporKodu>_<DersKodu>_<Dönem>_<tarih>` (ör. `SDS_SBA01_3301767_2025-2026_Bahar_20261115.pdf`).

| Rapor | Nereden indirilir | Demo kontrol değeri (2025-2026 Bahar Bulut Bilişim) |
|---|---|---|
| Sınav Başarı Analiz Raporu (TF-BM-SBA-01) | Sınav analizi → **Rapor İndir** | Ara Sınav ortalama **62,74**; ÖÇ1 %86,8 · ÖÇ2 %84,2 · ÖÇ3 %86,8 |
| Öğrenci Performans Raporu (kimlik görünür) | Sınav analizi → öğrenci seç → **Rapor İndir** | Ekrandaki öğrenci puanı ve ÖÇ puanı aynı |
| Örnek Kâğıtlar (yüksek / orta / düşük, kimlik gizli) | Sınav analizi → **Rapor İndir** (analizdeki "Her gruptan kâğıt sayısı" ile) | Görev 32: her gruptan N (1/3/5/10, varsayılan 3); "Öğrenci 1–9", numara `233******`; eski adres (adet yok) = her gruptan 1 |
| İyileştirme Raporu | Sınav analizi → **Rapor İndir** | "Öneri Üret" sonrası 8 öneri (Görev 32 sonrası, soru bankası metinleri olan demoda **10**: + S4, S12 "Tekrarlanan soru başarısı düştü"); ÖÇ3 eylemi %61,8 → %86,8 (+25,0) |
| Dönem Değerlendirme Raporu (TF-BM-SBA-02) | Dönem Analiz Raporu → **Rapor İndir** | ortalama **63,20**, geçme **%82,5**, AA 2 · BA 4 · BB 6 · CB 6 · CC 7 · DC 8 · FF 7 |
| Ders Öğrenme Çıktısı Raporu | Ders sayfası veya Dönem Analiz Raporu → **Rapor İndir** | ÖÇ1 %88,2 · ÖÇ2 %88,2 · ÖÇ3 %86,8 |
| Bölüm Raporu | Menü → Bölüm Raporu (dönem: 2025-2026 Bahar) | Bulut Bilişim: 40 öğrenci, 63,20, %82,5, "Ölçülen ÖÇ 3/3 · en düşük ÖÇ3 %86,8", tamamlandı: Evet |
| Fakülte Raporu (sadece Dekanlık) | Menü → Fakülte Raporu (dönem: 2025-2026 Bahar) | BM: 1 ders, 63,20 / %82,5 · EEM (Faz 4): 1 ders (Devre Analizi), 65,60 / %87,5 |

Yetki denemesi: `zacar@` (Veri Bilimi; Bulut Bilişim'de sadece 2026-2027 Güz yardımcısı) 2025-2026 Bahar Bulut Bilişim sınavının rapor adresini açarsa erişim engellenir; `akurt@` (EEM başkanı) BM bölüm raporunu açamaz; Fakülte Raporu: `hornek@` sadece Teknoloji Fakültesi, `rektorluk@` tüm fakülteler (Görev 36).

## Görev 30-A: Soru Bankası — demo beklenen değerleri
Yeni örnek dosya yok. Demo verisi (`DemoQuestionBankSeeder`, **BİZİM EKLEME**) 2024-2025 Güz ve 2025-2026 Bahar Bulut Bilişim **Ara Sınavlarına** A kitapçığı soru metinlerini ekler (Bahar metinleri `Yapay-Zeka/soru-kitapcigi-A` ile aynı). Sadece metin eklenir: puanlar, anahtar ve ÖÇ bağlantıları değişmez (Ara Sınav ortalaması **62,74**, dönem **63,20** / **62,00**, ÖÇ3 **%86,8** aynı).

Nereden: ders sayfası (2025-2026 Bahar veya 2024-2025 Güz Bulut Bilişim, `oinan@`) → **Soru Bankası** · Sınav analizi → "Madde Güçlük ve Ayırt Edicilik" tablosunda **"Bankada: 2 kullanım"** (tıklayınca geçmiş).

Beklenen: 4 tamamlanmış sınav tarandı, **44 banka sorusu**, **6 tanesi 2 kez kullanıldı** (üstte):

| Güz → Bahar | Soru (kısaltılmış) | Başarı Güz → Bahar | D Güz → Bahar | ÖÇ |
|---|---|---|---|---|
| S1 → S1 | IaaS (sunucu, depolama ve ağ altyapısı) | %73,7 → %73,7 | 0,50 → 0,30 | ÖÇ1 |
| S4 → S4 | Kaynakların otomatik artırılıp azaltılması (Güz metni BÜYÜK harf + soru işaretsiz; yine otomatik eşleşir) | %81,6 → %65,8 | 0,00 → 0,20 | ÖÇ1 |
| S6 → S6 | Hipervizör | %65,8 → %68,4 | 0,70 → 0,20 | ÖÇ1 |
| S10 → S12 | Yük dengeleyici (farklı soru numarası) | %65,8 → %50 | 0,30 → 0,60 | ÖÇ2 |
| S19 → S19 | Konteyner (Docker) | %68,4 → %73,7 | 0,30 → −0,10 | ÖÇ3 |
| S23 → S23 | IAM | %57,9 → %71,1 | 0,20 → 0,30 | ÖÇ3 |

Elle bağlama denemesi: Güz S14 ("…hizmet düzeyini tanımlayan sözleşmeye ne ad verilir?") ile Bahar S14 ("…sözleşme hangisidir?") aynı soru ama metin farklı → ayrı görünür (Güz %78,9, Bahar %68,4). Güz S14 satırında **Başka soruya bağla** → Bahar S14 seçilir → 7 tekrar kullanılan soru. **Bağı Kaldır** ile geri döner. Otomatik eşleşen bir soruda **Ayır** → ayrı banka sorusu olur; **Ayırmayı Geri Al** ile birleşir. Her işlem İşlem Kayıtları'nda ("Soru bankası bağlama / bağ kaldırma").

Faz 4: 2024-2025 Güz'de ÖÇ eşleştirmesi değiştiği için Güz kullanımlarının ÖÇ etiketi farklı olabilir (S19 Güz'de ÖÇ2); başarı ve D değerleri aynı.

Yetki: `fbasciftci@` (BM başkanı) görür, bağ düzenleyemez; `zacar@` ve `akurt@` açamaz; Dekanlık (`hornek@`) soru bankasını görmez. Yardımcı (`myalin@`, sadece bir döneme atanırsa) sadece o dönemin sorularını görür.

## Görev 30-B: Yedekleme / Geri Yükleme (Yönerge §6)
§6 "yedekleme, veri kurtarma ve işlem geri alma" üç parçası:

| Parça | Nerede |
|---|---|
| **Yedekleme** | Menü → **Yedekleme** (`/yonetim/yedekleme`; Görev 36'dan beri sadece **Rektörlük** `rektorluk@`) → **Şimdi Yedek Al** (isteğe bağlı not). Ayrıca açılışta günde bir otomatik yedek (en fazla 10 tutulur). Dosyalar `Sds.Web/Backups/sds-yedek-YYYYMMDD-HHmmss.db` (git'e girmez). Listede tarih, tür, boyut, alan kullanıcı, not, **İndir**. |
| **Veri kurtarma** | Aynı sayfada **Geri Yükle** → onay penceresi + şifre. Önce mevcut durumun "Geri yükleme öncesi" yedeği alınır; geçersiz dosya (SQLite değil, SDS şeması değil, farklı migration) reddedilir. Geri yükleme çalışan uygulamada hemen görünür; tüm oturumlar kapanır, yeniden giriş istenir. |
| **İşlem geri alma** | Not değişikliği: ders sayfası → sınav kartı ⋮ → **Not Değişiklik Geçmişi** → **Geri Al** (Görev 22-B, gerekçe zorunlu). |

Tarayıcı testi: Yedek Al → bir sınavda bonus ver (Sınavı Düzenle) → Yedekleme → az önceki yedekte **Geri Yükle** + şifre `Sds12345*` (Development) → "Giriş Sayfasına Git" → tekrar giriş → bonus yok, ortalama eski değerinde. Yanlış şifre → "Şifre hatalı." Development'ta `DemoVerisiniSifirla = true` olduğu için uygulama YENİDEN BAŞLATILIRSA veri zaten sıfırlanır; geri yüklemeyi yeniden başlatmadan deneyin.

## Görev 34: Hocanın gerçek dosyaları (`Hoca/`) — "Fakülte Formu (2026)"
Hoca gerçek örnek gönderdi (**gerçek kişisel veri değil**, hocanın hazırladığı örnek): `Hoca/ornek_optik_cikti.txt` + `Hoca/Sinif_Listesi.xlsx`.

**Optik dosyası:** UTF-8 (BOM yok), CRLF, 17 satır. Son satırda satır sonu ve sondaki boşluklar yok (67 karakter); 2. satır 141, diğerleri 142 karakter. Konumlar **1'den** başlar:

| Alan | Konum | Not |
|---|---|---|
| Öğrenci No | 1–9 | Anahtar satırlarında `000000000` |
| (bilinmeyen alan) | 19 | Öğrencilerde hep `1`, anahtar satırlarında boş → **okunmaz** (BELİRSİZ, hocaya sorulacak) |
| Kitapçık | 21 | Cevaplardan **ayrı** sütun (A/B) |
| Ad Soyad | 22–42 | |
| Cevaplar | 43–67 | 25 soru, A–E |

Sabit `F` alanı **yok**. İlk iki satır cevap anahtarı (A, B). Bilerek konmuş hatalı numaralar: `2133110 2` (8. hane boş; listede 213311042 AHMET MEHMET) ve `223301027` (2. hane farklı; listede 203301027 İSMAİL HAYTA).

**Sınıf listesi:** tek sayfa `Sayfa1`, sütunlar `OGRENCINO` (sayı) · `ADSOYAD` · `SINAVNOTU` (boş), 17 öğrenci. Hocanın istediği çıktı = aynı dosya, `SINAVNOTU` dolu.

**Şablon:** "Fakülte Formu (2026)" açılışta eklenir ve **varsayılan** yapılır (Faz 4: sistemdeki tek hazır şablon; Standart Form ve Alternatif Form kaldırıldı). Optik Şablonlar'da: F alanı yok, Kitapçık 21 (ayrı sütunda), Ad 22–42, Cevaplar 43–67, **Anahtar satırı öğrenci numarası** `000000000`.

### Beklenen değerler (soru başı 4 puan: Maksimum Puan 100, 25 soru, Puanları Dinamik Dağıt)
- Adım 1: **15 öğrenci satırı + 2 cevap anahtarı satırı**, sınıf listesinde 17 öğrenci. Uyarı: "Satır 11: öğrenci numarasında okunamayan hane var ("2133110 2") …" (satır reddedilmez).
- Adım 2: "Optik satırı" listesinin en üstünde **Cevap anahtarı – Kitapçık A (satır 1)** ve **Cevap anahtarı – Kitapçık B (satır 2)**; A ve B otomatik seçili gelir.
- Adım 3: 13 birebir eşleşme + **Öneriler (2)**, Gerekçe sütunu:
  - `2133110 2` AHMET MEHMET → 213311042 · **8. hane okunamadı · ad soyad aynı**
  - `223301027` İSMAİL HAYTA → 203301027 · **2. hane farklı · ad soyad aynı**
  - Onaylanmadan birleşmez ("İleri" kapalı). **Önerileri Kabul Et** sonrası: **15 giren / 17 kişi**; girmeyen **ALİ VELİ 223301016**, **AYŞE FATMA 233311045**. Anahtar satırları öğrenci sayılmaz.
- Adım 4 kartları: **Toplam / Giren 17 / 15** · **Ortalama 30,13** · **Medyan 24** · **Std. Sapma 24,47** (n−1) · **En Yüksek 84** (BERKAY TEMA, 21 doğru) · **En Düşük 0** (ZEYNEP CANERİ). 50 ve üstü: **2/15** (testte doğrulanır).
  Örnekler: MEHMET AK (A) **24**, DENİZ CANDENİZCİ (B) **80**, AHMET MEHMET (B) **36**, İSMAİL HAYTA (A) **24**.
- **Excel'e Aktar** (OBİS): sayfa adı **Sayfa1**, sütunlar `OGRENCINO | ADSOYAD | SINAVNOTU`, öğrenci sırası yüklenen listeyle aynı (193301061 … 233311060), `OGRENCINO` **sayı** hücresi, `SINAVNOTU` dolu. Girmeyen (ALİ VELİ, AYŞE FATMA): `SINAVNOTU` **boş** (mevcut davranış; boş mu, 0 mı, "G" mi — BELİRSİZ, hocaya sorulacak).

Testler: `Sds.Tests/FacultyFormTests.cs` (yukarıdaki tüm sayılar).

## Görev 32: Örnek kâğıtlar (N), optik form görseli, tekrarlanan sorularda başarı düşüşü
Yeni örnek dosya yok. Veri: 2025-2026 Bahar Bulut Bilişim **Ara Sınav** (`optik-ornek.txt`, 38 giren, ortalama **62,74**, medyan **62**) + soru bankası metinleri (Görev 30-A). Hesap: `oinan@`.

### 1. Örnek Kâğıtlar (analiz sayfası → "Örnek Kâğıtlar")
- **Her gruptan kâğıt sayısı**: 1, 3, 5, 10 (varsayılan **3**). Gruplar: **En yüksek N · Ortalamaya en yakın N · En düşük N** (her öğrenci tek grupta; önce en yüksek, sonra en düşük, sonra kalanlardan ortaya en yakın; eşitlikte küçük numara).
- "Orta" = sınıf **ortalaması** (62,74). **BELİRSİZ** (hocaya sorulacak): ortalama mı medyan mı — tek yer `SamplePapers.Center`. Görev 29'da medyandı: eski 3 kâğıtlık raporda orta kâğıt **60** puanlı öğrenciydi (medyan 62), şimdi **64** puanlı (ortalama 62,74).
- Giren < 3N ise gruplar küçülür (ör. 5 giren, N=3 → 2 · 1 · 2) ve ekranda/raporda not çıkar.
- **Rapor İndir → Örnek Kâğıtlar — her gruptan N**: PDF/Excel/Word aynı içerik; kimlikler "Öğrenci 1…", `233******`. N=5 → 15 kâğıt (Excel'de 16 sayfa).

### 2. Optik form görseli
- Analiz → **Öğrenci Performans İncelemesi** → öğrenci seç (veya Örnek Kâğıtlar'da **İncele**) → "Optik Form".
- Her soru bir satır, A–E yuvarlakları: işaretli doğru **yeşil dolu**, işaretli yanlış **kırmızı dolu**, işaretlenmeyen doğru cevap **yeşil çerçeve**, boş soru **gri satır**, çift işaret `*` (mor), geçersiz `?` (turuncu), iptal **İ** (gri). Üstte kitapçık, puan, doğru/yanlış/boş (+çift/geçersiz/iptal).
- Örnek: Ahmet Yılmaz (233011001) → Kitapçık A · Puan 72 · Doğru 18 · Yanlış 5 · Boş 2 (S6 ve S19 gri).
- Çift/geçersiz/iptal görmek için: Final'e `optik-cift-isaret-ornek.txt` yükleyin (Görev 25-A) veya Sınavı Düzenle'de bir soruyu iptal edin.
- Raporda: Öğrenci Performans Raporu ve Örnek Kâğıtlar PDF'inde çizim; Word/Excel'de aynı bilgi sembollerle (● işaretli, ◎ işaretlenmeyen doğru, ○ boş; durum ✓ ✗ – * ? İ).
- Soru sayısı ve kitapçık sınavdan gelir (Fakülte Formu ve eski formlarla aynı kod); 15'ten fazla soru eşit sütunlara bölünür (en çok 5 sütun).

### 3. Tekrarlanan sorularda başarı düşüşü
- "Önceki" = aynı banka sorusunun bu sınavdan ÖNCEKİ tamamlanmış sınavlardaki başarı ortalaması (iptal hariç). Eşik: Dekanlık → **Notlandırma Kuralları** → "Tekrarlanan Soru Başarı Düşüşü Eşiği" (varsayılan **10 puan**, dönem bazında).
- 2025-2026 Bahar Ara Sınav analizinin üstünde: **"2 soru önceki dönemlere göre belirgin düştü"** → **Listeyi Göster** → **Nasıl hesaplandı?**

| Soru | Önceki (Güz) | Bu sınav | ↓ |
|---|---|---|---|
| S4 | %81,6 | %65,8 | ↓ (15,8 puan) |
| S12 (Güz S10) | %65,8 | %50 | ↓ (15,8 puan) |
| S1 | %73,7 | %73,7 | — |
| S6 | %65,8 | %68,4 | — (artış) |
| S19 | %68,4 | %73,7 | — (artış) |
| S23 | %57,9 | %71,1 | — (artış) |

- "Madde Güçlük ve Ayırt Edicilik" tablosunun **Soru Bankası** sütunu: "Önceki %81,6 → Bu sınav %65,8 ↓" (kırmızı). 2024-2025 Güz Ara Sınav'da "önceki" yoktur (ilk kullanım).
- Eşik 16 yapılırsa uyarı kaybolur (15,8 < 16).
- İyileştirme önerileri: yeni kural **"Tekrarlanan soru başarısı düştü"** (S4, S12; gerekçe "S4 başarısı önceki 1 kullanımın ortalamasında %81,6 iken bu sınavda %65,8; düşüş 15,8 puan, eşik 10 puan."). Sayılar sunucuda soru bankasıyla doğrulanır. Bahar Ara Sınav: toplam **10** öneri (önceki 8 + 2). Not: öneri üretmek için sınavın dönemi açık olmalı (geçmiş dönemde salt okunur).
- Sınav Başarı Analiz Raporu (TF-BM-SBA-01) Soru Analizi tablosunda **Önceki başarı** sütunu (yoksa "-") + düşen sorular paragrafı.

Testler: `Sds.Tests/SamplePaperOptikSheetTests.cs`, `Sds.Tests/RepeatTrendReportTests.cs`.

## Görev 35: Rol değiştirme, Değerlendirme Durumu, küçük düzeltmeler
Yeni örnek dosya yok. Dönem: **2026-2027 Güz** (aktif). Hesap: `fbasciftci@` (Bölüm Başkanı BM + Büyük Veri Analitiği sorumlusu).

### 1. Rol değiştirme
- (Görev 31: "Rol: … ▾" menüsü yerine üst çubukta iki parçalı anahtar **[ Yönetim | Derslerim ]** — aşağıdaki "Görev 31" bölümü.) Sadece birden fazla görünümü olan kullanıcıda (ör. `fbasciftci@`, `akurt@`; Görev 31'den sonra bölümü tanımlı Dekanlık hesabı `hornek@` da). `oinan@` gibi tek rollü hesaplarda anahtar yok.
- **Bölüm Başkanı** görünümü: giriş sonrası **Yönetim** sayfası; menüde Yönetim Paneli, Kullanıcılar, Dönemler, Bologna Aktarımı, Şifre Talepleri, Optik Şablonlar, Notlandırma Kuralları, **Değerlendirme Durumu**, Bölüm Raporu, **Bölüm Dersleri** (bölümün tüm dersleri; eğitmeni olunmayanlar salt okunur).
- **Öğretim Elemanı** görünümü: ana sayfa ve tek menü **Derslerim** — sadece kendi dersleri + yardımcı olduğu dersler (`fbasciftci@` için 2026-2027 Güz: **3301778 Büyük Veri Analitiği**).
- Tekrar giriş yok; seçim oturum boyunca (cookie) hatırlanır, çıkışta sıfırlanır. Yetki değişmez: Öğretim Elemanı görünümündeyken `/yonetim/kullanicilar` adresle açılabilir (sunucu asıl rolü kullanır). İşlem Kayıtları'nda **Rol değiştirme**: "Rol değiştirildi: Bölüm Başkanı → Öğretim Elemanı (yetki değişmez)."

### 2. Değerlendirme Durumu (`/yonetim/degerlendirme-durumu`, sadece görüntüleme)
- Her ders: plandaki bileşenler (ağırlık · **Tamamlandı / Taslak / Girilmedi**), Bütünleme girilmişse ayrıca; **Dönem değerlendirmesi: Hazır / Hazır değil (eksik: …)** — ders sayfasındaki Dönem Değerlendirme kartıyla aynı kural.
- Mevcut sds.db (19-11-2026, aktif dönemde sınav yok) → BM: **Hazır 0 / 3**, Tamamlandı 0, Taslak 0, **Girilmedi 8** (Veri Bilimi 4 bileşen: Ara Sınav %30, Kısa Sınav 1 %10, Proje %20, Final %40; Bulut Bilişim ve Büyük Veri Analitiği: Ara Sınav %40, Final %60). EEM (`akurt@`): Devre Analizi Final %100 → Girilmedi 1.
- Bir dersin Ara Sınav girişine başlanınca (Yeni Sınav Girişi, Adım 1) o bileşen **Taslak**, sihirbaz bitince **Tamamlandı** olur.
- Dekanlık (`hornek@`) **Bölüm** seçerek kendi fakültesinin tüm bölümlerini görür (Görev 36); bölüm başkanı sadece kendi bölümü (başka bölüm sunucuda reddedilir).

### 3. Küçük düzeltmeler
- PDF: "Cevaplar (optik form)" başlığı optik çizimle birlikte kalır; **Örnek Kâğıtlar** raporunda her öğrenci yeni sayfada başlar (Word'de de). Öğrenci Performans Raporu'nda başlık + çizim birlikte.
- Dosya adları bileşenin gerçek adıyla: OBİS `SinavSonuclari_3301767_AraSinav.xlsx` (önceden `…_Vize.xlsx`), `NotSablonu_…_AraSinav.xlsx`, `SoruAnalizi_…_AraSinav.xlsx`; diğerleri `Final`, `Butunleme`, `Proje`, `Odev1`, `Uygulama`, `KisaSinav1`, `AraSinav2`.
- Soru Bankası → **Aynı soru olarak bağla**: "Bağlanacak banka sorusu" bir arama kutusu; yazmak sadece listeyi süzer, seçim satıra tıklayınca olur ("Seçilen: …"), **Bağla** ancak seçimden sonra açılır.

Testler: `Sds.Tests/RoleSwitchAndDepartmentHeadTests.cs`, `Sds.Tests/RoleSwitchHttpTests.cs`, `Sds.Tests/RepeatTrendReportTests.cs` (PDF sayfa düzeni).

## Görev 36: Çok fakülteli kullanım + Üniversite Yönetimi (Rektörlük)
Yeni örnek dosya yok. Demo (sadece Development, `DemoVerisiniSifirla` ile sıfırlanınca oluşur), şifre `Sds12345*` (ilk girişte değiştirme zorunlu):

| E-posta | Rol | Ad Soyad | Sicil | Fakülte |
|---|---|---|---|---|
| `rektorluk@selcuk.edu.tr` | Üniversite Yönetimi (Rektörlük) | Selçuk Üniversitesi Rektörlüğü | 10011 | — (tüm fakülteler) |
| `hornek@selcuk.edu.tr` | Dekanlık (Görev 31: ders verdiği bölüm BM) | Prof. Dr. Humar KAHRAMANLI ÖRNEK | 10001 | Teknoloji Fakültesi (BM, EEM; Görev 31: + MM, MKT) |
| `ftekin@selcuk.edu.tr` | Dekanlık | Prof. Dr. Fatma Tekin | 10012 | Mimarlık ve Tasarım Fakültesi (bölüm **Mimarlık**, kod MIM, dersi yok) |

Teknoloji Fakültesi'nin tüm verileri ve referans değerleri aynı (ör. 2025-2026 Bahar Bulut Bilişim Dönem Değerlendirme **63,20 / %82,5**; Fakülte Raporu BM satırı aynı).
`rektorluk@` her ortamda oluşturulur (Production'da rastgele geçici şifre konsola bir kez yazılır; Görev 36 öncesi veritabanında açılışta eklenir). `ftekin@` ve Mimarlık sadece Development demosu.

### Tarayıcı kontrolü
1. **`rektorluk@`** → giriş sonrası **/rektorluk** (Rektörlük Paneli). Menü: Rektörlük Paneli, Fakülteler, Dekanlık Hesapları, Şifre Talepleri, Fakülte Raporu, İşlem Kayıtları, Hata Kayıtları, Yedekleme. Ders/Derslerim/Bologna/Bölümler menüsü YOK; `/yonetim`, `/yonetim/bolumler`, `/derslerim`, `/yonetim/notlandirma` → "Erişim yok".
2. **Fakülteler** (`/yonetim/fakulteler`): 2 satır — Mimarlık ve Tasarım Fakültesi (Dekanlık: Prof. Dr. Fatma Tekin, Bölüm 1, Kullanıcı 0, Ders 0) ve Teknoloji Fakültesi (Prof. Dr. Humar KAHRAMANLI ÖRNEK, Bölüm 2, Kullanıcı 6, Ders 4; Dekanlık hesapları bölüme bağlı olmadığı için sayılmaz). **Yeni Fakülte** "Tıp Fakültesi" → 3. satır, Dekanlık "Atanmamış". **Adını Düzenle** çalışır; aynı ad → "Bu adla bir fakülte zaten kayıtlı."
3. **Dekanlık Hesapları** (`/yonetim/kullanicilar`): sadece Dekanlık hesapları (+ kendiniz); Bölüm sütununda "Dekanlık · Teknoloji Fakültesi". **Yeni Dekanlık Hesabı** (rol sabit: Dekanlık) → geçici şifre bir kez gösterilir. Fakülteler → Tıp → **Dekanlık Hesabı Ata** → yeni hesap. Başka fakülteye atanmış hesap listede pasif (seçilemez). `hornek@` için **Şifreyi Sıfırla** çalışır; atanmış hesap **Pasifleştir** → Görev 31'den sonra onay metni "Bu hesap Teknoloji Fakültesi'nin dekanlık hesabı; fakülte dekanlık hesabı olmadan kalacak." (onaylanırsa fakültenin Dekanlık ataması kalkar).
4. **Fakülte Raporu**: Fakülte seçimi (Mimarlık / Teknoloji). Teknoloji · 2025-2026 Bahar → BM ortalama **63,20**, geçme **%82,5** (Görev 29 ile aynı). İndirilen PDF/Excel/Word aynı fakülte.
5. **İşlem Kayıtları / Hata Kayıtları**: **Fakülte** filtresi (boş = tümü). Demo: "Fakülte eklendi" ve "Dekanlık hesabı atama" kayıtları (Rektörlük adına).
6. **Yedekleme**: sadece burada (Görev 30-B'deki tarayıcı testi `rektorluk@` ile).
7. **`ftekin@`** → `/yonetim`. **Bölümler**: sadece Mimarlık. **Kullanıcılar**: sadece Mimarlık bölümü (+ kendisi); Teknoloji'nin kullanıcıları görünmez, form bölüm listesinde sadece Mimarlık. **Optik Şablonlar**: kendi 3 şablonu (Fakülte Formu (2026) varsayılan, Standart, Alternatif) — Teknoloji'nin şablonlarından bağımsız; burada varsayılanı değiştirmek Teknoloji'yi etkilemez. **Notlandırma Kuralları**: başlıkta "Mimarlık ve Tasarım Fakültesi"; varsayılan kural (Ara Sınav %40, Final %60); kaydedilen değişiklik sadece Mimarlık'a uygulanır. **Fakülte Raporu**: seçim yok, sadece Mimarlık. **Değerlendirme Durumu / Bölüm Raporu / İşlem Kayıtları / Sürekli İyileştirme**: sadece Mimarlık. Menüde **Yedekleme yok**; `/yonetim/yedekleme` → "Erişim yok".
8. **`hornek@`**: Bölümler = BM, EEM (Mimarlık yok); Kullanıcılar'da `ftekin@` ve `rektorluk@` yok; Fakülte Raporu sadece Teknoloji; Optik Şablonlar ve Notlandırma Kuralları önceki gibi (değerler aynı). Kullanıcı formunda rol seçeneği sadece Öğretim Üyesi (Dekanlık hesabını artık Rektörlük oluşturur).

### Açık sorular (danışmana sorulacak)
- **Dönemler** şimdilik üniversite geneli: dönem ekleme ve **Aktif Yap** her Dekanlıkta (değiştirilmedi); bir Dekanlığın "Aktif Yap"ı tüm fakülteleri etkiler. Dönemleri Rektörlük mü yönetmeli, yoksa fakülte bazlı mı olmalı? (Dönemler sayfasındaki ders sayısı ve **Dersleri Aktar** Dekanlık için kendi fakültesiyle sınırlı.)
- Rektörlük hesabını kim oluşturur/sıfırlar? Şimdilik sadece açılış verisi (tek hesap); arayüzden Rektörlük hesabı oluşturulmaz.
- Yapay Zekâ Kayıtları Dekanlıkta (kendi fakültesi) kaldı; Rektörlük görmez.

## Görev 31: Arayüz sadeleştirme + düzeltmeler (Dekanlık, Bölüm Başkanı, Rektörlük, raporlar)
Yeni örnek dosya yok. Demo değişiklikleri (`DemoVerisiniSifirla` ile sıfırlanınca oluşur): Teknoloji Fakültesi'ne **Makine Mühendisliği (MM)** ve **Mekatronik Mühendisliği (MKT)** (başkanı ve dersi yok); `hornek@` Dekanlık hesabının **ders verdiği bölüm BM**; 2026-2027 Güz'de BM'de YENİ ders **3301571 Makine Öğrenmesi** (sorumlu: Prof. Dr. Humar KAHRAMANLI ÖRNEK, sınavı yok). Mevcut BM/EEM verileri ve referans değerler aynı: 2025-2026 Bahar Bulut Bilişim **63,20 / %82,5** (AA 2 · BA 4 · BB 6 · CB 6 · CC 7 · DC 8 · FF 7), optik **72 / 52 / 62,74**, hoca dosyası **30,13**.

- **Dekanlık hesabı ders verebilir:** Rektörlük → Dekanlık Hesapları → Düzenle → "Ders verdiği bölüm (isteğe bağlı)". O bölümün başkanı Dönemler → **Eğitmenleri Düzenle**'de hesabı seçip derse atar. Hesap üst çubuktaki **[ Yönetim | Derslerim ]** anahtarıyla Derslerim'e geçer ve sadece eğitmeni olduğu derslerde öğretim elemanı gibi çalışır; Dekanlık yetkisi değişmez, geçiş İşlem Kayıtları'na yazılır. **Dekan değişirse (Rektörlük fakülteye başka bir hesap atarsa) dersler eski hesapta kalır;** gerekirse bölüm başkanı derslerin eğitmenini değiştirir.
- **Denetim kaydı (İşlem Kayıtları):** sınav oluşturma/tamamlama/silme, optik + öğrenci listesi, öğrenci listesi, not/proje Excel'i yükleme, cevap anahtarı oluşturma/değiştirme/sıfırlama, birden fazla doğru şık, iptal soru, bonus, tekil not değişikliği (gerekçeyle, ör. "Kopya"), not geri alma, ÖÇ/kitapçık eşleştirme, yardımcı atama/kaldırma, dersi dönemden kaldırma (taslak sınav dahil). Şifre asla yazılmaz.

### Tarayıcı kontrolü (Görev 31)
1. **`rektorluk@` → Fakülteler → Yeni Fakülte** "Deneme Fakültesi"; **Dekanlık Hesapları → Yeni Dekanlık Hesabı** Ad "Deneme", Soyad "Dekan": listede aynen "Deneme Dekan" / "Deneme Fakültesi" (küçük harfe dönmez; sadece baş/son boşluk kırpılır). Formda **Rol: Dekanlık** düz metin.
2. **`hornek@` → Dönemler**: aktif dönem tablosu sütunları Ders Kodu · Ders Adı · Bölüm · Sınıf · Eğitmenler · İşlem (kaymadan). Tablonun üstünde **Bölüm** seçimi (BM varsayılan → 3301753, 3301767, 3301778 ve Görev 38-D'nin yeni Güz dersleri; EEM → 3302101; MM/MKT → "Bu dönemde bu bölümün dersi yok.").
3. **`rektorluk@` → Fakülte Raporu**: Dönem "2025-2026 Bahar" → Fakülte değiştir → dönem 2025-2026 Bahar kalır; adres `?fakulte=…&donem=…` (sayfa yenilenince de korunur).
4. **`hornek@` → Bölümler**: BM, EEM, **Makine Mühendisliği (MM)**, **Mekatronik Mühendisliği (MKT)** (son ikisinde başkan yok).
5. **`hornek@` → Kullanıcılar → Yeni Kullanıcı / Düzenle**: "Rol: Öğretim Üyesi" düz metin (seçim kutusu yok). (Görev 31-B: tekrar açılır liste, tek seçenek — aşağıda.)
6. **`hornek@`**: üst çubukta **[ 🏢 Yönetim | 📖 Derslerim ]** (Yönetim altın dolu). **Derslerim**'e tıkla → `/derslerim`: sadece **3301571 Makine Öğrenmesi**; kart → ders sayfası (Yeni Sınav Girişi, Yardımcı Ekle görünür). **Yönetim**'e tıkla → `/yonetim`. İşlem Kayıtları'nda "Rol değiştirildi: Dekanlık → Öğretim Elemanı (yetki değişmez)." `fbasciftci@` → Dönemler → Makine Öğrenmesi → Eğitmenleri Düzenle listesinde "Prof. Dr. Humar KAHRAMANLI ÖRNEK".
7. **`fbasciftci@` → Bölüm Dersleri**: ilk kart **3301778 Büyük Veri Analitiği** + altın **"Sizin dersiniz"**; tıklayınca dersin öğretim elemanı ekranı. (Görev 31-B: anahtar da otomatik Derslerim'e geçer — aşağıda.)
8. **`fbasciftci@`**: üst çubuk anahtarı **[ Yönetim | Derslerim ]**; her parça tek tıkla geçer (açılır menü yok).
9. **`fbasciftci@` → Dönemler** → ders satırında **Dönemden Kaldır**: sınavı olmayan derste açık → onay penceresi → ders listeden çıkar, İşlem Kayıtları'nda "Dersi dönemden kaldırma". Derste sınav varsa (ör. bir sınav girişine başlanmış ders) buton kapalı ve altında "Bu derste bu dönem N sınav kaydı var; sınavı olan ders dönemden kaldırılamaz."
10. **`fbasciftci@` → Notlandırma Kuralları**: kilit mesajı + değerler düz metin (plan "%40 / %60", harf alt sınırları 88, 80, …, eşikler "Eşik: %50", "Eşik: 10 puan"); sayı kutusu yok. `hornek@`'ta düzenleme aynı.
11. **`fbasciftci@` → İşlem Kayıtları** (menüde yeni): sadece BM kullanıcılarının (oinan, zacar, salan, icinar, myalin, fbasciftci) kayıtları; `hornek@`, `rektorluk@`, EEM kayıtları yok; Bölüm filtresi yok. `akurt@` sadece EEM.
12. **Şifre Talepleri** (`fbasciftci@` veya `hornek@`): bekleyen talep → **Onayla** → "Yeni geçici şifreyi e-posta adresine de gönder" (varsayılan işaretli) → geçici şifre penceresi → Tamam → "Geçici şifre … adresine gönderildi." (Development: `App_Data/GidenEpostalar/*.eml`).
13. **`rektorluk@` → Dekanlık Hesapları → `hornek@` Pasifleştir**: onay metni "Bu hesap Teknoloji Fakültesi'nin dekanlık hesabı; fakülte dekanlık hesabı olmadan kalacak." (Denemeden sonra `DemoVerisiniSifirla` ile geri alın.)
14. **`oinan@` → 2025-2026 Bahar Bulut Bilişim → Ara Sınav → analiz → Rapor İndir → Örnek Kâğıtlar (PDF, adet 3)**: **10 sayfa** (1 seçim + 9 öğrenci; her öğrencinin ÖÇ tablosu kendi sayfasında; önce 19 sayfaydı).
15. **`oinan@` → 2025-2026 Bahar Bulut Bilişim → Dönem Değerlendirme**: DC olan öğrencilerde "DC Şartlı geçer"; tablonun altında "DC: Şartlı geçer. Kesin karar OBİS'te YANO'ya göre verilir." **Dönem Analiz Raporu** harf tablosunda ve PDF/Excel/Word'de "Açıklama" sütunu (DC → Şartlı geçer); harf sayıları aynı.

Testler: `Sds.Tests/MultiFacultyTests.cs` (13), `Sds.Tests/RectorateHttpTests.cs` (1, gerçek HTTP + açılış verisi).

## Görev 31-B: Rol listesi, kendi dersine geçiş, yardımcı listesi, Maksimum Puan 100, kitapçık sayısı
Yeni örnek dosya yok, demo verisi değişmedi, migration yok. Referans değerler aynı: hoca dosyası **30,13 / 24 / 24,47**; 2025-2026 Bahar Bulut Bilişim **62,74 / 63,20 / %82,5**.
Sınıflandırma: **Maksimum Puan sabit 100 = ZORUNLU (hoca sözlü)**; diğer maddeler BİZİM EKLEME.

- **Maksimum Puan = 100:** sihirbaz Adım 2'de sadece gösterilir (çoktan seçmeli, açık uçlu, karma toplam); sunucu 100 dışını reddeder. Karmadaki "Çoktan Seçmeli Bölüm Puanı" (ör. 60) serbest, açık uçlu bölüm = 100 − bu değer.
- **Sınav içi proje payı (değişmedi, zaten vardı):** Adım 4 → **Proje Notları Yükle**: Sınav % ve Proje % öğretim elemanı seçer (toplam 100). Sınav notu = soru puanı × Sınav%/100 + proje notu × Proje%/100 (ör. %30 proje: 80 × 0,7 + 90 × 0,3 = 83). Bonus önce uygulanır ve 100'de kesilir.
- **Kitapçık Sayısı:** `optik-ornek.txt` (A ve B anahtar satırı) yüklenince Adım 2'de varsayılan **2 kitapçık (A, B)**; A'da "Cevap anahtarı – Kitapçık A", B'de "Cevap anahtarı – Kitapçık B" satırı seçili. Değiştirilebilir.

### Tarayıcı kontrolü (Görev 31-B)
1. **`hornek@` → Kullanıcılar → Yeni Kullanıcı**: **Rol** açılır liste, tek seçenek **Öğretim Üyesi**, seçili. Bir öğretim elemanında **Düzenle** → aynı liste. Kendi hesabınızda / bir bölüm başkanında liste pasif ve altında nedeni yazar. `fbasciftci@` → Kullanıcılar → Yeni Kullanıcı: aynı.
2. **`fbasciftci@`** (üst çubukta **Yönetim** seçili) → **Bölüm Dersleri** → **3301778 Büyük Veri Analitiği** ("Sizin dersiniz") kartına tıkla → ders sayfası açılır, anahtar **Derslerim** (altın), menü Derslerim. İşlem Kayıtları: "Rol değiştirildi: Bölüm Başkanı → Öğretim Elemanı (yetki değişmez)." Yönetim görünümünde **3301767 Bulut Bilişim**'e (başka hocanın) tıkla → anahtar **Yönetim**'de kalır, ders salt okunur.
3. **`oinan@` → 2025-2026 Bahar → Bulut Bilişim**: **Dönem Değerlendirme** kartında **Görüntüle** ve **Dönem Analiz Raporu** aynı renk ve boyda, alt alta tam genişlik, metin tek satır.
4. **`oinan@` → 2026-2027 Güz → Bulut Bilişim → Yardımcı Ekle**: listede **Prof. Dr. Humar KAHRAMANLI ÖRNEK YOK**; sıra: **Arş. Gör. Mert Yalın**, sonra Prof. Dr. Fatih BAŞÇİFTÇİ, Doç. Dr. İlkay ÇINAR, Prof. Dr. Selahattin ALAN (Görev 38-D; Züleyha YILMAZ ACAR bu derste zaten yardımcı olduğu için listede yok).
5. **`oinan@` → 2026-2027 Güz → Bulut Bilişim → Yeni Sınav Girişi** (Vize, Çoktan seçmeli) → Adım 1: `optik-ornek.txt` + `sinif-listesi-ornek.xlsx` → Adım 2: **Maksimum Puan 100** salt okunur ("Sabit: 100 (değiştirilemez)"); **Kitapçık Sayısı = 2 kitapçık (A, B)**; her kitapçıkta kendi anahtar satırı seçili. "Puanları Dinamik Dağıt" kapatılıp toplam 100 olmayan puanlarla **Kitapçığı Kaydet** → "Soru puanları toplamı (…) maksimum puana (100) eşit olmalıdır." ve kaydedilmez.
6. Aynı derste **Açık uçlu** sınav → Adım 2: **Maksimum Puan 100** salt okunur; Eşit Dağıt / soru puanları aynen çalışır.
7. (İsteğe bağlı) Adım 4 → **Proje Notları Yükle**: Sınav %70 + Proje %30 → not = soru × 0,7 + proje × 0,3; bonus sonrası not 100'ü geçmez.

Testler: `Sds.Tests/Gorev31BTests.cs` (43 durum). Toplam **967** test.

## Görev 33: Hızlı Tur, Puan Dağılımı grafiği, gerekçe her zaman zorunlu, kitapçık eşleştirme ızgarası
Yeni örnek dosya yok, demo verisi değişmedi. Migration: **AddUserTourViews** (tur "görüldü" kaydı). Referans değerler aynı: hoca dosyası **30,13 / 24 / 24,47**; 2025-2026 Bahar Bulut Bilişim **62,74 / 63,20 / %82,5**.
Sınıflandırma: **Not 28 (gerekçe her zaman zorunlu) = ZORUNLU (Yönerge §3)**; **Hızlı Tur = ÖNERİ** (hoca sözlü, "yapabilirsiniz"); Not 27, Not 29, "?" butonu, görüldü kaydı, testler ve dokümantasyon BİZİM EKLEME.

- **Hızlı Tur:** her rol için kısa tur. **Görev 40-A ile tamamen kaldırıldı** (düğme, tur, görüldü tablosu).
- **Puan Dağılımı (Not 27):** grafik kartın tüm genişliğinde; 50 altı aralıklar kırmızı (tema Error), 50 ve üstü yeşil (tema Success); ortalamada altın kesikli çizgi "Ortalama …"; üstte "Geçen (≥50) · Kalan · Ortalama"; fareyle "20-29: 6 öğrenci (%40)".
- **Gerekçe (Not 28):** Taslak sınav dahil Puan Düzelt, Bonus Ekle/Kaldır, Proje Notları Yükle/Kaldır ve Geri Al gerekçe ister (en az 5 karakter); boşsa Kaydet pasif + "Gerekçe yazmadan kaydedilemez.", sunucu da reddeder. Değişiklik Not Geçmişi'ne yazılır. Optikten ilk puan hesaplama gerekçe istemez.
- **Kitapçık eşleştirme (Not 29):** Adım 5'te her kitapçık için 5 sütunlu ızgara ("A1 →" + seçim kutusu), yatay kaydırma yok; "Hızlı doldur: B = A + [k]" isteğe bağlı (boşken Uygula pasif); "x/25 dolduruldu".

### Tarayıcı kontrolü (Görev 33)
Şifre: `Sds12345*` (ilk girişte şifre değiştirilir; tur ondan SONRA açılır).
1. **`rektorluk@`** → şifre değiştir → `/rektorluk` üzerinde **Rektörlük turu (7 adım)** kendiliğinden açılır: 1/7 "Hoş geldiniz" üst çubuktaki **?**'i vurgular; İleri ile Fakülteler, Dekanlık Hesapları, Şifre Talepleri, Fakülte Raporu, İşlem Kayıtları, Yedekleme menü öğeleri sırayla vurgulanır. **Geri** 1. adımda pasif. Son adımda **Turu Bitir** → kapanır. Sayfayı yenile → tur açılmaz. **?** → tur 1/7'den yeniden açılır; **Atla** → kapanır.
2. **`hornek@`** → **Dekanlık turu (7 adım)**: Yönetim Paneli, Bölümler, Kullanıcılar, Dönemler, Optik Şablonlar, Fakülte Raporu, İşlem Kayıtları. Üst çubuktan **Derslerim**'e geç → **Öğretim Elemanı turu** ayrıca açılır (ayrı görünüm).
3. **`fbasciftci@`** (Yönetim) → **Bölüm Başkanlığı turu (7 adım)**: Yönetim Paneli, Bölüm Dersleri, Kullanıcılar, Dönemler, Değerlendirme Durumu, Bölüm Raporu, son adımda üst çubuktaki **[Yönetim | Derslerim]** anahtarı vurgulanır. Bitir → **Derslerim**'e geç → **Öğretim Elemanı turu** açılır (ayrı kayıt). Tekrar **Yönetim**'e dön → tur açılmaz.
4. **`oinan@`** → `/derslerim` → **Öğretim Elemanı turu (7 adım)**: 1 ders kartı vurgulanır; 2 "Ders sayfası" (bu sayfada yok → ortada "Nerede: Ders sayfası: Değerlendirme Planı ve sınav kartları"); 3 Yardımcı/Soru Bankası/Rapor İndir; 4 Yeni Sınav Girişi; 5 sihirbazın 5 adımı (Dosya Yükleme · Cevap Anahtarı · Veri Eşleştirme · Not Düzenleme · Öğrenme Çıktıları); 6 Analiz; 7 **?**. Bitir → **Bulut Bilişim** ders sayfasını aç → **?** → 2. adımda **Değerlendirme Planı**, 3. adımda **Soru Bankası**, 4. adımda **Yeni Sınav Girişi** gerçekten vurgulanır.
5. **Yardımcı turu:** `oinan@` → 2026-2027 Güz → Bulut Bilişim → **Yardımcı Ekle** → Arş. Gör. Mert Yalın. Çıkış → **`myalin@`** → **Yardımcı Öğretim Elemanı turu (5 adım)**: Derslerim, Yetkiniz (ders + dönem bazında), Sınav girişi (gerekçe zorunlu), Sınırlar (plan ve yardımcı ekleme sorumluda), Analiz ve raporlar.
6. **Not 27:** `oinan@` → Bulut Bilişim → Yeni Sınav Girişi → Adım 1: `Hoca/ornek_optik_cikti.txt` + `Hoca/Sinif_Listesi.xlsx` → Adım 2 anahtarı kaydet → Adım 3 → **Adım 4 Puan Dağılımı**: grafik kartı tam doldurur; üstte **"Geçen (≥50): 2 · Kalan: 13 · Ortalama 30,13"**; 0–49 aralıkları kırmızı, 50+ yeşil; altın kesikli dikey çizgi ~30 hizasında "Ortalama 30,13"; **20-29** sütununa fareyle → **"20-29: 6 öğrenci (%40)"**. Özet kartlarında Ortalama 30,13 · Medyan 24 · Std. Sapma 24,47 (değişmedi). Aynı grafik **2025-2026 Bahar → Bulut Bilişim → Ara Sınav → Analiz**'de (Ortalama 62,74). Dönem Analiz Raporu harf grafiğinde FF kırmızı, diğer harfler yeşil, ortalama çizgisi yok.
7. **Not 28:** aynı taslak sınavda Adım 4 → bir satırda **kalem** (Puan Düzelt): gerekçe boşken **Kaydet** ve **Sıfırla** pasif + "Gerekçe yazmadan kaydedilemez."; "İtiraz kabul edildi" yaz → Kaydet → puan değişir, öğrenci numarasının yanında turuncu **geçmiş** ikonu (eski → yeni, kullanıcı, tarih, gerekçe). **Bonus Ekle** → gerekçe penceresi aynı kuralla. **Proje Notları Yükle** → gerekçe alanı zorunlu.
8. **Not 29:** 2 kitapçıklı sınavda (`optik-ornek.txt`, A + B) **Adım 5** → "Kitapçık B" ızgarası: geniş ekranda 5 sütun, yatay kaydırma yok, her hücre "A1 →" + seçim; altta "0/25 dolduruldu", **Kaydet** pasif. **Hızlı doldur** alanı boş → **Uygula** pasif. **3** yaz → Uygula → A1→4 … A22→25, A23→1, A24→2, A25→3, "25/25 dolduruldu", Kaydet aktif; bir hücreyi temizleyip elle başka numara seçilebilir. Pencereyi daraltınca sütun sayısı 4 → 3 → 2'ye iner.

Testler: `Sds.Tests/Gorev33Tests.cs` (12 durum) + `GradeChangeLogTests` (taslakta gerekçe, 5 durum). Toplam **984** test.

## Görev 33-B: Grafik tasarım karşılaştırması, Hızlı Tur sadece düğmeyle, kitapçık kartları altın
Yeni örnek dosya yok, demo verisi ve referans değerler aynı (30,13 / 24 / 24,47; 62,74). Sınıflandırma: hepsi **BİZİM EKLEME**.

- **Faz 4 notu:** Tasarım 1 seçildi; Tasarım 2 ve anahtar kaldırıldı. Hızlı Tur Görev 40-A ile kaldırıldı. Aşağıdaki maddeler Görev 33-B anındaki durumdur.
- **Puan Dağılımı (Not 27):** iki tasarım karşılaştırılıyor. **Tasarım 1 "Yumuşak"** (varsayılan): açık/yarı saydam kırmızı (50 altı) ve yeşil (50+) dolgu, sütunun sadece üst kenarında koyu çizgi, altın kesikli ortalama. **Tasarım 2 "Lacivert ve altın"**: 50 altı lacivert, 50+ altın, gri kesikli ortalama. Grafiğin sağ üstündeki **[Tasarım 1 | Tasarım 2]** anahtarı GEÇİCİDİR ve sadece Development'ta görünür; seçim sayfa yenilenince Tasarım 1'e döner.
- **Hızlı Tur (Not 30):** kendiliğinden açılmaz hale getirilmişti; Görev 40-A ile tamamen kaldırıldı.
- **Kitapçık eşleştirme (Not 31):** Adım 5 ızgarasında kart çerçeveleri turuncu yerine altın; dolu kartlarda daha kalın altın.

### Tarayıcı kontrolü (Görev 33-B)
1. (Hızlı Tur adımı — Görev 40-A ile kaldırıldı.)
2. **`oinan@`** → `/derslerim`: tur açılmaz; **Derslerim**'e geçen **`fbasciftci@`** için de açılmaz.
3. **Not 27:** `oinan@` → Bulut Bilişim → Yeni Sınav Girişi → Adım 1 `Hoca/ornek_optik_cikti.txt` + `Hoca/Sinif_Listesi.xlsx` → Adım 2 → Adım 3 → **Adım 4**: grafik **Tasarım 1** ile gelir (açık kırmızı/yeşil dolgu, üstte koyu 3px çizgi, yuvarlak üst köşeler; altın kesikli "Ortalama 30,13"); sağ üstte **[Tasarım 1 | Tasarım 2]**. **Tasarım 2** → 0–49 lacivert, 50+ altın, gri kesikli çizgi + gri "Ortalama 30,13"; üstteki "Geçen/Kalan" kareleri de altın/lacivert. Adım 5'e gidip geri gel → Tasarım 2 kalır; **F5** → Tasarım 1. Değerler (Geçen 2 · Kalan 13, 20-29: 6 öğrenci) değişmedi. Aynı anahtar Analiz sayfasında ve Dönem Analiz Raporu harf grafiğinde de var. Production'da (`ASPNETCORE_ENVIRONMENT=Production`) anahtar görünmez, Tasarım 1.
4. **Not 31:** 2 kitapçıklı sınavda (`optik-ornek.txt`) **Adım 5** → Kitapçık B ızgarası: boş kartlar ince altın çerçeve (turuncu yok); **Hızlı doldur 3 → Uygula** → dolu kartlar kalın altın çerçeve ("Sizin dersiniz" etiketiyle aynı ton).

Testler: `Gorev33Tests` +2 (tur kendiliğinden açılmaz, tur metinleri Hızlı Tur düğmesini gösterir). Toplam **986** test.

## Faz 4: Teslim öncesi temizlik + temiz demo verisi (05-12-2026)
Referans değerler DEĞİŞMEDİ: Hoca dosyaları 15 giren / 30,13 / 24 / 24,47 / 84 / 0 · 2025-2026 Bahar Bulut Bilişim Ara Sınav 62,74
(medyan 62, std 10,4, %92,1), Ahmet Yılmaz 72, Ayşe Demir 52 · Dönem 63,20 / %82,5 · 2024-2025 Güz 62,00 / %85.

| Madde | Önce | Sonra |
|---|---|---|
| Not 24 — optik şablonlar | 3 hazır şablon: Standart Form, Alternatif Form, Fakülte Formu (varsayılan); demo sınavları Standart Form ile okunuyordu | Tek hazır şablon **Fakülte Formu (2026)** (varsayılan, Sürüm 1). Demo sınavları ve örnek dosyalar Fakülte Formu düzeninde. Yeni şablon tanımlama + sürümleme aynı (testler "Alternatif Form"u Dekanlık olarak kendisi tanımlar). Eski veritabanındaki şablonsuz ayar kaydı yine "Standart Form" uyumluluk şablonuna bağlanır. |
| Not 25 — SampleFiles | Kök klasörde 9 dosya + `AI/`, `Bologna/`, `Hoca/` | `Hoca/`, `Demo-Veri/`, `Ozel-Durumlar/`, `Yapay-Zeka/`, `Bologna/`; `optik-alternatif-ornek.txt` ve `sinif-listesi-2.xlsx` kaldırıldı; dosya → kabul kriteri tablosu (en üstte) |
| Not 27 — Puan Dağılımı | [Tasarım 1 \| Tasarım 2] geçici anahtarı (Development) | Sadece Tasarım 1 "Yumuşak"; anahtar, Tasarım 2 CSS'i ve `ChartDesignPreview` silindi |
| Not 32 — tur düğmesi | Çerçeveli [? Hızlı Tur] (ikon + yazı) | Sadece **?** ikonu (Görev 40-A: tur tamamen kaldırıldı) |
| Not 33 — Arş. Gör. | `myalin@` (Arş. Gör.) "Yeni Ders Ekle" görüyor ve ekleyebiliyordu | Düğme görünmez; sunucu da reddeder (Forbidden). "Arş. Gör. Dr." da dahil. Diğer öğretim elemanları aynı. |
| Demo — aktif dönem | 2026-2027 Güz'de sınav yok | Aynı (Bulut Bilişim Ara Sınav sunumda canlı girilir) |
| Demo — MÜDEK eylemi | ÖÇ3 %86,8 → %86,8 (fark 0) | ÖÇ3 **%61,8 → %86,8 (+25,0)**; Güz'de ÖÇ3 = 17, 20, 23. sorular; Güz ÖÇ1 %88,2 · ÖÇ2 %93,4 · ÖÇ3 %61,8 |
| Demo — Fakülte Raporu | 2025-2026 Bahar'da sadece BM'de 1 ders | + EEM Devre Analizi (tek Final): 65,60 / %87,5 |
| Demo — adlar | Bologna kaynağı "(sentetik deneme verisi)" | "(sentetik örnek veri)"; test amaçlı ad yok (`Faz4DemoDataTests`) |

## Demo hesapları (Görev 38)
Şifre (Development): `Sds12345*` → ilk girişte zorunlu değişim (ör. `Sds123456*`). Demo senaryosunda SADECE bu 5 rol kullanılır:

| Rol | E-posta | Ad | Sicil | Ne görür |
|---|---|---|---|---|
| Rektörlük (Üniversite Yönetimi) | `rektorluk@selcuk.edu.tr` | Selçuk Üniversitesi Rektörlüğü (kişi adı yok) | 10011 | `/rektorluk`; 24 fakülte (Development), Dekanlık hesapları, Fakülte Raporu (tümü), Yedekleme |
| Dekanlık (Teknoloji Fakültesi) | `hornek@selcuk.edu.tr` | Prof. Dr. Humar KAHRAMANLI ÖRNEK | 10001 | `/yonetim`; Derslerim'de **3301571 Makine Öğrenmesi** (ders verdiği bölüm BM) |
| Bölüm Başkanı (BM) | `fbasciftci@selcuk.edu.tr` | Prof. Dr. Fatih BAŞÇİFTÇİ | 10002 | Bölüm Dersleri (11 BM dersi); kendi dersleri 3301778 Büyük Veri Analitiği, 3301353 Mantık Devreleri-1 |
| Öğretim Elemanı | `oinan@selcuk.edu.tr` | Doç. Dr. Onur İNAN | 10003 | Bulut Bilişim (tüm dönemler, sınav ve rapor verisi) + 3301570 Veri Tabanı Programlama |
| Yardımcı | `zacar@selcuk.edu.tr` | Dr. Öğr. Üyesi Züleyha YILMAZ ACAR | 10004 | Görev 40-C: açılışta yardımcı DEĞİL (sunumda Bulut Bilişim'e elle eklenir, adım 2a); kendi dersleri 3301753 Veri Bilimi (derse özel plan 30/10/20/40) ve 3301573 Doğal Dil İşleme Temelleri |

**Diğer demo hesapları (test için):** `salan@` (Prof. Dr. Selahattin ALAN, 10016) ve `icinar@` (Doç. Dr. İlkay ÇINAR, 10017) — sadece Kullanıcılar listesinde ve derslerinde; `myalin@` (Arş. Gör., yardımcı atama / "Yeni Ders Ekle" yok kuralı); `akurt@` (EEM başkanı), `coz@` (EEM, Devre Analizi); `karslan@` (MM başkanı), `sucar@` (MKT başkanı); `ftekin@` (Mimarlık ve Tasarım Fakültesi Dekanlığı) ve `daksoy@` (Mimarlık başkanı) sadece Development.

BM'deki öğretim elemanları izin veren gerçek hocalardır (Görev 38-D); **öğrenciler ve diğer hesaplar sentetiktir** (Yönerge §8, KVKK).

## Sunum senaryosu (Faz 4)
Şifre (Development): `Sds12345*` (ilk girişte yeni şifre istenir). Uygulama her başlatmada demo verisini sıfırlar (`DemoVerisiniSifirla`),
bu yüzden sunumdan hemen önce bir kez başlatın ve sunum bitene kadar yeniden başlatmayın.

| # | Hesap | Nereye / ne yapılır | Beklenen |
|---|---|---|---|
| 1 | `hornek@` (Dekanlık) | Menü → **Optik Şablonlar** | Tek satır: **Fakülte Formu (2026)** · Varsayılan · Sürüm 1 · 5 sınav. **Yeni Şablon** ile kod değişikliği olmadan şablon tanımlanabilir (Yönerge §3); kullanılmış sürüm değişince Sürüm 2 açılır, eski sınavlar Sürüm 1'de kalır. |
| 2 | `fbasciftci@` (BM Başkanı) | **Bologna Aktarımı** → `bologna-2026-guz.json` ile karşılaştır → onayla uygula | Yeni ders **0** · Değişen ders **3** · ÖÇ değişikliği **10**; uygulayınca Bulut Bilişim (2026-2027 Güz) ÖÇ1–ÖÇ3'ü alır (Kriter 3) |
| 2a | `oinan@` | **Derslerim** → Bulut Bilişim (2026-2027 Güz) → **Yardımcı Ekle** → **Züleyha YILMAZ ACAR** → Ekle | Görev 40-C: açılış verisinde Bulut Bilişim'in yardımcısı YOK; atama elle yapılır. Ders sayfasında Züleyha YILMAZ ACAR yardımcı olarak görünür; `zacar@` Derslerim'de Bulut Bilişim "Yardımcı" olarak görünür (Kriter 2) |
| 3 | `oinan@` | **Derslerim** → Bulut Bilişim (2026-2027 Güz) → Ara Sınav → **Yeni Sınav Girişi** (Çoktan Seçmeli) → Adım 1: `Hoca/ornek_optik_cikti.txt` + `Hoca/Sinif_Listesi.xlsx` (şablon seçmeden) | **15 öğrenci satırı + 2 cevap anahtarı**, listede 17 öğrenci; uyarı "Satır 11: öğrenci numarasında okunamayan hane var ("2133110 2")" |
| 4 | `oinan@` | Adım 2: anahtar satırları A ve B otomatik seçili, 25 soru, Maksimum Puan 100, Puanları Dinamik Dağıt → Kaydet | Soru başı **4** puan |
| 5 | `oinan@` | Adım 3: **Öneriler (2)** → Önerileri Kabul Et | `2133110 2` → 213311042 "8. hane okunamadı · ad soyad aynı"; `223301027` → 203301027 "2. hane farklı · ad soyad aynı"; **15 giren / 17** (Kriter 4) |
| 6 | `oinan@` | Adım 4: kartlar + Puan Dağılımı | Ortalama **30,13** · Medyan **24** · Std **24,47** · En yüksek **84** · En düşük **0**; Geçen 2 · Kalan 13. **Excel'e Aktar** → `Sayfa1`, `SINAVNOTU` dolu, girmeyen 2 kişi boş |
| 7 | `oinan@` | Derslerim → dönem **2025-2026 Bahar** → Bulut Bilişim → Ara Sınav → **Analiz** | Ortalama **62,74** · Medyan **62** · Std **10,4** · Geçme **%92,1**; ÖÇ1 %86,8 · ÖÇ2 %84,2 · ÖÇ3 %86,8; öğrenci seç → Ahmet Yılmaz **72**, Ayşe Demir **52** |
| 8 | `oinan@` | Aynı analiz → **Öneri Üret** | **10** öneri (S2, S13, S19 ayırt edicilik Yüksek; S4 %81,6 → %65,8 ve S12 %65,8 → %50 tekrarlanan soru düşüşü); her önerinin sayıları ekrandaki tabloyla aynı (Kriter 8) |
| 9 | `oinan@` | Aynı analiz → **Örnek Kâğıtlar** (her gruptan 3) | 9 kâğıt: en yüksek / ortalamaya (62,74) en yakın / en düşük; "Öğrenci 1–9", numara `233******`; optik form görseli |
| 10 | `oinan@` | Bulut Bilişim (2025-2026 Bahar) → **Dönem Analiz Raporu** → Rapor İndir (PDF/Excel/Word) | Ağırlıklı ortalama **63,20** · Geçme **%82,5** · ÖÇ1 %88,2 · ÖÇ2 %88,2 · ÖÇ3 %86,8; indirilen dosyada aynı sayılar (Kriter 9) |
| 11 | `oinan@` | Bulut Bilişim → **Soru Bankası** | 4 sınav tarandı · **44** banka sorusu · **6** tanesi 2 kez kullanıldı (S1, S4, S6, S10→S12, S19, S23) |
| 12 | `oinan@` | Bulut Bilişim (2026-2027 Güz) → **Sürekli İyileştirme** | Eylem "ÖÇ3 … %61,8 kaldı", karar 2024-2025 Güz → uygulama 2025-2026 Bahar, sorular 17, 20, 23, durum Uygulandı · Etki **%61,8 (47/76) → %86,8 (66/76), +25,0** · not "ÖÇ3 tanımı değişti" (Yönerge §5, MÜDEK) |
| 13 | `fbasciftci@` | **Bölüm Raporu** → dönem 2025-2026 Bahar | Bulut Bilişim: 40 öğrenci · **63,20** · **%82,5** · "Ölçülen ÖÇ 3/3 · en düşük ÖÇ3 %86,8" · tamamlandı |
| 14 | `hornek@` | **Fakülte Raporu** → dönem 2025-2026 Bahar | BM: 1 ders · 63,20 · %82,5 — EEM: 1 ders (Devre Analizi) · **65,60** · **%87,5** — MM, MKT: ders yok |
| 15 | `myalin@` (Arş. Gör.) / `oinan@` / `zacar@` | `myalin@` → Derslerim | **"Yeni Ders Ekle" yok** (Not 33). `oinan@` Veri Bilimi (`zacar@`'ın dersi) adresini açarsa erişim engellenir (Kriter 1). `zacar@` → Derslerim'de Bulut Bilişim "Yardımcı" (adım 2a'dan sonra; sadece 2026-2027 Güz, 2025-2026 Bahar kaydına erişemez). `oinan@` dersinde **Yardımcı Ekle** → `myalin@` (listenin başında) → Kaldır (Kriter 2). |

İsteğe bağlı: Adım 5 (ÖÇ matrisi) için Bologna'dan gelen ÖÇ1–ÖÇ3 kullanılır; hoca dosyasında B kitapçığının soru sırası bilinmiyor
(**BELİRSİZ**), kitapçık eşleştirmesi elle girilir. Çift işaret göstermek için ayrı bir sınavda `Ozel-Durumlar/optik-cift-isaret-ornek.txt` +
`Demo-Veri/sinif-listesi-ornek.xlsx` → Adım 4 "4 öğrencide 4 çift işaret, 1 geçersiz işaret".

Testler: `Faz4DemoDataTests` (gerçek açılış verisiyle 6 test: tek şablon, aktif dönem boş, referans değerler, MÜDEK etkisi, Fakülte Raporu,
temiz adlar), `CourseAddTests` +7 (Arş. Gör.), `OptikTemplateTests` (yeni şablonu test kendisi tanımlar). Toplam **1001** test.

## Görev 37: tarayıcı turu sonrası düzeltmeler
Yeni örnek dosyalar: `Ozel-Durumlar/bozuk-optik.txt`, `Ozel-Durumlar/bozuk-sinif-listesi.xlsx`. Bologna JSON'unda AKTS değişti
(aşağıda). **Referans değerler aynı:** Bahar 62,74 / 63,20 / %82,5 · EEM 65,60 / %87,5 · Hoca dosyası 30,13 / 24 / 24,47 / 84 / 0.

### Önce / sonra
| Madde | Önce | Sonra |
|---|---|---|
| 1 | Dekanlık Hesapları'nda "· ders verdiği bölüm: …" | yazı yok (alan formda aynı) |
| 2 | Dekanlık tüm fakülte kullanıcılarının şifre taleplerini görüyordu | Rektörlük → Dekanlık; Dekanlık → **sadece bölüm başkanları**; başkan → kendi bölümünün öğretim elemanları/yardımcıları (sunucuda) |
| 3 | MM, MKT (ve MIM) başkansız; Fakülte Raporu "Bölüm başkanı" boş | `karslan@` (MM), `sucar@` (MKT), `daksoy@` (MIM, sadece Development) |
| 4 | Lacivert #1B2A4A, altın #E8A317 | selcuk.edu.tr renkleri (#0F1D40, #EBB805, #1C458B, #DDEFFD, #F8F9FA) + hover kuralları |
| 5 | Rektörlük İşlem Kayıtları filtreleri iki satır | 5 filtre + Filtrele / Temizle tek satır |
| 6 | Rektörlük'te Hata Kayıtları | yok (menü, panel, sunucu); Dekanlık'ta var |
| 7 | Bölümler'de butonlar satıra göre kayıyordu | her satırda aynı hizada |
| 8, 11, 13 | Dekanlık'ta Bologna Aktarımı, Değerlendirme Durumu, Sürekli İyileştirme (Fakülte) | yok (sunucuda da); Sürekli İyileştirme ders sayfasında kalır |
| 9 | Bölüm başkanı Optik Şablonlar'ı görüyordu | sadece Dekanlık |
| 10 | Plan satırları serbestçe silinebiliyordu | varsayılan planda Ara Sınav ve Final, derse özel planda Final silinemez (kilit ikonu, sunucu) |
| 12 | Bozuk dosyada mesaj vardı ama hata kaydı yoktu | açık Türkçe mesaj + Hata Kayıtları'nda "Uyarı" (yükleyenin fakültesi) |
| 14 | İki sütunlu giriş sayfası | tam ekran kampüs fotoğrafı + lacivert katman, ortada lacivert başlıklı kart; form aynı (Görev 38-A: Tasarım 4, aşağıda) |
| 15 | Bulut Bilişim AKTS 5, Veri Bilimi 5 → 6 | ikisi **AKTS 4**, yarıyıl 7; güncel dosyada Veri Bilimi **4 → 5** |
| 16 | Bölüm Dersleri kartında öğretim elemanı yok | mavi satır (kişi ikonu) + "Öğretim elemanı" seçimi (Tümü) |
| 17 | Soru Sayısı sabit (şablonun cevap alanı) | düzenlenebilir: varsayılan anahtar satırındaki son dolu cevap; 1..25; dağıtım notu |
| 18, 19 | En Zor / En Kolay 3 Soru kutuları; Zorluk sütunu | kutular yok; "Doğru Oranı (Güçlük)", "En Çok Yanlış"; Excel aynı |
| 20 | "Derse özel plan oluştur" görünüyordu | `DegerlendirmePlani:DerseOzelPlanOlustur = false` → gizli |
| 21 | Rol adı "Öğretim Üyesi" | "Öğretim Elemanı" (unvanlar aynı) |
| 22 | Bologna sonrası Adım 5'te "Henüz öğrenme çıktısı eklenmedi" | adım her açılışta yeniden yüklenir; mesaj netleşti |

### Tarayıcı kontrolü
1. Çıkış yapın → **giriş sayfası** (Görev 38-B Tasarım 5, kalıcı; Görev 38-G başlık): solda kampüs fotoğrafı, sol üstte kutusuz logo + "Selçuk Üniversitesi" (Görev 38-C, Cormorant Garamond), alt köşede "© 2026 Selçuk Üniversitesi. Tüm hakları saklıdır."; sağda beyaz zeminde ortalı "SDS", "Sınav Değerlendirme Sistemi" (Poppins), altın çizgi, form ("Giriş Yap" başlığı yok); altta solda Şifremi Unuttum, sağda altın "Giriş Yap". Dar ekranda fotoğraf üstte kısa şerit.
2. **`rektorluk@`**: menüde Hata Kayıtları yok, `/yonetim/hata-kayitlari` → "Erişim yok". İşlem Kayıtları filtreleri tek satır. Dekanlık Hesapları'nda "ders verdiği bölüm" yazısı yok.
3. **`hornek@`**: menüde Bologna, Değerlendirme Durumu, Sürekli İyileştirme yok; Optik Şablonlar ve Hata Kayıtları var. Notlandırma Kuralları → plan: Ara Sınav ve Final satırlarında kilit, silme yok. Fakülte Raporu (2025-2026 Bahar): MM ve MKT satırlarında başkan adı. Şifre Talepleri: sadece başkan talepleri.
4. **`fbasciftci@`**: Optik Şablonlar yok. Bölüm Dersleri: kartlarda öğretim elemanı adı; "Öğretim elemanı" → Onur İNAN seçilince sadece onun dersleri (Bulut Bilişim, Veri Tabanı Programlama; Görev 38-D). Bologna → `bologna-2026-guz.json` (0 / 3 / 10) → Bulut Bilişim AKTS 4.
5. **`oinan@`** → Bulut Bilişim (2026-2027 Güz) → Ara Sınav → Yeni Sınav Girişi: Adım 1'de `Ozel-Durumlar/bozuk-optik.txt` → Türkçe mesaj; sonra hoca dosyalarıyla devam → Adım 2 Soru Sayısı **25** (26 yazınca "Bu optik şablon en fazla 25 soru okuyabilir; Dekanlık daha geniş bir şablon tanımlamalı."), soru başı 4 → Adım 4 **30,13**; Soru Analizi'nde Zorluk sütunu ve En Zor/En Kolay kutuları yok. Adım 5'te ÖÇ1–ÖÇ3 görünür. Ders sayfasında "Derse özel plan oluştur" yok.
6. **`hornek@`** → Hata Kayıtları: 5. adımdaki bozuk dosya "Uyarı" satırı.

Testler: `Gorev37Tests` (10), `Gorev37HttpTests` (6). Toplam **1018** test.

## Görev 38-A: Giriş sayfası Tasarım 4 (sadece görünüm)

| Önce (Görev 37) | Sonra (Görev 38-A) |
|---|---|
| Ortada tek kart: lacivert başlık (logo, "SELÇUK ÜNİVERSİTESİ", altın "Sınav Değerlendirme Sistemi") + altında form | Solda marka: logo, büyük beyaz "Sınav Değerlendirme Sistemi", ince altın çizgi, küçük "SELÇUK ÜNİVERSİTESİ"; sağda beyaz kart (sol kenarı 5px altın) + altında telif satırı |
| "Giriş Yap" lacivert, hover altın | altın zemin + lacivert yazı, hover koyu altın (geçiş animasyonu yok) |
| Dar ekranda kart tam genişlik | 900px altında marka kartın üstüne geçer (ortalı); 600px altında yazı/boşluk küçülür; yatay kaydırma yok |

Arka plan aynı kampüs fotoğrafı (`wwwroot/images/login-bg.jpg`) + lacivert katman; renkler `SdsTheme` → MudBlazor CSS değişkenleri (`--mud-palette-primary`, `--mud-palette-secondary`, `-rgb`, `-darken`). Form alanları, metinler, "Şifremi Unuttum" ve telif satırı aynı. Düzen (`AuthLayout`) ortak olduğu için Şifremi Unuttum ve Şifre Değiştir sayfaları da aynı görünümü alır (sayfa dosyaları değişmedi). Giriş mantığı, yetki, migration, paket değişmedi.

### Tarayıcı kontrolü (Görev 38-A)
1. Geniş ekran (≥ 1200px) `/giris`: solda marka, sağda kart; kartın sol kenarı altın; "Giriş Yap" altın / lacivert yazı; fareyle üzerine gelince koyu altın, animasyon yok.
2. Pencereyi 900px altına daraltın: marka (ortalı) kartın üstüne geçer. 375px (telefon): yatay kaydırma çubuğu yok, başlık satıra sığar.
3. `/sifremi-unuttum` ve ilk girişteki `/sifre-degistir`: aynı düzen, formlar aynı.

## Görev 38-B: Giriş sayfası Tasarım 5 (Görev 38-G ile kalıcı tasarım)

Görev 38-G'den beri kalıcı tasarım (sağ taraftaki başlık Görev 38-G'de ortalandı, aşağıya bakın).

| Önce (Görev 38-A, Tasarım 4) | Sonra (Görev 38-B, Tasarım 5) |
|---|---|
| Tam ekran fotoğraf + koyu lacivert katman; solda marka, sağda altın kenarlı kart | Ekran %50 / %50: **sol yarı** fotoğraf tüm yükseklikte, çok hafif lacivert katman (%12–22, fotoğraf net) |
| Logo + büyük beyaz "Sınav Değerlendirme Sistemi" + "SELÇUK ÜNİVERSİTESİ" | Sol üstte yarı saydam lacivert kutu: logo + beyaz "SELÇUK", altında küçük "ÜNİVERSİTESİ" |
| Telif satırı kartın altında | Telif satırı sol yarının alt köşesinde, küçük beyaz (sağdan kaldırıldı) |
| Beyaz kart, sol kenarı altın | **Sağ yarı** beyaz zemin, içerik ortada: büyük lacivert "SDS", lacivert "Sınav Değerlendirme Sistemi", kısa altın çizgi; form doğrudan zeminde (kart, çerçeve, altın kenar yok) |
| Tam genişlik "Giriş Yap", altında ortada "Şifremi Unuttum" | Tek satır: solda "Şifremi Unuttum", sağda altın zemin / lacivert yazı "Giriş Yap" |
| 900px altında marka kartın üstünde | 900px altında fotoğraf üstte kısa şerit (220px; 600px altında 190px), form altta; yatay kaydırma yok |

E-posta ve Şifre alanları (ikon, placeholder), "Giriş Yap" başlığı ve alt yazısı, hata mesajı aynı. e-Devlet, hızlı bağlantılar, "Beni Hatırla" yok; animasyon yok. Şifremi Unuttum ve Şifre Değiştir aynı düzeni (sağ yarı) kullanır; formları değişmedi.

### Tarayıcı kontrolü (Görev 38-B)
1. Geniş ekran `/giris`: sol yarı fotoğraf net, sol üstte lacivert kutu (logo, SELÇUK / ÜNİVERSİTESİ), sol altta telif. Sağ yarı beyaz, ortada SDS + sistem adı + altın çizgi + form; alt satırda solda Şifremi Unuttum, sağda altın Giriş Yap.
2. 900px altı / 375px: fotoğraf üstte kısa şerit, form altta; yatay kaydırma yok.
3. `/sifremi-unuttum` ve ilk girişte `/sifre-degistir`: aynı iki yarım düzen.

## Görev 38-C: Giriş sayfası — logo kutusu yerine logo + "Selçuk Üniversitesi"

Tek commit: `git revert <38-C commit>` ile Görev 38-B'deki lacivert logo kutusuna dönülür (font dosyaları da kalkar).

| Önce (Görev 38-B) | Sonra (Görev 38-C) |
|---|---|
| Sol üstte yarı saydam lacivert kutu (arka plan, köşe) | Kutu yok; fotoğraf görünür |
| Logo + iki satır "SELÇUK" / "ÜNİVERSİTESİ" (harf aralıklı) | Logo (64px, `filter: drop-shadow`) + sağında dikey ortalı tek satır **"Selçuk Üniversitesi"** |
| Sistem yazı tipi | **Cormorant Garamond** 700, 2rem, beyaz, normal harf aralığı, `text-shadow: 0 2px 8px rgba(5, 20, 40, 0.6)`; yedek Georgia, serif |
| Dar ekranda kutu üst şeritte | Aynı logo + yazı üst şeritte, yazı 1.5rem; yatay kaydırma yok |

- **Font:** Cormorant Garamond (Cormorant Project), **SIL Open Font License 1.1** — `wwwroot/fonts/OFL.txt`.
- **Dosya:** `wwwroot/fonts/CormorantGaramond-wght.ttf` = Google Fonts deposundaki `ofl/cormorantgaramond/CormorantGaramond[wght].ttf` (değişken ağırlık 300–700, alt kümeler latin + latin-ext → ç ğ ı İ ö ş ü; ad köşeli parantezsiz kaydedildi). Depoda ayrı Bold dosyası yok; 700 değişken dosyadan seçilir.
- **Tanım:** `wwwroot/app.css` başında `@font-face` (`font-weight: 300 700`, `font-display: swap`). CDN yok, NuGet paketi yok.
- Konum 38-B kutusuyla aynı (geniş ekranda üst/sol 32px, dar ekranda 20px / 16px). Sağ taraf, telif satırı, Şifremi Unuttum ve Şifre Değiştir değişmedi.

### Tarayıcı kontrolü (Görev 38-C)
1. Geniş ekran `/giris`: sol üstte kutusuz logo (hafif gölge) + tırnaklı (serif) beyaz "Selçuk Üniversitesi"; "ç" ve "Ü" doğru. F12 → Ağ: `CormorantGaramond-wght.ttf` 200.
2. 900px altı / 375px: üst şeritte aynı logo + biraz küçük yazı; yatay kaydırma yok.
3. Fotoğrafın açık bölgesinde yazı gölge sayesinde okunuyor mu bakın.

## Görev 38-D…H: Gerçek öğretim elemanları, gerçek ders kodları, fakülte/bölüm listesi, giriş başlığı

Yeni örnek dosya yok (sadece `Yapay-Zeka/soru-kitapcigi-A.pdf/.docx` başlığındaki öğretim elemanı satırı "Doç. Dr. Onur İNAN - E-posta: oinan@selcuk.edu.tr"; maskeleme yine **2 öğe**: 1 e-posta, 1 ad soyad). Hiçbir referans değer değişmedi.

### Hesaplar (önce → sonra; sicil numaraları aynı)

| Önce | Sonra |
|---|---|
| `rektorluk@` Prof. Dr. Ali Rıza Demir | `rektorluk@` **Selçuk Üniversitesi Rektörlüğü** (kişi adı yok) |
| `hkaplan@` Prof. Dr. Hüseyin Kaplan (Dekanlık) | `hornek@` Prof. Dr. Humar KAHRAMANLI ÖRNEK |
| `myildirim@` Prof. Dr. Murat Yıldırım (BM Başkanı) | `fbasciftci@` Prof. Dr. Fatih BAŞÇİFTÇİ |
| `saydogan@` Dr. Öğr. Üyesi Şükrü Aydoğan | `oinan@` Doç. Dr. Onur İNAN |
| `ekaratas@` Dr. Öğr. Üyesi Elif Karataş | `zacar@` Dr. Öğr. Üyesi Züleyha YILMAZ ACAR (+ 2026-2027 Güz Bulut Bilişim yardımcısı) |
| — | YENİ `salan@` Prof. Dr. Selahattin ALAN (10016), `icinar@` Doç. Dr. İlkay ÇINAR (10017) |

`myalin@`, `akurt@`, `coz@`, `ftekin@`, `karslan@`, `sucar@`, `daksoy@` ve 40 öğrenci aynı.

### Dersler (2026-2027 Güz, BM; sınavsız)
Yarıyıl koddan (3301**[yarıyıl]**xx), sınıf = yarıyıldan; kredi boş. Bulut Bilişim, Veri Bilimi, Büyük Veri Analitiği kodları zaten gerçekti, AKTS/yarıyıl Bologna aktarımıyla dolar (karşılaştırma sayıları bu yüzden aynı).

| Kod | Ders | AKTS | Sorumlu |
|---|---|---|---|
| 3301571 | Makine Öğrenmesi (seçmeli; eski "Mühendislik Etiği 3301790" yerine) | 4 | Humar KAHRAMANLI ÖRNEK (Dekanlık) |
| 3301353 | Mantık Devreleri-1 | 4 | Fatih BAŞÇİFTÇİ |
| 3301778 | Büyük Veri Analitiği (aynı) | Bologna | Fatih BAŞÇİFTÇİ |
| 3301767 | Bulut Bilişim (aynı; yardımcı Züleyha YILMAZ ACAR) | Bologna | Onur İNAN |
| 3301570 | Veri Tabanı Programlama (seçmeli) | 4 | Onur İNAN |
| 3301753 | Veri Bilimi (aynı; plan 30/10/20/40) | Bologna | Züleyha YILMAZ ACAR |
| 3301573 | Doğal Dil İşleme Temelleri (seçmeli) | 4 | Züleyha YILMAZ ACAR |
| 3301352 | İşletim Sistemleri | 4 | Selahattin ALAN |
| 3301567 | Web Tasarımı (seçmeli) | 4 | Selahattin ALAN |
| 3301751 | Bilgisayar Mühendisliği Uygulamaları | 4 | İlkay ÇINAR |
| 3301752 | Bilgisayar Mimarisi ve Organizasyonu | 4 | İlkay ÇINAR |

**Bahar dersleri EKLENMEDİ** (Kriptoloji 3301670, Mantık Devreleri-2 3301453, Programlama Dili-1 3301256, Ayrık Matematik 3301258, Mühendislik Tasarımı 3301654, Web Programlama 3301674, Görüntü İşleme 3301653): sistemde her ders bir döneme bağlı (`Course.AcademicTermId` zorunlu) ve Bölüm Dersleri dönem bazında; "hiçbir döneme eklemeden listede göstermek" için model değişikliği (migration) gerekir — karar bekliyor. Bologna örnek dosyaları değişmedi: `bologna-2026-guz.json` **0 / 3 / 10**, ardından `bologna-2026-guz-guncel.json` **1 / 2 / 2** (yeni dersler "Bologna'da olmayan" listesinde).

### Fakülteler ve bölümler (sadece Development)
- Rektörlük → Fakülteler: **24 fakülte** (Teknoloji, Mimarlık ve Tasarım + 22 boş: Eczacılık … Kulu Sağlık Bilimleri). Boşlarda Dekanlık "Atanmamış", Bölüm 0 · Kullanıcı 0 · Ders 0. Her biri hazır "Fakülte Formu (2026)" şablonuyla başlar (Görev 36 kuralı).
- Teknoloji Fakültesi → Bölümler: **6** — BM, EEM, MM, MKT + boş **Biyomedikal Mühendisliği (BYM)** ve **Metalurji ve Malzeme Mühendisliği (MTM)** (başkan, ders, kullanıcı yok; kodlar bizim seçimimiz).
- Fakülte Raporu: boş fakültede "Bu fakültede bölüm yok."; BYM/MTM satırlarında başkan "—", ÖÇ özeti "Ders yok". Teknoloji değerleri aynı (2025-2026 Bahar BM 63,20 / %82,5 · EEM 65,60 / %87,5).

### Giriş sayfası (Görev 38-G)
Sağ yarıda "Giriş Yap" başlığı ve "Sisteme erişim için bilgilerinizi girin" kaldırıldı (düğme kaldı). "SDS" (Poppins SemiBold 600, 3.9rem) ve "Sınav Değerlendirme Sistemi" (Poppins Regular 400, 2rem) formun üstünde yatay ortalı, lacivert; altında ortalı altın çizgi 70×4px. Font: `wwwroot/fonts/Poppins-Regular.ttf` + `Poppins-SemiBold.ttf` (github.com/google/fonts, `ofl/poppins`), lisans `wwwroot/fonts/OFL-Poppins.txt` (SIL OFL 1.1), `@font-face` `app.css`'te, CDN yok. Sol yarı aynı.

### Tarayıcı kontrolü (Görev 38)
1. `/giris`: sağda ortalı SDS + sistem adı + altın çizgi, hemen altında E-posta/Şifre; "Giriş Yap" başlığı yok, düğme var. F12 → Ağ: `Poppins-Regular.ttf` ve `Poppins-SemiBold.ttf` 200. 900px altı / 375px: başlık ortalı, yatay kaydırma yok. Sol yarı (fotoğraf, logo, "Selçuk Üniversitesi", telif) aynı.
2. `rektorluk@`: üst çubukta "Selçuk Üniversitesi Rektörlüğü"; Fakülteler 24 satır (22'si "Atanmamış"); Fakülte Raporu → boş bir fakülte → "Bu fakültede bölüm yok."; Teknoloji (2025-2026 Bahar) BM 63,20 / %82,5, EEM 65,60 / %87,5.
3. `hornek@`: Bölümler 6 (BYM, MTM başkansız); Dönemler → BM: 11 ders; [Yönetim | Derslerim] → Derslerim: **3301571 Makine Öğrenmesi**; Optik Şablonlar tek satır (5 sınav).
4. `fbasciftci@`: Bölüm Dersleri 11 kart (üstte "Sizin dersiniz": Büyük Veri Analitiği, Mantık Devreleri-1); "Öğretim elemanı" seçiminde 6 hoca; Bologna `bologna-2026-guz.json` → **0 / 3 / 10**.
5. `oinan@`: Derslerim (2026-2027 Güz) Bulut Bilişim + Veri Tabanı Programlama; 2025-2026 Bahar Bulut Bilişim → Ara Sınav analizi **62,74**, Ahmet **72**, Ayşe **52**; Dönem **63,20 / %82,5**.
6. `zacar@`: Derslerim (2026-2027 Güz) Veri Bilimi, Doğal Dil İşleme Temelleri ve **Bulut Bilişim (Yardımcı)**; Bulut Bilişim'de sınav girişi açık, Yardımcı Ekle / plan değişikliği yok; 2025-2026 Bahar Bulut Bilişim adresi → erişim yok.

Testler: `Gorev38Tests` (15), `Gorev37HttpTests` (+1, giriş başlığı ve yerel font).

## Görev 40: 5 küçük düzenleme (09-12-2026)
Yeni örnek dosya yok. Referans değerler aynı: Hoca **30,13 / 24 / 24,47 / 84 / 0** · Bahar Ara Sınav **62,74 / %92,1** · Dönem **63,20 / %82,5** · EEM **65,60 / %87,5**. Hepsi **BİZİM EKLEME**.

| Madde | Önce | Sonra |
|---|---|---|
| 40-A Hızlı Tur | Üst çubukta "?" → rol turu; `UserTourView` tablosu | Düğme, tur ve tablo yok (migration RemoveUserTourViews) |
| 40-B Sicil No | Formda elle yazılıyordu | "Otomatik atanacak"; kaydedince en büyük + 1 (demo'da ilk yeni kullanıcı **10018**); Düzenle'de salt okunur |
| 40-C Yardımcı | `zacar@` açılışta Bulut Bilişim yardımcısı | Açılışta yardımcı yok; sunum adımı **2a** ile elle eklenir |
| 40-D Soru Analizi | Kitapçık A/B tablosu yatay kayıyordu | Sayfaya sığar (küçük yazı, başlıklar satır kırar); soru sayısı > 25 uyarısı kutu içinde |
| 40-E Soru Ayarları | Eşit Dağıt + Tek soru düğmeleri | Düğmeler yok; soru sayısı değişince otomatik eşit dağıtım, 1 soru → S1 = 100 |

### Tarayıcı kontrolü (Görev 40)
1. Herhangi bir hesapla giriş → üst çubukta "?" düğmesi yok.
2. `fbasciftci@` → Kullanıcılar → Yeni Kullanıcı: Sicil No "Otomatik atanacak" (yazılamaz) → kaydet → listede **10018**. Düzenle → Sicil No salt okunur 10018.
3. `zacar@` → Derslerim: sadece Veri Bilimi ve Doğal Dil İşleme Temelleri. `oinan@` → Bulut Bilişim → Yardımcı Ekle → Züleyha YILMAZ ACAR → `zacar@` Derslerim'de Bulut Bilişim "Yardımcı".
4. `oinan@` → Bulut Bilişim → Ara Sınav → Adım 1 `Demo-Veri/optik-ornek.txt` + sınıf listesi → Adım 4 Soru Analizi A/B: yatay kaydırma çubuğu yok, A–E yüzdeleri ve En Çok Yanlış aynı anda görünür. Adım 2'de Soru Sayısı 30 → alanın altında "Bu optik şablon en fazla 25 soru okuyabilir…" uyarısı.
5. `oinan@` → Veri Tabanı Programlama (2026-2027 Güz) → plan bileşeni (ör. Final) → Yeni Sınav Girişi → **Açık Uçlu** → Soru Ayarları: düğme yok; Soru Sayısı 3 → 33,33 / 33,33 / 33,34; 1 → S1 = 100; bir puanı 50 yap → "Toplam … / 100" kırmızı, Kaydet pasif.

## Görev 42: Hocanın 10-12 sunum notları + "BMU Proje Son Kontroller" (12-12-2026)
Yeni örnek dosya yok. Referans değerler aynı: Dönem **63,20 / %82,5** · Bahar Ara Sınav **62,74** · Hoca **30,13 / 24 / 24,47 / 84 / 0** · EEM **65,60 / %87,5**. Şifre `Sds12345*` → ilk girişte yeni şifre (kurala uygun, ör. `Sds123456*`).

| Alt görev | Önce | Sonra | Sınıf |
|---|---|---|---|
| 42-A Fakülte Raporu | Rektörlük menüsünde vardı | Rektörlük'te menü, kart, sayfa ve indirme yok (`/erisim-yok`); Dekanlık aynı | hoca sözlü (10-12) — ZORUNLU mu ÖNERİ mi BELİRSİZ |
| 42-B İşlem Kayıtları | Başkan: sadece bölüm kullanıcıları; Dekanlık Rektörlük kayıtlarını da görüyordu | Başkan + bölüm derslerindeki eğitmen işlemleri; Dekanlık kendi fakültesi, Rektörlük hariç; Rektörlük tümü; Excel aynı | ZORUNLU (madde 8) |
| 42-C Yapay Zekâ Ayarları | Sağlayıcı sadece appsettings `Ai:Provider` (Demo) | Rektörlük ekranı: Demo / Claude, model, şifreli API anahtarı, bağlantı testi | ZORUNLU (Son Kontroller, yapay zekâ ayarı) · Claude sağlayıcısı ve bağlantı testi ayrıntısı BİZİM EKLEME |
| 42-D Notlandırma Kuralları | Varsayılan plana her bileşen eklenebiliyordu | Sadece Ara Sınav + Final (+ harf notları); diğerleri dersin planında; Bütünleme kuralı ekranda | ZORUNLU (madde 7) |
| 42-E Dekan yardımcısı | Fakülte başına tek Dekanlık hesabı | Birden fazla (aynı yetki); Rektörlük ekler / aktif-pasif / kaldırır | hoca sözlü (10-12) — ZORUNLU mu ÖNERİ mi BELİRSİZ |
| 42-F Şifre | 8 karakter + harf + rakam; rol sayfaları şifre değişmeden URL ile açılabiliyordu | 5 kural (ekranda liste); zorunlu değişim her korumalı adreste | ZORUNLU (Son Kontroller, şifre politikası) · ara katman düzeltmesi BİZİM EKLEME |
| 42-G Yetki testleri | — | 38 gizli sayfa, indirme adresleri, başkan/yardımcı sınırları testle | ZORUNLU (madde 1) |

### Tarayıcı kontrolü (Görev 42)
1. **42-A:** `rektorluk@` → menüde Fakülte Raporu YOK (Fakülteler, Dekanlık hesapları/Kullanıcılar, Şifre Talepleri, İşlem Kayıtları, Yedekleme, Yapay Zekâ Ayarları var). Adres çubuğuna `/raporlar/fakulte` → "Erişim yok". `hornek@` → Fakülte Raporu (2025-2026 Bahar) → BM 63,20 / %82,5.
2. **42-B:** `oinan@` → Bulut Bilişim → Yardımcı Ekle → Züleyha YILMAZ ACAR; `zacar@` → Bulut Bilişim → Ara Sınav kartı → Yeni Sınav Girişi. `fbasciftci@` → İşlem Kayıtları → `zacar@` ve `oinan@` işlemleri var; Rektörlük işlemi yok; "Excel indir" aynı satırlar. `hornek@` → İşlem Kayıtları → Rektörlük satırı yok. `rektorluk@` → İşlem Kayıtları → hepsi (Fakülte filtresiyle).
3. **42-C:** `rektorluk@` → Yapay Zekâ Ayarları → Sağlayıcı "Demo" → Bağlantıyı Test Et → başarılı. Sağlayıcı "Claude", model `claude-opus-5-5`, API anahtarı gir → Kaydet → alanda sadece "••••" + son 4 karakter; İşlem Kayıtları'nda "Yapay zekâ ayarı değişikliği" (anahtar yazmaz). Bağlantıyı Test Et → gerçek anahtarla "Bağlantı başarılı", yanlış anahtarla Türkçe hata. Anahtar yokken / erişilemezken `oinan@` Adım 2 elle cevap anahtarı girer (çalışır). Development'ta uygulama yeniden başlatılınca ayar sıfırlanır.
4. **42-D:** `hornek@` → Notlandırma Kuralları → bileşen listesinde sadece Ara Sınav ve Final; Bütünleme açıklaması görünür. `oinan@` → Veri Tabanı Programlama → Değerlendirme Planı → "Derse özel plan oluştur" → Kısa Sınav / Proje eklenebilir. 2025-2026 Bahar Bulut Bilişim → Dönem Değerlendirme → **63,20 / %82,5**.
5. **42-E:** `rektorluk@` → Fakülteler → Teknoloji Fakültesi satırında "Dekan Yardımcısı Ekle" → bir Dekanlık hesabı seç (önce Kullanıcılar'da yeni Dekanlık hesabı oluşturulur) → "Dekan Yardımcıları" sütununda "Aktif"; o hesapla giriş → Bölümler, Kullanıcılar, İşlem Kayıtları Teknoloji Fakültesi kapsamında. Rektörlük'te "Pasif Yap" → hesap bir sonraki istekte yetkisiz.
6. **42-F:** Herhangi bir demo hesabıyla `Sds12345*` → Şifre Değiştir sayfası, altında 5 kural. Adres çubuğuna `/yonetim/kullanicilar` veya `/derslerim` → yine Şifre Değiştir. Yeni şifre `sds123456` → "Şifre kuralı sağlanmadı: En az bir büyük harf…" + "özel karakter". `Sds123456*` → ana sayfa. `fbasciftci@` → Kullanıcılar → `oinan@` Şifreyi Sıfırla → geçici şifreyle giriş → yine Şifre Değiştir.
7. **42-G:** `oinan@` ile `/yonetim/bolumler`, `/yonetim/yedekleme`, `/raporlar/bolum` → "Erişim yok". `fbasciftci@` ile EEM Devre Analizi ders adresi (`/dersler/{id}`) → "Bu derse erişim yetkiniz yok." `zacar@` (yardımcı) ile 2025-2026 Bahar Bulut Bilişim ders/sınav adresi → erişim yok.

## Görev 43: "BMU Proje Son Kontroller" madde 3, 5, 6, 9, 10 + hocanın 10-12 sözlü notları (13-12-2026)
Kaynak: **A** = hocanın "BMU_Proje_SonKontroller" PDF'i, **B** = 10-12 sözlü notlar. Referans değerler DEĞİŞMEDİ: Bahar Ara Sınav **62,74** (Ahmet **72**, Ayşe **52**) · Dönem **63,20 / %82,5** · Hoca **30,13 / 24 / 24,47 / 84 / 0** · Bologna **0 / 3 / 10 → 1 / 2 / 2**.
Yeni örnek: `Ozel-Durumlar/Uc-Kitapcik/` (`tools/GenerateSamples.cs` üretir). Migration: AddBookletOptionMap (43-A), AddExamEvaluationSource (43-C), AddCourseKind (43-D).

| Alt görev | Önce | Sonra | Sınıf (kaynak) |
|---|---|---|---|
| 43-A Birden fazla kitapçık (madde 9) | Kitapçık eşleştirmesi sadece soru numarası; şık sırası değişirse şık dağılımı/çeldirici analizi yanlış şıkka yazılıyordu; elle giriş | Soru + **şık** eşlemesi (`BookletQuestionMap.OptionMap`, tek kural `BookletOptions`; ör. B kitapçığı S4'ün A şıkkı = A kitapçığı S1'in C şıkkı). Yapay zekâ önerisi (Demo `DemoBookletMatcher`: soru ve şık metinlerinden; emin değilse önermez) veya elle; öneri sadece tabloya gelir, **Kaydet = onay**, onaysız sınav tamamlanmaz. Soru analizi, güçlük/ayırt edicilik, çeldirici, ÖÇ ve tüm PDF/Excel/Word raporlarında aynı soru tek soru; şık analizi ana kitapçığın şıklarına çevrilir. Puanlama değişmedi (her kitapçık kendi anahtarıyla). | ZORUNLU (A) · yapay zekâ önerisi ZORUNLU (A) · örnek dosya ve Demo eşleştirici kuralları BİZİM EKLEME |
| 43-B Örnek Kâğıtlar (madde 6) | Siyah-beyaz tablo | Her öğrencide renkli grup şeridi (**Yüksek** yeşil / **Orta** altın / **Düşük** kırmızı; puan, D/Y/B, kitapçık), soru tablosunda doğru yeşil · yanlış kırmızı · boş gri, özet tablosunda grup rengi + renk açıklaması; PDF, Excel, Word aynı renkler (tek renk tablosu `ReportTones`); analiz sayfasında grup kartı renkli üst kenar. Kimlik gizli; adet seçimi aynı (1–5). | ZORUNLU (A madde 6) + MÜDEK için renkli (B) · renk tonları BİZİM EKLEME |
| 43-C Sınavın genel değerlendirmesi (madde 10) | Görev 28: kabul edilen önerilerden düz metin taslak; raporda yoktu | "Sınavın Genel Değerlendirmesi": **Yapay zekâ ile taslak oluştur** (başlıklar: Genel başarı durumu · Öğrencilerin zorlandığı konular / sorular · Başarılı öğrenme çıktıları · Eksik kalan kazanımlar · Öğretim sürecine iyileştirme önerileri · Soru bazlı kısa değerlendirme), **Boş başlık şablonu**, **Kabul edilen önerilerden taslak**, **Önceki metne dön**. Sadece toplu sayılar gider (gönderim önizlemesi, kimliksizleştirme, `AiRequestLog` "Sınav değerlendirmesi taslağı"). Taslak kaydedilmez; öğretim elemanı düzenler/ekler/siler/tamamen yazar. Kaynak satırı **sunucuda**: "Yapay zekâ taslağı, öğretim elemanı tarafından değiştirilmeden onaylandı" / "… düzenlendi" / "Öğretim elemanı tarafından yazıldı". Kaydedilen metin **Sınav Başarı Analiz Raporu (TF-BM-SBA-01) PDF/Excel/Word**'de son bölüm (kaynak, model, kaydeden, tarih). | ZORUNLU (A) · başlıklar A · kaynak satırının belirlenme kuralı ve Demo yazıcının eşikleri BİZİM EKLEME |
| 43-D Bologna (madde 5) | Kod, ad, yarıyıl, kredi, AKTS, ÖÇ; tür ve öğretim elemanı yoktu | + **Tür** (Zorunlu / Seçmeli; ders sayfasında "· Seçmeli") + **öğretim elemanı** (ad, e-posta). Öğretim elemanı bölümün aktif kullanıcısıyla SADECE e-postayla eşleşir → yeni derste / sorumlusu olmayan derste onaylı uygulamayla sorumlu atanır. Bologna'da yoksa veya eşleşmezse uyarı: **bölüm başkanı Dönemler → Eğitmenleri Düzenle ile atar (Görev 21'den beri VARDI)**. Yerel sorumlu Bologna ile değiştirilmez (uyarı). Güncelleme kontrolü aynı. JSON'lara `tur` + `ogretimElemani`. | ZORUNLU (A) · e-posta ile eşleştirme ve yerel atamayı değiştirmeme BİZİM EKLEME · gerçek Bologna biçimi BELİRSİZ |
| 43-E Cevap anahtarı (madde 3) | Üç yol VARDI (Adım 2: Optikten seç / Manuel giriş / Soru dosyasından (Yapay Zekâ), PDF + Word); ekran sihirbazı kayıtsız kitapçıkta ilerletmiyordu ama **sunucu** "en az bir kitapçık kayıtlı" yeterli sayıyordu | Her yolda anahtar ekranda gösterilir; **her kitapçık kaydedilmeden (onay) puanlama ve sınavı tamamlama sunucuda reddedilir** (tek kural `AnswerKeyService.MissingBooklets`): "Cevap anahtarı onaylanmadı: Kitapçık B kaydedilmedi…". Adım 2'de "Onay bekleyen kitapçık" uyarısı + optik satırı altında "henüz kaydedilmedi" notu. İşlem kaydında yöntem ("optik dosyasındaki anahtar satırı (satır 1)", "elle giriş", "soru dosyasından yapay zekâ önerisi…"). | ZORUNLU (A) · yöntemin işlem kaydına yazılması BİZİM EKLEME |
| 43-F | — | Testler: `Gorev43BookletTests` (20), `Gorev43EvaluationTests` (5), `Gorev43BolognaTests` (3), `Gorev43AnswerKeyTests` (4), `RepeatTrendReportTests` +2; CLAUDE.md, bu bölüm | BİZİM EKLEME |

### Tarayıcı kontrolü (Görev 43)
Şifre `Sds12345*` → ilk girişte yeni şifre (ör. `Sds123456*`). Uygulamayı bir kez başlatın.
1. **43-E (önce):** `oinan@` → Derslerim → Bulut Bilişim (2026-2027 Güz) → Ara Sınav → Yeni Sınav Girişi → Adım 1 `Hoca/ornek_optik_cikti.txt` + `Hoca/Sinif_Listesi.xlsx` → Adım 2: sarı "Onay bekleyen kitapçık: A, B"; her kitapçıkta "Optikten seç" seçili, cevaplar anahtar satırından dolu, altında "(henüz kaydedilmedi)". Adım 3 başlığı tıklanamaz. Kitapçık A → Kitapçığı Kaydet → uyarı "B"; Kitapçık B → Kaydet → uyarı kalkar, Adım 3 açılır (2 öneri). Bir kitapçıkta "Manuel giriş"e geçip bir cevabı değiştirip kaydetmek de aynı şekilde onaydır; "Soru dosyasından (Yapay Zekâ)" Görev 26 ile aynı ("Anahtarı Onayla"). İşlem Kayıtları (`oinan@`) → "Cevap anahtarı kaydı … yöntem: optik dosyasındaki anahtar satırı (satır 1)".
2. **43-A:** `oinan@` → Bulut Bilişim (2026-2027 Güz) → **Final** kartı → Yeni Sınav Girişi → Adım 1 `Ozel-Durumlar/Uc-Kitapcik/optik-uc-kitapcik-sik-karisik.txt` + `Demo-Veri/sinif-listesi-ornek.xlsx` → **3 anahtar satırı (A, B, C)**, kitapçık sayısı 3; "Soru dosyaları"na A/B/C için `uc-kitapcik-soru-A/B/C.docx`. Adım 2: her kitapçık "Soru dosyasından (Yapay Zekâ)" → Gönder ve Ayrıştır → Anahtarı Onayla (veya Optikten seç → Kaydet). Adım 3: öneriler kabul. Adım 4: Ahmet **72**, Ayşe **52**, ortalama **62,74**. Adım 5 → Kitapçık Soru Eşleştirme: "Yapay zekâ ile öner" → gönderim önizlemesi → Gönder → B ve C ızgaralarında soru + "Şık sırası da değişti" alanları dolu (her B ve C sorusunun A karşılığı ve şık eşlemesi); Kaydet'e basmadan "Sınavı Tamamla" reddedilir; Kaydet → Tamamla. Analiz → Şık Bazlı Seçenek Dağılımı ve Soru Analizi tek soru listesi (25 soru), `optik-ornek.txt` sınavındakiyle aynı oranlar.
3. **43-B:** `oinan@` → 2025-2026 Bahar Bulut Bilişim → Ara Sınav → Analiz → Örnek Kâğıtlar: grup kartlarında yeşil/altın/kırmızı üst kenar. Rapor İndir → Örnek Kâğıtlar → **PDF**: her öğrencinin sayfasının başında renkli şerit "YÜKSEK BAŞARI · Öğrenci 1 · Puan … · D/Y/B … · Kitapçık …", soru tablosunda doğru yeşil, yanlış kırmızı, boş gri; adı/numarası görünmez (`233******`). Excel ve Word aynı renkler.
4. **43-C:** Adım 2'deki (43-A) tamamlanmış sınav → Analiz → en altta "Sınavın Genel Değerlendirmesi" → Değerlendirme Yaz → **Yapay zekâ ile taslak oluştur** → "Gönderilecek veriyi göster" (öğrenci adı yok) → Gönder ve Taslak Oluştur → metin kutusunda "1. Genel başarı durumu … Ortalama 62,74 …" … "6. Soru bazlı kısa değerlendirme" (S1…S25). Bir satır ekleyip Kaydet → altında "Kaynak: Yapay zekâ taslağı, öğretim elemanı tarafından düzenlendi (demo-degerlendirme 1.0)". Rapor İndir → Sınav Başarı Analiz Raporu PDF/Excel/Word → son bölüm "Sınavın Genel Değerlendirmesi" + Kaynak satırı + eklenen satır. Düzenle → tüm metni silip kendi metnini yaz → Kaydet → "Kaynak: Öğretim elemanı tarafından yazıldı". Kapalı dönemdeki sınavda (2025-2026 Bahar) düğme yok, salt okunur.
5. **43-D:** `fbasciftci@` → Bologna Aktarımı → `bologna-2026-guz.json` → Getir: **0 / 3 / 10**; "Değişen Ders Bilgileri"nde her derste "Tür — → Seçmeli"; öğretim elemanı uyarısı yok (Bologna'daki `oinan@`, `zacar@`, `fbasciftci@` derslerin sorumlularıyla aynı). Tümünü Seç → Uygula → Bulut Bilişim ders sayfası "… AKTS 4 · Seçmeli". `bologna-2026-guz-guncel.json` → **1 / 2 / 2**; Yeni Dersler: Derin Öğrenme (3301785), Tür Seçmeli, Öğretim elemanı "Doç. Dr. İlkay ÇINAR (icinar@selcuk.edu.tr)" → Uygula → Dönemler (2026-2027 Güz) → Derin Öğrenme'nin eğitmeni İlkay ÇINAR; İşlem Kayıtları → "Sorumlu öğretim elemanı atandı: 3301785 → …". Bologna'da öğretim elemanı olmayan / eşleşmeyen derste sarı uyarı "… bölüm başkanı Dönemler → Eğitmenleri Düzenle ile atar" (testle doğrulandı).

## Görev 44-A: Hızlı Tur ilk girişte (hocanın 10-12 sözlü notu)

Sınıflandırma: ilk girişte, role göre farklı hızlı tur **ÖNERİ** (kaynak B = 10-12 sözlü notlar); "?" ile tekrar açma, görüldü kaydı, adım metinleri ve testler **BİZİM EKLEME**. Görev 40-A'da kaldırılan tur geri getirildi ve güncellendi.

| Konu | Önce | Sonra |
|---|---|---|
| Tur | yok | Üst çubukta "?" + ilk girişte (zorunlu şifre değişiminden sonra) kendiliğinden bir kez; **Atla** / **Bitir** |
| Görüldü kaydı | tablo yok | `UserTourViews` (migration RestoreUserTourViews); kullanıcı + tur başına bir satır |
| Adım sayısı | — | Rektörlük 6 · Dekanlık 7 · Bölüm Başkanı 8 · Öğretim Elemanı 7 · Yardımcı 6 |

Bölüm Başkanı'nın Yönetim ve Derslerim görünümleri ayrı turdur (Derslerim'e ilk geçişte Öğretim Elemanı turu bir kez açılır). Yardımcı turu, hiçbir dersin sorumlusu olmayan ama en az bir derste yardımcı olan kullanıcıya gösterilir. Hedef öğe o sayfada yoksa kart ortada "Nerede:" satırıyla çıkar.

**Sunumda:** Development'ta veritabanı her başlatmada sıfırlandığı için her demo hesabının ilk girişinde tur açılır; **Atla** ile kapatın.

**Yedekler:** yeni migration nedeniyle bu sürümden önce alınmış yedekler geri yüklenemez (Görev 30-B kuralı).

### Tarayıcı kontrolü (ilk şifre `Sds12345*`, yeni şifre `Sds123456*`)

1. `rektorluk@` → şifre değiştir → Rektörlük Paneli'nde tur kendiliğinden açılır (1/6), menü öğeleri altın çerçeveyle vurgulanır → İleri … → **Bitir** → F5: tur açılmaz → "?": yeniden açılır.
2. `hornek@` → 1/7 "Dekanlık"; `fbasciftci@` → 1/8 "Bölüm Başkanlığı"; son adım [Yönetim | Derslerim] anahtarını gösterir.
3. `fbasciftci@` → Derslerim'e geç → 1/7 "Öğretim Elemanı" (bir kez).
4. `oinan@` → 1/7 → **Atla** → çıkış yapıp tekrar gir: açılmaz. "?" → ders sayfasında İleri: Değerlendirme Planı, sınav kartı, ⋮ menüsü, gönderim paneli vurgulanır.
5. Yardımcı turu: `oinan@` → Bulut Bilişim → Yardımcı Ekle → Mert Yalın; `myalin@` ile gir → 1/6 "Yardımcı Öğretim Elemanı".
