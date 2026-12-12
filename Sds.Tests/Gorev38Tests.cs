using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;
using Sds.Web.Services.Reports;

namespace Sds.Tests;

/// <summary>
/// Görev 38-D/E: GERÇEK açılış verisi (SeedData; ortam "Testing", geçici veritabanı). Gerçek öğretim elemanları (ad, unvan, e-posta,
/// sicil), gerçek kodlu 2026-2027 Güz dersleri, Bahar derslerinin hiçbir dönemde olmaması, ders kodu tekrarı olmaması, referans
/// raporların aynı kalması, Bologna karşılaştırma sayılarının aynı kalması ve (Development) boş fakülte/bölüm listesi.
/// </summary>
public sealed class Gorev38Tests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"sds-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;

    public Gorev38Tests()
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

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    private Task<User> UserAsync(string email) => _db.Users.AsNoTracking().SingleAsync(u => u.Email == email);

    private Task<int> SpringTermIdAsync() =>
        _db.AcademicTerms.Where(t => t.Year == "2025-2026" && t.Semester == Semester.Bahar).Select(t => t.Id).SingleAsync();

    [Theory]
    [InlineData("rektorluk@selcuk.edu.tr", "Selçuk Üniversitesi Rektörlüğü", "10011", UserRole.Rektorluk, null)]
    [InlineData("hornek@selcuk.edu.tr", "Prof. Dr. Humar KAHRAMANLI ÖRNEK", "10001", UserRole.Admin, "BM")]
    [InlineData("fbasciftci@selcuk.edu.tr", "Prof. Dr. Fatih BAŞÇİFTÇİ", "10002", UserRole.BolumBaskani, "BM")]
    [InlineData("oinan@selcuk.edu.tr", "Doç. Dr. Onur İNAN", "10003", UserRole.OgretimUyesi, "BM")]
    [InlineData("zacar@selcuk.edu.tr", "Dr. Öğr. Üyesi Züleyha YILMAZ ACAR", "10004", UserRole.OgretimUyesi, "BM")]
    [InlineData("salan@selcuk.edu.tr", "Prof. Dr. Selahattin ALAN", "10016", UserRole.OgretimUyesi, "BM")]
    [InlineData("icinar@selcuk.edu.tr", "Doç. Dr. İlkay ÇINAR", "10017", UserRole.OgretimUyesi, "BM")]
    public async Task Real_instructors_have_expected_name_email_and_number(string email, string fullName, string number, UserRole role, string? department)
    {
        var user = await _db.Users.AsNoTracking().Include(u => u.Department).SingleAsync(u => u.Email == email);

        Assert.Equal((fullName, number, role, department), (user.FullName, user.EmployeeNumber, user.Role, user.Department?.Code));
        Assert.True(user.MustChangePassword);
    }

    [Fact]
    public async Task Old_fictional_accounts_are_gone_and_others_are_kept()
    {
        foreach (var old in new[] { "hkaplan", "myildirim", "saydogan", "ekaratas" })
            Assert.False(await _db.Users.AnyAsync(u => u.Email == old + "@selcuk.edu.tr"));
        // Testlerin ve kuralların bağlı olduğu sentetik hesaplar aynı
        foreach (var kept in new[] { "myalin", "akurt", "coz", "karslan", "sucar" })
            Assert.True(await _db.Users.AnyAsync(u => u.Email == kept + "@selcuk.edu.tr"));
        Assert.Equal("Selçuk Üniversitesi Rektörlüğü", (await UserAsync(SeedData.RectorateEmail)).FullName);
    }

    [Fact]
    public async Task Autumn_courses_are_in_active_term_with_their_instructors()
    {
        var expected = new Dictionary<string, (string Name, string Email, int? Ects)>
        {
            ["3301571"] = ("Makine Öğrenmesi", "hornek@selcuk.edu.tr", 4),
            ["3301353"] = ("Mantık Devreleri-1", "fbasciftci@selcuk.edu.tr", 4),
            ["3301778"] = ("Büyük Veri Analitiği", "fbasciftci@selcuk.edu.tr", null),   // Bologna aktarımıyla dolar
            ["3301767"] = ("Bulut Bilişim", "oinan@selcuk.edu.tr", null),
            ["3301570"] = ("Veri Tabanı Programlama", "oinan@selcuk.edu.tr", 4),
            ["3301753"] = ("Veri Bilimi", "zacar@selcuk.edu.tr", null),
            ["3301573"] = ("Doğal Dil İşleme Temelleri", "zacar@selcuk.edu.tr", 4),
            ["3301352"] = ("İşletim Sistemleri", "salan@selcuk.edu.tr", 4),
            ["3301567"] = ("Web Tasarımı", "salan@selcuk.edu.tr", 4),
            ["3301751"] = ("Bilgisayar Mühendisliği Uygulamaları", "icinar@selcuk.edu.tr", 4),
            ["3301752"] = ("Bilgisayar Mimarisi ve Organizasyonu", "icinar@selcuk.edu.tr", 4)
        };
        var courses = await _db.Courses.AsNoTracking()
            .Where(c => c.AcademicTerm.IsActive && c.Department.Code == "BM")
            .Select(c => new
            {
                c.Code, c.Name, c.Ects,
                Responsible = c.CourseInstructors.Where(i => i.Role == InstructorRole.Sorumlu).Select(i => i.User.Email).Single(),
                HasExam = c.Id != 0 && _db.Exams.Any(e => e.CourseId == c.Id)
            })
            .ToListAsync();

        Assert.Equal(expected.Keys.Order(), courses.Select(c => c.Code).Order());
        foreach (var c in courses)
            Assert.Equal(expected[c.Code], (c.Name, c.Responsible, c.Ects));
        Assert.DoesNotContain(courses, c => c.HasExam);
        // Dekanlık dersi değişti: eski kurgusal Mühendislik Etiği yok
        Assert.False(await _db.Courses.AnyAsync(c => c.Code == "3301790"));
        // Veri Bilimi'nin derse özel planı aynı (Ara Sınav 30, Kısa Sınav 1 10, Proje 20, Final 40)
        var plan = await _db.CoursePlanItems.AsNoTracking()
            .Where(p => p.Course.Code == "3301753" && p.Course.AcademicTerm.IsActive)
            .OrderBy(p => p.Id).Select(p => p.WeightPercent).ToListAsync();
        Assert.Equal([30, 10, 20, 40], plan);
    }

    // Görev 40-C: açılış verisinde yardımcı YOK; oinan@ sunumda "Yardımcı Ekle" ile zacar@'ı aktif dönemin Bulut Bilişim'ine atar
    [Fact]
    public async Task Assistant_is_only_on_active_term_cloud_computing()
    {
        Assert.False(await _db.CourseInstructors.AnyAsync(i => i.Role == InstructorRole.Yardimci));

        var zacar = await UserAsync("zacar@selcuk.edu.tr");
        var oinan = await UserAsync("oinan@selcuk.edu.tr");
        var activeCloud = await _db.Courses.Where(c => c.Code == "3301767" && c.AcademicTerm.IsActive).Select(c => c.Id).SingleAsync();
        var added = await Get<CourseService>().AddAssistantAsync(activeCloud, zacar.Id, oinan.Id, UserRole.OgretimUyesi);
        Assert.True(added.Ok, added.Error);

        var assistantOf = await _db.CourseInstructors.AsNoTracking()
            .Where(i => i.UserId == zacar.Id && i.Role == InstructorRole.Yardimci)
            .Select(i => new { i.Course.Code, i.Course.AcademicTerm.IsActive }).ToListAsync();

        var only = Assert.Single(assistantOf);
        Assert.Equal(("3301767", true), (only.Code, only.IsActive));
        // Yardımcılık ders + dönem bazında: geçmiş dönemin Bulut Bilişim kaydına erişemez
        var pastCloud = await _db.Courses.Where(c => c.Code == "3301767" && c.AcademicTerm.Year == "2025-2026").Select(c => c.Id).SingleAsync();
        Assert.Equal(CourseAccessStatus.Forbidden, (await Get<CourseService>().GetCourseForUserAsync(pastCloud, zacar.Id, UserRole.OgretimUyesi)).Status);
    }

    [Fact]
    public async Task Spring_courses_are_in_no_term()
    {
        // Görev 38 (B): Bahar dersleri HİÇBİR döneme eklenmedi (kapalı 2025-2026 Bahar raporları değişmesin)
        string[] springCodes = ["3301670", "3301453", "3301256", "3301258", "3301654", "3301674", "3301653"];
        Assert.False(await _db.Courses.AnyAsync(c => springCodes.Contains(c.Code)));
        // 2025-2026 Bahar'da yalnızca eski iki ders (Bulut Bilişim, Devre Analizi)
        var spring = await SpringTermIdAsync();
        Assert.Equal(["3301767", "3302101"], await _db.Courses.Where(c => c.AcademicTermId == spring).Select(c => c.Code).OrderBy(c => c).ToListAsync());
    }

    [Fact]
    public async Task Course_codes_are_not_shared_by_different_courses()
    {
        var courses = await _db.Courses.AsNoTracking().Select(c => new { c.Code, c.Name, c.DepartmentId, c.AcademicTermId }).ToListAsync();

        // Bir kod = tek ders adı ve tek bölüm (aynı ders farklı dönemlerde aynı kodla olabilir), aynı dönemde bir kez
        Assert.All(courses.GroupBy(c => c.Code), g =>
        {
            Assert.Single(g.Select(c => c.Name).Distinct());
            Assert.Single(g.Select(c => c.DepartmentId).Distinct());
        });
        Assert.Equal(courses.Count, courses.Select(c => (c.Code, c.AcademicTermId)).Distinct().Count());
    }

    [Fact]
    public async Task Spring_faculty_report_values_are_unchanged_for_dean_and_rectorate()
    {
        var spring = await SpringTermIdAsync();
        var reports = Get<DepartmentReportService>();
        var dean = await UserAsync("hornek@selcuk.edu.tr");
        var rector = await UserAsync(SeedData.RectorateEmail);

        // Görev 42-A: Rektörlük Fakülte Raporu'nu artık görmez (sunucuda)
        Assert.Equal(ReportStatus.Forbidden, (await reports.GetFacultyReportAsync(spring, rector.Id, UserRole.Rektorluk)).Status);
        foreach (var report in new[] { await reports.GetFacultyReportAsync(spring, dean.Id, UserRole.Admin) })
        {
            Assert.True(report.Ok);
            var bm = report.Departments.Single(d => d.Code == "BM");
            var eem = report.Departments.Single(d => d.Code == "EEM");
            Assert.Equal((1, 1, 63.20m, 82.5m), (bm.CourseCount, bm.CompletedCount, bm.Mean, bm.PassRate));
            Assert.Equal((1, 1, 65.60m, 87.5m), (eem.CourseCount, eem.CompletedCount, eem.Mean, eem.PassRate));
            Assert.Equal("Prof. Dr. Fatih BAŞÇİFTÇİ", bm.Head);
        }
    }

    [Fact]
    public async Task Bologna_comparison_counts_are_unchanged()
    {
        var head = await UserAsync("fbasciftci@selcuk.edu.tr");
        var bologna = Get<BolognaImportService>();

        var first = await bologna.CompareAsync(null, "bologna-2026-guz.json", head.Id, UserRole.BolumBaskani);
        Assert.True(first.Ok, first.Message);
        Assert.Equal((0, 3, 10), (first.NewCourses.Count(), first.ChangedCourses.Count(), first.OutcomeChanges.Count()));
        // Yeni gerçek dersler Bologna örneğinde yok: sadece "Bologna'da olmayan" listesinde
        Assert.Contains(first.NotInBologna, n => n.StartsWith("3301571 "));

        var applied = await bologna.ApplyAsync("bologna-2026-guz.json", first.Changes.Select(c => c.Key).ToList(), head.Id, UserRole.BolumBaskani);
        Assert.True(applied.Ok, applied.Message);
        var second = await bologna.CompareAsync(null, "bologna-2026-guz-guncel.json", head.Id, UserRole.BolumBaskani);
        Assert.Equal((1, 2, 2), (second.NewCourses.Count(), second.ChangedCourses.Count(), second.OutcomeChanges.Count()));
        Assert.Equal("3301785", second.NewCourses.Single().CourseCode);
    }

    /// <summary>
    /// Görev 38-E: Development demo listesi (22 boş fakülte + Teknoloji'nin 2 boş bölümü). Testing ortamında seed eklemediği için
    /// aynı katalog burada uygulanır: Dekanlık hesabı / bölüm / kullanıcı / ders yok; Fakülteler listesi, Fakülte ve Bölüm raporu
    /// (ekran + PDF/Excel/Word) hata vermez; Teknoloji değerleri aynı.
    /// </summary>
    [Fact]
    public async Task Empty_demo_faculties_and_departments_have_no_dean_and_do_not_break_reports()
    {
        var technology = await _db.Faculties.SingleAsync(f => f.Name == "Teknoloji Fakültesi");
        var (faculties, departments) = DemoFacultyCatalog.Add(_db, technology);
        await _db.SaveChangesAsync();
        await OptikTemplateStore.EnsureAllFacultiesAsync(_db);

        Assert.Equal(22, faculties.Count);
        Assert.Equal(22, faculties.Select(f => f.Name).Distinct().Count());
        Assert.All(faculties, f => Assert.Null(f.DeanUserId));
        var facultyIds = faculties.Select(f => f.Id).ToList();
        Assert.False(await _db.Departments.AnyAsync(d => facultyIds.Contains(d.FacultyId)));
        var departmentIds = departments.Select(d => d.Id).ToList();
        Assert.All(departments, d => Assert.Null(d.HeadUserId));
        Assert.False(await _db.Users.AnyAsync(u => u.DepartmentId != null && departmentIds.Contains(u.DepartmentId.Value)));
        Assert.False(await _db.Courses.AnyAsync(c => departmentIds.Contains(c.DepartmentId)));
        Assert.Equal(["BM", "BYM", "EEM", "MKT", "MM", "MTM"],
            await _db.Departments.Where(d => d.FacultyId == technology.Id).Select(d => d.Code).OrderBy(c => c).ToListAsync());

        // Rektörlük → Fakülteler: 23 fakülte (Testing'de Mimarlık yok), boşların Dekanlığı "Atanmamış"
        var rows = (await Get<FacultyService>().GetFacultiesAsync(UserRole.Rektorluk))!;
        Assert.Equal(23, rows.Count);
        Assert.All(rows.Where(r => facultyIds.Contains(r.Id)), r => Assert.Equal((null, 0, 0, 0), (r.DeanName, r.DepartmentCount, r.UserCount, r.CourseCount)));

        var rector = await UserAsync(SeedData.RectorateEmail);
        var spring = await SpringTermIdAsync();
        var reportService = Get<ReportService>();
        // Görev 42-A: Rektörlük Fakülte Raporu'nu görmez; boş fakülteyi o fakülteye atanan bir Dekanlık hesabı açar
        Assert.Equal(ReportStatus.Forbidden,
            (await Get<DepartmentReportService>().GetFacultyReportAsync(spring, rector.Id, UserRole.Rektorluk, facultyIds[0])).Status);
        var emptyDean = new User { Email = "bosdekan@selcuk.edu.tr", FirstName = "Boş", LastName = "Dekan", FullName = "Boş Dekan", EmployeeNumber = "99901", Role = UserRole.Admin, MustChangePassword = false };
        _db.Users.Add(emptyDean);
        await _db.SaveChangesAsync();
        (await _db.Faculties.SingleAsync(f => f.Id == facultyIds[0])).DeanUserId = emptyDean.Id;
        await _db.SaveChangesAsync();
        var empty = await Get<DepartmentReportService>().GetFacultyReportAsync(spring, emptyDean.Id, UserRole.Admin, facultyIds[0]);
        Assert.True(empty.Ok);
        Assert.Empty(empty.Departments);
        // Bölüm Raporu'nu Rektörlük görmez (Görev 36); Teknoloji Dekanlığı kendi fakültesinin boş bölümünü görür
        var dean = await UserAsync("hornek@selcuk.edu.tr");
        var emptyDepartment = await Get<DepartmentReportService>().GetDepartmentReportAsync(departmentIds[0], spring, dean.Id, UserRole.Admin);
        Assert.True(emptyDepartment.Ok);
        Assert.Empty(emptyDepartment.Courses);
        foreach (var (request, userId, role) in new[]
                 {
                     (new ReportRequest(ReportKind.Fakulte, TermId: spring, FacultyId: facultyIds[0]), emptyDean.Id, UserRole.Admin),
                     (new ReportRequest(ReportKind.Bolum, DepartmentId: departmentIds[0], TermId: spring), dean.Id, UserRole.Admin)
                 })
        {
            var result = await reportService.BuildAsync(request, userId, role);
            Assert.True(result.Ok, result.Message);
            foreach (var format in new[] { ReportFormat.Pdf, ReportFormat.Excel, ReportFormat.Word })
                Assert.NotEmpty(ReportWriter.Write(result.Document!, format));
        }

        // Teknoloji Fakültesi (yeni boş bölümlerle) — BM / EEM değerleri aynı, boş bölümler "Ders yok"
        var tech = await Get<DepartmentReportService>().GetFacultyReportAsync(spring, dean.Id, UserRole.Admin, technology.Id);
        Assert.Equal((63.20m, 82.5m), (tech.Departments.Single(d => d.Code == "BM").Mean, tech.Departments.Single(d => d.Code == "BM").PassRate));
        Assert.Equal((65.60m, 87.5m), (tech.Departments.Single(d => d.Code == "EEM").Mean, tech.Departments.Single(d => d.Code == "EEM").PassRate));
        Assert.All(tech.Departments.Where(d => d.Code is "BYM" or "MTM"), d => Assert.Equal((0, null, "Ders yok"), (d.CourseCount, d.Head, d.OutcomeSummary)));
    }
}
