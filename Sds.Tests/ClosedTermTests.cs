using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Geçmiş (kapalı) dönem salt okunurdur: sınav oluşturma/düzenleme/silme sunucuda reddedilir;
/// sonuçlar, analiz ve Excel görüntülenebilir. Demo geçmiş dönem sınavı servislerle gerçek hesaplanır.
/// </summary>
public sealed class ClosedTermTests : IDisposable
{
    private const UserRole Role = UserRole.OgretimUyesi;
    private const string Password = "Sahip12345*";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;
    private readonly AcademicTerm _pastTerm;
    private readonly AcademicTerm _activeTerm;
    private readonly int _courseId;
    private readonly int _ownerId;

    public ClosedTermTests()
    {
        _connection.Open();
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));
        services.AddScoped<CourseService>();
        services.AddScoped<IExamService, ExamService>();
        services.AddScoped<IOptikParser, OptikParser>();
        services.AddScoped<IClassListReader, ClassListReader>();
        services.AddScoped<IExamFileService, ExamFileService>();
        services.AddScoped<IAnswerKeyService, AnswerKeyService>();
        services.AddScoped<IScoringService, ScoringService>();
        services.AddScoped<IMatchingService, MatchingService>();
        services.AddScoped<ILearningOutcomeService, LearningOutcomeService>();
        services.AddScoped<IGradeAdjustmentService, GradeAdjustmentService>();
        services.AddScoped<IStatisticsService, StatisticsService>();
        services.AddScoped<IQuestionAnalysisService, QuestionAnalysisService>();
        services.AddScoped<IExcelExportService, ExcelExportService>();
        services.AddScoped<IExamReportService, ExamReportService>();
        services.AddScoped<TermService>();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _db.Database.EnsureCreated();

        // Demo ile aynı: sınav girilirken geçmiş dönem aktif, sonra kapanır
        _pastTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar, IsActive = true };
        _activeTerm = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = false };
        var owner = new User { Email = "a@test", FullName = "Sahip", EmployeeNumber = "1", Role = Role };
        owner.PasswordHash = new Microsoft.AspNetCore.Identity.PasswordHasher<User>().HashPassword(owner, Password);
        var dept = TestDepartments.New();
        var course = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTerm = _pastTerm, EducationType = EducationType.Normal, ClassLevel = 4, Department = dept };
        course.CourseInstructors.Add(new CourseInstructor { Course = course, User = owner });
        _db.AddRange(_activeTerm, owner, course);
        _db.OptikFormSettings.Add(new OptikFormSetting
        {
            StudentNoStart = 0, StudentNoLength = 9, ExamTypeStart = 9,
            NameStart = 10, NameLength = 30, AnswersStart = 40, AnswersLength = 26, BookletInFirstChar = true
        });
        _db.SaveChanges();
        (_courseId, _ownerId) = (course.Id, owner.Id);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
        _connection.Dispose();
    }

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    private static string SampleDir => Path.Combine(AppContext.BaseDirectory, "SampleFiles");

    /// <summary>Demo seeder ile tamamlanmış Vize oluşturur, sonra geçmiş dönemi kapatır.</summary>
    private async Task<int> CreateClosedExamAsync()
    {
        var examId = await DemoPastTermSeeder.CreateCompletedVizeAsync(_scope.ServiceProvider, _courseId, _ownerId, SampleDir);
        await Get<TermService>().SetActiveAsync(_activeTerm.Id, UserRole.Admin);
        _db.ChangeTracker.Clear();
        return examId;
    }

    [Fact]
    public async Task Demo_seeder_completes_exam_with_real_scores()
    {
        var examId = await CreateClosedExamAsync();

        var exam = await _db.Exams.AsNoTracking().SingleAsync(e => e.Id == examId);
        Assert.Equal(ExamStatus.Tamamlandi, exam.Status);
        Assert.Equal(2, exam.BookletCount);
        Assert.Equal(38, await _db.ExamScores.CountAsync(s => s.ExamId == examId && s.Attended));
        Assert.Equal(25, await _db.BookletQuestionMaps.CountAsync(m => m.ExamId == examId && m.Booklet == "B"));
        // B = A + 3: A1 → B4, A23 → B1
        var map = await _db.BookletQuestionMaps.AsNoTracking().Where(m => m.ExamId == examId).ToDictionaryAsync(m => m.AQuestionNo, m => m.QuestionNo);
        Assert.Equal((4, 1), (map[1], map[23]));
        Assert.Equal(3, await _db.LearningOutcomes.CountAsync(o => o.CourseId == _courseId));
        Assert.Equal(25, await _db.OutcomeQuestions.CountAsync(q => q.ExamId == examId));
    }

    [Fact]
    public async Task Closed_term_results_analysis_and_excel_are_viewable()
    {
        var examId = await CreateClosedExamAsync();

        var access = await Get<IExamService>().GetExamForUserAsync(examId, _ownerId, Role);
        Assert.Equal(CourseAccessStatus.Allowed, access.Status);
        Assert.True(access.Course!.IsReadOnly);

        var scores = await Get<IScoringService>().GetScoresAsync(examId, _ownerId, Role);
        Assert.Equal(ExamFileStatus.Ok, scores.Status);
        Assert.True((await Get<IExamReportService>().GetReportAsync(examId, _ownerId, Role)).Ok);
        Assert.Equal(ExamFileStatus.Ok, (await Get<IExcelExportService>().ExportObisAsync(examId, _ownerId, Role)).Status);
    }

    [Fact]
    public async Task Closed_term_rejects_create_edit_and_delete_on_server()
    {
        var examId = await CreateClosedExamAsync();
        var exams = Get<IExamService>();

        // Oluşturma
        var create = await exams.CreateExamAsync(_courseId, ExamType.Final, ExamFormat.CoktanSecmeli, _ownerId, Role);
        Assert.Equal(CreateExamStatus.TermClosed, create.Status);
        Assert.False(await _db.Exams.AnyAsync(e => e.ExamType == ExamType.Final));

        // Silme (doğru şifreyle bile)
        Assert.Equal(DeleteExamStatus.TermClosed, await exams.DeleteExamAsync(examId, Password, _ownerId, Role));
        Assert.True(await _db.Exams.AnyAsync(e => e.Id == examId));

        // Düzenleme: not, cevap anahtarı, eşleştirme, çıktılar, yeniden puanlama, adım
        var before = await _db.ExamScores.AsNoTracking().Where(s => s.ExamId == examId).Select(s => s.RawScore).ToListAsync();
        Assert.Equal(ExamFileStatus.Forbidden, (await Get<IGradeAdjustmentService>().AddBonusAsync(examId, 5, null, _ownerId, Role)).Status);
        var keyLine = await _db.OptikRecords.AsNoTracking().FirstAsync(r => r.ExamId == examId && r.IsKeyLine);
        var key = await Get<IAnswerKeyService>().SaveBookletAsync(examId, new AnswerKeySettings(100, 2, true, false), keyLine.Booklet,
            keyLine.Answers.Select(c => c.ToString()).ToList(), null, _ownerId, Role);
        Assert.Equal(ExamFileStatus.Forbidden, key.Status);
        Assert.Equal(ExamFileStatus.Forbidden, await Get<IMatchingService>().AcceptSuggestionsAsync(examId, null, _ownerId, Role));
        Assert.Equal(ExamFileStatus.Forbidden, (await Get<IScoringService>().ScoreExamAsync(examId, _ownerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await Get<ILearningOutcomeService>().AddOutcomeAsync(_courseId, "Yeni", _ownerId, Role)).Status);
        var outcomeId = (await _db.LearningOutcomes.FirstAsync(o => o.CourseId == _courseId)).Id;
        Assert.Equal(ExamFileStatus.Forbidden, (await Get<ILearningOutcomeService>().DeleteOutcomeAsync(outcomeId, _ownerId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await Get<ILearningOutcomeService>().SaveMatrixAsync(examId, [], _ownerId, Role)).Status);
        Assert.False(await exams.SaveCurrentStepAsync(examId, 1, _ownerId, Role));

        var after = await _db.ExamScores.AsNoTracking().Where(s => s.ExamId == examId).Select(s => s.RawScore).ToListAsync();
        Assert.Equal(before, after);
        Assert.Equal(3, await _db.LearningOutcomes.CountAsync(o => o.CourseId == _courseId));
        Assert.Equal(25, await _db.OutcomeQuestions.CountAsync(q => q.ExamId == examId));
    }

    [Fact]
    public async Task Reopening_term_allows_editing_again()
    {
        var examId = await CreateClosedExamAsync();
        await Get<TermService>().SetActiveAsync(_pastTerm.Id, UserRole.Admin);

        Assert.Equal(CourseAccessStatus.Allowed, (await Get<IExamService>().GetExamForEditAsync(examId, _ownerId, Role)).Status);
    }
}
