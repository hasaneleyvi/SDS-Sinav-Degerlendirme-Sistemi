# SDS — Sınav Değerlendirme Sistemi · canlı sürüm imajı (Görev 47-A)
# Çok aşamalı: 1) .NET 10 SDK ile derle ve yayınla, 2) sadece ASP.NET çalışma ortamı + yayın çıktısı.
# Testler imaja girmez (yerelde `dotnet test`).

# ---------- 1) Derleme ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Önce sadece proje dosyası: paketler değişmedikçe "restore" katmanı önbellekten gelir
COPY Sds.Web/Sds.Web.csproj Sds.Web/
RUN dotnet restore Sds.Web/Sds.Web.csproj -r linux-x64

# Kaynak kod (bin/obj, testler, yerel veritabanı ve yedekler .dockerignore ile dışarıda)
COPY Sds.Web/ Sds.Web/
RUN dotnet publish Sds.Web/Sds.Web.csproj -c Release -r linux-x64 --self-contained false --no-restore -o /app/publish
# Görev 48-B: Blazor betiği yayın çıktısında yoksa imaj DERLENMEZ (önceden sessizce eksik kalıyordu → canlıda blazor.web.js 404,
# açılır listeler / düğmeler çalışmıyordu). Neden ve çözüm: Sds.Web.csproj → RequiresAspNetWebAssets.
RUN test -f /app/publish/wwwroot/_framework/blazor.web.js \
    || (echo "HATA: _framework/blazor.web.js yayın çıktısında yok (RequiresAspNetWebAssets)" && exit 1)

# ---------- 2) Çalışma ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final

# Linux'ta gerekenler:
#  - tzdata: saat dilimi (TZ=Europe/Istanbul) → işlem kayıtları ve rapor tarihleri Türkiye saatiyle
#  - fontconfig + fonts-dejavu-core: Türkçe karakterli (ş ğ ı İ ç ö ü) sistem yazı tipi; QuestPDF kendi gömülü Lato'sunu kullanır,
#    eksik karakterde ve ClosedXML'in sütun genişliği ölçümünde yedek olarak sistem yazı tipine bakılır
#  - ICU: aspnet imajında hazır (Türkçe kültür, sıralama, büyük/küçük harf: "i" → "İ"); kapalı modda uygulama açılmaz
RUN apt-get update \
    && apt-get install -y --no-install-recommends tzdata fontconfig fonts-dejavu-core \
    && rm -rf /var/lib/apt/lists/* \
    && fc-cache -f

# Kültür (tr-TR) ortam değişkeniyle değil kodda verilir (HostingSettings.ApplyTurkishCulture)
# Görev 48: bu imaj canlı DEMO sürümü içindir → boş veritabanına Development demosuyla aynı veri (3 dönem, geçmiş dönem sınavları,
# 63,20 …) kurulur. Önceden bu ayar sadece render.yaml'daydı; Render servisi Blueprint'siz açılınca okunmuyor, Production varsayılanı
# "temiz kurulum" çalışıyordu (sadece 2026-2027 Güz). Gerçek kurulumda panelden / ortam değişkeniyle Sds__DemoVerisiYukle=false verilir.
ENV TZ=Europe/Istanbul \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false \
    ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
    Sds__VeriKlasoru=/app/veri \
    Sds__DemoVerisiYukle=true

WORKDIR /app
COPY --from=build /app/publish .

# Kalıcı veri klasörü (veritabanı, yedekler, anahtarlar). Uygulama yetkisiz "app" kullanıcısıyla çalışır.
RUN mkdir -p /app/veri && chown -R $APP_UID /app/veri
USER $APP_UID

# Yerelde 8080; Render PORT ortam değişkenini verir, uygulama onu dinler (HostingSettings.UrlFromPort)
EXPOSE 8080
ENTRYPOINT ["dotnet", "Sds.Web.dll"]
