using Microsoft.EntityFrameworkCore;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 31-C — Bölüm Başkanı: kendi dersleri en üstte (Not 11), Dönemden Kaldır (Not 12), İşlem Kayıtları kapsamı (Not 19),
/// sınav işlemlerinin denetim kaydı (Not 19). Yetki kısıtları SUNUCUDA.
/// </summary>
public sealed partial class Gorev31Tests
{
    // ---------- C8 (Not 11): Bölüm Dersleri — başkanın kendi dersleri en üstte ----------

    [Fact]
    public async Task Head_own_courses_are_listed_first()
    {
        // Başkan Bulut Bilişim'e yardımcı olarak da eklensin: sıra = sorumlu → yardımcı → diğerleri
        _db.CourseInstructors.Add(new CourseInstructor { CourseId = _bmCourse.Id, UserId = _bmHead.Id, Role = InstructorRole.Yardimci });
        var other = new Course { Code = "3301701", Name = "Algoritmalar", AcademicTermId = _term.Id, DepartmentId = _bm.Id, ClassLevel = 1 };
        other.CourseInstructors.Add(new CourseInstructor { Course = other, UserId = _bmInstructor.Id });
        _db.Courses.Add(other);
        await _db.SaveChangesAsync();

        var courses = await Courses.GetTermCoursesAsync(null, _bmHead.Id, UserRole.BolumBaskani);
        Assert.Equal(["3301701", "3301767", "3301778"], courses.Select(c => c.Code));   // servis: sınıf, kod
        var ordered = CourseService.OwnCoursesFirst(courses);
        Assert.Equal(["3301778", "3301767", "3301701"], ordered.Select(c => c.Code));
        Assert.True(ordered[0].IsOwnCourse && !ordered[0].IsAssistant);
        // Kendi dersine tıklayınca öğretim elemanı ekranı: düzenleme yetkisi var
        Assert.True(CourseService.CanEdit(ordered[0]));
    }

    // ---------- C10 (Not 12): Dönemden Kaldır ----------

    [Fact]
    public async Task Course_with_exam_cannot_be_removed_from_term()
    {
        _db.Exams.Add(new Exam { CourseId = _bmCourse.Id, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli });
        await _db.SaveChangesAsync();

        var reasons = await Courses.TermRemovalReasonsAsync([_bmCourse.Id, _headCourse.Id]);
        Assert.Equal("Bu derste bu dönem 1 sınav kaydı var; sınavı olan ders dönemden kaldırılamaz.", reasons[_bmCourse.Id]);
        Assert.Null(reasons[_headCourse.Id]);

        var blocked = await Courses.RemoveFromTermAsync(_bmCourse.Id, _bmHead.Id, UserRole.BolumBaskani);
        Assert.Equal(InstructorUpdateStatus.Invalid, blocked.Status);
        Assert.Contains("sınavı olan ders", blocked.Error);
        Assert.True(await _db.Courses.AnyAsync(c => c.Id == _bmCourse.Id));
        Assert.False(await _db.AuditLogs.AnyAsync(a => a.Action == AuditAction.CourseRemovedFromTerm));
    }

    [Fact]
    public async Task Head_removes_course_without_exam_only_in_own_department()
    {
        _db.LearningOutcomes.Add(new LearningOutcome { CourseId = _headCourse.Id, Code = "ÖÇ1", Text = "Deneme çıktısı" });
        await _db.SaveChangesAsync();

        // Başka bölümün başkanı, Dekanlık, Rektörlük ve öğretim elemanı kaldıramaz (sunucuda)
        Assert.Equal(InstructorUpdateStatus.Forbidden, (await Courses.RemoveFromTermAsync(_headCourse.Id, _eemHead.Id, UserRole.BolumBaskani)).Status);
        Assert.Equal(InstructorUpdateStatus.Forbidden, (await Courses.RemoveFromTermAsync(_headCourse.Id, _hkaplan.Id, UserRole.Admin)).Status);
        Assert.Equal(InstructorUpdateStatus.Forbidden, (await Courses.RemoveFromTermAsync(_headCourse.Id, _rector.Id, UserRole.Rektorluk)).Status);
        Assert.Equal(InstructorUpdateStatus.Forbidden, (await Courses.RemoveFromTermAsync(_headCourse.Id, _bmHead.Id, UserRole.OgretimUyesi)).Status);

        var removed = await Courses.RemoveFromTermAsync(_headCourse.Id, _bmHead.Id, UserRole.BolumBaskani);
        Assert.True(removed.Ok, removed.Error);
        Assert.False(await _db.Courses.AnyAsync(c => c.Id == _headCourse.Id));
        Assert.False(await _db.CourseInstructors.AnyAsync(ci => ci.CourseId == _headCourse.Id));
        Assert.False(await _db.LearningOutcomes.AnyAsync(o => o.CourseId == _headCourse.Id));
        var log = await _db.AuditLogs.SingleAsync(a => a.Action == AuditAction.CourseRemovedFromTerm);
        Assert.Equal((_bmHead.Id, _bm.Id), (log.UserId!.Value, log.DepartmentId!.Value));
        Assert.Equal("Ders dönemden kaldırıldı: 3301778 Büyük Veri Analitiği (2026-2027 Güz) (sınavı yoktu).", log.Description);
    }

    [Fact]
    public async Task Closed_term_course_cannot_be_removed()
    {
        var past = new Course { Code = "3301767", Name = "Bulut Bilişim", AcademicTermId = _pastTerm.Id, DepartmentId = _bm.Id, ClassLevel = 4 };
        _db.Courses.Add(past);
        await _db.SaveChangesAsync();
        var result = await Courses.RemoveFromTermAsync(past.Id, _bmHead.Id, UserRole.BolumBaskani);
        Assert.Equal(InstructorUpdateStatus.TermClosed, result.Status);
        Assert.True(await _db.Courses.AnyAsync(c => c.Id == past.Id));
    }

    // ---------- C12 (Not 19): İşlem Kayıtları — başkan sadece kendi bölümündeki kullanıcıların kayıtları ----------

    [Fact]
    public async Task Head_sees_only_own_department_users_audit_logs()
    {
        // Dekanlık hesabı BM'de ders veriyor olsa bile (bölümü BM) başkan onun kayıtlarını görmez
        await _db.Users.Where(u => u.Id == _hkaplan.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DepartmentId, _bm.Id));
        var audit = new AuditService(_db);
        foreach (var (user, text) in new[]
                 {
                     (_bmInstructor, "bm-hoca"), (_bmAssistant, "bm-yardimci"), (_bmHead, "bm-baskan"),
                     (_eemInstructor, "eem-hoca"), (_eemHead, "eem-baskan"), (_hkaplan, "dekanlik"), (_rector, "rektorluk")
                 })
            await audit.LogAsync(AuditAction.LoginSucceeded, user.Id, text, departmentId: _bm.Id);
        await audit.LogAsync(AuditAction.LoginFailed, null, "bilinmeyen");

        var page = await audit.SearchAsync(new AuditLogFilter(), UserRole.BolumBaskani, _bmHead.Id);
        Assert.Equal(["bm-baskan", "bm-hoca", "bm-yardimci"], page!.Rows.Select(r => r.Description).Order());
        // Bölüm/fakülte filtresiyle başka bölüme kaçamaz; kullanıcı filtresiyle başka bölümün kullanıcısı boş döner
        Assert.Equal(3, (await audit.SearchAsync(new AuditLogFilter(DepartmentId: _eem.Id, FacultyId: _arch.Id), UserRole.BolumBaskani, _bmHead.Id))!.TotalCount);
        Assert.Equal(0, (await audit.SearchAsync(new AuditLogFilter(UserId: _eemInstructor.Id), UserRole.BolumBaskani, _bmHead.Id))!.TotalCount);
        Assert.Equal(0, (await audit.SearchAsync(new AuditLogFilter(UserId: _hkaplan.Id), UserRole.BolumBaskani, _bmHead.Id))!.TotalCount);
        // Kullanıcı filtresi seçenekleri de aynı kapsam
        Assert.Equal(new[] { _bmAssistant.Id, _bmHead.Id, _bmInstructor.Id }.Order(),
            (await audit.GetUserOptionsAsync(UserRole.BolumBaskani, _bmHead.Id))!.Select(u => u.Id).Order());

        // EEM başkanı sadece EEM; öğretim elemanı hiç göremez; başkanlığı olmayan "başkan" rolü göremez; hata kayıtları başkana kapalı
        Assert.Equal(["eem-baskan", "eem-hoca"], (await audit.SearchAsync(new AuditLogFilter(), UserRole.BolumBaskani, _eemHead.Id))!.Rows.Select(r => r.Description).Order());
        // Görev 41-B: öğretim elemanı artık sadece KENDİ kayıtlarını (ve yardımcılarının ders kayıtlarını) görür
        Assert.Equal(["bm-hoca"], (await audit.SearchAsync(new AuditLogFilter(), UserRole.OgretimUyesi, _bmInstructor.Id))!.Rows.Select(r => r.Description));
        Assert.Null(await audit.SearchAsync(new AuditLogFilter(), UserRole.BolumBaskani, _bmInstructor.Id));
        Assert.False(AuditService.CanView(UserRole.BolumBaskani));
        Assert.True(AuditService.CanViewAuditLogs(UserRole.BolumBaskani));
        // Dekanlık eskisi gibi tüm fakülteyi görür; Görev 42-B: üst kademe (Rektörlük) işlemi hariç → 6
        var deanRows = (await audit.SearchAsync(new AuditLogFilter(), UserRole.Admin, _hkaplan.Id))!;
        Assert.Equal(6, deanRows.TotalCount);
        Assert.DoesNotContain(deanRows.Rows, r => r.Description == "rektorluk");
    }

    // ---------- C13 (Not 19): sınav işlemleri denetim kaydı (taslak sınavda da) ----------

    [Fact]
    public async Task Exam_operations_are_written_to_audit_log_without_passwords()
    {
        var exam = new Exam { CourseId = _bmCourse.Id, ExamType = ExamType.Vize, Format = ExamFormat.CoktanSecmeli, QuestionCount = 5 };
        _db.Exams.Add(exam);
        await _db.SaveChangesAsync();
        var examService = new ExamService(_db, Courses);
        var scoring = new ScoringService(_db, examService);
        var keys = new AnswerKeyService(_db, examService, scoring);
        var settings = new AnswerKeySettings(100, 1, DynamicScoring: true, AllowMultipleCorrect: true);

        Assert.True((await keys.SaveSettingsAsync(exam.Id, settings, _bmInstructor.Id, UserRole.OgretimUyesi)).Ok);
        Assert.True((await keys.SaveBookletAsync(exam.Id, settings, "A", ["A", "B", "CD", "D", "E"], null, _bmInstructor.Id, UserRole.OgretimUyesi)).Ok);
        Assert.True((await keys.SaveBookletAsync(exam.Id, settings, "A", ["A", "B", "C", "D", "E"], null, _bmInstructor.Id, UserRole.OgretimUyesi)).Ok);
        Assert.True((await new CancelledQuestionService(_db, examService, scoring).SaveAsync(
            exam.Id, new Dictionary<string, IReadOnlyCollection<int>> { ["A"] = [2] }, CancelMethod.FullPoints, _bmInstructor.Id, UserRole.OgretimUyesi)).Ok);

        // Bonus ve tekil not değişikliği (gerekçeyle)
        foreach (var number in new[] { "233011001", "233011002" })
        {
            _db.ClassListEntries.Add(new ClassListEntry { ExamId = exam.Id, StudentNumber = number, FullName = "Öğrenci" });
            _db.ExamScores.Add(new ExamScore { ExamId = exam.Id, StudentNumber = number, Attended = true, Booklet = "A", RawScore = 60 });
        }
        await _db.SaveChangesAsync();
        var adjustments = new GradeAdjustmentService(_db, examService, new ClassListReader());
        Assert.True((await adjustments.AddBonusAsync(exam.Id, 5, null, _bmInstructor.Id, UserRole.OgretimUyesi, "Bonus gerekçesi")).Ok);
        Assert.True((await adjustments.SetManualScoreAsync(exam.Id, "233011001", 0, null, _bmInstructor.Id, UserRole.OgretimUyesi, "Kopya")).Ok);
        Assert.True((await keys.ResetAsync(exam.Id, _bmInstructor.Id, UserRole.OgretimUyesi)).Ok);

        var logs = await _db.AuditLogs.AsNoTracking().OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(
            [AuditAction.AnswerKeySettingsChanged, AuditAction.AnswerKeySaved, AuditAction.AnswerKeySaved, AuditAction.CancelledQuestionsChanged,
             // Görev 33 (Not 28): taslakta da elle değişiklik not geçmişine yazılır → her birinin önünde GradeChanged özeti
             AuditAction.GradeChanged, AuditAction.BonusChanged, AuditAction.GradeChanged, AuditAction.ManualScoreChanged, AuditAction.AnswerKeyReset],
            logs.Select(l => l.Action));
        Assert.All(logs, l => Assert.Equal((AuditTargets.Exam, exam.Id, _bm.Id, _bmInstructor.Id), (l.TargetType!, l.TargetId!.Value, l.DepartmentId!.Value, l.UserId!.Value)));
        Assert.Contains("cevap anahtarı oluşturuldu — Kitapçık A (5 soru; birden fazla doğru şık açık, 1 soruda birden çok doğru)", logs[1].Description);
        Assert.Contains("cevap anahtarı değiştirildi", logs[2].Description);
        Assert.Contains("iptal edilen sorular (herkese tam puan): Kitapçık A: 2.", logs[3].Description);
        Assert.Contains("bonus +5 puan uygulandı (tüm girenler: 2 öğrenci)", logs[5].Description);
        Assert.EndsWith("233011001 öğrencisinin puanı elle 0 yapıldı. Gerekçe: Kopya", logs[7].Description);
        // Şifre asla yazılmaz
        Assert.DoesNotContain(logs, l => l.Description.Contains("şifre", StringComparison.OrdinalIgnoreCase) || l.Description.Contains("password", StringComparison.OrdinalIgnoreCase));

        // Bölüm başkanı bu kayıtları kendi İşlem Kayıtları'nda görür
        Assert.Equal(9, (await new AuditService(_db).SearchAsync(new AuditLogFilter(), UserRole.BolumBaskani, _bmHead.Id))!.TotalCount);
        Assert.Equal("Bonus", AuditLabels.ActionName(AuditAction.BonusChanged));
        Assert.Equal("Tekil not değişikliği", AuditLabels.ActionName(AuditAction.ManualScoreChanged));
    }
}
