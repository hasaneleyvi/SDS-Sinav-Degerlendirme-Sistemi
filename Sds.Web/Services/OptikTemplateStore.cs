using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>Şablon düzenlemesinin sonucu.</summary>
public enum OptikTemplateChange
{
    /// <summary>Okuma ayarları aynı (sadece ad değişmiş olabilir).</summary>
    None,
    /// <summary>Sürüm kullanılmamış (veya sadece açık dönemdeki taslak sınavlarda) → yerinde güncellendi.</summary>
    Edited,
    /// <summary>Sürüm tamamlanmış sınavda / kapalı dönemde kullanılmış → eski sürüm emekli, Version+1 açıldı.</summary>
    NewVersion
}

public record OptikTemplateChangeResult(OptikTemplateChange Change, OptikFormSetting Current, int MovedDraftCount);

/// <summary>
/// Optik şablon SÜRÜMLEME KURALI — TEK yer (Görev 25-C; Yönerge §6 "optik şablonlar sürümlenir; arşivdeki dönemler yeni ayarlardan
/// etkilenmez", Kabul kriteri 7). ÖÇ sürümlemesiyle (OutcomeStore) aynı yaklaşım:
/// <list type="bullet">
/// <item>Bir sürüm TAMAMLANMIŞ bir sınavda veya KAPALI dönemdeki bir sınavda kullanılmışsa DEĞİŞTİRİLMEZ: emekli edilir (RetiredAt)
/// ve aynı şablona Version+1 yeni kayıt açılır. Bu sınavlar eski sürümde kalır.</item>
/// <item>Açık dönemdeki TASLAK sınavlar yeni sürüme taşınır (ÖÇ'de taslak bağlantıların taşınması gibi).</item>
/// <item>Sürüm hiç kilitli sınavda kullanılmamışsa yerinde güncellenir (gereksiz sürüm açılmaz).</item>
/// <item>Şablon ve sürüm kayıtları silinmez; şablon pasif yapılır.</item>
/// </list>
/// Ham optik dosyası SAKLANMAZ (sadece standart karakterlere çevrilmiş cevaplar); bu yüzden dosyası yüklenmiş bir sınav (taslak dahil)
/// yeni sürümle yeniden okunamaz: sürümü kilitler ve eski sürümde kalır (etiket = verinin okunduğu sürüm, Görev 25-E). Yeni sürümle
/// okumak için dosya yeniden yüklenir. Yetki kontrolü çağırandadır.
/// </summary>
public static class OptikTemplateStore
{
    public const string StandardName = "Standart Form";
    public const string AlternativeName = "Alternatif Form";

    /// <summary>Sürümü değiştirilemez yapan sınav: tamamlanmış veya kapalı dönemde.</summary>
    public static readonly Expression<Func<Exam, bool>> LocksVersion =
        e => e.Status == ExamStatus.Tamamlandi || !e.Course.AcademicTerm.IsActive;

    /// <summary>Ekranda: "Standart Form (Sürüm 2)". Şablonu olmayan eski kayıt: "Optik ayarı (Sürüm 1)".</summary>
    public static string Label(string? templateName, int version) =>
        $"{(string.IsNullOrWhiteSpace(templateName) ? "Optik ayarı" : templateName)} (Sürüm {version})";

    /// <summary>"Alternatif Form" düzeni (0 tabanlı): Ad Soyad 1–30, Öğrenci No 31–39, F 40, Kitapçık 45, Cevaplar 46–70.</summary>
    public static OptikFormSetting AlternativeLayout() => new()
    {
        NameStart = 0, NameLength = 30,
        StudentNoStart = 30, StudentNoLength = 9,
        ExamTypeStart = 39,
        AnswersStart = 44, AnswersLength = 26, BookletInFirstChar = true,
        BlankChars = OptikMarks.DefaultBlankChars, DoubleMarkChar = OptikMarks.DefaultDoubleChar
    };

    public const string FacultyName = "Fakülte Formu (2026)";

    /// <summary>
    /// "Fakülte Formu (2026)" düzeni = hocanın gerçek optik çıktısı (SampleFiles/Hoca/ornek_optik_cikti.txt; Görev 34). Konumlar 1 tabanlı:
    /// Öğrenci No 1–9 · Kitapçık 21 (cevaplardan ayrı) · Ad Soyad 22–42 · Cevaplar 43–67 (25 soru). F alanı YOK.
    /// 19. konumdaki alan (öğrencilerde "1", anahtar satırlarında boş) anlamı belirsiz olduğu için okunmaz.
    /// Cevap anahtarı satırları öğrenci no "000000000".
    /// </summary>
    public static OptikFormSetting FacultyLayout() => new()
    {
        StudentNoStart = 0, StudentNoLength = 9,
        NoExamTypeField = true, ExamTypeStart = 0,
        BookletStart = 20, BookletInFirstChar = false,
        NameStart = 21, NameLength = 21,
        AnswersStart = 42, AnswersLength = 25,
        KeyLineStudentNo = OptikFormSetting.DefaultKeyLineStudentNo,
        BlankChars = OptikMarks.DefaultBlankChars, DoubleMarkChar = OptikMarks.DefaultDoubleChar
    };

    /// <summary>
    /// Açılış (SeedData, EnsureSeedAsync'ten sonra): "Fakülte Formu (2026)" yoksa oluşturulur ve VARSAYILAN yapılır (Görev 34).
    /// Aynı adda veya aynı okuma ayarlarında bir şablon zaten varsa hiçbir şey yapılmaz (Dekanlık sonradan varsayılanı değiştirdiyse korunur).
    /// Standart Form ve Alternatif Form olduğu gibi kalır. Kaydeder.
    /// </summary>
    public static async Task EnsureFacultyFormAsync(AppDbContext db, int? facultyId = null)
    {
        // Görev 36: her fakültenin kendi şablonları (fakülte verilmezse ilk fakülte; hiç fakülte yoksa fakültesiz eski kayıtlar)
        facultyId ??= await FacultyScope.FirstFacultyIdAsync(db);
        if (await db.OptikTemplates.AnyAsync(t => t.Name == FacultyName && t.FacultyId == facultyId))
            return;
        var layout = FacultyLayout();
        var current = await db.OptikFormSettings.AsNoTracking()
            .Where(s => s.RetiredAt == null && s.OptikTemplateId != null && s.OptikTemplate!.FacultyId == facultyId).ToListAsync();
        if (current.Any(s => SameReading(s, layout)))
            return;

        var faculty = new OptikTemplate { Name = FacultyName, IsDefault = true, FacultyId = facultyId };
        layout.OptikTemplate = faculty;
        // İzlenen kayıtlar üzerinden (aynı bağlamda bayat varsayılan kalmasın); tek SaveChanges. Varsayılan fakülte içinde tektir.
        foreach (var previous in await db.OptikTemplates.Where(t => t.IsDefault && t.FacultyId == facultyId).ToListAsync())
            previous.IsDefault = false;
        db.OptikTemplates.Add(faculty);
        db.OptikFormSettings.Add(layout);
        await db.SaveChangesAsync();
    }

    /// <summary>"Standart Form" düzeni = SampleFiles/optik-ornek.txt (ve Görev 25 öncesi varsayılan ayar).</summary>
    public static OptikFormSetting StandardLayout() => OptikSettingsService.ToEntity(OptikSettingsService.Defaults());

    /// <summary>Şablonun yürürlükteki sürümü (yoksa null).</summary>
    public static Task<OptikFormSetting?> CurrentVersionAsync(AppDbContext db, int templateId) =>
        db.OptikFormSettings.Include(s => s.OptikTemplate)
            .Where(s => s.OptikTemplateId == templateId && s.RetiredAt == null)
            .OrderByDescending(s => s.Version)
            .FirstOrDefaultAsync();

    /// <summary>
    /// Yükleme için sürüm: şablon seçildiyse onun güncel sürümü (şablon aktif olmalı), seçilmediyse varsayılan şablonunki.
    /// Şablon tablosu boşsa (Görev 25 öncesi veritabanı / testler) ilk ayar kaydı.
    /// </summary>
    public static async Task<OptikFormSetting?> ResolveForUploadAsync(AppDbContext db, int? templateId, int? facultyId = null)
    {
        // Görev 36: facultyId verilirse sadece o fakültenin (veya fakültesiz eski) şablonları; başka fakültenin şablonu seçilemez
        var templates = InFaculty(db.OptikTemplates.AsNoTracking(), facultyId);
        if (templateId is int id)
        {
            var template = await templates.FirstOrDefaultAsync(t => t.Id == id && t.IsActive);
            return template is null ? null : await CurrentVersionAsync(db, id);
        }
        var fallback = await templates.Where(t => t.IsDefault && t.IsActive).OrderByDescending(t => t.FacultyId).FirstOrDefaultAsync();
        if (fallback is not null)
            return await CurrentVersionAsync(db, fallback.Id);
        return await db.OptikFormSettings.Include(s => s.OptikTemplate).OrderBy(s => s.Id).FirstOrDefaultAsync();
    }

    /// <summary>
    /// Görev 36: fakültenin şablonları. facultyId verilirse o fakültenin ve fakültesiz eski şablonlar; null ise hepsi (eski çağrılar).
    /// </summary>
    public static IQueryable<OptikTemplate> InFaculty(IQueryable<OptikTemplate> templates, int? facultyId) =>
        facultyId is int f ? templates.Where(t => t.FacultyId == f || t.FacultyId == null) : templates;

    /// <summary>
    /// Fakültenin şablonu yoksa "Standart Form"u (varsayılan) oluşturur ve şablonsuz eski ayar kayıtlarını ona bağlar
    /// (eski kayıt yoksa varsayılan düzenle sürüm 1). Kaydeder. facultyId verilmezse ilk fakülte (hiç yoksa fakültesiz).
    /// </summary>
    public static async Task<OptikTemplate> EnsureDefaultAsync(AppDbContext db, int? facultyId = null)
    {
        facultyId ??= await FacultyScope.FirstFacultyIdAsync(db);
        var existing = await db.OptikTemplates.FirstOrDefaultAsync(t => t.IsDefault && t.FacultyId == facultyId)
            ?? await db.OptikTemplates.Where(t => t.FacultyId == facultyId).OrderBy(t => t.Id).FirstOrDefaultAsync();
        if (existing is not null)
            return existing;

        var standard = new OptikTemplate { Name = StandardName, IsDefault = true, FacultyId = facultyId };
        db.OptikTemplates.Add(standard);
        var orphans = await db.OptikFormSettings.Where(s => s.OptikTemplateId == null).OrderBy(s => s.Id).ToListAsync();
        if (orphans.Count == 0)
        {
            var first = StandardLayout();
            first.OptikTemplate = standard;
            db.OptikFormSettings.Add(first);
        }
        // Birden çok eski kayıt varsa sonuncusu yürürlükte, öncekiler emekli
        for (var i = 0; i < orphans.Count; i++)
        {
            orphans[i].OptikTemplate = standard;
            orphans[i].Version = i + 1;
            if (i < orphans.Count - 1)
                orphans[i].RetiredAt ??= DateTime.UtcNow;
        }
        await db.SaveChangesAsync();
        return standard;
    }

    /// <summary>
    /// Açılış (SeedData): şablon tablosu boşsa "Standart Form" (varsayılan; eski ayar kaydı) + "Alternatif Form" oluşturulur ve
    /// optik dosyası yüklenmiş ama sürümü kayıtlı olmayan eski sınavlar Standart Form'un güncel sürümüne bağlanır.
    /// Şablon varsa hiçbir şey yapmaz (Dekanlığın değişiklikleri korunur).
    /// </summary>
    public static async Task EnsureSeedAsync(AppDbContext db, int? facultyId = null)
    {
        facultyId ??= await FacultyScope.FirstFacultyIdAsync(db);
        if (await db.OptikTemplates.AnyAsync(t => t.FacultyId == facultyId))
            return;

        var standard = await EnsureDefaultAsync(db, facultyId);
        var alternative = new OptikTemplate { Name = AlternativeName, FacultyId = facultyId };
        var layout = AlternativeLayout();
        layout.OptikTemplate = alternative;
        db.OptikTemplates.Add(alternative);
        db.OptikFormSettings.Add(layout);
        await db.SaveChangesAsync();

        var current = await CurrentVersionAsync(db, standard.Id);
        await db.Exams
            .Where(e => e.OptikFormSettingId == null && db.OptikRecords.Any(r => r.ExamId == e.Id))
            .Where(e => facultyId == null || e.Course.Department.FacultyId == facultyId)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.OptikFormSettingId, current!.Id));
    }

    /// <summary>
    /// Açılış (SeedData, Görev 36): her fakülte için <see cref="EnsureSeedAsync"/> + <see cref="EnsureFacultyFormAsync"/> — şablonu olmayan
    /// fakülte (ör. Rektörlüğün yeni eklediği fakülte) hazır şablonlarla (Fakülte Formu varsayılan, Standart, Alternatif) başlar.
    /// Şablonu olan fakülteye dokunulmaz.
    /// </summary>
    public static async Task EnsureAllFacultiesAsync(AppDbContext db)
    {
        var faculties = await db.Faculties.AsNoTracking().OrderBy(f => f.Id).Select(f => (int?)f.Id).ToListAsync();
        foreach (var facultyId in faculties.DefaultIfEmpty(null))
        {
            await EnsureSeedAsync(db, facultyId);
            await EnsureFacultyFormAsync(db, facultyId);
        }
    }

    /// <summary>Okuma ayarları aynı mı (konumlar + işaret karakterleri; ad hariç)?</summary>
    public static bool SameReading(OptikFormSetting a, OptikFormSetting b) =>
        a.StudentNoStart == b.StudentNoStart && a.StudentNoLength == b.StudentNoLength &&
        a.ExamTypeStart == b.ExamTypeStart && a.NameStart == b.NameStart && a.NameLength == b.NameLength &&
        a.AnswersStart == b.AnswersStart && a.AnswersLength == b.AnswersLength && a.BookletInFirstChar == b.BookletInFirstChar &&
        a.BlankChars == b.BlankChars && a.DoubleMarkChar == b.DoubleMarkChar &&
        a.BookletStart == b.BookletStart && a.NoExamTypeField == b.NoExamTypeField && a.KeyLineStudentNo == b.KeyLineStudentNo;

    /// <summary>
    /// Sürüm kuralını uygular (yukarıdaki liste) ve kaydeder. current izlenen (tracked) yürürlükteki sürüm olmalıdır.
    /// </summary>
    public static async Task<OptikTemplateChangeResult> ChangeAsync(AppDbContext db, OptikFormSetting current, OptikFormSetting values)
    {
        if (!current.IsCurrent)
            throw new InvalidOperationException("Emekli edilmiş optik şablon sürümü değiştirilemez.");
        if (SameReading(current, values))
            return new OptikTemplateChangeResult(OptikTemplateChange.None, current, 0);

        // Ham dosya saklanmadığı için dosyası yüklenmiş sınav (taslak dahil) sürümü kilitler (Görev 25-E)
        var locked = await db.Exams.Where(e => e.OptikFormSettingId == current.Id)
            .AnyAsync(e => e.Status == ExamStatus.Tamamlandi || !e.Course.AcademicTerm.IsActive || db.OptikRecords.Any(r => r.ExamId == e.Id));
        if (!locked)
        {
            CopyReading(values, current);
            await db.SaveChangesAsync();
            return new OptikTemplateChangeResult(OptikTemplateChange.Edited, current, 0);
        }

        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        var now = DateTime.UtcNow;
        current.RetiredAt = now;
        var next = new OptikFormSetting
        {
            OptikTemplateId = current.OptikTemplateId,
            Version = current.Version + 1,
            CreatedAt = now
        };
        CopyReading(values, next);
        db.OptikFormSettings.Add(next);
        await db.SaveChangesAsync();

        // Sadece dosyası HİÇ yüklenmemiş açık dönem taslakları yeni sürüme geçer. Dosyası yüklenmiş sınav (taslak dahil) eski sürümde
        // kalır: ham dosya saklanmadığından yeniden okunamaz; etiket ile verinin okunduğu sürüm hep aynı olmalı.
        // Yeni sürümle okumak için dosyalar sihirbazda yeniden yüklenir (yükleme güncel sürümü yazar).
        var moved = await db.Exams
            .Where(e => e.OptikFormSettingId == current.Id && e.Status != ExamStatus.Tamamlandi && e.Course.AcademicTerm.IsActive
                && !db.OptikRecords.Any(r => r.ExamId == e.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.OptikFormSettingId, next.Id));
        if (tx is not null)
            await tx.CommitAsync();
        return new OptikTemplateChangeResult(OptikTemplateChange.NewVersion, next, moved);
    }

    private static void CopyReading(OptikFormSetting from, OptikFormSetting to)
    {
        to.StudentNoStart = from.StudentNoStart;
        to.StudentNoLength = from.StudentNoLength;
        to.ExamTypeStart = from.ExamTypeStart;
        to.NameStart = from.NameStart;
        to.NameLength = from.NameLength;
        to.AnswersStart = from.AnswersStart;
        to.AnswersLength = from.AnswersLength;
        to.BookletInFirstChar = from.BookletInFirstChar;
        to.BlankChars = from.BlankChars;
        to.DoubleMarkChar = from.DoubleMarkChar;
        to.BookletStart = from.BookletStart;
        to.NoExamTypeField = from.NoExamTypeField;
        to.KeyLineStudentNo = from.KeyLineStudentNo;
    }
}
