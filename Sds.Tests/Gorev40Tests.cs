using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 40: GERÇEK açılış verisi (SeedData; ortam "Testing", geçici veritabanı).
/// 40-B: yeni kullanıcının sicil nosu otomatik (en büyük + 1 = 10018), demo sicilleri aynı.
/// </summary>
public sealed class Gorev40Tests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"sds-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;

    public Gorev40Tests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}");
        });
        _scope = _factory.Services.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
    }

    private Task<User> UserAsync(string email) => _db.Users.AsNoTracking().SingleAsync(u => u.Email == email + "@selcuk.edu.tr");

    // ---------- 40-B: Sicil No otomatik ----------

    [Fact]
    public async Task New_user_gets_next_employee_number_and_demo_numbers_stay()
    {
        var head = await UserAsync("fbasciftci");
        var service = new UserManagementService(_db);
        Assert.Equal("10018", await service.NextEmployeeNumberAsync());

        var result = await service.CreateAsync(new UserForm
        {
            Title = "Arş. Gör.", FirstName = "Deneme", LastName = "Kişi", Email = "dkisi@selcuk.edu.tr", EmployeeNumber = "10003"
        }, head.Id, UserRole.BolumBaskani);

        Assert.True(result.Ok, result.Message);
        Assert.Equal("10018", (await _db.Users.AsNoTracking().SingleAsync(u => u.Id == result.UserId)).EmployeeNumber);
        Assert.Equal("10019", await service.NextEmployeeNumberAsync());
        // Demo hesaplarının sicilleri değişmedi
        Assert.Equal("10003", (await UserAsync("oinan")).EmployeeNumber);
        Assert.Equal("10004", (await UserAsync("zacar")).EmployeeNumber);
        Assert.Equal("10017", (await UserAsync("icinar")).EmployeeNumber);
    }
}

/// <summary>Görev 40: veritabanı gerektirmeyen kontroller (görünüm kaynağı + saf kurallar).</summary>
public sealed class Gorev40StaticTests
{
    private static string WebFile(params string[] parts) =>
        File.ReadAllText(Path.GetFullPath(Path.Combine([AppContext.BaseDirectory, "..", "..", "..", "..", "Sds.Web", .. parts])));

    // ---------- 40-D: Soru Analizi yatay kaydırmasız + soru sayısı sınırı uyarısı ----------

    [Fact]
    public void Question_analysis_tables_fit_the_page()
    {
        Assert.Contains("Class=\"sds-fit-table sds-qa-table\"", WebFile("Components", "Pages", "Exams", "Steps", "QuestionAnalysis.razor"));
        Assert.Contains("Class=\"sds-fit-table sds-option-table\"", WebFile("Components", "Pages", "Analysis", "ExamAnalysis.razor"));
        var css = WebFile("wwwroot", "app.css");
        Assert.Contains(".sds-qa-table.sds-fit-table .mud-table-head .mud-table-cell { white-space: normal;", css);
    }

    [Fact]
    public void Question_count_over_template_limit_shows_visible_warning()
    {
        Assert.Equal("Bu optik şablon en fazla 25 soru okuyabilir; Dekanlık daha geniş bir şablon tanımlamalı.",
            AnswerKeyService.ValidateQuestionCount(26, 25));
        Assert.Null(AnswerKeyService.ValidateQuestionCount(25, 25));
        var step = WebFile("Components", "Pages", "Exams", "Steps", "StepAnswerKey.razor");
        Assert.Contains("<MudAlert Severity=\"Severity.Warning\" Dense=\"true\" Class=\"mt-2\">@_questionCountError</MudAlert>", step);
    }
}
