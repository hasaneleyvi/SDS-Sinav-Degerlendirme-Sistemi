using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public enum BolognaChangeKind
{
    /// <summary>Bologna'da var, bölümün aktif döneminde yok → ders (öğretim elemanı olmadan) ve ÖÇ'leri oluşturulur.</summary>
    NewCourse,
    /// <summary>Ders bilgisi farklı (ad, yarıyıl, kredi, AKTS).</summary>
    CourseChanged,
    OutcomeAdded,
    OutcomeRemoved,
    OutcomeTextChanged,
    /// <summary>Metin aynı ama çıktı elle girilmiş: kaynağı "Bologna" olarak işaretlenir (metin/sürüm değişmez).</summary>
    OutcomeLinked
}

public record BolognaFieldChange(string Field, string? Old, string? New);

/// <summary>
/// Karşılaştırmanın bir satırı (ekranda bir onay kutusu). Key satırı tanımlar; uygulamada sunucu karşılaştırmayı yeniden yapar
/// ve SADECE seçilen anahtarları uygular.
/// </summary>
public record BolognaChange(
    string Key, BolognaChangeKind Kind, string CourseCode, string CourseName, int? CourseId,
    IReadOnlyList<BolognaFieldChange> Fields, string? OutcomeCode = null, string? OldText = null, string? NewText = null,
    BolognaCourse? NewCourse = null, int? OutcomeId = null)
{
    public string KindName => Kind switch
    {
        BolognaChangeKind.NewCourse => "Yeni ders",
        BolognaChangeKind.CourseChanged => "Değişen ders",
        BolognaChangeKind.OutcomeAdded => "Eklenen",
        BolognaChangeKind.OutcomeRemoved => "Çıkarılan",
        BolognaChangeKind.OutcomeTextChanged => "Metni değişen",
        _ => "Bologna'ya bağlanacak (metin aynı)"
    };

    public bool IsOutcome => Kind is BolognaChangeKind.OutcomeAdded or BolognaChangeKind.OutcomeRemoved
        or BolognaChangeKind.OutcomeTextChanged or BolognaChangeKind.OutcomeLinked;
}

/// <summary>Karşılaştırma için yerel ders (aktif dönem, bölüm) ve güncel ÖÇ'leri.</summary>
public record LocalBolognaCourse(int Id, string Code, string Name, EducationType EducationType,
    int? Semester, int? Credit, int? Ects, IReadOnlyList<LocalBolognaOutcome> Outcomes);

public record LocalBolognaOutcome(int Id, string Code, string Text, OutcomeSource Source);

/// <summary>Saf karşılaştırma sonucu.</summary>
public record BolognaDiff(List<BolognaChange> Changes, int UnchangedCourses, int UnchangedOutcomes,
    List<string> NotInBologna, List<string> Warnings);

public enum BolognaStatus { Ok, Forbidden, NoActiveTerm, SourceError, NothingSelected, Stale, NotFound }

public class BolognaComparison
{
    public BolognaStatus Status { get; init; }
    public bool Ok => Status == BolognaStatus.Ok;
    public string? Message { get; init; }
    public int DepartmentId { get; init; }
    public string DepartmentName { get; init; } = string.Empty;
    public string TermName { get; init; } = string.Empty;
    public string SourceName { get; init; } = string.Empty;
    public List<BolognaChange> Changes { get; init; } = [];
    public int UnchangedCourses { get; init; }
    public int UnchangedOutcomes { get; init; }
    /// <summary>Aktif dönemde olup Bologna listesinde olmayan dersler (dokunulmaz, sadece bilgi).</summary>
    public List<string> NotInBologna { get; init; } = [];
    public List<string> Warnings { get; init; } = [];
    /// <summary>Uygulama sadece bölüm başkanına açık (Dekanlık görüntüler).</summary>
    public bool CanApply { get; init; }

    public IEnumerable<BolognaChange> NewCourses => Changes.Where(c => c.Kind == BolognaChangeKind.NewCourse);
    public IEnumerable<BolognaChange> ChangedCourses => Changes.Where(c => c.Kind == BolognaChangeKind.CourseChanged);
    public IEnumerable<BolognaChange> OutcomeChanges => Changes.Where(c => c.IsOutcome);
}

public class BolognaApplyResult
{
    public BolognaStatus Status { get; init; }
    public bool Ok => Status == BolognaStatus.Ok;
    public string? Message { get; init; }
    public int CoursesCreated { get; init; }
    public int CoursesUpdated { get; init; }
    public int OutcomesAdded { get; init; }
    public int OutcomesChanged { get; init; }
    public int OutcomesRemoved { get; init; }
    public int OutcomesLinked { get; init; }
    /// <summary>Kullanıcıya bildirilecek notlar (örn. taslak sınavdan kaldırılan ÖÇ bağlantıları).</summary>
    public List<string> Notes { get; init; } = [];
    public int OutcomeTotal => OutcomesAdded + OutcomesChanged + OutcomesRemoved + OutcomesLinked;
}

/// <summary>
/// "Bologna'dan Dersleri Getir" (Yönerge Bölüm 2): bölümün aktif dönem dersleri Bologna ile karşılaştırılır; HİÇBİR ŞEY otomatik
/// kaydedilmez. Bölüm başkanı seçtiği değişiklikleri onaylayınca uygulanır (seçilmeyen uygulanmaz) ve işlem kaydına yazılır.
/// Yetki (sunucuda): uygulama SADECE bölüm başkanı, kendi bölümü, aktif dönem. Dekanlık her bölümü görüntüler, uygulayamaz.
/// ÖÇ yazma işlemleri tek yerden: <see cref="OutcomeStore"/> (sürümleme kuralları orada).
/// </summary>
public class BolognaImportService(AppDbContext db, IBolognaService bologna, IAuditService audit)
{
    // Görev 37 (Madde 8): Bologna aktarımı Dekanlık'tan kaldırıldı; görme de uygulama da sadece bölüm başkanı (kendi bölümü).
    public static bool CanView(UserRole role) => role == UserRole.BolumBaskani;
    public static bool CanApply(UserRole role) => role == UserRole.BolumBaskani;

    // ---------- Saf karşılaştırma (veritabanı yok; testlerde doğrudan kullanılır) ----------

    /// <summary>
    /// Yerel dersler ↔ Bologna. Ders kodla, ÖÇ ders içinde KODLA (ÖÇ1 ↔ ÖÇ1) eşleşir; metinde boşluk farkı yok sayılır.
    /// otherDepartmentCodes: aktif dönemde başka bölümde kayıtlı kodlar (yeni ders olarak önerilmez, uyarı verilir).
    /// </summary>
    public static BolognaDiff Compare(IReadOnlyList<LocalBolognaCourse> local, IReadOnlyList<BolognaCourse> remote,
        IReadOnlySet<string>? otherDepartmentCodes = null)
    {
        var changes = new List<BolognaChange>();
        var warnings = new List<string>();
        int unchangedCourses = 0, unchangedOutcomes = 0;
        var remoteCodes = new HashSet<string>(StringComparer.Ordinal);

        foreach (var course in remote)
        {
            if (!remoteCodes.Add(course.Code))
            {
                warnings.Add($"{course.Code}: Bologna listesinde iki kez geçiyor; ilk kayıt kullanıldı.");
                continue;
            }
            var matches = local.Where(l => l.Code == course.Code).ToList();
            if (matches.Count == 0)
            {
                if (otherDepartmentCodes?.Contains(course.Code) == true)
                {
                    warnings.Add($"{course.Code} {course.Name}: bu kodla başka bir bölümde ders var; aktarılmadı.");
                    continue;
                }
                changes.Add(new BolognaChange($"new:{course.Code}", BolognaChangeKind.NewCourse, course.Code, course.Name, null,
                    CourseFields(null, course), NewCourse: course));
                continue;
            }

            foreach (var mine in matches)
            {
                var name = matches.Count > 1 && mine.EducationType == EducationType.IkinciOgretim ? $"{mine.Name} (İÖ)" : mine.Name;
                var courseChanged = false;
                var fields = CourseFields(mine, course);
                if (fields.Count > 0)
                {
                    courseChanged = true;
                    changes.Add(new BolognaChange($"course:{mine.Id}", BolognaChangeKind.CourseChanged, mine.Code, name, mine.Id, fields));
                }

                var localByCode = mine.Outcomes.GroupBy(o => OutcomeCodes.Key(o.Code)).ToDictionary(g => g.Key, g => g.First());
                var seen = new HashSet<string>();
                foreach (var outcome in course.Outcomes)
                {
                    var key = OutcomeCodes.Key(outcome.Code);
                    if (!seen.Add(key))
                        continue;
                    if (!localByCode.TryGetValue(key, out var existing))
                    {
                        courseChanged = true;
                        changes.Add(new BolognaChange($"oc-add:{mine.Id}:{key}", BolognaChangeKind.OutcomeAdded, mine.Code, name, mine.Id, [],
                            outcome.Code, null, outcome.Text));
                    }
                    else if (!OutcomeCodes.SameText(existing.Text, outcome.Text))
                    {
                        courseChanged = true;
                        changes.Add(new BolognaChange($"oc-text:{existing.Id}", BolognaChangeKind.OutcomeTextChanged, mine.Code, name, mine.Id, [],
                            existing.Code, existing.Text, outcome.Text, OutcomeId: existing.Id));
                    }
                    else if (existing.Source != OutcomeSource.Bologna)
                    {
                        courseChanged = true;
                        changes.Add(new BolognaChange($"oc-link:{existing.Id}", BolognaChangeKind.OutcomeLinked, mine.Code, name, mine.Id, [],
                            existing.Code, existing.Text, outcome.Text, OutcomeId: existing.Id));
                    }
                    else
                        unchangedOutcomes++;
                }
                foreach (var (key, existing) in localByCode.Where(kv => !seen.Contains(kv.Key)))
                {
                    courseChanged = true;
                    changes.Add(new BolognaChange($"oc-remove:{existing.Id}", BolognaChangeKind.OutcomeRemoved, mine.Code, name, mine.Id, [],
                        existing.Code, existing.Text, null, OutcomeId: existing.Id));
                }
                if (!courseChanged)
                    unchangedCourses++;
            }
        }

        var notInBologna = local.Where(l => !remoteCodes.Contains(l.Code)).Select(l => $"{l.Code} {l.Name}").Distinct().ToList();
        return new BolognaDiff(changes, unchangedCourses, unchangedOutcomes, notInBologna, warnings);
    }

    private static List<BolognaFieldChange> CourseFields(LocalBolognaCourse? mine, BolognaCourse remote)
    {
        var fields = new List<BolognaFieldChange>();
        void Check(string field, string? old, string? @new)
        {
            if (@new is not null && old != @new)
                fields.Add(new BolognaFieldChange(field, old, @new));
        }
        Check("Ad", mine?.Name, remote.Name);
        Check("Yarıyıl", mine?.Semester?.ToString(), remote.Semester?.ToString());
        Check("Kredi", mine?.Credit?.ToString(), remote.Credit?.ToString());
        Check("AKTS", mine?.Ects?.ToString(), remote.Ects?.ToString());
        return fields;
    }

    /// <summary>Yeni dersin sınıfı yarıyıldan: 1–2 → 1. sınıf, 7–8 → 4. sınıf (yarıyıl yoksa 1).</summary>
    public static int ClassLevelOf(int? semester) => semester is int s and > 0 ? Math.Clamp((s + 1) / 2, 1, 6) : 1;

    // ---------- Veritabanı ----------

    private sealed record Scope(BolognaStatus Status, int DepartmentId = 0, string DepartmentName = "", string DepartmentCode = "",
        int TermId = 0, string TermName = "");

    // Başkan: sadece kendi bölümü (veritabanından). Dekanlık: seçilen bölüm. Diğer roller: yok. Hepsi aktif dönem.
    private async Task<Scope> ResolveScopeAsync(int? departmentId, int userId, UserRole role)
    {
        int? target = role switch
        {
            UserRole.BolumBaskani => await DepartmentScope.HeadedDepartmentAsync(db, userId, role),
            UserRole.Admin => departmentId,
            _ => null
        };
        if (target is null)
            return new Scope(role == UserRole.Admin ? BolognaStatus.NotFound : BolognaStatus.Forbidden);
        var department = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == target);
        if (department is null)
            return new Scope(BolognaStatus.NotFound);
        // Görev 36: Dekanlık sadece kendi fakültesinin bölümlerini görüntüler (Rektörlük hiç göremez: yukarıda Forbidden)
        if (role == UserRole.Admin && !(await FacultyScope.DeanAsync(db, userId, role)).Includes(department.FacultyId))
            return new Scope(BolognaStatus.Forbidden);
        var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(t => t.IsActive);
        if (term is null)
            return new Scope(BolognaStatus.NoActiveTerm);
        return new Scope(BolognaStatus.Ok, department.Id, department.Name, department.Code, term.Id, TermLabels.Format(term.Year, term.Semester));
    }

    private async Task<List<LocalBolognaCourse>> LoadLocalAsync(int departmentId, int termId)
    {
        var courses = await db.Courses.AsNoTracking()
            .Where(c => c.DepartmentId == departmentId && c.AcademicTermId == termId)
            .OrderBy(c => c.Code).ThenBy(c => c.EducationType)
            .ToListAsync();
        var ids = courses.Select(c => c.Id).ToList();
        var outcomes = (await OutcomeStore.Current(db.LearningOutcomes.AsNoTracking())
                .Where(o => ids.Contains(o.CourseId))
                .OrderBy(o => o.OrderNo).ThenBy(o => o.Id)
                .ToListAsync())
            .ToLookup(o => o.CourseId);
        return courses.Select(c => new LocalBolognaCourse(c.Id, c.Code, c.Name, c.EducationType, c.CurriculumSemester, c.Credit, c.Ects,
            outcomes[c.Id].Select(o => new LocalBolognaOutcome(o.Id, o.Code, o.Text, o.Source)).ToList())).ToList();
    }

    private async Task<(BolognaDiff? Diff, string SourceName, string? Error)> DiffAsync(Scope scope, string? sourceKey)
    {
        BolognaCatalog catalog;
        try
        {
            catalog = await bologna.GetDepartmentCoursesAsync(scope.DepartmentCode, sourceKey);
        }
        catch (BolognaException ex)
        {
            return (null, string.Empty, ex.Message);
        }
        var local = await LoadLocalAsync(scope.DepartmentId, scope.TermId);
        var otherCodes = (await db.Courses.AsNoTracking()
                .Where(c => c.AcademicTermId == scope.TermId && c.DepartmentId != scope.DepartmentId)
                .Select(c => c.Code).ToListAsync())
            .ToHashSet();
        return (Compare(local, catalog.Courses, otherCodes), catalog.SourceName, null);
    }

    /// <summary>Karşılaştırma (salt okunur; hiçbir şey kaydedilmez). departmentId sadece Dekanlık için kullanılır.</summary>
    public async Task<BolognaComparison> CompareAsync(int? departmentId, string? sourceKey, int userId, UserRole role)
    {
        if (!CanView(role))
            return new BolognaComparison { Status = BolognaStatus.Forbidden };
        var scope = await ResolveScopeAsync(departmentId, userId, role);
        if (scope.Status != BolognaStatus.Ok)
            return new BolognaComparison { Status = scope.Status, Message = StatusMessage(scope.Status) };

        var (diff, sourceName, error) = await DiffAsync(scope, sourceKey);
        if (diff is null)
            return new BolognaComparison { Status = BolognaStatus.SourceError, Message = error };
        return new BolognaComparison
        {
            Status = BolognaStatus.Ok,
            DepartmentId = scope.DepartmentId,
            DepartmentName = scope.DepartmentName,
            TermName = scope.TermName,
            SourceName = sourceName,
            Changes = diff.Changes,
            UnchangedCourses = diff.UnchangedCourses,
            UnchangedOutcomes = diff.UnchangedOutcomes,
            NotInBologna = diff.NotInBologna,
            Warnings = diff.Warnings,
            CanApply = CanApply(role)
        };
    }

    /// <summary>
    /// Seçilen değişiklikleri uygular. Karşılaştırma sunucuda YENİDEN yapılır; seçilen bir satır artık yoksa (veri arada
    /// değişti) hiçbir şey uygulanmaz (Stale). Tümü tek işlemde (hepsi ya da hiçbiri) + işlem kaydı.
    /// </summary>
    public async Task<BolognaApplyResult> ApplyAsync(string? sourceKey, IReadOnlyCollection<string> selectedKeys, int userId, UserRole role)
    {
        if (!CanApply(role))
            return new BolognaApplyResult { Status = BolognaStatus.Forbidden, Message = StatusMessage(BolognaStatus.Forbidden) };
        var scope = await ResolveScopeAsync(null, userId, role);
        if (scope.Status != BolognaStatus.Ok)
            return new BolognaApplyResult { Status = scope.Status, Message = StatusMessage(scope.Status) };
        var selected = selectedKeys.ToHashSet(StringComparer.Ordinal);
        if (selected.Count == 0)
            return new BolognaApplyResult { Status = BolognaStatus.NothingSelected, Message = StatusMessage(BolognaStatus.NothingSelected) };

        var (diff, sourceName, error) = await DiffAsync(scope, sourceKey);
        if (diff is null)
            return new BolognaApplyResult { Status = BolognaStatus.SourceError, Message = error };
        var byKey = diff.Changes.ToDictionary(c => c.Key);
        if (selected.Any(k => !byKey.ContainsKey(k)))
            return new BolognaApplyResult { Status = BolognaStatus.Stale, Message = StatusMessage(BolognaStatus.Stale) };

        var chosen = diff.Changes.Where(c => selected.Contains(c.Key)).ToList();
        var notes = new List<string>();
        int created = 0, updated = 0, added = 0, changed = 0, removed = 0, linked = 0;
        var touched = new SortedSet<string>(StringComparer.Ordinal);

        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var change in chosen)
        {
            touched.Add(change.CourseCode);
            switch (change.Kind)
            {
                case BolognaChangeKind.NewCourse:
                {
                    var source = change.NewCourse!;
                    var course = new Course
                    {
                        Code = source.Code, Name = source.Name, AcademicTermId = scope.TermId, DepartmentId = scope.DepartmentId,
                        EducationType = EducationType.Normal, ClassLevel = ClassLevelOf(source.Semester),
                        CurriculumSemester = source.Semester, Credit = source.Credit, Ects = source.Ects
                    };
                    db.Courses.Add(course);   // öğretim elemanı yok: başkan sonra atar
                    await db.SaveChangesAsync();
                    var order = 0;
                    foreach (var outcome in source.Outcomes.DistinctBy(o => OutcomeCodes.Key(o.Code)))
                        OutcomeStore.Add(db, course.Id, outcome.Code, outcome.Text, ++order, OutcomeSource.Bologna);
                    created++;
                    added += order;
                    break;
                }
                case BolognaChangeKind.CourseChanged:
                {
                    var course = await db.Courses.FirstAsync(c => c.Id == change.CourseId);
                    foreach (var field in change.Fields)
                    {
                        switch (field.Field)
                        {
                            case "Ad": course.Name = field.New!; break;
                            case "Yarıyıl": course.CurriculumSemester = int.Parse(field.New!); break;
                            case "Kredi": course.Credit = int.Parse(field.New!); break;
                            case "AKTS": course.Ects = int.Parse(field.New!); break;
                        }
                    }
                    updated++;
                    break;
                }
                case BolognaChangeKind.OutcomeAdded:
                {
                    var remoteCourse = await RemoteOrderAsync(change);
                    OutcomeStore.Add(db, change.CourseId!.Value, change.OutcomeCode!, change.NewText!, remoteCourse, OutcomeSource.Bologna);
                    added++;
                    break;
                }
                case BolognaChangeKind.OutcomeTextChanged:
                {
                    var outcome = await db.LearningOutcomes.FirstAsync(o => o.Id == change.OutcomeId);
                    var (_, moved) = await OutcomeStore.ChangeTextAsync(db, outcome, change.NewText!, OutcomeSource.Bologna);
                    notes.AddRange(moved);
                    changed++;
                    break;
                }
                case BolognaChangeKind.OutcomeRemoved:
                {
                    var outcome = await db.LearningOutcomes.FirstAsync(o => o.Id == change.OutcomeId);
                    notes.AddRange(await OutcomeStore.RemoveAsync(db, outcome));
                    removed++;
                    break;
                }
                case BolognaChangeKind.OutcomeLinked:
                {
                    var outcome = await db.LearningOutcomes.FirstAsync(o => o.Id == change.OutcomeId);
                    outcome.Source = OutcomeSource.Bologna;
                    linked++;
                    break;
                }
            }
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();

        var result = new BolognaApplyResult
        {
            Status = BolognaStatus.Ok,
            CoursesCreated = created, CoursesUpdated = updated,
            OutcomesAdded = added, OutcomesChanged = changed, OutcomesRemoved = removed, OutcomesLinked = linked,
            Notes = notes
        };
        var description = $"Bologna aktarımı uygulandı ({sourceName}; {scope.TermName}, {scope.DepartmentName}): " +
            $"{created} yeni ders, {updated} ders bilgisi güncellendi; ÖÇ: {added} eklendi, {changed} metni değişti, {removed} çıkarıldı, " +
            $"{linked} Bologna'ya bağlandı. Dersler: {string.Join(", ", touched)}.";
        if (notes.Count > 0)
            description += " " + string.Join(" ", notes);
        if (description.Length > AuditService.MaxDescriptionLength)
            description = description[..(AuditService.MaxDescriptionLength - 1)] + "…";
        await audit.LogAsync(AuditAction.BolognaImported, userId, description, AuditTargets.Department, scope.DepartmentId, scope.DepartmentId);
        return result;

        // Eklenen ÖÇ'nün sırası: dersin mevcut en büyük sırasından sonra
        async Task<int> RemoteOrderAsync(BolognaChange change) =>
            (await db.LearningOutcomes.Where(o => o.CourseId == change.CourseId).MaxAsync(o => (int?)o.OrderNo) ?? 0) + 1;
    }

    public static string StatusMessage(BolognaStatus status) => status switch
    {
        BolognaStatus.Forbidden => "Bologna aktarımını sadece bölüm başkanı kendi bölümü için uygulayabilir.",
        BolognaStatus.NoActiveTerm => "Aktif dönem yok; önce Dekanlık bir dönemi aktif yapmalı.",
        BolognaStatus.NotFound => "Bölüm bulunamadı.",
        BolognaStatus.NothingSelected => "Uygulanacak değişiklik seçilmedi.",
        BolognaStatus.Stale => "Karşılaştırma güncel değil (veriler arada değişti). Lütfen tekrar \"Bologna'dan Dersleri Getir\" deyin; hiçbir değişiklik uygulanmadı.",
        _ => string.Empty
    };
}
