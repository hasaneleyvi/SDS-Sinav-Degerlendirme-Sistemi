using Microsoft.EntityFrameworkCore;
using Sds.Web.Data.Entities;
using Sds.Web.Services;
using Sds.Web.Services.Reports;

namespace Sds.Tests;

/// <summary>
/// Görev 42-G (BMU Son Kontroller madde 1): menüde görünmeyen işlem URL veya API ile de yapılamaz.
/// Gerçek açılış verisi + gerçek HTTP (sayfa ve indirme adresleri) + servis çağrıları (formların arkasındaki işlemler).
/// </summary>
public sealed partial class Gorev42Tests
{
    /// <summary>Rolün menüsünde olmayan sayfa adrese yazılınca açılmaz (/erisim-yok).</summary>
    [Theory]
    // Öğretim elemanı: yönetim sayfalarının hiçbiri
    [InlineData("oinan", "/yonetim")]
    [InlineData("oinan", "/yonetim/kullanicilar")]
    [InlineData("oinan", "/yonetim/bolumler")]
    [InlineData("oinan", "/yonetim/donemler")]
    [InlineData("oinan", "/yonetim/notlandirma")]
    [InlineData("oinan", "/yonetim/optik-ayarlari")]
    [InlineData("oinan", "/yonetim/sifre-talepleri")]
    [InlineData("oinan", "/yonetim/bologna")]
    [InlineData("oinan", "/yonetim/hata-kayitlari")]
    [InlineData("oinan", "/yonetim/yapay-zeka-kayitlari")]
    [InlineData("oinan", "/yonetim/yapay-zeka-ayarlari")]
    [InlineData("oinan", "/yonetim/fakulteler")]
    [InlineData("oinan", "/yonetim/yedekleme")]
    [InlineData("oinan", "/raporlar/bolum")]
    [InlineData("oinan", "/raporlar/fakulte")]
    [InlineData("oinan", "/rektorluk")]
    // Bölüm başkanı: Dekanlık ve Rektörlük sayfaları
    [InlineData("fbasciftci", "/yonetim/bolumler")]
    [InlineData("fbasciftci", "/yonetim/optik-ayarlari")]
    [InlineData("fbasciftci", "/yonetim/hata-kayitlari")]
    [InlineData("fbasciftci", "/yonetim/yapay-zeka-kayitlari")]
    [InlineData("fbasciftci", "/yonetim/fakulteler")]
    [InlineData("fbasciftci", "/yonetim/yedekleme")]
    [InlineData("fbasciftci", "/yonetim/yapay-zeka-ayarlari")]
    [InlineData("fbasciftci", "/raporlar/fakulte")]
    // Dekanlık: Rektörlük sayfaları ve başkanın sayfaları
    [InlineData("hornek", "/rektorluk")]
    [InlineData("hornek", "/yonetim/fakulteler")]
    [InlineData("hornek", "/yonetim/yedekleme")]
    [InlineData("hornek", "/yonetim/yapay-zeka-ayarlari")]
    [InlineData("hornek", "/yonetim/bologna")]
    [InlineData("hornek", "/yonetim/degerlendirme-durumu")]
    // Rektörlük: ders/sınav/bölüm sayfaları
    [InlineData("rektorluk", "/derslerim")]
    [InlineData("rektorluk", "/yonetim/bolumler")]
    [InlineData("rektorluk", "/yonetim/notlandirma")]
    [InlineData("rektorluk", "/yonetim/optik-ayarlari")]
    [InlineData("rektorluk", "/yonetim/bologna")]
    [InlineData("rektorluk", "/raporlar/bolum")]
    [InlineData("rektorluk", "/raporlar/fakulte")]
    [InlineData("rektorluk", "/yonetim/hata-kayitlari")]
    public async Task Gorev42G_hidden_pages_cannot_be_opened_by_url(string login, string url)
    {
        var client = await LoginAsync(login);
        Assert.Equal("/erisim-yok", PathOf(await client.GetAsync(url)));
    }

    /// <summary>İndirme adresleri (API): başka hocanın / başka bölümün sınavı ve dersi indirilemez.</summary>
    [Fact]
    public async Task Gorev42G_download_endpoints_check_course_access()
    {
        var springExam = await _db.Exams
            .Where(e => e.Course.Code == "3301767" && !e.Course.AcademicTerm.IsActive && e.Course.AcademicTerm.Year == "2025-2026"
                        && e.ExamType == ExamType.Vize)
            .Select(e => e.Id).SingleAsync();
        var springCourse = await _db.Exams.Where(e => e.Id == springExam).Select(e => e.CourseId).SingleAsync();
        var eemExam = await _db.Exams.Where(e => e.Course.Code == "3302101").Select(e => e.Id).FirstAsync();
        var eemCourse = await _db.Exams.Where(e => e.Id == eemExam).Select(e => e.CourseId).SingleAsync();

        // Sahibi (oinan@) indirebilir — kontrol doğru adresle yapılıyor
        var owner = await LoginAsync("oinan");
        Assert.Equal("200", PathOf(await owner.GetAsync($"/sinav/{springExam}/excel")));

        // Başka hoca (icinar@, aynı bölüm) ve başka bölümün başkanı (akurt@, EEM): hiçbir indirme adresi
        foreach (var login in new[] { "icinar", "akurt" })
        {
            var client = await LoginAsync(login);
            foreach (var url in new[]
            {
                $"/sinav/{springExam}/excel",
                $"/sinav/{springExam}/soru-analizi/excel",
                $"/sinav/{springExam}/not-sablonu",
                $"/dersler/{springCourse}/donem-analiz/excel",
                ReportKinds.Url(ReportKind.Sinav, ReportFormat.Pdf, examId: springExam),
                ReportKinds.Url(ReportKind.Donem, ReportFormat.Excel, courseId: springCourse),
            })
                Assert.NotEqual("200", PathOf(await client.GetAsync(url)));
        }

        // BM başkanı EEM dersinin raporlarını indiremez; EEM başkanı kendi bölümünün gönderilmiş dersini indirebilir
        var bmHead = await LoginAsync("fbasciftci");
        Assert.NotEqual("200", PathOf(await bmHead.GetAsync($"/sinav/{eemExam}/excel")));
        Assert.NotEqual("200", PathOf(await bmHead.GetAsync(ReportKinds.Url(ReportKind.Donem, ReportFormat.Pdf, courseId: eemCourse))));
        var eemHead = await LoginAsync("akurt");
        Assert.Equal("200", PathOf(await eemHead.GetAsync(ReportKinds.Url(ReportKind.Donem, ReportFormat.Pdf, courseId: eemCourse))));

        // Yedek indirme sadece Rektörlük
        Assert.Equal("/erisim-yok", PathOf(await (await LoginAsync("hornek")).GetAsync("/yonetim/yedekleme/indir/sds-yedek-20261212-000000.db")));
    }

    /// <summary>Bölüm başkanı kendi bölümü dışını yönetemez (sunucuda; formu atlayıp servisi çağırmak da işe yaramaz).</summary>
    [Fact]
    public async Task Gorev42G_department_head_cannot_manage_other_departments()
    {
        var head = await UserAsync("fbasciftci");
        var eemTeacher = await UserAsync("coz");
        var eem = await DepartmentAsync("EEM");
        var circuits = await _db.Courses.Where(c => c.Code == "3302101").OrderByDescending(c => c.Id).Select(c => c.Id).FirstAsync();
        var courses = Get<CourseService>();
        var users = Get<IUserManagementService>();
        const UserRole role = UserRole.BolumBaskani;

        Assert.Equal(CourseAccessStatus.Forbidden, (await courses.GetCourseForUserAsync(circuits, head.Id, role)).Status);
        Assert.Equal(CourseAccessStatus.Forbidden, (await courses.GetCourseForEditAsync(circuits, head.Id, role)).Status);
        Assert.Equal(CreateExamStatus.Forbidden,
            (await Get<IExamService>().CreateExamAsync(circuits, ExamType.Vize, ExamFormat.CoktanSecmeli, head.Id, role)).Status);
        Assert.False((await courses.SetCourseInstructorsAsync(circuits, [head.Id], head.Id, role)).Ok);

        Assert.NotEqual(UserActionStatus.Ok, (await users.ResetPasswordAsync(eemTeacher.Id, head.Id, role)).Status);
        Assert.NotEqual(UserActionStatus.Ok, (await users.SetActiveAsync(eemTeacher.Id, false, head.Id, role)).Status);
        Assert.NotEqual(UserActionStatus.Ok, (await users.CreateAsync(new UserForm
        {
            Title = "Dr.", FirstName = "Deneme", LastName = "Kişi", Email = "deneme42g@selcuk.edu.tr",
            Role = UserRole.OgretimUyesi, DepartmentId = eem
        }, head.Id, role)).Status);
        Assert.False(await _db.Users.AnyAsync(u => u.Email == "deneme42g@selcuk.edu.tr"));

        var reports = Get<DepartmentReportService>();
        Assert.Equal(ReportStatus.Forbidden, (await reports.ResolveDepartmentAsync(eem, head.Id, role)).Status);

        _db.ChangeTracker.Clear();
        var coz = await UserAsync("coz");
        Assert.True(coz.IsActive);
        Assert.Equal(eemTeacher.PasswordHash, coz.PasswordHash); // şifre sıfırlanmadı
    }

    /// <summary>Yardımcı sadece atandığı ders + dönemde çalışır; başka derse ve aynı dersin başka dönemine erişemez.</summary>
    [Fact]
    public async Task Gorev42G_assistant_cannot_access_other_courses()
    {
        var owner = await UserAsync("oinan");
        var assistant = await UserAsync("zacar");
        var cloud = await CourseAsync("3301767");
        var dbProgramming = await CourseAsync("3301570");
        var springCloud = await _db.Courses
            .Where(c => c.Code == "3301767" && !c.AcademicTerm.IsActive && c.AcademicTerm.Year == "2025-2026").Select(c => c.Id).SingleAsync();
        var springExam = await _db.Exams.Where(e => e.CourseId == springCloud && e.ExamType == ExamType.Vize).Select(e => e.Id).SingleAsync();
        var courses = Get<CourseService>();
        var exams = Get<IExamService>();
        const UserRole role = UserRole.OgretimUyesi;

        // Atanmadan önce Bulut Bilişim'e de erişemez
        Assert.Equal(CourseAccessStatus.Forbidden, (await courses.GetCourseForUserAsync(cloud, assistant.Id, role)).Status);
        Assert.True((await courses.AddAssistantAsync(cloud, assistant.Id, owner.Id, role)).Ok);

        // Atandığı ders + dönem: görüntüler ve sınav girer
        Assert.Equal(CourseAccessStatus.Allowed, (await courses.GetCourseForEditAsync(cloud, assistant.Id, role)).Status);
        Assert.Equal(CreateExamStatus.Created, (await exams.CreateExamAsync(cloud, ExamType.Vize, ExamFormat.CoktanSecmeli, assistant.Id, role)).Status);

        // Aynı hocanın başka dersi ve aynı dersin geçmiş dönemi: yok
        Assert.Equal(CourseAccessStatus.Forbidden, (await courses.GetCourseForUserAsync(dbProgramming, assistant.Id, role)).Status);
        Assert.Equal(CreateExamStatus.Forbidden, (await exams.CreateExamAsync(dbProgramming, ExamType.Vize, ExamFormat.CoktanSecmeli, assistant.Id, role)).Status);
        Assert.Equal(CourseAccessStatus.Forbidden, (await courses.GetCourseForUserAsync(springCloud, assistant.Id, role)).Status);
        Assert.Equal(CourseAccessStatus.Forbidden, (await exams.GetExamForUserAsync(springExam, assistant.Id, role)).Status);

        // Yardımcı başka yardımcı atayamaz
        Assert.False(await courses.CanManageAssistantsAsync(cloud, assistant.Id, role));
        Assert.False((await courses.AddAssistantAsync(cloud, (await UserAsync("myalin")).Id, assistant.Id, role)).Ok);

        // HTTP: geçmiş dönem sınavının OBİS Excel'i ve rapor adresi
        var client = await LoginAsync("zacar");
        Assert.NotEqual("200", PathOf(await client.GetAsync($"/sinav/{springExam}/excel")));
        Assert.NotEqual("200", PathOf(await client.GetAsync(ReportKinds.Url(ReportKind.Sinav, ReportFormat.Excel, examId: springExam))));
    }
}
