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
