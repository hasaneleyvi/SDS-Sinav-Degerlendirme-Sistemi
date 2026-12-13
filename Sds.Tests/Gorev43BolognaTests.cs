using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 43-D (madde 5): Bologna'dan ders kodu, adı, yarıyıl, TÜR (Zorunlu / Seçmeli), ÖÇ'ler ve ÖĞRETİM ELEMANI (ad, e-posta) gelir.
/// Öğretim elemanı bölümün aktif kullanıcısıyla SADECE e-postayla eşleşir; eşleşmezse veya Bologna'da yoksa bölüm başkanı atar
/// (Dönemler → Eğitmenleri Düzenle, Görev 21). Yerel sorumlu Bologna ile değiştirilmez (uyarı). Güncelleme kontrolü (onaylı uygulama) aynı.
/// </summary>
public sealed class Gorev43BolognaTests : IDisposable
{
    private const string First = "bologna-2026-guz.json";
    private const string Updated = "bologna-2026-guz-guncel.json";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly int _headId, _inanId, _acarId, _cinarId, _cloudId, _dataScienceId, _bigDataId;

    public Gorev43BolognaTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var bm = TestDepartments.New();
        var eem = TestDepartments.New("Elektrik-Elektronik Mühendisliği", "EEM", bm.Faculty);
        User NewUser(string email, string name, string no, UserRole role, Department d) =>
            new() { Email = email, FullName = name, EmployeeNumber = no, Role = role, PasswordHash = "x", Department = d };
        var head = NewUser("fbasciftci@selcuk.edu.tr", "Prof. Dr. Fatih BAŞÇİFTÇİ", "1", UserRole.BolumBaskani, bm);
        var inan = NewUser("oinan@selcuk.edu.tr", "Doç. Dr. Onur İNAN", "2", UserRole.OgretimUyesi, bm);
        var acar = NewUser("ZACAR@selcuk.edu.tr", "Dr. Öğr. Üyesi Züleyha YILMAZ ACAR", "3", UserRole.OgretimUyesi, bm);   // büyük harf: önemsiz
        var cinar = NewUser("icinar@selcuk.edu.tr", "Doç. Dr. İlkay ÇINAR", "4", UserRole.OgretimUyesi, bm);
        Course NewCourse(string code, string name, User? owner)
        {
            var c = new Course { Code = code, Name = name, AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 4, Department = bm };
            if (owner is not null)
                c.CourseInstructors.Add(new CourseInstructor { Course = c, User = owner });
            return c;
        }
        var cloud = NewCourse("3301767", "Bulut Bilişim", inan);          // Bologna ile aynı sorumlu
        var dataScience = NewCourse("3301753", "Veri Bilimi", null);       // sorumlusu yok → Bologna'dan önerilir
        var bigData = NewCourse("3301778", "Büyük Veri Analitiği", inan);  // sorumlu farklı → uyarı, değişmez
        _db.AddRange(term, head, inan, acar, cinar, eem, cloud, dataScience, bigData);
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, bm, head);
        (_headId, _inanId, _acarId, _cinarId) = (head.Id, inan.Id, acar.Id, cinar.Id);
        (_cloudId, _dataScienceId, _bigDataId) = (cloud.Id, dataScience.Id, bigData.Id);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private BolognaImportService Service() => new(_db, new DemoBolognaService(TestSamples.BolognaDir), new AuditService(_db));

    private async Task<BolognaApplyResult> ApplyAllAsync(string source)
    {
        var comparison = await Service().CompareAsync(null, source, _headId, UserRole.BolumBaskani);
        Assert.True(comparison.Ok, comparison.Message);
        var result = await Service().ApplyAsync(source, comparison.Changes.Select(c => c.Key).ToList(), _headId, UserRole.BolumBaskani);
        _db.ChangeTracker.Clear();
        return result;
    }

    private Task<List<int>> ResponsibleAsync(int courseId) =>
        _db.CourseInstructors.AsNoTracking().Where(ci => ci.CourseId == courseId && ci.Role == InstructorRole.Sorumlu).Select(ci => ci.UserId).ToListAsync();

    [Fact]
    public async Task Provider_reads_code_name_semester_kind_outcomes_and_instructor()
    {
        var provider = new DemoBolognaService(TestSamples.BolognaDir);
        var bm = await provider.GetDepartmentCoursesAsync("BM", First);
        var cloud = bm.Courses.Single(c => c.Code == "3301767");
        Assert.Equal(("Bulut Bilişim", 7, CourseKind.Secmeli), (cloud.Name, cloud.Semester!.Value, cloud.Kind!.Value));
        Assert.Equal(new BolognaInstructor("Doç. Dr. Onur İNAN", "oinan@selcuk.edu.tr"), cloud.Instructor);
        Assert.Equal(3, cloud.Outcomes.Count);
        Assert.All(bm.Courses, c => Assert.NotNull(c.Instructor));

        var eem = await provider.GetDepartmentCoursesAsync("EEM", First);
        Assert.Equal(CourseKind.Zorunlu, eem.Courses.Single().Kind);
        Assert.Equal("coz@selcuk.edu.tr", eem.Courses.Single().Instructor!.Email);

        var updated = await provider.GetDepartmentCoursesAsync("BM", Updated);
        Assert.Equal("icinar@selcuk.edu.tr", updated.Courses.Single(c => c.Code == "3301785").Instructor!.Email);

        Assert.Equal(CourseKind.Secmeli, CourseKinds.Parse("SEÇMELİ"));
        Assert.Equal(CourseKind.Zorunlu, CourseKinds.Parse(" Zorunlu "));
        Assert.Null(CourseKinds.Parse("bilinmiyor"));
    }

    [Fact]
    public void Compare_matches_instructor_only_by_email_and_never_overwrites_local_responsible()
    {
        var users = new Dictionary<string, BolognaUser> { ["oinan@selcuk.edu.tr"] = new(7, "Doç. Dr. Onur İNAN", "oinan@selcuk.edu.tr") };
        BolognaCourse Remote(string code, BolognaInstructor? instructor) =>
            new(code, "Ders " + code, 7, 3, 4, [], CourseKind.Secmeli, instructor);
        LocalBolognaCourse Local(int id, string code, params string[] responsible) =>
            new(id, code, "Ders " + code, EducationType.Normal, 7, 3, 4, [], CourseKind.Secmeli, responsible);
        var inan = new BolognaInstructor("Doç. Dr. Onur İNAN", "OINAN@selcuk.edu.tr");
        var stranger = new BolognaInstructor("Prof. Dr. Ayşe Örnek", "aornek@selcuk.edu.tr");

        var diff = BolognaImportService.Compare(
            [Local(1, "A1"), Local(2, "A2", "oinan@selcuk.edu.tr"), Local(3, "A3", "baska@selcuk.edu.tr"), Local(4, "A4")],
            [Remote("A1", inan), Remote("A2", inan), Remote("A3", inan), Remote("A4", stranger), Remote("N1", inan), Remote("N2", null), Remote("N3", stranger)],
            departmentUsers: users);

        // A1: sorumlusu yok + eşleşti → alan önerisi; A2: aynı sorumlu → değişiklik yok
        var a1 = diff.Changes.Single(c => c.CourseId == 1);
        Assert.Equal(7, a1.InstructorUserId);
        Assert.Equal("Doç. Dr. Onur İNAN (oinan@selcuk.edu.tr)", a1.Fields.Single(f => f.Field == BolognaImportService.InstructorField).New);
        Assert.DoesNotContain(diff.Changes, c => c.CourseId == 2);
        // A3: sorumlu farklı → sadece uyarı (değiştirilmez); A4: e-posta sistemde yok → uyarı, başkan atar
        Assert.DoesNotContain(diff.Changes, c => c.CourseId == 3);
        Assert.Contains(diff.Warnings, w => w.StartsWith("A3") && w.Contains("dersin sorumlusu farklı"));
        Assert.Contains(diff.Warnings, w => w.StartsWith("A4") && w.Contains("bulunamadı") && w.Contains("Eğitmenleri Düzenle"));
        // Yeni dersler: eşleşen atanır, Bologna'da öğretim elemanı yoksa / eşleşmezse başkan atar
        Assert.Equal(7, diff.Changes.Single(c => c.Key == "new:N1").InstructorUserId);
        Assert.Null(diff.Changes.Single(c => c.Key == "new:N2").InstructorUserId);
        Assert.Contains(diff.Warnings, w => w.StartsWith("N2") && w.Contains(BolognaImportService.NoInstructorNote));
        Assert.Null(diff.Changes.Single(c => c.Key == "new:N3").InstructorUserId);
        Assert.Contains(diff.Warnings, w => w.StartsWith("N3") && w.Contains("aornek@selcuk.edu.tr"));

        // Kullanıcı listesi verilmezse (eski çağrı) öğretim elemanı hiç karşılaştırılmaz
        var plain = BolognaImportService.Compare([Local(1, "A1")], [Remote("A1", stranger)]);
        Assert.Empty(plain.Changes);
        Assert.Empty(plain.Warnings);
    }

    [Fact]
    public async Task Import_sets_kind_assigns_matched_instructor_and_keeps_update_check()
    {
        var first = await Service().CompareAsync(null, First, _headId, UserRole.BolumBaskani);
        Assert.Equal((0, 3), (first.NewCourses.Count(), first.ChangedCourses.Count()));   // sayılar Görev 24 ile aynı
        var dataScience = first.ChangedCourses.Single(c => c.CourseId == _dataScienceId);
        Assert.Contains(dataScience.Fields, f => f.Field == "Tür" && f.Old is null && f.New == "Seçmeli");
        Assert.Contains(dataScience.Fields, f => f.Field == BolognaImportService.InstructorField && f.New!.Contains("YILMAZ ACAR"));
        Assert.DoesNotContain(first.ChangedCourses.Single(c => c.CourseId == _cloudId).Fields, f => f.Field == BolognaImportService.InstructorField);
        Assert.Contains(first.Warnings, w => w.StartsWith("3301778") && w.Contains("Prof. Dr. Fatih BAŞÇİFTÇİ") && w.Contains("dersin sorumlusu farklı"));

        // Onaysız hiçbir şey değişmez
        Assert.Empty(await ResponsibleAsync(_dataScienceId));
        Assert.Null((await _db.Courses.AsNoTracking().SingleAsync(c => c.Id == _dataScienceId)).Kind);

        var result = await ApplyAllAsync(First);
        Assert.True(result.Ok, result.Message);
        Assert.Equal([_acarId], await ResponsibleAsync(_dataScienceId));
        Assert.Equal([_inanId], await ResponsibleAsync(_bigDataId));                       // yerel sorumlu değişmedi
        Assert.All(await _db.Courses.AsNoTracking().ToListAsync(), c => Assert.Equal(CourseKind.Secmeli, c.Kind));
        Assert.Single(result.InstructorsAssigned);
        var audit = await _db.AuditLogs.AsNoTracking().SingleAsync(a => a.Action == AuditAction.BolognaImported);
        Assert.Contains("Sorumlu öğretim elemanı atandı: 3301753 → Dr. Öğr. Üyesi Züleyha YILMAZ ACAR", audit.Description);

        // Güncelleme kontrolü aynı: yeni ders (Derin Öğrenme) eşleşen öğretim elemanıyla, tür Seçmeli
        var updated = await Service().CompareAsync(null, Updated, _headId, UserRole.BolumBaskani);
        var deep = updated.NewCourses.Single();
        Assert.Equal(("3301785", _cinarId), (deep.CourseCode, deep.InstructorUserId!.Value));
        Assert.Equal(2, updated.ChangedCourses.Count());
        Assert.DoesNotContain(updated.ChangedCourses.SelectMany(c => c.Fields), f => f.Field is "Tür" or BolognaImportService.InstructorField);
        await ApplyAllAsync(Updated);
        var created = await _db.Courses.AsNoTracking().SingleAsync(c => c.Code == "3301785");
        Assert.Equal(CourseKind.Secmeli, created.Kind);
        Assert.Equal([_cinarId], await ResponsibleAsync(created.Id));
    }
}
