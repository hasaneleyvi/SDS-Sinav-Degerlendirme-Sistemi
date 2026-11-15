using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Soru bankası kimliği (Görev 30-A) — TEK yer. Soru metni normalleştirilir (Türkçe küçük harf, [GÖRSEL] işareti ve noktalama
/// atılır, boşluklar tekleşir) ve SHA-256 parmak izi alınır: aynı parmak izi = aynı banka sorusu.
/// </summary>
public static class QuestionBankKeys
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Soru dosyasından okunan görsel işareti (Görev 26); metin sayılmaz.</summary>
    public const string ImageMarker = "[GÖRSEL]";

    /// <summary>"Bulut  bilişimde, IaaS nedir?" → "bulut bilişimde ıaas nedir" (harf ve rakam dışı her şey boşluk).</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;
        var lower = text.Replace(ImageMarker, " ", StringComparison.OrdinalIgnoreCase).ToLower(Tr);
        var builder = new StringBuilder(lower.Length);
        var space = false;
        foreach (var c in lower)
        {
            if (char.IsLetterOrDigit(c))
            {
                if (space && builder.Length > 0)
                    builder.Append(' ');
                builder.Append(c);
                space = false;
            }
            else
            {
                space = true;
            }
        }
        return builder.ToString();
    }

    /// <summary>Banka kimliği "h:" + parmak izinin ilk 16 onaltılık hanesi; metni olmayan (sadece görsel) soru için null (bankaya alınmaz).</summary>
    public static string? Fingerprint(string? text)
    {
        var normalized = Normalize(text);
        if (normalized.Length == 0)
            return null;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return "h:" + Convert.ToHexStringLower(hash)[..16];
    }

    /// <summary>Elle "ayrılan" sorunun kendine özel kimliği.</summary>
    public static string SeparateKey(int examId, int questionNo) => $"x:{examId}:{questionNo}";
}

public enum QuestionBankStatus
{
    Ok,
    NotFound,
    Forbidden,
    Invalid
}

/// <summary>Banka sorusunun bir sınavdaki eşleşme türü.</summary>
public enum BankMatch
{
    /// <summary>Metin parmak izi aynı.</summary>
    Otomatik,
    /// <summary>Öğretim elemanı "aynı soru" diye bağladı.</summary>
    ElleBaglandi,
    /// <summary>Öğretim elemanı otomatik eşleşmeden ayırdı.</summary>
    ElleAyrildi
}

/// <summary>
/// Banka sorusunun bir kullanımı: ders, dönem, sınav, soru no (A kitapçığı) ve Sınav Başarı Analiz Raporu'ndaki AYNI değerler
/// (başarı oranı, ayırt edicilik D, ilgili ÖÇ'ler). Sadece toplu istatistik; öğrenci adı/numarası yok.
/// </summary>
public record BankUsage(
    int ExamId, int CourseId, string CourseLabel, string TermName, string ExamName, int QuestionNo, string Text,
    decimal? Rate, bool IsCancelled, decimal? Discrimination, string Outcomes, BankMatch Match, string? LinkedBy)
{
    internal (string Year, Semester Semester, ExamType Type, int Sequence) Order { get; init; }
    public string QuestionLabel => $"S{QuestionNo}";
}

/// <summary>Bir banka sorusu (aynı kimlikteki kullanımlar, dönem sırasıyla).</summary>
public record BankQuestion(string Key, string Text, IReadOnlyList<BankUsage> Usages)
{
    public int UsageCount => Usages.Count;
    public bool IsReused => UsageCount >= 2;

    /// <summary>İlk ve son ölçülen başarı (iptal edilen kullanım hariç); en az iki ölçüm yoksa null.</summary>
    public (decimal First, decimal Last)? Trend
    {
        get
        {
            var rated = Usages.Where(u => u.Rate.HasValue).Select(u => u.Rate!.Value).ToList();
            return rated.Count >= 2 ? (rated[0], rated[^1]) : null;
        }
    }

    public BankUsage Latest => Usages[^1];
}

public class QuestionBankPage
{
    public QuestionBankStatus Status { get; init; }
    public int CourseId { get; init; }
    public string CourseCode { get; init; } = string.Empty;
    public string CourseName { get; init; } = string.Empty;
    public string TermName { get; init; } = string.Empty;
    /// <summary>Bağ düzenleyebilir: bu ders kaydının sorumlu veya yardımcı öğretim elemanı.</summary>
    public bool CanEdit { get; init; }
    public List<BankQuestion> Questions { get; init; } = [];
    /// <summary>Taranan tamamlanmış sınav sayısı.</summary>
    public int ExamCount { get; init; }
    /// <summary>Aynı ders kodunun, kullanıcının görüntüleme yetkisi olmayan dönem kayıtları (bankaya alınmadı).</summary>
    public int HiddenCourseCount { get; init; }
    public bool Ok => Status == QuestionBankStatus.Ok;
}

/// <summary>Analiz sayfasındaki işaret: sorunun banka kimliği ve toplam kullanım sayısı.</summary>
public record BankBadge(string Key, int UsageCount);

public record QuestionBankResult(QuestionBankStatus Status, string? Error = null)
{
    public bool Ok => Status == QuestionBankStatus.Ok;
}

/// <summary>
/// Soru bankası (Yönerge §5: "Tekrar kullanılan soruların geçmiş başarısı soru bankasında izlenir; erişim ve gizlilik kurallarına uyulur").
/// <para>Kapsam: aynı ders KODU + aynı BÖLÜM, tüm dönemler; sadece TAMAMLANMIŞ sınavlar; soru metni = <see cref="BookletQuestion"/>
/// (A kitapçığı). Kimlik <see cref="QuestionBankKeys"/>; elle düzeltme <see cref="QuestionBankLink"/>.</para>
/// <para>Değerler YENİ HESAPLANMAZ: her sınav için <see cref="IExamReportService.GetReportAsync"/> (Sınav Başarı Analiz Raporu) çağrılır.</para>
/// <para>Yetki sunucuda: görüntüleme = <see cref="CourseService.GetCourseForUserAsync"/> (eğitmen + kendi bölümünün başkanı); Dekanlık
/// soru metinlerini görmez. Bağ düzenleme = dersin sorumlu / yardımcı öğretim elemanı. Kullanıcının görüntüleyemediği dönem kaydı
/// (başka hocanın dersi) bankaya alınmaz, sadece sayısı yazılır (Dönem Analiz Raporu karşılaştırmasıyla aynı kural).</para>
/// </summary>
public class QuestionBankService(AppDbContext db, CourseService courses, IExamReportService reports, IAuditService audit)
{
    /// <summary>Dekanlık soru bankasını görmez (soru metinleri gizli).</summary>
    public static bool CanView(UserRole role) => role is UserRole.OgretimUyesi or UserRole.BolumBaskani;

    // Bir kullanım (istatistiksiz): banka kimliği hesaplanmış soru
    private sealed record RawUsage(
        Exam Exam, Course Course, int QuestionNo, string Text, string Key, BankMatch Match, string? LinkedBy);

    public async Task<QuestionBankPage> GetCourseBankAsync(int courseId, int userId, UserRole role)
    {
        var (status, course) = await AccessAsync(courseId, userId, role);
        if (status != QuestionBankStatus.Ok)
            return new QuestionBankPage { Status = status };

        var (usages, examCount, hidden) = await LoadUsagesAsync(courseId, userId, role);

        // Değerler sınavın analiz raporundan (tek hesap); her sınav için bir kez
        var stats = new Dictionary<int, ExamReport>();
        foreach (var examId in usages.Select(u => u.Exam.Id).Distinct())
            stats[examId] = await reports.GetReportAsync(examId, userId, role);

        var questions = usages
            .GroupBy(u => u.Key)
            .Select(g =>
            {
                var list = g.Select(u => ToUsage(u, stats[u.Exam.Id]))
                    .OrderBy(u => u.Order.Year, StringComparer.Ordinal).ThenBy(u => u.Order.Semester)
                    .ThenBy(u => u.Order.Type).ThenBy(u => u.Order.Sequence).ThenBy(u => u.QuestionNo)
                    .ToList();
                return new BankQuestion(g.Key, list[^1].Text, list);
            })
            .OrderByDescending(q => q.UsageCount)
            .ThenByDescending(q => q.Latest.Order.Year, StringComparer.Ordinal).ThenByDescending(q => q.Latest.Order.Semester)
            .ThenBy(q => q.Latest.QuestionNo)
            .ToList();

        return new QuestionBankPage
        {
            Status = QuestionBankStatus.Ok,
            CourseId = course!.Id,
            CourseCode = course.Code,
            CourseName = course.Name,
            TermName = course.TermName,
            CanEdit = course.IsOwnCourse,
            Questions = questions,
            ExamCount = examCount,
            HiddenCourseCount = hidden
        };
    }

    /// <summary>
    /// Analiz sayfası için: sınavın her sorusunun banka kimliği ve kullanım sayısı (soru no → işaret). Yetki yoksa veya sınav
    /// tamamlanmamışsa boş. İstatistik hesaplanmaz (sadece metin eşleşmesi).
    /// </summary>
    public async Task<Dictionary<int, BankBadge>> GetExamBadgesAsync(int examId, int userId, UserRole role)
    {
        var courseId = await db.Exams.AsNoTracking().Where(e => e.Id == examId && e.Status == ExamStatus.Tamamlandi)
            .Select(e => (int?)e.CourseId).FirstOrDefaultAsync();
        if (courseId is null || (await AccessAsync(courseId.Value, userId, role)).Status != QuestionBankStatus.Ok)
            return [];
        var (usages, _, _) = await LoadUsagesAsync(courseId.Value, userId, role);
        var counts = usages.GroupBy(u => u.Key).ToDictionary(g => g.Key, g => g.Count());
        return usages.Where(u => u.Exam.Id == examId)
            .ToDictionary(u => u.QuestionNo, u => new BankBadge(u.Key, counts[u.Key]));
    }

    /// <summary>
    /// "Aynı soru": sınavdaki soruyu (A soru no) bankadaki başka bir soruya bağlar (metinler farklı olsa da). Sadece dersin
    /// sorumlu / yardımcı öğretim elemanı; soru ve hedef bu dersin bankasında olmalı.
    /// </summary>
    public async Task<QuestionBankResult> LinkAsync(int courseId, int examId, int questionNo, string targetKey, int userId, UserRole role)
    {
        var edit = await EditAccessAsync(courseId, userId, role);
        if (edit != QuestionBankStatus.Ok)
            return new QuestionBankResult(edit);

        var (usages, _, _) = await LoadUsagesAsync(courseId, userId, role);
        var source = usages.FirstOrDefault(u => u.Exam.Id == examId && u.QuestionNo == questionNo);
        if (source is null)
            return new QuestionBankResult(QuestionBankStatus.Invalid, "Soru bu dersin bankasında yok.");
        var target = usages.FirstOrDefault(u => u.Key == targetKey);
        if (target is null)
            return new QuestionBankResult(QuestionBankStatus.Invalid, "Bağlanacak banka sorusu bulunamadı.");
        if (source.Key == targetKey)
            return new QuestionBankResult(QuestionBankStatus.Invalid, "Soru zaten bu banka sorusunda.");

        await SetLinkAsync(examId, questionNo, targetKey, userId);
        var (label, department) = await audit.DescribeExamAsync(examId);
        await audit.LogAsync(AuditAction.QuestionBankLinked, userId,
            $"Soru bankası: {label} S{questionNo} \"{Shorten(source.Text)}\" → \"{Shorten(target.Text)}\" ile aynı soru olarak bağlandı.",
            AuditTargets.Exam, examId, department);
        return new QuestionBankResult(QuestionBankStatus.Ok);
    }

    /// <summary>
    /// Bağı kaldır: elle bağlanmış / ayrılmış soru otomatik eşleşmeye döner; otomatik eşleşmiş (aynı metinli) soru ise
    /// diğerlerinden AYRILIR (otomatik eşleşme yanlışsa). Tek başına duran otomatik soru için yapılacak bir şey yoktur.
    /// </summary>
    public async Task<QuestionBankResult> UnlinkAsync(int courseId, int examId, int questionNo, int userId, UserRole role)
    {
        var edit = await EditAccessAsync(courseId, userId, role);
        if (edit != QuestionBankStatus.Ok)
            return new QuestionBankResult(edit);

        var (usages, _, _) = await LoadUsagesAsync(courseId, userId, role);
        var source = usages.FirstOrDefault(u => u.Exam.Id == examId && u.QuestionNo == questionNo);
        if (source is null)
            return new QuestionBankResult(QuestionBankStatus.Invalid, "Soru bu dersin bankasında yok.");

        string description;
        if (source.Match != BankMatch.Otomatik)
        {
            await db.QuestionBankLinks.Where(l => l.ExamId == examId && l.QuestionNo == questionNo).ExecuteDeleteAsync();
            description = source.Match == BankMatch.ElleBaglandi
                ? "elle bağ kaldırıldı (otomatik eşleşmeye döndü)"
                : "ayırma geri alındı (otomatik eşleşmeye döndü)";
        }
        else if (usages.Count(u => u.Key == source.Key) >= 2)
        {
            await SetLinkAsync(examId, questionNo, QuestionBankKeys.SeparateKey(examId, questionNo), userId);
            description = "otomatik eşleşmeden ayrıldı (ayrı banka sorusu)";
        }
        else
        {
            return new QuestionBankResult(QuestionBankStatus.Invalid, "Bu soru başka bir soruyla bağlı değil.");
        }

        var (label, department) = await audit.DescribeExamAsync(examId);
        await audit.LogAsync(AuditAction.QuestionBankUnlinked, userId,
            $"Soru bankası: {label} S{questionNo} \"{Shorten(source.Text)}\" — {description}.",
            AuditTargets.Exam, examId, department);
        return new QuestionBankResult(QuestionBankStatus.Ok);
    }

    // ---------- Yardımcılar ----------

    private async Task<(QuestionBankStatus Status, CourseSummary? Course)> AccessAsync(int courseId, int userId, UserRole role)
    {
        if (!CanView(role))
            return (QuestionBankStatus.Forbidden, null);
        var access = await courses.GetCourseForUserAsync(courseId, userId, role);
        return access.Status switch
        {
            CourseAccessStatus.Allowed => (QuestionBankStatus.Ok, access.Course),
            CourseAccessStatus.NotFound => (QuestionBankStatus.NotFound, null),
            _ => (QuestionBankStatus.Forbidden, null)
        };
    }

    /// <summary>
    /// Bağ düzenleme: dersin sorumlu veya yardımcı öğretim elemanı (bölüm başkanı başkasının dersinde sadece görür).
    /// BELİRSİZ (bizim yorumumuz): banka dönemler arası olduğu için kapalı dönem kaydından da düzenlenebilir (sınav verisi değişmez).
    /// </summary>
    private async Task<QuestionBankStatus> EditAccessAsync(int courseId, int userId, UserRole role)
    {
        var (status, course) = await AccessAsync(courseId, userId, role);
        return status != QuestionBankStatus.Ok ? status
            : course!.IsOwnCourse ? QuestionBankStatus.Ok
            : QuestionBankStatus.Forbidden;
    }

    private async Task SetLinkAsync(int examId, int questionNo, string bankKey, int userId)
    {
        var link = await db.QuestionBankLinks.FirstOrDefaultAsync(l => l.ExamId == examId && l.QuestionNo == questionNo);
        if (link is null)
        {
            link = new QuestionBankLink { ExamId = examId, QuestionNo = questionNo };
            db.QuestionBankLinks.Add(link);
        }
        link.BankKey = bankKey;
        link.CreatedByUserId = userId;
        link.CreatedByName = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync() ?? string.Empty;
        link.CreatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    /// <summary>Kapsamdaki tüm kullanımlar (istatistiksiz), taranan sınav sayısı ve gizlenen dönem kaydı sayısı.</summary>
    private async Task<(List<RawUsage> Usages, int ExamCount, int Hidden)> LoadUsagesAsync(int courseId, int userId, UserRole role)
    {
        var course = await db.Courses.AsNoTracking().FirstAsync(c => c.Id == courseId);
        var related = await db.Courses.AsNoTracking().Include(c => c.AcademicTerm)
            .Where(c => c.Code == course.Code && c.DepartmentId == course.DepartmentId)
            .ToListAsync();
        var visible = new List<Course>();
        foreach (var c in related)
        {
            if ((await courses.GetCourseForUserAsync(c.Id, userId, role)).Status == CourseAccessStatus.Allowed)
                visible.Add(c);
        }
        var visibleIds = visible.Select(c => c.Id).ToList();
        var exams = await db.Exams.AsNoTracking()
            .Where(e => visibleIds.Contains(e.CourseId) && e.Status == ExamStatus.Tamamlandi)
            .ToListAsync();
        var examIds = exams.Select(e => e.Id).ToList();
        var texts = await db.BookletQuestions.AsNoTracking()
            .Where(q => examIds.Contains(q.ExamId) && q.Booklet == "A")
            .Select(q => new { q.ExamId, q.QuestionNo, q.Text })
            .ToListAsync();
        var links = await db.QuestionBankLinks.AsNoTracking()
            .Where(l => examIds.Contains(l.ExamId))
            .ToDictionaryAsync(l => (l.ExamId, l.QuestionNo));

        var examById = exams.ToDictionary(e => e.Id);
        var courseById = visible.ToDictionary(c => c.Id);
        var usages = new List<RawUsage>();
        foreach (var t in texts)
        {
            var exam = examById[t.ExamId];
            string? key;
            BankMatch match;
            string? linkedBy = null;
            if (links.TryGetValue((t.ExamId, t.QuestionNo), out var link))
            {
                key = link.BankKey;
                match = key == QuestionBankKeys.SeparateKey(t.ExamId, t.QuestionNo) ? BankMatch.ElleAyrildi : BankMatch.ElleBaglandi;
                linkedBy = $"{link.CreatedByName}, {link.CreatedAt.ToLocalTime():dd.MM.yyyy}";
            }
            else
            {
                key = QuestionBankKeys.Fingerprint(t.Text);
                match = BankMatch.Otomatik;
            }
            if (key is null)
                continue;   // metni olmayan (sadece görsel) soru bankaya alınmaz
            usages.Add(new RawUsage(exam, courseById[exam.CourseId], t.QuestionNo, t.Text.Trim(), key, match, linkedBy));
        }
        return (usages, exams.Count, related.Count - visible.Count);
    }

    private static BankUsage ToUsage(RawUsage u, ExamReport report)
    {
        var question = report.Ok ? report.Questions.FirstOrDefault(q => q.QuestionNo == u.QuestionNo && !q.IsOpen) : null;
        var outcomes = report.Ok
            ? string.Join(", ", report.Outcomes.Where(o => o.QuestionNos.Contains(u.QuestionNo)).Select(o => o.Label))
            : string.Empty;
        var term = TermLabels.Format(u.Course.AcademicTerm.Year, u.Course.AcademicTerm.Semester);
        return new BankUsage(u.Exam.Id, u.Course.Id, $"{u.Course.Code} {u.Course.Name}", term,
            ExamLabels.ExamName(u.Exam.ExamType, u.Exam.Sequence), u.QuestionNo, u.Text,
            question?.Rate, question?.IsCancelled ?? false, question?.Discrimination, outcomes, u.Match, u.LinkedBy)
        {
            Order = (u.Course.AcademicTerm.Year, u.Course.AcademicTerm.Semester, u.Exam.ExamType, u.Exam.Sequence)
        };
    }

    private static string Shorten(string text) => text.Length <= 60 ? text : text[..57] + "...";
}
