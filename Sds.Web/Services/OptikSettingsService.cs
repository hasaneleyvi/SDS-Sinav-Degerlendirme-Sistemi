using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Optik form sütun ayarlarını okuma, doğrulama, önizleme ve kaydetme.
/// Görüntüleme ve önizleme: Dekanlık ve bölüm başkanı. Kaydetme: sadece Dekanlık (Admin).
/// Yetki her işlemde sunucuda kontrol edilir.
/// </summary>
public class OptikSettingsService(AppDbContext db, IOptikParser optikParser, IHostEnvironment environment, IAuditService? audit = null) : IOptikSettingsService
{
    // İşlem kaydı (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    public const int MaxColumn = 1000;
    public const int PreviewRowCount = 8;
    public const string SampleFileName = "optik-ornek.txt";

    private record Field(string Name, int Start, int Length)
    {
        public long End => (long)Start + Length - 1;
    }

    /// <summary>Ayarları görme ve önizleme.</summary>
    public static bool CanView(UserRole role) => role is UserRole.Admin or UserRole.BolumBaskani;

    /// <summary>Ayarları değiştirme: sadece Dekanlık.</summary>
    public static bool CanManage(UserRole role) => role == UserRole.Admin;

    public async Task<OptikSettingsForm?> GetAsync(UserRole role)
    {
        if (!CanView(role))
            return null;

        var setting = await db.OptikFormSettings.AsNoTracking().OrderBy(s => s.Id).FirstOrDefaultAsync();
        return setting is null ? GetDefaults() : FromEntity(setting);
    }

    // SeedData'daki varsayılan düzenle (ve SampleFiles/optik-ornek.txt ile) aynı
    public OptikSettingsForm GetDefaults() => new()
    {
        StudentNoStart = 1, StudentNoLength = 9,
        ExamTypeStart = 10,
        NameStart = 11, NameLength = 30,
        HasBooklet = true,
        AnswersStart = 42, QuestionCount = 25
    };

    public async Task<OptikSettingsResult> SaveAsync(OptikSettingsForm form, UserRole role, int? actorUserId = null)
    {
        if (!CanManage(role))
            return new OptikSettingsResult { Status = OptikSettingsStatus.Forbidden };

        var errors = Validate(form);
        if (errors.Count > 0)
            return new OptikSettingsResult { Status = OptikSettingsStatus.Invalid, Errors = errors };

        // Tek satırlık ayar tablosu: varsa güncellenir, yoksa eklenir.
        // Daha önce yüklenmiş sınavlar ayrıştırılmış haliyle saklandığı için etkilenmez.
        var values = ToEntity(form);
        var setting = await db.OptikFormSettings.OrderBy(s => s.Id).FirstOrDefaultAsync();
        if (setting is null)
        {
            db.OptikFormSettings.Add(values);
        }
        else
        {
            setting.StudentNoStart = values.StudentNoStart;
            setting.StudentNoLength = values.StudentNoLength;
            setting.ExamTypeStart = values.ExamTypeStart;
            setting.NameStart = values.NameStart;
            setting.NameLength = values.NameLength;
            setting.AnswersStart = values.AnswersStart;
            setting.AnswersLength = values.AnswersLength;
            setting.BookletInFirstChar = values.BookletInFirstChar;
            setting.BlankChars = values.BlankChars;
            setting.DoubleMarkChar = values.DoubleMarkChar;
        }
        await db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.OptikSettingsChanged, actorUserId,
            $"Optik form ayarları kaydedildi: öğrenci no {values.StudentNoStart}/{values.StudentNoLength}, ad {values.NameStart}/{values.NameLength}, cevaplar {values.AnswersStart}/{values.AnswersLength} (başlangıç/uzunluk).",
            AuditTargets.OptikSettings, setting?.Id ?? values.Id);
        return new OptikSettingsResult { Status = OptikSettingsStatus.Ok };
    }

    public OptikPreviewResult Preview(Stream optik, OptikSettingsForm form, UserRole role)
    {
        if (!CanView(role))
            return new OptikPreviewResult { Status = OptikSettingsStatus.Forbidden };

        var errors = Validate(form);
        if (errors.Count > 0)
            return new OptikPreviewResult { Status = OptikSettingsStatus.Invalid, Errors = errors };

        var parsed = optikParser.Parse(optik, ToEntity(form));
        var keyRows = parsed.KeyLines.Select(k =>
            new OptikPreviewRow(k.LineNumber, true, string.Empty, string.Empty, k.Booklet ?? string.Empty, k.Answers.Replace(' ', '·')));
        var recordRows = parsed.Records.Select(r =>
            new OptikPreviewRow(r.LineNumber, false, r.StudentNoRaw.Trim(), r.Name, r.Booklet ?? string.Empty,
                new string(r.Answers.Select(a => a ?? '·').ToArray())));

        return new OptikPreviewResult
        {
            Status = OptikSettingsStatus.Ok,
            Rows = keyRows.Concat(recordRows).OrderBy(r => r.LineNumber).Take(PreviewRowCount).ToList(),
            Warnings = parsed.Warnings,
            RecordCount = parsed.Records.Count,
            KeyLineCount = parsed.KeyLines.Count
        };
    }

    public OptikPreviewResult PreviewSample(OptikSettingsForm form, UserRole role)
    {
        if (!CanView(role))
            return new OptikPreviewResult { Status = OptikSettingsStatus.Forbidden };

        var path = Path.Combine(environment.ContentRootPath, "SampleFiles", SampleFileName);
        if (!File.Exists(path))
            return new OptikPreviewResult { Status = OptikSettingsStatus.Invalid, Errors = ["Örnek optik dosyası bulunamadı."] };

        using var stream = File.OpenRead(path);
        return Preview(stream, form, role);
    }

    /// <summary>
    /// Negatif/0 değer, 1000. sütunu aşan alan, çakışan alanlar ve işaret karakterleri (OptikMarks.Validate) için Türkçe hata listesi.
    /// </summary>
    public static List<string> Validate(OptikSettingsForm form)
    {
        var errors = OptikMarks.Validate(form.BlankChars, form.DoubleMarkChar);
        errors.AddRange(ValidatePositions(form));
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
                errors.Add(field.Name == "Kitapçık"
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
            new("Sınav Türü (F)", form.ExamTypeStart, 1),
            new("Ad Soyad", form.NameStart, form.NameLength)
        };
        if (form.HasBooklet)
            fields.Add(new Field("Kitapçık", form.BookletColumn, 1));
        fields.Add(new Field("Cevaplar", form.AnswersStart, form.QuestionCount));
        return fields;
    }

    /// <summary>1 tabanlı form → 0 tabanlı tablo. Kitapçık varsa cevap alanının ilk karakteridir.</summary>
    public static OptikFormSetting ToEntity(OptikSettingsForm form) => new()
    {
        StudentNoStart = form.StudentNoStart - 1,
        StudentNoLength = form.StudentNoLength,
        ExamTypeStart = form.ExamTypeStart - 1,
        NameStart = form.NameStart - 1,
        NameLength = form.NameLength,
        AnswersStart = (form.HasBooklet ? form.BookletColumn : form.AnswersStart) - 1,
        AnswersLength = form.QuestionCount + (form.HasBooklet ? 1 : 0),
        BookletInFirstChar = form.HasBooklet,
        BlankChars = OptikMarks.NormalizeBlankChars(form.BlankChars),
        DoubleMarkChar = (form.DoubleMarkChar ?? string.Empty).Trim()
    };

    public static OptikSettingsForm FromEntity(OptikFormSetting setting) => new()
    {
        StudentNoStart = setting.StudentNoStart + 1,
        StudentNoLength = setting.StudentNoLength,
        ExamTypeStart = setting.ExamTypeStart + 1,
        NameStart = setting.NameStart + 1,
        NameLength = setting.NameLength,
        HasBooklet = setting.BookletInFirstChar,
        AnswersStart = setting.AnswersStart + 1 + (setting.BookletInFirstChar ? 1 : 0),
        QuestionCount = ExamFileService.AnswerLength(setting),
        BlankChars = new string((setting.BlankChars ?? OptikMarks.DefaultBlankChars).Where(c => !char.IsWhiteSpace(c)).ToArray()),
        DoubleMarkChar = string.IsNullOrEmpty(setting.DoubleMarkChar) ? OptikMarks.DefaultDoubleChar : setting.DoubleMarkChar
    };
}
