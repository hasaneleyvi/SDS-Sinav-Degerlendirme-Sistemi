using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using MudBlazor.Services;
using Sds.Web.Data;
using Sds.Web.Components;
using Sds.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddMudServices();
// MudBlazor hazır metinleri ("Required", sihirbaz butonları...) Türkçe
builder.Services.AddTransient<MudBlazor.MudLocalizer, Sds.Web.Components.Layout.TurkishMudLocalizer>();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));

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
builder.Services.AddScoped<CourseService>();
builder.Services.AddScoped<IExamService, ExamService>();
builder.Services.AddScoped<IOptikParser, OptikParser>();
builder.Services.AddScoped<IClassListReader, ClassListReader>();
builder.Services.AddScoped<IExamFileService, ExamFileService>();
builder.Services.AddScoped<IAnswerKeyService, AnswerKeyService>();
builder.Services.AddScoped<IScoringService, ScoringService>();
builder.Services.AddScoped<IGradeAdjustmentService, GradeAdjustmentService>();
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

// E-posta: GERÇEK gönderim sadece Production + appsettings "Eposta" dolu ise (SMTP).
// Diğer her durumda (Development, ayar boş) e-posta App_Data/GidenEpostalar klasörüne .eml olarak yazılır.
var emailSettings = EmailSettings.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(emailSettings);
if (emailSettings.ShouldUseSmtp(builder.Environment.IsProduction()))
    builder.Services.AddSingleton<IEmailService, SmtpEmailService>();
else
    builder.Services.AddSingleton<IEmailService>(_ => new FileEmailService(
        Path.Combine(builder.Environment.ContentRootPath, "App_Data", "GidenEpostalar"), emailSettings));
builder.Services.AddScoped<TemporaryPasswordMailer>();
builder.Services.AddScoped<GradingRuleService>();
builder.Services.AddScoped<TermEvaluationService>();

var app = builder.Build();

// Demo verisi sıfırlama: SADECE geliştirme ortamında ve ayar açıksa veritabanı silinir.
// Production'da veya ayar kapalıyken hiçbir şey silinmez (veriler kalıcı saklanır).
if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("DemoVerisiniSifirla"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
    Console.WriteLine("Demo verisi sıfırlandı.");
}

// Bekleyen migration'ları uygula ve boşsa deneme verilerini ekle
await SeedData.InitializeAsync(app.Services);

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// Çıkış: interaktif bileşen cookie silemediği için normal form post ile bu endpoint çağrılır
// Antiforgery token'ı başka sitelerin kullanıcıyı habersizce çıkış yaptırmasını engeller
app.MapPost("/cikis", async (HttpContext context, IAntiforgery antiforgery) =>
{
    if (!await antiforgery.IsRequestValidAsync(context))
        return Results.BadRequest();

    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.LocalRedirect("/giris");
});

// OBİS Excel indirme: interaktif bileşen dosya indiremediği için (JavaScript yerine) normal GET isteği.
// Giriş zorunlu; derse yetki kontrolünü servis yapar (sayfalarla aynı kontrol).
app.MapGet("/sinav/{examId:int}/excel", async (int examId, HttpContext context, IExcelExportService excel) =>
{
    var user = context.User;
    var result = await excel.ExportObisAsync(examId, user.GetUserId(), user.GetRole());
    return result.Status switch
    {
        ExamFileStatus.Ok => Results.File(result.Content,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", result.FileName),
        ExamFileStatus.NotFound => Results.NotFound(),
        _ => Results.Forbid()
    };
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
