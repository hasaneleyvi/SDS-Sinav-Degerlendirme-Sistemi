using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 24-A: Bologna deneme sağlayıcı + karşılaştırma + onaylı uygulama. Veri: SampleFiles/Bologna (bologna-2026-guz.json,
/// bologna-2026-guz-guncel.json). Aktif dönem BM dersleri demo ile aynı (Bulut Bilişim'in ÖÇ'leri elle girilmiş).
/// </summary>
public sealed class BolognaImportTests : IDisposable
{
    private const string First = "bologna-2026-guz.json";
    private const string Updated = "bologna-2026-guz-guncel.json";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly int _headId, _otherHeadId, _instructorId, _adminId;
    private readonly int _cloudId, _dataScienceId, _bigDataId, _bmId, _eemId, _termId;

    public BolognaImportTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var bm = TestDepartments.New();
        var eem = TestDepartments.New("Elektrik-Elektronik Mühendisliği", "EEM", bm.Faculty);
        var head = new User { Email = "h@test", FullName = "Başkan", EmployeeNumber = "1", Role = UserRole.BolumBaskani, PasswordHash = "x", Department = bm };
        var otherHead = new User { Email = "o@test", FullName = "EEM Başkanı", EmployeeNumber = "2", Role = UserRole.BolumBaskani, PasswordHash = "x", Department = eem };
        var instructor = new User { Email = "i@test", FullName = "Hoca", EmployeeNumber = "3", Role = UserRole.OgretimUyesi, PasswordHash = "x", Department = bm };
        var admin = new User { Email = "a@test", FullName = "Dekan", EmployeeNumber = "4", Role = UserRole.Admin, PasswordHash = "x" };
        Course NewCourse(string code, string name, Department d, User? owner)
        {
            var c = new Course { Code = code, Name = name, AcademicTerm = term, EducationType = EducationType.Normal, ClassLevel = 4, Department = d };
            if (owner is not null)
                c.CourseInstructors.Add(new CourseInstructor { Course = c, User = owner });
            return c;
        }
        var cloud = NewCourse("3301767", "Bulut Bilişim", bm, instructor);
        var dataScience = NewCourse("3301753", "Veri Bilimi", bm, instructor);
        var bigData = NewCourse("3301778", "Büyük Veri Analitiği", bm, head);
        var circuits = NewCourse("3302101", "Devre Analizi", eem, null);
        _db.AddRange(term, head, otherHead, instructor, admin, cloud, dataScience, bigData, circuits);
        _db.SaveChanges();
        TestDepartments.MakeHead(_db, bm, head);
        TestDepartments.MakeHead(_db, eem, otherHead);
        // Bulut Bilişim: ÖÇ'ler demo ile aynı metinle ELLE girilmiş
        for (var i = 0; i < DemoPastTermSeeder.OutcomeTexts.Length; i++)
            _db.LearningOutcomes.Add(new LearningOutcome { CourseId = cloud.Id, OrderNo = i + 1, Code = $"ÖÇ{i + 1}", Text = DemoPastTermSeeder.OutcomeTexts[i] });
        _db.SaveChanges();

        (_headId, _otherHeadId, _instructorId, _adminId) = (head.Id, otherHead.Id, instructor.Id, admin.Id);
        (_cloudId, _dataScienceId, _bigDataId, _bmId, _eemId, _termId) = (cloud.Id, dataScience.Id, bigData.Id, bm.Id, eem.Id, term.Id);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static string Dir => TestSamples.BolognaDir;

    private BolognaImportService Service() => new(_db, new DemoBolognaService(Dir), new AuditService(_db));

    private Task<BolognaComparison> CompareAsync(string source, int? userId = null, UserRole role = UserRole.BolumBaskani, int? departmentId = null) =>
        Service().CompareAsync(departmentId, source, userId ?? _headId, role);

    private async Task<BolognaApplyResult> ApplyAllAsync(string source)
    {
        var comparison = await CompareAsync(source);
        var result = await Service().ApplyAsync(source, comparison.Changes.Select(c => c.Key).ToList(), _headId, UserRole.BolumBaskani);
        _db.ChangeTracker.Clear();
        return result;
    }

    private async Task<string> SnapshotAsync()
    {
        _db.ChangeTracker.Clear();
        var courses = await _db.Courses.AsNoTracking().OrderBy(c => c.Id)
            .Select(c => $"{c.Id}|{c.Code}|{c.Name}|{c.CurriculumSemester}|{c.Credit}|{c.Ects}").ToListAsync();
        var outcomes = await _db.LearningOutcomes.AsNoTracking().OrderBy(o => o.Id)
            .Select(o => $"{o.Id}|{o.CourseId}|{o.Code}|{o.Text}|{o.Source}").ToListAsync();
        return string.Join("\n", courses.Concat(outcomes)) + $"\naudit:{await _db.AuditLogs.CountAsync()}";
    }

    // ---------- Sağlayıcı ----------

    [Fact]
    public async Task Demo_provider_lists_both_files_default_first_and_filters_by_department()
    {
        var provider = new DemoBolognaService(Dir);
        Assert.Equal([First, Updated], provider.GetSources().Select(s => s.Key));

        var bm = await provider.GetDepartmentCoursesAsync("BM", Updated);
        Assert.Equal(["3301767", "3301753", "3301778", "3301785"], bm.Courses.Select(c => c.Code));
        var cloud = bm.Courses[0];
        Assert.Equal((7, 3, 4), (cloud.Semester!.Value, cloud.Credit!.Value, cloud.Ects!.Value));
        Assert.Equal(["ÖÇ1", "ÖÇ2", "ÖÇ3", "ÖÇ4"], cloud.Outcomes.Select(o => o.Code));

        // Bilinmeyen anahtar (örn. yol denemesi) → varsayılan dosya
        var fallback = await provider.GetDepartmentCoursesAsync("eem", "..\\appsettings.json");
        Assert.Equal(["3302101"], fallback.Courses.Select(c => c.Code));
        Assert.Contains(First, fallback.SourceName);
    }

    [Fact]
    public async Task Missing_directory_gives_source_error()
    {
        var service = new BolognaImportService(_db, new DemoBolognaService(Path.Combine(Dir, "yok")), new AuditService(_db));
        var result = await service.CompareAsync(null, null, _headId, UserRole.BolumBaskani);
        Assert.Equal(BolognaStatus.SourceError, result.Status);
        Assert.NotNull(result.Message);
    }

    // ---------- Karşılaştırma ----------

    [Fact]
    public async Task First_file_compare_finds_course_fields_new_outcomes_and_links_manual_outcomes()
    {
        var before = await SnapshotAsync();
        var c = await CompareAsync(First);

        Assert.True(c.Ok);
        Assert.True(c.CanApply);
        Assert.Equal("Bilgisayar Mühendisliği", c.DepartmentName);
        Assert.Empty(c.NewCourses);
        // Üç dersin de yarıyıl/kredi/AKTS'si boştan doluya
        Assert.Equal(3, c.ChangedCourses.Count());
        var cloud = c.ChangedCourses.Single(x => x.CourseId == _cloudId);
        Assert.Equal(["Yarıyıl", "Kredi", "AKTS", "Tür"], cloud.Fields.Select(f => f.Field));   // Görev 43-D: tür de Bologna'dan
        Assert.All(cloud.Fields, f => Assert.Null(f.Old));
        // Bulut Bilişim: metin aynı, kaynak Manuel → 3 "bağlanacak"; Veri Bilimi 4, Büyük Veri 3 eklenecek
        Assert.Equal(3, c.OutcomeChanges.Count(x => x.Kind == BolognaChangeKind.OutcomeLinked && x.CourseId == _cloudId));
        Assert.Equal(4, c.OutcomeChanges.Count(x => x.Kind == BolognaChangeKind.OutcomeAdded && x.CourseId == _dataScienceId));
        Assert.Equal(3, c.OutcomeChanges.Count(x => x.Kind == BolognaChangeKind.OutcomeAdded && x.CourseId == _bigDataId));
        Assert.Equal(0, c.UnchangedCourses);
        // Getirme hiçbir şey kaydetmez
        Assert.Equal(before, await SnapshotAsync());
    }

    [Fact]
    public async Task Updated_file_compare_finds_new_changed_and_unchanged()
    {
        Assert.True((await ApplyAllAsync(First)).Ok);
        var before = await SnapshotAsync();

        var c = await CompareAsync(Updated);

        var newCourse = Assert.Single(c.NewCourses);
        Assert.Equal("3301785", newCourse.CourseCode);
        Assert.Equal("Derin Öğrenme", newCourse.CourseName);
        Assert.Equal(3, newCourse.NewCourse!.Outcomes.Count);

        var changed = c.ChangedCourses.ToDictionary(x => x.CourseId!.Value);
        Assert.Equal([_dataScienceId, _bigDataId], changed.Keys.Order());
        var ects = Assert.Single(changed[_dataScienceId].Fields);
        Assert.Equal(("AKTS", "4", "5"), (ects.Field, ects.Old, ects.New));
        var name = Assert.Single(changed[_bigDataId].Fields);
        Assert.Equal(("Ad", "Büyük Veri Analitiği", "Büyük Veri Analitiği ve Uygulamaları"), (name.Field, name.Old, name.New));

        var outcomeChanges = c.OutcomeChanges.ToList();
        Assert.Equal(2, outcomeChanges.Count);
        var text = outcomeChanges.Single(x => x.Kind == BolognaChangeKind.OutcomeTextChanged);
        Assert.Equal(("ÖÇ3", _cloudId), (text.OutcomeCode, text.CourseId!.Value));
        Assert.Equal(DemoPastTermSeeder.OutcomeTexts[2], text.OldText);
        Assert.Equal("Bulut üzerinde ölçeklenebilir, güvenli ve maliyet etkin bir uygulama mimarisi tasarlar.", text.NewText);
        var added = outcomeChanges.Single(x => x.Kind == BolognaChangeKind.OutcomeAdded);
        Assert.Equal(("ÖÇ4", _cloudId), (added.OutcomeCode, added.CourseId!.Value));

        // Değişmeyen: ders yok (üçünde de değişiklik var); ÖÇ: Bulut 2 + Veri Bilimi 4 + Büyük Veri 3
        Assert.Equal(0, c.UnchangedCourses);
        Assert.Equal(9, c.UnchangedOutcomes);
        Assert.Equal(before, await SnapshotAsync());
    }

    [Fact]
    public void Pure_compare_ignores_whitespace_detects_removed_and_counts_unchanged()
    {
        var local = new List<LocalBolognaCourse>
        {
            new(1, "X1", "Ders", EducationType.Normal, 3, 3, 5,
            [
                new(10, "ÖÇ1", "Bir  metin ", OutcomeSource.Bologna),
                new(11, "ÖÇ2", "Silinecek", OutcomeSource.Bologna)
            ]),
            new(2, "Y2", "Bologna'da yok", EducationType.Normal, null, null, null, [])
        };
        var remote = new List<BolognaCourse> { new("X1", "Ders", 3, 3, 5, [new("öç1", "Bir metin")]) };

        var diff = BolognaImportService.Compare(local, remote);

        var removed = Assert.Single(diff.Changes);
        Assert.Equal((BolognaChangeKind.OutcomeRemoved, "ÖÇ2", 11), (removed.Kind, removed.OutcomeCode!, removed.OutcomeId!.Value));
        Assert.Equal(1, diff.UnchangedOutcomes);
        Assert.Equal(["Y2 Bologna'da yok"], diff.NotInBologna);
        Assert.Equal(4, BolognaImportService.ClassLevelOf(7));
        Assert.Equal(1, BolognaImportService.ClassLevelOf(null));
    }

    [Fact]
    public void Code_in_another_department_is_not_offered_as_new_course()
    {
        var diff = BolognaImportService.Compare([], [new BolognaCourse("Z9", "Ders", 1, 2, 3, [])], new HashSet<string> { "Z9" });
        Assert.Empty(diff.Changes);
        Assert.Single(diff.Warnings);
    }

    // ---------- Uygulama ----------

    [Fact]
    public async Task Only_selected_changes_are_applied()
    {
        await ApplyAllAsync(First);
        var c = await CompareAsync(Updated);
        var onlyAdd = c.OutcomeChanges.Single(x => x.Kind == BolognaChangeKind.OutcomeAdded).Key;

        var result = await Service().ApplyAsync(Updated, [onlyAdd], _headId, UserRole.BolumBaskani);
        _db.ChangeTracker.Clear();

        Assert.True(result.Ok);
        Assert.Equal(1, result.OutcomesAdded);
        Assert.Equal(0, result.CoursesCreated + result.CoursesUpdated + result.OutcomesChanged + result.OutcomesRemoved);
        var cloudOutcomes = await _db.LearningOutcomes.Where(o => o.CourseId == _cloudId).OrderBy(o => o.OrderNo).ToListAsync();
        Assert.Equal(["ÖÇ1", "ÖÇ2", "ÖÇ3", "ÖÇ4"], cloudOutcomes.Select(o => o.Code));
        Assert.Equal(DemoPastTermSeeder.OutcomeTexts[2], cloudOutcomes[2].Text);                 // seçilmeyen metin değişikliği uygulanmadı
        Assert.Equal(4, (await _db.Courses.FindAsync(_dataScienceId))!.Ects);                     // AKTS değişmedi
        Assert.Equal("Büyük Veri Analitiği", (await _db.Courses.FindAsync(_bigDataId))!.Name);   // ad değişmedi
        Assert.False(await _db.Courses.AnyAsync(x => x.Code == "3301785"));                        // yeni ders oluşmadı

        // Kalanlar hâlâ karşılaştırmada
        var again = await CompareAsync(Updated);
        Assert.Single(again.NewCourses);
        Assert.Single(again.OutcomeChanges);
    }

    [Fact]
    public async Task Applying_first_file_fills_course_fields_and_marks_outcomes_bologna()
    {
        var result = await ApplyAllAsync(First);

        Assert.True(result.Ok);
        Assert.Equal((0, 3, 7, 3), (result.CoursesCreated, result.CoursesUpdated, result.OutcomesAdded, result.OutcomesLinked));
        var cloud = await _db.Courses.FindAsync(_cloudId);
        Assert.Equal((7, 3, 4), (cloud!.CurriculumSemester!.Value, cloud.Credit!.Value, cloud.Ects!.Value));
        Assert.All(await _db.LearningOutcomes.ToListAsync(), o => Assert.Equal(OutcomeSource.Bologna, o.Source));
        // Tekrar getirince fark kalmaz
        var again = await CompareAsync(First);
        Assert.Empty(again.Changes);
        Assert.Equal(3, again.UnchangedCourses);
        Assert.Equal(10, again.UnchangedOutcomes);
    }

    [Fact]
    public async Task New_course_is_created_without_instructor_in_active_term_and_department()
    {
        await ApplyAllAsync(First);
        var key = (await CompareAsync(Updated)).NewCourses.Single().Key;

        Assert.True((await Service().ApplyAsync(Updated, [key], _headId, UserRole.BolumBaskani)).Ok);
        _db.ChangeTracker.Clear();

        var course = await _db.Courses.Include(x => x.CourseInstructors).SingleAsync(x => x.Code == "3301785");
        Assert.Empty(course.CourseInstructors);
        Assert.Equal((_termId, _bmId, 4, EducationType.Normal), (course.AcademicTermId, course.DepartmentId, course.ClassLevel, course.EducationType));
        Assert.Equal((7, 3, 5), (course.CurriculumSemester!.Value, course.Credit!.Value, course.Ects!.Value));
        var outcomes = await _db.LearningOutcomes.Where(o => o.CourseId == course.Id).OrderBy(o => o.OrderNo).ToListAsync();
        Assert.Equal(["ÖÇ1", "ÖÇ2", "ÖÇ3"], outcomes.Select(o => o.Code));
        Assert.All(outcomes, o => Assert.Equal(OutcomeSource.Bologna, o.Source));

        // Ders sayfası üst bilgisi: başkan kendi bölümünde görür
        var info = await new CourseService(_db).GetCatalogInfoAsync(course.Id, _headId, UserRole.BolumBaskani);
        Assert.Equal((7, 3, 5, "Bologna"), (info!.Semester!.Value, info.Credit!.Value, info.Ects!.Value, info.OutcomeSourceLabel));
    }

    [Fact]
    public async Task Course_catalog_label_shows_manual_and_mixed_sources()
    {
        var courses = new CourseService(_db);
        Assert.Equal("Manuel", (await courses.GetCatalogInfoAsync(_cloudId, _instructorId, UserRole.OgretimUyesi))!.OutcomeSourceLabel);
        Assert.Null((await courses.GetCatalogInfoAsync(_dataScienceId, _instructorId, UserRole.OgretimUyesi))!.OutcomeSourceLabel);
        Assert.False((await courses.GetCatalogInfoAsync(_dataScienceId, _instructorId, UserRole.OgretimUyesi))!.HasCatalog);

        var link = (await CompareAsync(First)).OutcomeChanges.First(x => x.Kind == BolognaChangeKind.OutcomeLinked).Key;
        await Service().ApplyAsync(First, [link], _headId, UserRole.BolumBaskani);
        _db.ChangeTracker.Clear();
        Assert.Equal("Bologna + Manuel", (await courses.GetCatalogInfoAsync(_cloudId, _instructorId, UserRole.OgretimUyesi))!.OutcomeSourceLabel);
        // Başka bölümün başkanı göremez
        Assert.Null(await courses.GetCatalogInfoAsync(_cloudId, _otherHeadId, UserRole.BolumBaskani));
    }

    [Fact]
    public async Task Apply_writes_audit_log_with_counts_and_user()
    {
        await ApplyAllAsync(First);

        var log = await _db.AuditLogs.SingleAsync(l => l.Action == AuditAction.BolognaImported);
        Assert.Equal(_headId, log.UserId);
        Assert.Equal("Başkan", log.UserName);
        Assert.Equal(_bmId, log.DepartmentId);
        Assert.Contains("3 ders bilgisi güncellendi", log.Description);
        Assert.Contains("7 eklendi", log.Description);
        Assert.Contains("3 Bologna'ya bağlandı", log.Description);
        Assert.Contains(First, log.Description);
        Assert.Equal("Bologna aktarımı", AuditLabels.ActionName(AuditAction.BolognaImported));
    }

    [Fact]
    public async Task Nothing_selected_or_stale_selection_changes_nothing()
    {
        var before = await SnapshotAsync();
        Assert.Equal(BolognaStatus.NothingSelected, (await Service().ApplyAsync(First, [], _headId, UserRole.BolumBaskani)).Status);

        // Ekranda karşılaştırma alındı, sonra veri değişti (ÖÇ elle düzenlendi) → seçilen satır artık yok
        var keys = (await CompareAsync(First)).Changes.Select(c => c.Key).ToList();
        var outcome = await _db.LearningOutcomes.FirstAsync(o => o.CourseId == _cloudId && o.Code == "ÖÇ1");
        outcome.Source = OutcomeSource.Bologna;
        await _db.SaveChangesAsync();
        before = await SnapshotAsync();

        var result = await Service().ApplyAsync(First, keys, _headId, UserRole.BolumBaskani);
        Assert.Equal(BolognaStatus.Stale, result.Status);
        Assert.Equal(before, await SnapshotAsync());
    }

    // ---------- Yetki ----------

    [Fact]
    public async Task Instructor_cannot_view_or_apply()
    {
        Assert.Equal(BolognaStatus.Forbidden, (await CompareAsync(First, _instructorId, UserRole.OgretimUyesi)).Status);
        var keys = (await CompareAsync(First)).Changes.Select(c => c.Key).ToList();
        var before = await SnapshotAsync();
        Assert.Equal(BolognaStatus.Forbidden, (await Service().ApplyAsync(First, keys, _instructorId, UserRole.OgretimUyesi)).Status);
        Assert.Equal(before, await SnapshotAsync());
    }

    [Fact]
    public async Task Dean_cannot_view_or_apply()
    {
        // Görev 37 (Madde 8): Bologna Aktarımı Dekanlık'tan kaldırıldı (önce her bölümü görüntülüyor, uygulayamıyordu)
        var c = await CompareAsync(First, _adminId, UserRole.Admin, _bmId);
        Assert.Equal(BolognaStatus.Forbidden, c.Status);
        Assert.Equal(BolognaStatus.Forbidden, (await CompareAsync(First, _adminId, UserRole.Admin, _eemId)).Status);
        var keys = (await CompareAsync(First)).Changes.Select(x => x.Key).ToList();

        var before = await SnapshotAsync();
        var result = await Service().ApplyAsync(First, keys, _adminId, UserRole.Admin);
        Assert.Equal(BolognaStatus.Forbidden, result.Status);
        Assert.Equal(before, await SnapshotAsync());
    }

    [Fact]
    public async Task Head_of_another_department_cannot_apply_to_this_department()
    {
        var bmKeys = (await CompareAsync(First)).Changes.Select(c => c.Key).ToList();
        // EEM başkanı her zaman kendi bölümünü görür (departmentId yok sayılır)
        var own = await CompareAsync(First, _otherHeadId, UserRole.BolumBaskani, _bmId);
        Assert.Equal("Elektrik-Elektronik Mühendisliği", own.DepartmentName);
        Assert.DoesNotContain(own.Changes, c => c.CourseCode.StartsWith("33017"));

        var before = await SnapshotAsync();
        var result = await Service().ApplyAsync(First, bmKeys, _otherHeadId, UserRole.BolumBaskani);
        Assert.Equal(BolognaStatus.Stale, result.Status);   // BM satırları EEM karşılaştırmasında yok → hiçbir şey uygulanmaz
        Assert.Equal(before, await SnapshotAsync());
    }

    [Fact]
    public async Task Former_head_loses_access_immediately()
    {
        var department = await _db.Departments.FindAsync(_bmId);
        department!.HeadUserId = null;
        await _db.SaveChangesAsync();

        Assert.Equal(BolognaStatus.Forbidden, (await CompareAsync(First)).Status);
    }

    [Fact]
    public async Task No_active_term_is_reported()
    {
        await _db.AcademicTerms.ExecuteUpdateAsync(s => s.SetProperty(t => t.IsActive, false));
        Assert.Equal(BolognaStatus.NoActiveTerm, (await CompareAsync(First)).Status);
    }
}
