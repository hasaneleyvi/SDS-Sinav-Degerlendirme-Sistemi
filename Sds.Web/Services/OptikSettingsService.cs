using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Optik şablonları (Görev 25-B/C): listeleme, oluşturma, düzenleme (sürüm kuralı: OptikTemplateStore), pasif/varsayılan yapma,
/// doğrulama ve önizleme. Görüntüleme ve önizleme: Dekanlık ve bölüm başkanı. Değiştirme: sadece Dekanlık (Admin).
/// Yetki her işlemde sunucuda kontrol edilir. Her değişiklik işlem kaydına yazılır.
/// </summary>
public class OptikSettingsService(AppDbContext db, IOptikParser optikParser, IHostEnvironment environment, IAuditService? audit = null) : IOptikSettingsService
{
    // İşlem kaydı (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    public const int MaxColumn = 1000;
    public const int MaxNameLength = 100;
    public const int PreviewRowCount = 8;
    /// <summary>Görev 34: hocanın gerçek optik çıktısı (Fakülte Formu). Faz 4: önizlemenin varsayılan örneği.</summary>
    public const string FacultySampleFileName = "Hoca/ornek_optik_cikti.txt";
    /// <summary>Faz 4 (Not 25): demo veritabanının kaynağı olan 40 öğrencilik dosya (Fakülte Formu düzeni).</summary>
    public const string DemoSampleFileName = "Demo-Veri/optik-ornek.txt";
    /// <summary>Görev 25-A: çift / geçersiz işaret örneği (Fakülte Formu düzeni).</summary>
    public const string DoubleMarkSampleFileName = "Ozel-Durumlar/optik-cift-isaret-ornek.txt";
    public const string SampleFileName = FacultySampleFileName;

    /// <summary>Önizlemede seçilebilen örnek dosyalar (SampleFiles; hepsi Fakülte Formu düzeninde).</summary>
    public static readonly string[] SampleFileNames = [FacultySampleFileName, DemoSampleFileName, DoubleMarkSampleFileName];

    private record Field(string Name, int Start, int Length)
    {
        public long End => (long)Start + Length - 1;
    }

    /// <summary>Ayarları görme ve önizleme. Görev 37 (Madde 9): sadece Dekanlık (bölüm başkanından kaldırıldı; sihirbaz şablon
    /// listesini <see cref="ActiveTemplatesAsync"/> ile ayrıca alır).</summary>
    public static bool CanView(UserRole role) => role == UserRole.Admin;

    /// <summary>Ayarları değiştirme: sadece Dekanlık.</summary>
    public static bool CanManage(UserRole role) => role == UserRole.Admin;

    /// <summary>
    /// Görev 36: şablonların fakültesi. Dekanlık → atandığı fakülte (<see cref="FacultyScope.DeanAsync"/>); bölüm başkanı → bölümünün
    /// fakültesi. actorUserId verilmeyen eski çağrılar: tek fakülte uyumluluğu (Dekanlık) / tüm şablonlar (başkan). Yetki yoksa Allowed = false.
    /// </summary>
    private async Task<(bool Allowed, int? FacultyId)> FacultyOfActorAsync(UserRole role, int? actorUserId)
    {
        if (!CanView(role))
            return (false, null);
        if (role == UserRole.Admin)
        {
            var scope = await FacultyScope.DeanAsync(db, actorUserId, role);
            return (scope.Allowed, scope.FacultyId);
        }
        if (actorUserId is null)
            return (true, null);
        var facultyId = await FacultyScope.OfUserAsync(db, actorUserId, role);
        return (facultyId is not null, facultyId);
    }

    /// <summary>Şablon işlemi yapanın kapsamında mı (değiştirme işlemleri)? Başka fakültenin şablonu → false.</summary>
    private async Task<(OptikTemplate? Template, OptikSettingsResult? Error, int? FacultyId)> FindManagedAsync(int templateId, UserRole role, int? actorUserId)
    {
        if (!CanManage(role))
            return (null, new OptikSettingsResult { Status = OptikSettingsStatus.Forbidden }, null);
        var (allowed, facultyId) = await FacultyOfActorAsync(role, actorUserId);
        if (!allowed)
            return (null, new OptikSettingsResult { Status = OptikSettingsStatus.Forbidden }, null);
        var template = await db.OptikTemplates.FirstOrDefaultAsync(t => t.Id == templateId);
        if (template is null)
            return (null, Invalid(["Optik şablon bulunamadı."]), facultyId);
        if (facultyId is not null && template.FacultyId is not null && template.FacultyId != facultyId)
            return (null, new OptikSettingsResult { Status = OptikSettingsStatus.Forbidden }, facultyId);
        return (template, null, facultyId);
    }

    public async Task<OptikSettingsForm?> GetAsync(UserRole role, int? actorUserId = null)
    {
        var (allowed, facultyId) = await FacultyOfActorAsync(role, actorUserId);
        if (!allowed)
            return null;

        var setting = await OptikTemplateStore.ResolveForUploadAsync(db, null, facultyId);
        return setting is null ? GetDefaults() : FromEntity(setting);
    }

    // Faz 4 (Not 24): varsayılan düzen = "Fakülte Formu (2026)" (hocanın gerçek çıktısı; SampleFiles/Hoca ve Demo-Veri dosyaları)
    public OptikSettingsForm GetDefaults() => Defaults();

    public static OptikSettingsForm Defaults()
    {
        var form = FromEntity(OptikTemplateStore.FacultyLayout());
        form.Name = OptikTemplateStore.FacultyName;
        return form;
    }

    public async Task<OptikSettingsResult> SaveAsync(OptikSettingsForm form, UserRole role, int? actorUserId = null)
    {
        if (!CanManage(role))
            return new OptikSettingsResult { Status = OptikSettingsStatus.Forbidden };
        var (allowed, facultyId) = await FacultyOfActorAsync(role, actorUserId);
        if (!allowed)
            return new OptikSettingsResult { Status = OptikSettingsStatus.Forbidden };
        var template = await OptikTemplateStore.EnsureDefaultAsync(db, facultyId);
        return await UpdateAsync(template.Id, form, role, actorUserId);
    }

    public async Task<List<OptikTemplateRow>?> ListAsync(UserRole role, int? actorUserId = null)
    {
        var (allowed, facultyId) = await FacultyOfActorAsync(role, actorUserId);
        if (!allowed)
            return null;
        if (!await OptikTemplateStore.InFaculty(db.OptikTemplates, facultyId).AnyAsync())
            await OptikTemplateStore.EnsureDefaultAsync(db, facultyId);

        var templates = await OptikTemplateStore.InFaculty(db.OptikTemplates.AsNoTracking(), facultyId)
            .OrderByDescending(t => t.IsDefault).ThenBy(t => t.Name).ToListAsync();
        var versions = await db.OptikFormSettings.AsNoTracking().Where(s => s.OptikTemplateId != null).ToListAsync();
        // Kullanan sınav sayısı: şablonun herhangi bir sürümüyle okunmuş sınavlar
        var examCounts = await db.Exams.AsNoTracking()
            .Where(e => e.OptikFormSetting != null && e.OptikFormSetting.OptikTemplateId != null)
            .GroupBy(e => e.OptikFormSetting!.OptikTemplateId!.Value)
            .Select(g => new { TemplateId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TemplateId, x => x.Count);

        var rows = new List<OptikTemplateRow>();
        foreach (var t in templates)
        {
            var own = versions.Where(v => v.OptikTemplateId == t.Id).ToList();
            var current = own.Where(v => v.IsCurrent).OrderByDescending(v => v.Version).FirstOrDefault()
                ?? own.OrderByDescending(v => v.Version).FirstOrDefault();
            if (current is null)
                continue;
            var form = FromEntity(current);
            form.Name = t.Name;
            rows.Add(new OptikTemplateRow(t.Id, t.Name, t.IsDefault, t.IsActive, current.Version, own.Count,
                examCounts.GetValueOrDefault(t.Id), form));
        }
        return rows;
    }

    public async Task<OptikSettingsResult> CreateAsync(OptikSettingsForm form, UserRole role, int? actorUserId = null, string? copiedFrom = null)
    {
        if (!CanManage(role))
            return new OptikSettingsResult { Status = OptikSettingsStatus.Forbidden };
        var (allowed, facultyId) = await FacultyOfActorAsync(role, actorUserId);
        if (!allowed)
            return new OptikSettingsResult { Status = OptikSettingsStatus.Forbidden };
        // Görev 36: yeni şablon Dekanlığın fakültesine eklenir (tek fakülte uyumluluğunda ilk fakülte)
        facultyId ??= await FacultyScope.FirstFacultyIdAsync(db);
        var name = (form.Name ?? string.Empty).Trim();
        var errors = await ValidateNameAsync(name, null, facultyId);
        errors.AddRange(Validate(form));
        if (errors.Count > 0)
            return Invalid(errors);

        var template = new OptikTemplate { Name = name, FacultyId = facultyId };
        // Fakültenin ilk şablonu ise varsayılan olur
        template.IsDefault = !await db.OptikTemplates.AnyAsync(t => t.FacultyId == facultyId);
        var version = ToEntity(form);
        version.OptikTemplate = template;
        db.OptikTemplates.Add(template);
        db.OptikFormSettings.Add(version);
        await db.SaveChangesAsync();

        await _audit.LogAsync(AuditAction.OptikTemplateCreated, actorUserId,
            $"Optik şablon oluşturuldu: {OptikTemplateStore.Label(name, 1)}{(copiedFrom is null ? "" : $" ({copiedFrom} şablonundan kopyalandı)")}; {Describe(version)}.",
            AuditTargets.OptikTemplate, template.Id);
        return new OptikSettingsResult { Status = OptikSettingsStatus.Ok, TemplateId = template.Id, Version = 1, Change = OptikTemplateChange.Edited };
    }

    public async Task<OptikSettingsResult> UpdateAsync(int templateId, OptikSettingsForm form, UserRole role, int? actorUserId = null)
    {
        var (template, error, _) = await FindManagedAsync(templateId, role, actorUserId);
        if (template is null)
            return error!;

        var name = (form.Name ?? string.Empty).Trim();
        var errors = await ValidateNameAsync(name, templateId, template.FacultyId);
        errors.AddRange(Validate(form));
        if (errors.Count > 0)
            return Invalid(errors);

        var current = await OptikTemplateStore.CurrentVersionAsync(db, templateId);
        var values = ToEntity(form);
        if (current is null)
        {
            // Sürümü olmayan şablon (olmamalı): sürüm 1 açılır
            values.OptikTemplateId = templateId;
            db.OptikFormSettings.Add(values);
            await db.SaveChangesAsync();
            current = values;
        }

        var oldName = template.Name;
        var oldDescription = Describe(current);
        var result = await OptikTemplateStore.ChangeAsync(db, current, values);
        var renamed = oldName != name;
        if (renamed)
        {
            template.Name = name;
            await db.SaveChangesAsync();
        }

        var label = OptikTemplateStore.Label(name, result.Current.Version);
        var rename = renamed ? $" (ad: {oldName} → {name})" : string.Empty;
        switch (result.Change)
        {
            case OptikTemplateChange.NewVersion:
                await _audit.LogAsync(AuditAction.OptikTemplateVersionCreated, actorUserId,
                    $"Optik şablon yeni sürüm: {label}{rename}. Sürüm {result.Current.Version - 1} tamamlanmış sınavda / kapalı dönemde kullanıldığı için değiştirilmedi; " +
                    $"{result.MovedDraftCount} taslak sınav yeni sürüme taşındı (dosyası yüklenmiş taslaklar, ham dosya saklanmadığı için eski sürümde kaldı). Eski: {oldDescription}. Yeni: {Describe(result.Current)}.",
                    AuditTargets.OptikTemplate, templateId);
                break;
            case OptikTemplateChange.Edited:
                await _audit.LogAsync(AuditAction.OptikSettingsChanged, actorUserId,
                    $"Optik şablon düzenlendi: {label}{rename}; {Describe(result.Current)} (önce: {oldDescription}).",
                    AuditTargets.OptikTemplate, templateId);
                break;
            default:
                await _audit.LogAsync(AuditAction.OptikSettingsChanged, actorUserId,
                    $"Optik şablon kaydedildi: {label}{rename}; okuma ayarları değişmedi ({Describe(result.Current)}).",
                    AuditTargets.OptikTemplate, templateId);
                break;
        }

        return new OptikSettingsResult
        {
            Status = OptikSettingsStatus.Ok,
            TemplateId = templateId,
            Change = result.Change,
            Version = result.Current.Version,
            MovedDraftCount = result.MovedDraftCount
        };
    }

    public async Task<OptikSettingsResult> SetActiveAsync(int templateId, bool active, UserRole role, int? actorUserId = null)
    {
        var (template, error, _) = await FindManagedAsync(templateId, role, actorUserId);
        if (template is null)
            return error!;
        if (!active && template.IsDefault)
            return Invalid(["Varsayılan şablon pasif yapılamaz; önce başka bir şablonu varsayılan yapın."]);
        if (template.IsActive == active)
            return new OptikSettingsResult { Status = OptikSettingsStatus.Ok, TemplateId = templateId };

        template.IsActive = active;
        await db.SaveChangesAsync();
        await _audit.LogAsync(active ? AuditAction.OptikTemplateActivated : AuditAction.OptikTemplateDeactivated, actorUserId,
            active
                ? $"Optik şablon aktif yapıldı: {template.Name}."
                : $"Optik şablon pasif yapıldı: {template.Name} (kullanan sınavlar etkilenmez; sihirbazda seçilemez).",
            AuditTargets.OptikTemplate, templateId);
        return new OptikSettingsResult { Status = OptikSettingsStatus.Ok, TemplateId = templateId };
    }

    public async Task<OptikSettingsResult> SetDefaultAsync(int templateId, UserRole role, int? actorUserId = null)
    {
        var (template, error, _) = await FindManagedAsync(templateId, role, actorUserId);
        if (template is null)
            return error!;
        if (!template.IsActive)
            return Invalid(["Pasif şablon varsayılan yapılamaz."]);
        if (template.IsDefault)
            return new OptikSettingsResult { Status = OptikSettingsStatus.Ok, TemplateId = templateId };

        // Varsayılan fakülte içinde tektir (Görev 36)
        var previous = await db.OptikTemplates.Where(t => t.IsDefault && t.FacultyId == template.FacultyId).ToListAsync();
        foreach (var p in previous)
            p.IsDefault = false;
        template.IsDefault = true;
        await db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.OptikTemplateDefaultChanged, actorUserId,
            $"Varsayılan optik şablon: {string.Join(", ", previous.Select(p => p.Name).DefaultIfEmpty("-"))} → {template.Name}.",
            AuditTargets.OptikTemplate, templateId);
        return new OptikSettingsResult { Status = OptikSettingsStatus.Ok, TemplateId = templateId };
    }

    public async Task<List<OptikTemplateOption>> ActiveTemplatesAsync(int? courseId = null)
    {
        // Görev 36: dersin fakültesinin şablonları
        var facultyId = courseId is int c ? await FacultyScope.OfCourseAsync(db, c) : null;
        var current = await db.OptikFormSettings.AsNoTracking()
            .Where(s => s.RetiredAt == null && s.OptikTemplate != null && s.OptikTemplate.IsActive)
            .Where(s => facultyId == null || s.OptikTemplate!.FacultyId == facultyId || s.OptikTemplate!.FacultyId == null)
            .Select(s => new { s.OptikTemplateId, s.OptikTemplate!.Name, s.Version, s.OptikTemplate.IsDefault })
            .ToListAsync();
        return current
            .GroupBy(s => s.OptikTemplateId!.Value)
            .Select(g => g.OrderByDescending(s => s.Version).First())
            .OrderByDescending(s => s.IsDefault).ThenBy(s => s.Name)
            .Select(s => new OptikTemplateOption(s.OptikTemplateId!.Value, s.Name, s.Version, s.IsDefault))
            .ToList();
    }

    public OptikPreviewResult Preview(Stream optik, OptikSettingsForm form, UserRole role)
    {
        if (!CanView(role))
            return new OptikPreviewResult { Status = OptikSettingsStatus.Forbidden };

        var errors = Validate(form);
        if (errors.Count > 0)
            return new OptikPreviewResult { Status = OptikSettingsStatus.Invalid, Errors = errors };

        return BuildPreview(optikParser, optik, ToEntity(form));
    }

    /// <summary>Önizleme tablosu (yetki ve doğrulama çağıranda). Sihirbaz Adım 1 de bunu kullanır.</summary>
    public static OptikPreviewResult BuildPreview(IOptikParser parser, Stream optik, OptikFormSetting setting, int rowCount = PreviewRowCount)
    {
        var parsed = parser.Parse(optik, setting);
        var keyRows = parsed.KeyLines.Select(k =>
            new OptikPreviewRow(k.LineNumber, true, string.Empty, string.Empty, k.Booklet ?? string.Empty, k.Answers.Replace(' ', '·')));
        var recordRows = parsed.Records.Select(r =>
            new OptikPreviewRow(r.LineNumber, false, r.StudentNoRaw.Trim(), r.Name, r.Booklet ?? string.Empty,
                new string(r.Answers.Select(a => a ?? '·').ToArray())));

        return new OptikPreviewResult
        {
            Status = OptikSettingsStatus.Ok,
            Rows = keyRows.Concat(recordRows).OrderBy(r => r.LineNumber).Take(rowCount).ToList(),
            Warnings = parsed.Warnings,
            RecordCount = parsed.Records.Count,
            KeyLineCount = parsed.KeyLines.Count
        };
    }

    public OptikPreviewResult PreviewSample(OptikSettingsForm form, UserRole role, string? sampleFileName = null)
    {
        if (!CanView(role))
            return new OptikPreviewResult { Status = OptikSettingsStatus.Forbidden };

        // Sadece bilinen örnek dosyalar (yol dışarıdan verilemez)
        var name = SampleFileNames.FirstOrDefault(n => n == sampleFileName) ?? SampleFileName;
        var path = Path.Combine(environment.ContentRootPath, "SampleFiles", name);
        if (!File.Exists(path))
            return new OptikPreviewResult { Status = OptikSettingsStatus.Invalid, Errors = ["Örnek optik dosyası bulunamadı."] };

        using var stream = File.OpenRead(path);
        return Preview(stream, form, role);
    }

    private async Task<List<string>> ValidateNameAsync(string name, int? templateId, int? facultyId)
    {
        if (name.Length == 0)
            return ["Şablon adı boş olamaz."];
        if (name.Length > MaxNameLength)
            return [$"Şablon adı en fazla {MaxNameLength} karakter olabilir."];
        // Ad fakülte içinde benzersiz (Görev 36)
        var names = await db.OptikTemplates.AsNoTracking().Where(t => t.Id != templateId && t.FacultyId == facultyId).Select(t => t.Name).ToListAsync();
        return names.Any(n => string.Equals(n.Trim(), name, StringComparison.CurrentCultureIgnoreCase))
            ? [$"\"{name}\" adlı bir şablon zaten var."]
            : [];
    }

    private static OptikSettingsResult Invalid(List<string> errors) =>
        new() { Status = OptikSettingsStatus.Invalid, Errors = errors };

    /// <summary>İşlem kaydı için okunur özet (başlangıç/uzunluk 0 tabanlı, eski kayıtlarla aynı biçim).</summary>
    private static string Describe(OptikFormSetting s) =>
        $"öğrenci no {s.StudentNoStart}/{s.StudentNoLength}, ad {s.NameStart}/{s.NameLength}, cevaplar {s.AnswersStart}/{s.AnswersLength} (başlangıç/uzunluk), " +
        $"boş: {OptikMarks.DescribeBlankChars(s.BlankChars)}, çift: '{s.DoubleMarkChar}'" +
        (s.BookletStart is int b ? $", kitapçık {b} (ayrı sütun)" : string.Empty) +
        (s.NoExamTypeField ? ", F alanı yok" : string.Empty) +
        $", anahtar satırı no: {(string.IsNullOrEmpty(s.KeyLineStudentNo) ? "(boş)" : s.KeyLineStudentNo)}";

    /// <summary>
    /// Negatif/0 değer, 1000. sütunu aşan alan, çakışan alanlar ve işaret karakterleri (OptikMarks.Validate) için Türkçe hata listesi.
    /// </summary>
    public static List<string> Validate(OptikSettingsForm form)
    {
        var errors = OptikMarks.Validate(form.BlankChars, form.DoubleMarkChar);
        errors.AddRange(ValidatePositions(form));
        // Görev 34: anahtar satırı numarası öğrenci no alanına sığmalı (boş = sadece numarası boş satırlar anahtardır)
        var keyNo = (form.KeyLineStudentNo ?? string.Empty).Trim();
        if (keyNo.Length > form.StudentNoLength)
            errors.Add($"Anahtar satırı öğrenci numarası en fazla {form.StudentNoLength} karakter olabilir (öğrenci no uzunluğu).");
        return errors;
    }

    private static List<string> ValidatePositions(OptikSettingsForm form)
    {
        var errors = new List<string>();
        var fields = Fields(form);

        foreach (var field in fields)
        {
            if (field.Start < 1)
            {
                // Kitapçık sütunu hesaplanır (Cevaplar - 1); kullanıcıya düzeltmesi gereken alan söylenir
                errors.Add(field.Name == "Kitapçık" && form.SeparateBookletColumn is null
                    ? "Kitapçık: Kitapçık harfi cevaplardan hemen önceki sütunda olduğu için Cevaplar en az 2. sütundan başlamalıdır."
                    : $"{field.Name}: Başlangıç sütunu 1 veya daha büyük olmalıdır.");
            }
            if (field.Length < 1)
                errors.Add($"{field.Name}: Uzunluk 1 veya daha büyük olmalıdır.");
            else if (field.Start >= 1 && field.End > MaxColumn)
                errors.Add($"{field.Name}: Alan {MaxColumn}. sütunu geçemez.");
        }
        if (errors.Count > 0)
            return errors;

        for (var i = 0; i < fields.Count; i++)
        {
            for (var j = i + 1; j < fields.Count; j++)
            {
                var a = fields[i];
                var b = fields[j];
                if (a.Start <= b.End && b.Start <= a.End)
                {
                    var from = Math.Max(a.Start, b.Start);
                    var to = Math.Min(a.End, b.End);
                    var columns = from == to ? $"sütun {from}" : $"sütun {from}-{to}";
                    errors.Add($"{a.Name} ile {b.Name} alanları çakışıyor ({columns}).");
                }
            }
        }
        return errors;
    }

    private static List<Field> Fields(OptikSettingsForm form)
    {
        var fields = new List<Field>
        {
            new("Öğrenci No", form.StudentNoStart, form.StudentNoLength),
            new("Ad Soyad", form.NameStart, form.NameLength)
        };
        // Görev 34: F alanı olmayan şablon (Fakülte Formu)
        if (form.HasExamTypeField)
            fields.Insert(1, new Field("Sınav Türü (F)", form.ExamTypeStart, 1));
        if (form.HasBooklet)
            fields.Add(new Field("Kitapçık", form.BookletColumn, 1));
        fields.Add(new Field("Cevaplar", form.AnswersStart, form.QuestionCount));
        return fields;
    }

    /// <summary>
    /// 1 tabanlı form → 0 tabanlı tablo. Kitapçık cevaplardan hemen önceki sütundaysa cevap alanının ilk karakteri olarak saklanır
    /// (eski şablonlarla aynı); ayrı bir sütundaysa BookletStart'a yazılır (Görev 34).
    /// </summary>
    public static OptikFormSetting ToEntity(OptikSettingsForm form)
    {
        var separate = form.HasBooklet && form.SeparateBookletColumn is int column && column != form.AnswersStart - 1;
        var firstChar = form.HasBooklet && !separate;
        return new OptikFormSetting
        {
            StudentNoStart = form.StudentNoStart - 1,
            StudentNoLength = form.StudentNoLength,
            NoExamTypeField = !form.HasExamTypeField,
            ExamTypeStart = form.HasExamTypeField ? form.ExamTypeStart - 1 : 0,
            NameStart = form.NameStart - 1,
            NameLength = form.NameLength,
            AnswersStart = (firstChar ? form.BookletColumn : form.AnswersStart) - 1,
            AnswersLength = form.QuestionCount + (firstChar ? 1 : 0),
            BookletInFirstChar = firstChar,
            BookletStart = separate ? form.SeparateBookletColumn!.Value - 1 : null,
            KeyLineStudentNo = (form.KeyLineStudentNo ?? string.Empty).Trim(),
            BlankChars = OptikMarks.NormalizeBlankChars(form.BlankChars),
            DoubleMarkChar = (form.DoubleMarkChar ?? string.Empty).Trim()
        };
    }

    public static OptikSettingsForm FromEntity(OptikFormSetting setting) => new()
    {
        Name = setting.OptikTemplate?.Name ?? string.Empty,
        StudentNoStart = setting.StudentNoStart + 1,
        StudentNoLength = setting.StudentNoLength,
        HasExamTypeField = !setting.NoExamTypeField,
        ExamTypeStart = setting.NoExamTypeField ? 0 : setting.ExamTypeStart + 1,
        NameStart = setting.NameStart + 1,
        NameLength = setting.NameLength,
        HasBooklet = setting.HasBooklet,
        SeparateBookletColumn = setting.BookletStart is int b ? b + 1 : null,
        AnswersStart = setting.AnswersStart + 1 + (setting.BookletInFirstChar ? 1 : 0),
        QuestionCount = ExamFileService.AnswerLength(setting),
        KeyLineStudentNo = setting.KeyLineStudentNo ?? string.Empty,
        BlankChars = new string((setting.BlankChars ?? OptikMarks.DefaultBlankChars).Where(c => !char.IsWhiteSpace(c)).ToArray()),
        DoubleMarkChar = string.IsNullOrEmpty(setting.DoubleMarkChar) ? OptikMarks.DefaultDoubleChar : setting.DoubleMarkChar
    };
}
