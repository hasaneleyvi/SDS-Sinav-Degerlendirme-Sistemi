using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using MudBlazor.Services;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Components;
using Sds.Web.Services;
using Sds.Web.Services.Reports;

// Görev 47-A: sayılar ve tarihler her ortamda Türkçe biçimde ("62,74"); Linux konteynerinde sistem kültürü Türkçe değildir
HostingSettings.ApplyTurkishCulture();

var builder = WebApplication.CreateBuilder(args);

// Görev 47-A: Render dinlenecek portu PORT ortam değişkeniyle verir (yoksa ASP.NET varsayılanı / ASPNETCORE_URLS kalır).
if (HostingSettings.UrlFromPort(Environment.GetEnvironmentVariable("PORT")) is { } portUrl)
    builder.WebHost.UseUrls(portUrl);

// Görev 51-C: ters vekil (Render HTTPS'i kendisi sonlandırır, isteği iç ağdan 10.x.x.x adresiyle iletir). X-Forwarded-Proto → istek
// "https" sayılır (Secure çerez, Blazor bağlantısı); X-Forwarded-For → işlem kaydındaki IP kullanıcının adresi. Önceden yerleşik
// ASPNETCORE_FORWARDEDHEADERS_ENABLED kullanılıyordu: o sadece zincirin SON adresini alır (ForwardLimit 1) → canlıda Render'ın iç
// vekili (10.x.x.x) görünüyordu. Şimdi bilinen vekil/ağ listesi boş (Render'ın adresleri sabit değil) ve sınır yok → zincirdeki ilk
// (istemci) adresi. Başlık yoksa (yerel çalışma) hiçbir şey değişmez. Ayar tek yer: HostingSettings.ConfigureForwardedHeaders.
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(HostingSettings.ConfigureForwardedHeaders);

// Görev 45-A (T6): kalıcı dosyalar (veritabanı, yedekler, anahtarlar) ayardan / ortam değişkeninden (Sds__VeriKlasoru vb.).
// Çözülmüş bağlantı dizesi yapılandırmaya yazılır; veritabanını kullanan her yer aynı dosyayı görür.
var storage = StorageSettings.FromConfiguration(builder.Configuration, builder.Environment.ContentRootPath);
storage.Apply(builder.Configuration);
builder.Services.AddSingleton(storage);
// Görev 45-B/D: boş veritabanına demo verisi mi (Development/Testing varsayılanı) temiz kurulum mu (Production varsayılanı)
var startup = StartupSettings.FromConfiguration(builder.Configuration, builder.Environment);
builder.Services.AddSingleton(startup);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddMudServices();
// MudBlazor hazır metinleri ("Required", sihirbaz butonları...) Türkçe
builder.Services.AddTransient<MudBlazor.MudLocalizer, Sds.Web.Components.Layout.TurkishMudLocalizer>();

// optionsLifetime Singleton: hata kaydı servisi (singleton) kendi bağlantısını aynı ayarlarla açabilsin
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(storage.ConnectionString),
    contextLifetime: ServiceLifetime.Scoped, optionsLifetime: ServiceLifetime.Singleton);

// İşlem (denetim) kaydı ve hata kaydı (Görev 22-A)
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ClientInfo>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddSingleton<IErrorLogService, ErrorLogService>();
// HTTP isteğindeki yakalanmayan hata: önce ErrorLog'a yazılır, sonra genel Türkçe hata sayfası
builder.Services.AddExceptionHandler<ErrorLogExceptionHandler>();

// Cookie ile kimlik doğrulama (ASP.NET Identity kullanılmıyor)
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "Sds.Auth";
        options.LoginPath = "/giris";
        options.LogoutPath = "/cikis";
        options.AccessDeniedPath = "/erisim-yok";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Events.OnRedirectToAccessDenied = context =>
        {
            // Şifresini değiştirmesi gereken kullanıcı "erişim yok" yerine şifre değiştirme sayfasına gider
            var target = context.HttpContext.User.MustChangePassword() ? "/sifre-degistir" : context.RedirectUri;
            context.Response.Redirect(target);
            return Task.CompletedTask;
        };
        // Uygulama yeniden başlatıldıysa eski cookie geçersiz → giriş sayfası
        options.Events.OnValidatePrincipal = AppBootId.ValidatePrincipalAsync;
    });
builder.Services.AddSingleton<AppBootId>();

builder.Services.AddAuthorization(options =>
{
    // [Authorize] olan her sayfa: giriş yapılmış olmalı ve zorunlu şifre değişimi bekliyor olmamalı
    options.DefaultPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .RequireAssertion(context => !context.User.MustChangePassword())
        .Build();
});
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<RoleSwitchService>();
builder.Services.AddScoped<EvaluationStatusService>();
builder.Services.AddScoped<CourseService>();
builder.Services.AddScoped<IExamService, ExamService>();
builder.Services.AddScoped<IOptikParser, OptikParser>();
builder.Services.AddScoped<IClassListReader, ClassListReader>();
builder.Services.AddScoped<IExamFileService, ExamFileService>();
builder.Services.AddScoped<IAnswerKeyService, AnswerKeyService>();
builder.Services.AddScoped<IScoringService, ScoringService>();
builder.Services.AddScoped<IGradeAdjustmentService, GradeAdjustmentService>();
builder.Services.AddScoped<IGradeHistoryService, GradeHistoryService>();
builder.Services.AddScoped<IMatchingService, MatchingService>();
builder.Services.AddScoped<IStatisticsService, StatisticsService>();
builder.Services.AddScoped<IQuestionAnalysisService, QuestionAnalysisService>();
builder.Services.AddScoped<IExcelExportService, ExcelExportService>();
builder.Services.AddScoped<IOptikSettingsService, OptikSettingsService>();
builder.Services.AddScoped<IPasswordResetService, PasswordResetService>();
builder.Services.AddScoped<ILearningOutcomeService, LearningOutcomeService>();
builder.Services.AddScoped<ICancelledQuestionService, CancelledQuestionService>();
builder.Services.AddScoped<IOpenEndedExamService, OpenEndedExamService>();
builder.Services.AddScoped<IExamReportService, ExamReportService>();
builder.Services.AddScoped<IUserManagementService, UserManagementService>();
builder.Services.AddScoped<TermService>();
builder.Services.AddScoped<DepartmentService>();
// Görev 36: fakülteler (Rektörlük)
builder.Services.AddScoped<FacultyService>();

// E-posta: GERÇEK gönderim sadece Production + appsettings "Eposta" dolu ise (SMTP).
// Diğer her durumda (Development, ayar boş) e-posta App_Data/GidenEpostalar klasörüne .eml olarak yazılır.
var emailSettings = EmailSettings.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(emailSettings);
if (emailSettings.ShouldUseSmtp(builder.Environment.IsProduction()))
    builder.Services.AddSingleton<IEmailService, SmtpEmailService>();
else
    builder.Services.AddSingleton<IEmailService>(_ => new FileEmailService(storage.EmailDirectory, emailSettings));
builder.Services.AddScoped<TemporaryPasswordMailer>();
builder.Services.AddScoped<GradingRuleService>();
builder.Services.AddScoped<TermEvaluationService>();
builder.Services.AddScoped<AssessmentPlanService>();
builder.Services.AddScoped<TermAnalysisService>();

// Bologna (Görev 24): sağlayıcı appsettings "Bologna:Saglayici" ile seçilir. Şimdilik sadece "Demo" (SampleFiles/Bologna JSON).
// Gerçek API gelince: IBolognaService uygulayan yeni sınıf + burada yeni bir dal + ayar.
var bolognaSettings = BolognaSettings.FromConfiguration(builder.Configuration, builder.Environment.ContentRootPath);
builder.Services.AddSingleton<IBolognaService>(bolognaSettings.Provider switch
{
    BolognaSettings.DemoProvider => new DemoBolognaService(bolognaSettings.DemoDirectory, bolognaSettings.DemoDefaultFile),
    _ => throw new InvalidOperationException($"Bilinmeyen Bologna sağlayıcısı: {bolognaSettings.Provider}")
});
builder.Services.AddScoped<BolognaImportService>();

// Yapay zekâ (Görev 26; Görev 42-C): sağlayıcı artık Rektörlük → Yapay Zekâ Ayarları'ndan (veritabanı) seçilir: "Demo" veya "Claude".
// IAiService = AiServiceRouter (her istekte geçerli ayara bakar; Claude seçili ama anahtar yoksa Demo). Anahtar DataProtection ile
// şifreli saklanır; appsettings'te veya git'te anahtar YOK. Kimliksizleştirme, kayıt, onay ve doğrulama değişmez.
var aiSettings = AiSettings.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(aiSettings);
builder.Services.AddDataProtection()
    .SetApplicationName("SDS")
    // Görev 45-A: anahtar halkası kalıcı klasörde (Sds:VeriKlasoru/Anahtarlar veya Sds:AnahtarKlasoru); hiçbir açılışta silinmez
    .PersistKeysToFileSystem(new DirectoryInfo(storage.KeyDirectory));
builder.Services.AddHttpClient(ClaudeAiService.HttpClientName, client => client.Timeout = TimeSpan.FromMinutes(3));
builder.Services.AddSingleton<AiProviderState>();
builder.Services.AddSingleton<IAiService, AiServiceRouter>();
builder.Services.AddScoped<AiSettingsService>();
builder.Services.AddScoped<AnonymizationService>();
builder.Services.AddScoped<AiRequestLogService>();
builder.Services.AddScoped<IQuestionFileService, QuestionFileService>();
builder.Services.AddScoped<IAiAnswerKeyService, AiAnswerKeyService>();
builder.Services.AddScoped<IAiOutcomeService, AiOutcomeService>();
builder.Services.AddScoped<AiBookletMapService>();
builder.Services.AddScoped<IImprovementService, ImprovementService>();
builder.Services.AddScoped<ExamEvaluationService>();
builder.Services.AddScoped<ContinuousImprovementService>();
// Raporlar (Görev 29): ortak model + PDF (QuestPDF) / Excel (ClosedXML) / Word (OpenXml); bölüm ve fakülte özeti
builder.Services.AddScoped<Sds.Web.Services.Reports.DepartmentReportService>();
builder.Services.AddScoped<Sds.Web.Services.Reports.ReportService>();
builder.Services.AddScoped<ReportSubmissionService>();
// Soru bankası (Görev 30-A): değerler sınav analiz raporundan; yetki serviste
builder.Services.AddScoped<QuestionBankService>();
// Görev 32: örnek kâğıtlar (analiz sayfası ve rapor aynı seçim)
builder.Services.AddScoped<SamplePaperService>();
// Yedekleme / geri yükleme (Görev 30-B, Yönerge §6): klasör appsettings "Yedekleme:Klasor" (varsayılan Sds.Web/Backups)
builder.Services.AddSingleton(BackupSettings.FromConfiguration(builder.Configuration, storage));
builder.Services.AddScoped<BackupService>();

var app = builder.Build();

// Demo verisi sıfırlama: SADECE geliştirme ortamında ve ayar açıksa veritabanı silinir (StorageSettings.ShouldResetDatabase).
// Production'da veya ayar kapalıyken hiçbir şey silinmez (veriler kalıcı saklanır); yedekler ve anahtarlar hiçbir ortamda silinmez.
Console.WriteLine($"Ortam: {app.Environment.EnvironmentName} · {storage.Describe()} · Açılış verisi: {startup.Describe()}");
if (StorageSettings.ShouldResetDatabase(app.Environment, app.Configuration))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
    Console.WriteLine("Demo verisi sıfırlandı.");
}

// Bekleyen migration'ları uygula ve boşsa deneme verilerini ekle
await SeedData.InitializeAsync(app.Services);

// Görev 42-C: yapay zekâ ayarını (sağlayıcı, model, şifreli anahtar) belleğe al
using (var aiScope = app.Services.CreateScope())
    await app.Services.GetRequiredService<AiProviderState>().ReloadAsync(aiScope.ServiceProvider.GetRequiredService<AppDbContext>());

// Otomatik yedek (Görev 30-B): açılışta günde bir kez, en fazla 10 otomatik yedek. Testlerde (Testing ortamı) alınmaz.
if (!app.Environment.IsEnvironment("Testing") && app.Services.GetRequiredService<BackupSettings>().AutomaticBackup)
{
    using var scope = app.Services.CreateScope();
    try
    {
        if (await scope.ServiceProvider.GetRequiredService<BackupService>().RunDailyAutomaticBackupAsync() is { } backup)
            Console.WriteLine($"Otomatik yedek alındı: {backup}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Otomatik yedek alınamadı: {ex.Message}");
    }
}

// Configure the HTTP request pipeline.
// Görev 51-C: vekil başlıkları EN BAŞTA (hata sayfası, HTTPS yönlendirmesi, kimlik ve işlem kaydı gerçek şema/IP'yi görsün)
app.UseForwardedHeaders();
// Yakalanmayan hata (her ortamda): ErrorLogExceptionHandler ayrıntıyı ErrorLog'a yazar, kullanıcı sadece
// genel Türkçe mesajı (/Error) görür. Ayrıntılar Yönetim > Hata Kayıtları'nda (sadece Dekanlık).
app.UseExceptionHandler("/Error", createScopeForErrors: true);
if (!app.Environment.IsDevelopment())
{
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
// Görev 47-A: her istek (Blazor bağlantısı dahil) tr-TR; tarayıcının dil tercihi kültürü değiştirmez
app.UseRequestLocalization(HostingSettings.CultureName);
app.UseHttpsRedirection();

app.UseAuthentication();
// /sifre-degistir [AllowAnonymous]: şifre değişimi bekleyen kullanıcı varsayılan politikaya takıldığı için sayfa anonim açılır.
// Giriş yapmamış istek (GET veya doğrudan form POST) sayfaya ulaşmadan giriş sayfasına yönlenir. Bileşen içindeki
// NavigateTo, POST'ta form işleyicisini durdurmadığı için 500 hatasına yol açıyordu (Görev 23-D).
app.Use(async (context, next) =>
{
    if (context.Request.Path.Equals("/sifre-degistir", StringComparison.OrdinalIgnoreCase)
        && context.User.Identity?.IsAuthenticated != true)
    {
        context.Response.Redirect("/giris");
        return;
    }
    // Görev 42-F: zorunlu şifre değişimi TÜM korumalı adreslerde (rol kısıtlı sayfalar ve indirme adresleri dahil).
    // [Authorize(Roles = …)] varsayılan politikayı (şifre değişimi kontrolü) birleştirmediği için kontrol burada da yapılır.
    if (context.User.MustChangePassword())
    {
        var endpoint = context.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>() is not null
            && endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() is null)
        {
            context.Response.Redirect("/sifre-degistir");
            return;
        }
    }
    await next();
});
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// Görev 47-B: sağlık kontrolü (Render "Health Check Path"). Giriş gerektirmez; sadece veritabanına bağlanılabiliyor mu bakar,
// hiçbir kişisel veri / sayı döndürmez. Bağlanamazsa 503 → barındırıcı uygulamayı yeniden başlatır.
app.MapGet("/saglik", async (AppDbContext db) =>
    await db.Database.CanConnectAsync()
        ? Results.Ok(new { durum = "Sağlıklı" })
        : Results.Json(new { durum = "Veritabanına bağlanılamıyor" }, statusCode: StatusCodes.Status503ServiceUnavailable))
    .AllowAnonymous();

// Çıkış: interaktif bileşen cookie silemediği için normal form post ile bu endpoint çağrılır
// Antiforgery token'ı başka sitelerin kullanıcıyı habersizce çıkış yaptırmasını engeller
app.MapPost("/cikis", async (HttpContext context, IAntiforgery antiforgery, IAuditService audit, AppDbContext db) =>
{
    if (!await antiforgery.IsRequestValidAsync(context))
        return Results.BadRequest();

    if (context.User.Identity?.IsAuthenticated == true)
    {
        var userId = context.User.GetUserId();
        await audit.LogAsync(AuditAction.Logout, userId, "Çıkış yapıldı.",
            AuditTargets.User, userId, await DepartmentScope.UserDepartmentAsync(db, userId));
    }
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.LocalRedirect("/giris");
});

// Rol değiştirme (Görev 35): üst çubuktaki "Rol: … ▾" menüsü normal form post ile bu endpoint'i çağırır (Çıkış ile aynı yöntem).
// Sadece cookie'deki görünüm değişir (tekrar giriş yok); yetki rolü aynı kalır. Geçersiz rol → 400. Sonra görünümün ana sayfası.
app.MapPost("/rol-degistir", async (HttpContext context, IAntiforgery antiforgery, RoleSwitchService roleSwitch) =>
{
    if (!await antiforgery.IsRequestValidAsync(context))
        return Results.BadRequest();
    var form = await context.Request.ReadFormAsync();
    var principal = await roleSwitch.SwitchAsync(context.User, form["rol"]);
    if (principal is null)
        return Results.BadRequest();
    await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal,
        new AuthenticationProperties { IsPersistent = false });
    // Görev 31-B (Not 21): Bölüm Dersleri'nde kendi dersine tıklayınca Derslerim'e geçip o dersin sayfasına dönülür
    // (sadece /dersler/{id} biçimi kabul edilir; dersin yetki kontrolü ders sayfasında aynen yapılır)
    return Results.LocalRedirect(RoleSwitchService.SafeReturnUrl(form["donus"], principal.GetActiveRole()) ?? principal.GetStartUrl());
}).RequireAuthorization();

// OBİS Excel indirme: interaktif bileşen dosya indiremediği için (JavaScript yerine) normal GET isteği.
// Giriş zorunlu; derse yetki kontrolünü servis yapar (sayfalarla aynı kontrol).
app.MapGet("/sinav/{examId:int}/excel", async (int examId, HttpContext context, IExcelExportService excel, IAuditService audit) =>
{
    var user = context.User;
    var result = await excel.ExportObisAsync(examId, user.GetUserId(), user.GetRole());
    if (result.Status == ExamFileStatus.Ok)
    {
        var (label, department) = await audit.DescribeExamAsync(examId);
        await audit.LogAsync(AuditAction.ObisExcelDownloaded, user.GetUserId(), $"OBİS Excel indirildi: {label} ({result.FileName}).",
            AuditTargets.Exam, examId, department);
    }
    return result.Status switch
    {
        ExamFileStatus.Ok => Results.File(result.Content,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", result.FileName),
        ExamFileStatus.NotFound => Results.NotFound(),
        _ => Results.Forbid()
    };
}).RequireAuthorization();

// Adım 4 Soru Analizi Excel (Görev 25-A): ekrandaki tabloyla aynı nesneden; yetki kontrolü serviste (görüntüleme)
app.MapGet("/sinav/{examId:int}/soru-analizi/excel", async (int examId, HttpContext context, IQuestionAnalysisService analysis, IExamService exams) =>
{
    var user = context.User;
    var result = await analysis.GetAnalysisAsync(examId, user.GetUserId(), user.GetRole());
    if (!result.Ok)
        return result.Status == ExamFileStatus.NotFound ? Results.NotFound() : Results.Forbid();
    var access = await exams.GetExamForUserAsync(examId, user.GetUserId(), user.GetRole());
    var exam = access.Exam!;
    var title = $"{access.Course!.Code} {access.Course.Name} · {ExamLabels.ExamName(exam.ExamType, exam.Sequence)} · Soru Analizi";
    return Results.File(QuestionAnalysisExcel.Create(result, title),
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        QuestionAnalysisExcel.FileName(access.Course.Code, exam.ExamType, exam.Sequence));
}).RequireAuthorization();

// Dönem Analiz Raporu Excel indirme (GET): giriş zorunlu; yetki ve "Dönem Değerlendirme açık mı" kontrolü serviste
app.MapGet("/dersler/{courseId:int}/donem-analiz/excel", async (int courseId, HttpContext context, TermAnalysisService analysis, IAuditService audit) =>
{
    var user = context.User;
    var report = await analysis.GetAnalysisAsync(courseId, user.GetUserId(), user.GetRole());
    if (!report.Ok)
    {
        return report.Status switch
        {
            TermAnalysisStatus.NotFound => Results.NotFound(),
            TermAnalysisStatus.NotAvailable => Results.BadRequest(),
            _ => Results.Forbid()
        };
    }
    // Görev 41-D: bölüm başkanı sadece Bölüm Başkanlığına gönderilmiş dersin raporunu indirir (URL ile de)
    if (!(await ReportSubmissionService.GateAsync(context.RequestServices.GetRequiredService<AppDbContext>(), courseId, user.GetUserId(), user.GetRole())).Allowed)
        return Results.Forbid();
    var (label, department) = await audit.DescribeCourseAsync(courseId);
    await audit.LogAsync(AuditAction.TermAnalysisExcelDownloaded, user.GetUserId(),
        $"Dönem Analiz Raporu Excel indirildi: {label} ({report.FileName}).", AuditTargets.Course, courseId, department);
    return Results.File(TermAnalysisExcel.Create(report),
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", report.FileName);
}).RequireAuthorization();

// Yedek indirme (Görev 30-B; Görev 36: tüm veritabanını etkilediği için sadece Rektörlük); dosya adı doğrulanır, indirme işlem kaydına yazılır
app.MapGet("/yonetim/yedekleme/indir/{fileName}", async (string fileName, HttpContext context, BackupService backups) =>
{
    var user = context.User;
    var (status, path) = await backups.PrepareDownloadAsync(fileName, user.GetUserId(), user.GetRole());
    return status switch
    {
        BackupStatus.Ok => Results.File(path!, "application/vnd.sqlite3", fileName),
        BackupStatus.NotFound => Results.NotFound(),
        _ => Results.Forbid()
    };
}).RequireAuthorization(new AuthorizeAttribute { Roles = RoleNames.Rektorluk });

// Raporlar (Görev 29): GET /rapor/{tür}/{biçim} — PDF / Excel / Word; yetki serviste, indirme işlem kaydına yazılır
app.MapReportEndpoints();

// Görev 41-B: İşlem Kayıtları Excel'i — ekrandaki filtre; görünürlük SUNUCUDA (AuditService.ExportRowsAsync = SearchAsync kapsamı)
app.MapGet("/yonetim/islem-kayitlari/excel", async (HttpContext context, IAuditService audit) =>
{
    var user = context.User;
    var filter = AuditLogExcel.ParseFilter(context.Request.Query);
    var rows = await audit.ExportRowsAsync(filter, user.GetRole(), user.GetUserId());
    if (rows is null)
        return Results.Forbid();
    var fileName = AuditLogExcel.FileName(DateTime.Now);
    await audit.LogAsync(AuditAction.AuditLogExported, user.GetUserId(),
        $"İşlem kayıtları Excel indirildi ({rows.Count} kayıt; {AuditLogExcel.Describe(filter)}).");
    return Results.File(AuditLogExcel.Create(rows, AuditLogExcel.Describe(filter)),
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
}).RequireAuthorization();

// Açık uçlu sınav not şablonu (OGRENCINO, ADSOYAD, S1..Sn); yetki kontrolü serviste
app.MapGet("/sinav/{examId:int}/not-sablonu", async (int examId, HttpContext context, IOpenEndedExamService openEnded) =>
{
    var user = context.User;
    var result = await openEnded.CreateTemplateAsync(examId, user.GetUserId(), user.GetRole());
    return result.Status switch
    {
        ExamFileStatus.Ok => Results.File(result.Content,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", result.FileName),
        ExamFileStatus.NotFound => Results.NotFound(),
        ExamFileStatus.Invalid => Results.BadRequest(),
        _ => Results.Forbid()
    };
}).RequireAuthorization();

app.Run();

// Entegrasyon testleri (WebApplicationFactory<Program>) için Program sınıfı test projesinden görünür olmalı
public partial class Program;
