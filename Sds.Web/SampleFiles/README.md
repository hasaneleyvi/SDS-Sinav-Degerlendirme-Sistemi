# Örnek dosyalar (SAHTE VERİ)

Bu klasördeki dosyalar `tools/GenerateSamples.cs` ile üretilir (`dotnet run tools/GenerateSamples.cs`).
Gerçek kişisel veri yoktur. Öğrenci adları `SeedData` içindeki 40 sahte öğrenciyle aynıdır.

> **VARSAYIM:** Optik dosyanın düzeni gerçek bir dosyayla DOĞRULANMAMIŞTIR.
> Gerçek dosya gelince sütun konumları `OptikFormSetting` tablosundan değiştirilecek; kod değişmeyecek.

## optik-ornek.txt
- Kodlama: Windows-1254, satır sonu: CRLF. Satır uzunluğu 66 karakter.
- Satır düzeni (0 tabanlı konumlar):

| Alan | Başlangıç | Uzunluk | Not |
|---|---|---|---|
| Öğrenci no | 0 | 9 | Cevap anahtarı satırlarında boşluk |
| Sabit `F` | 9 | 1 | |
| Ad soyad | 10 | 30 | Sağdan boşluk dolgulu |
| Kitapçık + cevaplar | 40 | 26 | İlk karakter kitapçık (A/B), sonra 25 cevap (A-E); boş cevap = boşluk |

- İlk 2 satır cevap anahtarıdır (A ve B kitapçığı).
- Sonra 38 öğrenci satırı: 233011008 ve 233011029 numaralı öğrenciler sınava girmedi.
- Hatalı numaralar: `033011017` (doğrusu 233011017) ve `933011033` (doğrusu 233011033).
- Çift sıradaki öğrenciler A, tek sıradakiler B kitapçığındadır. Bazı cevaplar boştur.

### Kitapçık soru eşleştirmesi
A kitapçığındaki **i.** soru, B kitapçığında **((i + 2) mod 25) + 1.** sıradadır (3 kaydırma).
Örnek: A 1 → B 4, A 2 → B 5, A 22 → B 25, A 23 → B 1, A 25 → B 3.

## sinif-listesi-ornek.xlsx
Sütunlar `OGRENCINO`, `ADSOYAD`; 40 öğrenci (233011001-233011040). `OGRENCINO` metin olarak saklanır.

## sinif-listesi-2.xlsx
İkinci şube gibi 5 öğrenci (233011041-233011045); birleştirme testi içindir. Ana listede yoktur.

## proje-notlari-ornek.xlsx
Adım 4'te **Proje Notları Yükle** için örnek (OBİS ile aynı yapı): `OGRENCINO`, `ADSOYAD`, `SINAVNOTU` (50-100 arası, yarım puanlı).
- `sinif-listesi-ornek.xlsx` öğrencileri (örn. Bulut Bilişim sınavı); **233011015 eksiktir** → girdiyse proje notu 0 kabul edilir, satır uyarı rengiyle gösterilir.
- **233011099** sınıf listesinde yoktur → dialogda "eşleşmeyen satır" olarak listelenir, kaydedilmez.

## klasik-notlar-ornek.xlsx
Açık uçlu (klasik) sınav için Adım 3'te **Excel'den Yükle** örneği: `OGRENCINO`, `ADSOYAD`, `S1`…`S5`.
Adım 2'de **5 soru × 20 puan** (Maksimum Puan 100) ayarlanmalıdır. Puanlar yarım puanlıdır; S1 kolay, S5 zor.
- `sinif-listesi-ornek.xlsx` öğrencileri (örn. Bulut Bilişim sınavı).
- **233011008** ve **233011029** satırlarında tüm hücreler boş → "Girmedi" kabul edilir.
- **233011012** öğrencisinin **S3** değeri **25** (sınır dışı, en fazla 20) → dialogda listelenir, tabloda kırmızı görünür; düzeltilmeden kaydedilemez.
- **233011099** sınıf listesinde yoktur → dialogda "eşleşmeyen satır" olarak listelenir, alınmaz.

## optik-final-ornek.txt (Final)
Demo geçmiş dönemde (2025-2026 Bahar) **Bulut Bilişim** dersinin tamamlanmış Final sınavı bu dosyayla girilir (`DemoPastTermSeeder`).
- Düzen `optik-ornek.txt` ile aynı (Windows-1254, CRLF, 66 karakter, ilk 2 satır A/B anahtarı, B = A + 3). Anahtar ve cevaplar Vize'den farklıdır.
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
