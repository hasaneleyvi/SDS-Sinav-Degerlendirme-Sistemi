using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data.Entities;

namespace Sds.Web.Data;

public static class SeedData
{
    private const string DemoPassword = "Sds12345*";

    // Sahte öğrenci adları (233011001'den başlar)
    public static readonly string[] StudentNames =
    [
        "Ahmet Yılmaz", "Ayşe Demir", "Mehmet Çelik", "Fatma Şahin", "Mustafa Öztürk",
        "Zeynep Kaya", "Emre Aydın", "Elif Özdemir", "Burak Arslan", "Merve Doğan",
        "Yusuf Kılıç", "Büşra Aslan", "Ömer Çetin", "Hatice Kara", "İbrahim Koç",
        "Esra Kurt", "Hüseyin Özkan", "Rabia Şimşek", "Ali Polat", "Sümeyye Güneş",
        "Kemal Erdoğan", "Gülşen Yıldız", "Oğuzhan Aksoy", "Neslihan Çakır", "Serkan Tekin",
        "Ceren Uğur", "Tuğba Bozkurt", "Barış Yavuz", "İrem Özçelik", "Furkan Işık",
        "Dilara Karaca", "Gökhan Şen", "Pınar Taş", "Cem Ünal", "Şeyma Erdem",
        "Volkan Güler", "Özge Acar", "Uğur Çiftçi", "Ebru Sönmez", "Çağlar Yüce"
    ];

    public static async Task InitializeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Database.MigrateAsync();

        // Optik form ayarı yoksa varsayılan (varsayım) düzeni ekle, varsa dokunma
        if (!await db.OptikFormSettings.AnyAsync())
        {
            db.OptikFormSettings.Add(new OptikFormSetting
            {
                StudentNoStart = 0,
                StudentNoLength = 9,
                ExamTypeStart = 9,
                NameStart = 10,
                NameLength = 30,
                AnswersStart = 40,
                AnswersLength = 26,
                BookletInFirstChar = true
            });
            await db.SaveChangesAsync();
        }

        // Veritabanı doluysa hiçbir şey ekleme (kopya oluşmasın)
        if (await db.Users.AnyAsync())
            return;

        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        db.AcademicTerms.Add(term);

        var hasher = new PasswordHasher<User>();
        User CreateUser(string email, string fullName, string employeeNumber, UserRole role)
        {
            var user = new User
            {
                Email = email,
                FullName = fullName,
                EmployeeNumber = employeeNumber,
                Role = role,
                MustChangePassword = true
            };
            user.PasswordHash = hasher.HashPassword(user, DemoPassword);
            return user;
        }

        // E-posta: adın ilk harfi + soyadı (unvansız, Türkçe karakterler İngilizce karşılığıyla)
        // Sicil no: uydurma 5 haneli (şifre sıfırlamada geçici şifrenin parçası)
        var dean = CreateUser("hkaplan@selcuk.edu.tr", "Prof. Dr. Hüseyin Kaplan", "10001", UserRole.Admin);
        var head = CreateUser("myildirim@selcuk.edu.tr", "Prof. Dr. Murat Yıldırım", "10002", UserRole.BolumBaskani);
        var instructor1 = CreateUser("saydogan@selcuk.edu.tr", "Dr. Öğr. Üyesi Şükrü Aydoğan", "10003", UserRole.OgretimUyesi);
        var instructor2 = CreateUser("ekaratas@selcuk.edu.tr", "Dr. Öğr. Üyesi Elif Karataş", "10004", UserRole.OgretimUyesi);
        db.Users.AddRange(dean, head, instructor1, instructor2);

        Course CreateCourse(string code, string name, int classLevel, User instructor)
        {
            var course = new Course
            {
                Code = code,
                Name = name,
                AcademicTerm = term,
                EducationType = EducationType.Normal,
                ClassLevel = classLevel
            };
            course.CourseInstructors.Add(new CourseInstructor { Course = course, User = instructor });
            return course;
        }

        db.Courses.AddRange(
            CreateCourse("3301767", "Bulut Bilişim", 4, instructor1),
            CreateCourse("3301753", "Veri Bilimi", 4, instructor2),
            CreateCourse("3301778", "Büyük Veri Analitiği", 4, head));

        for (var i = 0; i < StudentNames.Length; i++)
        {
            db.Students.Add(new Student
            {
                StudentNumber = (233011001 + i).ToString(),
                FullName = StudentNames[i]
            });
        }

        await db.SaveChangesAsync();
    }
}
