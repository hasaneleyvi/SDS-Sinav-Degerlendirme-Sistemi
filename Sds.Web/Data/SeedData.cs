using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Web.Data;

public static class SeedData
{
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
        var provider = scope.ServiceProvider;
        var db = provider.GetRequiredService<AppDbContext>();

        await db.Database.MigrateAsync();

        // Veritabanı doluysa hiçbir şey ekleme (kopya oluşmasın); sadece eski kayıtların Ad/Soyad alanlarını doldur
        if (await db.Users.AnyAsync())
        {
            // Görev 25/34/36, Faz 4: şablonu olmayan fakülteye hocanın gerçek formu "Fakülte Formu (2026)" (varsayılan) eklenir;
            // eski veritabanında şablonsuz ayar kaydı varsa "Standart Form" uyumluluk şablonuna bağlanır. Şablonu olan fakülteye dokunulmaz.
            await OptikTemplateStore.EnsureAllFacultiesAsync(db);
            await BackfillNamesAsync(db);
            // Görev 36: Rektörlük hesabı yoksa (Görev 36 öncesi veritabanı) oluşturulur; yoksa yedekleme ve fakülte yönetimi kimsede kalmazdı
            await EnsureRectorateAsync(db, provider);
            return;
        }

        // Görev 45-B: temiz kurulum (Production varsayılanı) — sadece temel yapı; ders, öğrenci, sınav, not YOK.
        // Demo verisi Development/Testing'de veya Sds:DemoVerisiYukle=true ise (45-D), yine SADECE boş veritabanında.
        if (!provider.GetRequiredService<StartupSettings>().LoadDemoData)
        {
            await InitialSetupSeeder.SeedAsync(provider, db);
            return;
        }

        // Demo: aktif dönem 2026-2027 Güz + geçmiş (kapalı) dönem 2025-2026 Bahar
        var term = new AcademicTerm { Year = "2026-2027", Semester = Semester.Guz, IsActive = true };
        var pastTerm = new AcademicTerm { Year = "2025-2026", Semester = Semester.Bahar, IsActive = false };
        // Görev 23-C: Dönem Analiz Raporu karşılaştırması için bir dönem daha geriye (kapalı)
        var olderTerm = new AcademicTerm { Year = "2024-2025", Semester = Semester.Guz, IsActive = false };
        db.AcademicTerms.AddRange(term, pastTerm, olderTerm);
        // Her dönemin kendi notlandırma kuralı (varsayılan: Vize %40, Final %60, AA 88 … FF 0)
        // Teknoloji Fakültesi, iki bölüm (adlar ve kişiler uydurmadır). Görev 36: notlandırma kuralları fakülte bazlı
        var faculty = new Faculty { Name = DepartmentService.DefaultFacultyName };
        foreach (var t in new[] { term, pastTerm, olderTerm })
        {
            var rule = GradingRuleService.CreateRule(t, GradeRules.Default);
            rule.Faculty = faculty;
            db.GradingRules.Add(rule);
        }
        var bm = new Department { Name = "Bilgisayar Mühendisliği", Code = "BM", Faculty = faculty };
        var eem = new Department { Name = "Elektrik-Elektronik Mühendisliği", Code = "EEM", Faculty = faculty };
        // Görev 31 (Not 16): Teknoloji Fakültesi'nin diğer iki bölümü — dersi yok (Görev 37: başkanları aşağıda)
        var mm = new Department { Name = "Makine Mühendisliği", Code = "MM", Faculty = faculty };
        var mkt = new Department { Name = "Mekatronik Mühendisliği", Code = "MKT", Faculty = faculty };
        db.Departments.AddRange(bm, eem, mm, mkt);

        // Şifre: Development'ta appsettings.Development.json → "Demo:Sifre" (demo kolaylığı; değişmedi).
        // Görev 45-D: başka ortamda (Production demo) kodda sabit şifre yoktur: Sds:BaslangicSifresi (ortam değişkeni) varsa o,
        // yoksa her hesap rastgele geçici şifre alır (aşağıda konsola bir kez yazılır); ilk girişte değiştirme zorunludur.
        var environment = provider.GetRequiredService<IHostEnvironment>();
        var demoPassword = InitialAccounts.ConfiguredPassword(provider.GetRequiredService<IConfiguration>(), environment, out var passwordProblem);
        if (passwordProblem is not null)
            Console.WriteLine($"UYARI: {passwordProblem}");
        var hasher = new PasswordHasher<User>();
        var generatedPasswords = new Dictionary<User, string>();
        User CreateUser(string email, string title, string firstName, string lastName, string employeeNumber, UserRole role, Department? department)
        {
            var user = new User
            {
                Email = email,
                Title = title,
                FirstName = firstName,
                LastName = lastName,
                FullName = User.BuildFullName(title, firstName, lastName),
                EmployeeNumber = employeeNumber,
                Role = role,
                Department = department,
                MustChangePassword = true
            };
            var password = string.IsNullOrEmpty(demoPassword) ? TemporaryPasswordGenerator.Generate() : demoPassword;
            if (string.IsNullOrEmpty(demoPassword))
                generatedPasswords[user] = password;
            user.PasswordHash = hasher.HashPassword(user, password);
            return user;
        }

        // E-posta: adın ilk harfi + soyadı (unvansız, Türkçe karakterler İngilizce karşılığıyla). Sicil no: uydurma 5 haneli.
        // Görev 38-D: BM'deki öğretim elemanları izin veren GERÇEK hocalar (ad, unvan, e-posta kullanıcının verdiği gibi; soyadı büyük
        // harf). Öğrenciler ve diğer hesaplar (myalin, akurt, coz, karslan, sucar, ftekin, daksoy) sentetik kaldı. Sicil numaraları aynı.
        // Dekanlık (Admin) bir bölüme bağlı değildir; Görev 31 (Not 15): isteğe bağlı "kendi bölümü" ders verebilmek içindir —
        // demo'da hornek BM'de ders verir (üst çubuktaki [Yönetim | Derslerim] anahtarıyla Derslerim'e geçer).
        // Görev 45-C: sunum senaryosunun 5 hesabı temiz kurulumdaki başlangıç hesaplarıyla aynı tanımdan (InitialAccounts)
        User FromInitial(InitialAccount a) => CreateUser(a.Email, a.Title, a.FirstName, a.LastName, a.EmployeeNumber, a.Role, a.InDepartment ? bm : null);
        var dean = FromInitial(InitialAccounts.Dean);
        var head = FromInitial(InitialAccounts.Head);
        var instructor1 = FromInitial(InitialAccounts.Instructor);
        var instructor2 = FromInitial(InitialAccounts.Assistant);
        // Görev 38-D: iki yeni BM öğretim üyesi (sadece Kullanıcılar listesinde ve 2026-2027 Güz derslerinde; sunum senaryosunda yok)
        var alan = CreateUser("salan@selcuk.edu.tr", "Prof. Dr.", "Selahattin", "ALAN", "10016", UserRole.OgretimUyesi, bm);
        var cinar = CreateUser("icinar@selcuk.edu.tr", "Doç. Dr.", "İlkay", "ÇINAR", "10017", UserRole.OgretimUyesi, bm);
        var eemHead = CreateUser("akurt@selcuk.edu.tr", "Prof. Dr.", "Ahmet", "Kurt", "10007", UserRole.BolumBaskani, eem);
        var eemInstructor = CreateUser("coz@selcuk.edu.tr", "Dr. Öğr. Üyesi", "Canan", "Öz", "10008", UserRole.OgretimUyesi, eem);
        // Hiçbir derse atanmamış araştırma görevlisi (yardımcı öğretim elemanı atamasını denemek için)
        var assistant = CreateUser("myalin@selcuk.edu.tr", "Arş. Gör.", "Mert", "Yalın", "10009", UserRole.OgretimUyesi, bm);
        // Görev 37 (Madde 3): başkanı olmayan Teknoloji bölümlerine (MM, MKT) birer sentetik öğretim üyesi, bölüm başkanı olarak
        // (Fakülte Raporu'nda "Bölüm başkanı" sütunu dolu görünsün). Dersleri yok. Adlar hayalidir.
        var mmHead = CreateUser("karslan@selcuk.edu.tr", "Prof. Dr.", "Kemal", "Arslan", "10013", UserRole.BolumBaskani, mm);
        var mktHead = CreateUser("sucar@selcuk.edu.tr", "Doç. Dr.", "Selin", "Uçar", "10014", UserRole.BolumBaskani, mkt);
        db.Users.AddRange(dean, head, instructor1, instructor2, alan, cinar, eemHead, eemInstructor, assistant, mmHead, mktHead);
        // Görev 36: Üniversite Yönetimi (Rektörlük) — bölüme/fakülteye bağlı değil. Her ortamda oluşturulur (yoksa fakülte yönetimi ve
        // yedekleme kimsede kalmaz); şifre Development'ta demo şifresi, diğer ortamlarda rastgele (Dekanlık gibi konsola bir kez yazılır).
        // Görev 38-D: görünen ad kurumun adıdır (kişi adı yok)
        var rectorate = FromInitial(InitialAccounts.Rectorate);
        db.Users.Add(rectorate);
        // Görev 36 demo (SADECE Development): ikinci fakülte, dersi olmayan bir bölüm ve fakültenin Dekanlık hesabı
        Faculty? architecture = null;
        User? architectureDean = null;
        Department? mim = null;
        User? mimHead = null;
        // Görev 38-E (sadece Development): 22 boş fakülte + Teknoloji Fakültesi'nin 2 boş bölümü (DemoFacultyCatalog)
        List<Faculty> catalogFaculties = [];
        List<Department> catalogDepartments = [];
        if (environment.IsDevelopment())
        {
            architecture = new Faculty { Name = "Mimarlık ve Tasarım Fakültesi" };
            mim = new Department { Name = "Mimarlık", Code = "MIM", Faculty = architecture };
            db.Departments.Add(mim);
            architectureDean = CreateUser("ftekin@selcuk.edu.tr", "Prof. Dr.", "Fatma", "Tekin", "10012", UserRole.Admin, null);
            // Görev 37 (Madde 3): Mimarlık bölüm başkanı (sentetik)
            mimHead = CreateUser("daksoy@selcuk.edu.tr", "Prof. Dr.", "Deniz", "Aksoy", "10015", UserRole.BolumBaskani, mim);
            db.Users.AddRange(architectureDean, mimHead);
            (catalogFaculties, catalogDepartments) = DemoFacultyCatalog.Add(db, faculty);
        }

        Course CreateCourse(AcademicTerm courseTerm, Department department, string code, string name, int classLevel, User instructor,
            int? semester = null, int? ects = null)
        {
            var course = new Course
            {
                Code = code,
                Name = name,
                AcademicTerm = courseTerm,
                Department = department,
                EducationType = EducationType.Normal,
                ClassLevel = classLevel,
                CurriculumSemester = semester,
                Ects = ects
            };
            course.CourseInstructors.Add(new CourseInstructor { Course = course, User = instructor });
            return course;
        }

        // Görev 38-D: Bologna'daki gerçek kod / ad / AKTS ile 2026-2027 Güz dersleri (sınavsız, boş). Yarıyıl koddan (3301[yarıyıl]xx),
        // sınıf = yarıyıldan (Bologna aktarımıyla aynı kural). Bu dersler Bologna örnek dosyalarında YOK → karşılaştırma sayıları aynı
        // (Bologna'da olmayan yerel ders sadece listelenir). Kredi verilmediği için boş.
        Course RealCourse(string code, string name, int ects, User instructor)
        {
            var semester = code[4] - '0';
            return CreateCourse(term, bm, code, name, (semester + 1) / 2, instructor, semester, ects);
        }

        static void AddPlan(Course course, PlanComponent[] plan)
        {
            foreach (var item in plan)
                course.PlanItems.Add(new CoursePlanItem { Course = course, Component = item.Component, Sequence = item.Sequence, WeightPercent = item.WeightPercent });
        }

        var pastCloud = CreateCourse(pastTerm, bm, "3301767", "Bulut Bilişim", 4, instructor1);
        var olderCloud = CreateCourse(olderTerm, bm, "3301767", "Bulut Bilişim", 4, instructor1);
        var dataScience = CreateCourse(term, bm, "3301753", "Veri Bilimi", 4, instructor2);
        var circuits = CreateCourse(term, eem, "3302101", "Devre Analizi", 2, eemInstructor);
        // Faz 4: Fakülte Raporu'nda ikinci bölüm de dolu görünsün diye 2025-2026 Bahar'da EEM'nin tamamlanmış Devre Analizi dersi
        // (tek Final %100; aynı sentetik sınıf ve Demo-Veri dosyası)
        var pastCircuits = CreateCourse(pastTerm, eem, "3302101", "Devre Analizi", 2, eemInstructor);
        // Derse özel değerlendirme planları (Görev 23-A). Bulut Bilişim ve Büyük Veri dönemin varsayılan planını kullanır.
        AddPlan(dataScience, [new(ExamType.Vize, 1, 30), new(ExamType.KisaSinav, 1, 10), new(ExamType.Proje, 1, 20), new(ExamType.Final, 1, 40)]);
        AddPlan(circuits, [new(ExamType.Final, 1, 100)]);   // tek final örneği
        AddPlan(pastCircuits, [new(ExamType.Final, 1, 100)]);
        var activeCloud = CreateCourse(term, bm, "3301767", "Bulut Bilişim", 4, instructor1);
        // Görev 40-C: Bulut Bilişim'de otomatik yardımcı YOK (Görev 38-D'de zacar@ vardı); sunumda oinan@ "Yardımcı Ekle" ile atar
        db.Courses.AddRange(
            activeCloud,
            dataScience,
            CreateCourse(term, bm, "3301778", "Büyük Veri Analitiği", 4, head),
            // Görev 31 (Not 15) → Görev 38-D: Dekanlık hesabının verdiği ders (eski kurgusal "Mühendislik Etiği 3301790" yerine)
            RealCourse("3301571", "Makine Öğrenmesi", 4, dean),
            RealCourse("3301353", "Mantık Devreleri-1", 4, head),
            RealCourse("3301570", "Veri Tabanı Programlama", 4, instructor1),
            RealCourse("3301573", "Doğal Dil İşleme Temelleri", 4, instructor2),
            RealCourse("3301352", "İşletim Sistemleri", 4, alan),
            RealCourse("3301567", "Web Tasarımı", 4, alan),
            RealCourse("3301751", "Bilgisayar Mühendisliği Uygulamaları", 4, cinar),
            RealCourse("3301752", "Bilgisayar Mimarisi ve Organizasyonu", 4, cinar),
            circuits,
            pastCloud,
            olderCloud,
            pastCircuits);

        for (var i = 0; i < StudentNames.Length; i++)
        {
            db.Students.Add(new Student
            {
                StudentNumber = (233011001 + i).ToString(),
                FullName = StudentNames[i]
            });
        }

        await db.SaveChangesAsync();

        // Başkanlar ayrı kaydedilir: bölüm ↔ başkan karşılıklı bağlı olduğu için aynı SaveChanges'te eklenemez
        bm.HeadUserId = head.Id;
        eem.HeadUserId = eemHead.Id;
        mm.HeadUserId = mmHead.Id;
        mkt.HeadUserId = mktHead.Id;
        if (mim is not null && mimHead is not null)
            mim.HeadUserId = mimHead.Id;
        // Görev 36: fakültelerin Dekanlık hesapları (Dekanlığın yetki kapsamı bu alandan okunur)
        faculty.DeanUserId = dean.Id;
        if (architecture is not null && architectureDean is not null)
            architecture.DeanUserId = architectureDean.Id;
        await db.SaveChangesAsync();

        // Görev 25/34/36, Faz 4 (Not 24): her fakültenin tek hazır optik şablonu "Fakülte Formu (2026)" (varsayılan)
        await OptikTemplateStore.EnsureAllFacultiesAsync(db);

        // Örnek işlem kayıtları: demo kurulumunda gerçekten yapılanlar (Dekanlık adına). Geçmiş dönem sınavları
        // aşağıda servisler üzerinden girildiği için "Sınav oluşturma/tamamlama" kayıtları ayrıca kendiliğinden düşer.
        var audit = provider.GetRequiredService<IAuditService>();
        foreach (var t in new[] { olderTerm, pastTerm, term })
            await audit.LogAsync(AuditAction.TermCreated, dean.Id, $"Dönem eklendi: {TermLabels.Format(t.Year, t.Semester)} (demo verisi).", AuditTargets.Term, t.Id);
        await audit.LogAsync(AuditAction.TermActivated, dean.Id, $"Aktif dönem: {TermLabels.Format(term.Year, term.Semester)} (demo verisi).", AuditTargets.Term, term.Id);
        foreach (var (department, departmentHead) in new (Department, User?)[] { (bm, head), (eem, eemHead), (mm, mmHead), (mkt, mktHead) })
        {
            await audit.LogAsync(AuditAction.DepartmentCreated, dean.Id, $"Bölüm eklendi: {department.Name} ({department.Code}) (demo verisi).",
                AuditTargets.Department, department.Id, department.Id);
            if (departmentHead is null)
                continue;
            await audit.LogAsync(AuditAction.DepartmentHeadAssigned, dean.Id, $"{department.Name} bölüm başkanı: {departmentHead.FullName} (demo verisi).",
                AuditTargets.Department, department.Id, department.Id);
        }

        foreach (var f in new[] { faculty, architecture }.OfType<Faculty>())
        {
            var facultyDean = f == faculty ? dean : architectureDean!;
            await audit.LogAsync(AuditAction.FacultyCreated, rectorate.Id, $"Fakülte eklendi: {f.Name} (demo verisi).", AuditTargets.Faculty, f.Id);
            await audit.LogAsync(AuditAction.FacultyDeanAssigned, rectorate.Id,
                $"{f.Name} Dekanlık hesabı: {facultyDean.FullName} ({facultyDean.Email}) (demo verisi).", AuditTargets.Faculty, f.Id);
        }
        // Görev 38-E (sadece Development): boş fakülteler (Dekanlık ataması yok) ve Teknoloji Fakültesi'nin boş bölümleri
        foreach (var f in catalogFaculties)
            await audit.LogAsync(AuditAction.FacultyCreated, rectorate.Id, $"Fakülte eklendi: {f.Name} (demo verisi).", AuditTargets.Faculty, f.Id);
        foreach (var department in catalogDepartments)
            await audit.LogAsync(AuditAction.DepartmentCreated, dean.Id, $"Bölüm eklendi: {department.Name} ({department.Code}) (demo verisi).",
                AuditTargets.Department, department.Id, department.Id);

        // Demo şifresi yoksa (Production demo, Görev 45-D): sunum senaryosunun 5 rol hesabının geçici şifresi bir kez konsola yazılır
        // (ortak şifre ayardan geldiyse şifre yazılmaz). Diğer demo hesaplarının şifresini Dekanlık / Rektörlük "Şifreyi Sıfırla" ile verir.
        foreach (var (account, user) in new[] { (InitialAccounts.Rectorate, rectorate), (InitialAccounts.Dean, dean), (InitialAccounts.Head, head),
                     (InitialAccounts.Instructor, instructor1), (InitialAccounts.Assistant, instructor2) })
        {
            if (generatedPasswords.TryGetValue(user, out var generated))
                Console.WriteLine(InitialAccounts.ConsoleLine(account, generated));
            else if (!environment.IsDevelopment())
                Console.WriteLine(InitialAccounts.ConsoleLine(account, null));
        }

        // Geçmiş dönemde tamamlanmış Vize ve Final (örnek dosyalarla, servisler üzerinden)
        // Faz 4 (Not 25): kaynak dosyalar SampleFiles/Demo-Veri (Fakülte Formu düzeni)
        var sampleDir = Path.Combine(provider.GetRequiredService<IWebHostEnvironment>().ContentRootPath, "SampleFiles", DemoPastTermSeeder.DemoFolder);
        await SeedPastExamAsync(provider, db, pastTerm, term, pastCloud.Id, instructor1.Id, sampleDir);
        await SeedPastCircuitsAsync(provider, db, pastTerm, term, pastCircuits.Id, eemInstructor.Id, sampleDir);
        await SeedOlderExamAsync(provider, db, olderTerm, term, olderCloud.Id, instructor1.Id, sampleDir);
        // Görev 30-A: soru bankası demosu — iki dönemin Ara Sınavına soru metinleri (bazıları aynı); puanlar değişmez
        await DemoQuestionBankSeeder.SeedAsync(db, olderCloud.Id, pastCloud.Id);

        // Görev 28-C (MÜDEK), Faz 4: 2024-2025 Güz'de kararlaştırılıp 2025-2026 Bahar'da uygulanmış örnek iyileştirme eylemi (ÖÇ3).
        // Etki kaydedilmez; Sürekli İyileştirme sayfası açılınca iki dönemin ÖÇ3 başarısından hesaplanır:
        // Güz %61,8 (47/76; ÖÇ3 sadece 17, 20, 23. sorularla ölçüldü) → Bahar %86,8 (66/76), fark +25,0.
        db.ImprovementActions.Add(new ImprovementAction
        {
            CourseId = olderCloud.Id,
            ApplyTermId = pastTerm.Id,
            OutcomeCode = "ÖÇ3",
            QuestionNos = "17, 20, 23",
            Text = "ÖÇ3 (bulut uygulama mimarisi) başarısı %61,8 kaldı: derse bir ölçeklenebilir mimari tasarım örneği ve haftalık uygulama "
                + "ödevi eklenecek; ÖÇ3 sınavlarda daha fazla soruyla ölçülecek.",
            Status = ImprovementActionStatus.Uygulandi,
            Responsible = instructor1.FullName,
            Notes = "2024-2025 Güz dönem sonu değerlendirmesinde kararlaştırıldı; 2025-2026 Bahar'da uygulandı (mimari örnek + 6 haftalık ödev).",
            Source = "Elle",
            CreatedByUserId = instructor1.Id,
            CreatedByName = instructor1.FullName
        });
        await db.SaveChangesAsync();
        await audit.LogAsync(AuditAction.ImprovementActionCreated, instructor1.Id,
            "İyileştirme eylemi eklendi: 3301767 Bulut Bilişim (2024-2025 Güz): ÖÇ3, uygulama 2025-2026 Bahar (demo verisi).",
            AuditTargets.Course, olderCloud.Id, bm.Id);

        // Görev 41-D: geçmiş dönemlerin değerlendirmesi tamamlanmış dersleri Bölüm Başkanlığına GÖNDERİLMİŞ (Bölüm/Fakülte Raporu ve
        // referans değerler aynı kalsın: 63,20 / %82,5; EEM 65,60). Aktif dönem (2026-2027 Güz) dersleri Taslak (kayıt yok).
        foreach (var (course, by) in new[] { (pastCloud, instructor1), (olderCloud, instructor1), (pastCircuits, eemInstructor) })
        {
            db.ReportSubmissions.Add(new ReportSubmission
            {
                CourseId = course.Id, Status = ReportSubmissionStatus.Gonderildi, SubmittedByUserId = by.Id,
                SubmittedAt = DateTime.UtcNow, SubmissionCount = 1
            });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// 2024-2025 Güz Bulut Bilişim (karşılaştırma + Faz 4 MÜDEK demosu): aynı örnek dosyalar ters sırayla kullanılır
    /// (Vize = optik-final-ornek.txt, Final = optik-ornek.txt) → 2025-2026 Bahar'dan farklı sayılar. ÖÇ3 metni farklıdır ve
    /// ÖÇ3 sadece 17, 20, 23. sorularla ölçülmüştür (<see cref="DemoPastTermSeeder.CreateOlderTermExamsAsync"/>).
    /// </summary>
    private static Task SeedOlderExamAsync(IServiceProvider provider, AppDbContext db,
        AcademicTerm olderTerm, AcademicTerm activeTerm, int courseId, int instructorId, string sampleDir) =>
        RunInTermAsync(db, olderTerm, activeTerm, sampleDir,
            () => DemoPastTermSeeder.CreateOlderTermExamsAsync(provider, courseId, instructorId, sampleDir));

    /// <summary>2025-2026 Bahar Bulut Bilişim: tamamlanmış Vize (optik-ornek.txt) ve Final (optik-final-ornek.txt).</summary>
    private static Task SeedPastExamAsync(IServiceProvider provider, AppDbContext db,
        AcademicTerm pastTerm, AcademicTerm activeTerm, int courseId, int instructorId, string sampleDir) =>
        RunInTermAsync(db, pastTerm, activeTerm, sampleDir, async () =>
        {
            await DemoPastTermSeeder.CreateCompletedVizeAsync(provider, courseId, instructorId, sampleDir);
            await DemoPastTermSeeder.CreateCompletedFinalAsync(provider, courseId, instructorId, sampleDir);
        });

    /// <summary>ÖÇ metinleri Bologna örneğindeki Devre Analizi çıktılarıyla aynı (+ bir üçüncü çıktı).</summary>
    private static readonly string[] CircuitOutcomeTexts =
    [
        "Temel devre yasalarını uygular.",
        "Doğru ve alternatif akım devrelerini analiz eder.",
        "Devre analiz yöntemlerini (düğüm, çevre, Thevenin) karşılaştırarak uygun olanı seçer."
    ];

    /// <summary>
    /// Faz 4: 2025-2026 Bahar EEM Devre Analizi — tek Final (%100), optik-final-ornek.txt ile (Bulut Bilişim Final'iyle aynı cevaplar;
    /// sentetik). Bölüm/Fakülte Raporu'nda ikinci bölüm dolu görünsün diye. Bulut Bilişim değerleri bundan etkilenmez.
    /// </summary>
    private static Task SeedPastCircuitsAsync(IServiceProvider provider, AppDbContext db,
        AcademicTerm pastTerm, AcademicTerm activeTerm, int courseId, int instructorId, string sampleDir) =>
        RunInTermAsync(db, pastTerm, activeTerm, sampleDir,
            () => DemoPastTermSeeder.CreateCompletedExamAsync(provider, courseId, instructorId, sampleDir,
                ExamType.Final, DemoPastTermSeeder.FinalOptikFile, CircuitOutcomeTexts));

    /// <summary>
    /// Servisler kapalı dönemde değişikliği reddeder; bu yüzden sınav girilirken geçmiş dönem geçici olarak
    /// aktif yapılır, sonra (hata olsa da) asıl aktif dönem geri yüklenir. Örnek dosyalar yoksa hiçbir şey yapılmaz.
    /// </summary>
    private static async Task RunInTermAsync(AppDbContext db, AcademicTerm term, AcademicTerm activeTerm, string sampleDir, Func<Task> seed)
    {
        if (!File.Exists(Path.Combine(sampleDir, DemoPastTermSeeder.VizeOptikFile))
            || !File.Exists(Path.Combine(sampleDir, DemoPastTermSeeder.FinalOptikFile))
            || !File.Exists(Path.Combine(sampleDir, DemoPastTermSeeder.ClassListFile)))
        {
            Console.WriteLine("Örnek dosyalar bulunamadı (SampleFiles/Demo-Veri); geçmiş dönem sınavı eklenmedi.");
            return;
        }

        await SetActiveTermAsync(db, term.Id);
        try
        {
            await seed();
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }
        finally
        {
            await SetActiveTermAsync(db, activeTerm.Id);
        }
    }

    public const string RectorateEmail = "rektorluk@selcuk.edu.tr";
    public const string RectorateEmployeeNumber = "10011";
    // Görev 38-D: Rektörlük hesabının görünen adı kurumun adıdır (kişi adı yok): "Selçuk Üniversitesi Rektörlüğü"
    public const string RectorateFirstName = "Selçuk Üniversitesi";
    public const string RectorateLastName = "Rektörlüğü";

    /// <summary>
    /// Görev 36: Rektörlük hesabı yoksa oluşturur (Görev 36 öncesi veritabanı). E-posta veya sicil no başkasında kayıtlıysa dokunmaz.
    /// Şifre: Development'ta demo şifresi, diğer ortamlarda rastgele geçici şifre (konsola bir kez yazılır). İlk girişte değiştirme zorunlu.
    /// </summary>
    private static async Task EnsureRectorateAsync(AppDbContext db, IServiceProvider provider)
    {
        if (await db.Users.AnyAsync(u => u.Role == UserRole.Rektorluk || u.Email == RectorateEmail || u.EmployeeNumber == RectorateEmployeeNumber))
            return;
        // Görev 45-C: şifre kaynağı başlangıç hesaplarıyla aynı (Development: Demo:Sifre; diğer: Sds:BaslangicSifresi, yoksa rastgele)
        var configured = InitialAccounts.ConfiguredPassword(provider.GetRequiredService<IConfiguration>(),
            provider.GetRequiredService<IHostEnvironment>(), out var problem);
        if (problem is not null)
            Console.WriteLine($"UYARI: {problem}");
        var generated = configured is null ? TemporaryPasswordGenerator.Generate() : null;
        db.Users.Add(InitialAccounts.CreateUser(InitialAccounts.Rectorate, null, configured ?? generated!));
        await db.SaveChangesAsync();
        if (generated is not null || !provider.GetRequiredService<IHostEnvironment>().IsDevelopment())
            Console.WriteLine(InitialAccounts.ConsoleLine(InitialAccounts.Rectorate, generated));
    }

    private static Task SetActiveTermAsync(AppDbContext db, int termId) =>
        db.AcademicTerms.ExecuteUpdateAsync(s => s.SetProperty(t => t.IsActive, t => t.Id == termId));

    // Eski unvanlar (en uzun önce denenir: "Öğr. Gör. Dr." "Öğr. Gör."den önce)
    private static readonly string[] KnownTitles =
        UserManagementService.Titles.Where(t => t.Length > 0).OrderByDescending(t => t.Length).ToArray();

    /// <summary>Ad/Soyad alanları eklenmeden önce oluşturulmuş kullanıcılar: FullName'den unvan, ad ve soyad çıkarılır.</summary>
    private static async Task BackfillNamesAsync(AppDbContext db)
    {
        var users = await db.Users.Where(u => u.FirstName == "" && u.FullName != "").ToListAsync();
        foreach (var user in users)
        {
            var rest = user.FullName.Trim();
            var title = KnownTitles.FirstOrDefault(t => rest.StartsWith(t + " ", StringComparison.Ordinal)) ?? string.Empty;
            rest = rest[title.Length..].Trim();
            var lastSpace = rest.LastIndexOf(' ');
            user.Title = title;
            user.FirstName = lastSpace < 0 ? rest : rest[..lastSpace];
            user.LastName = lastSpace < 0 ? string.Empty : rest[(lastSpace + 1)..];
        }
        if (users.Count > 0)
            await db.SaveChangesAsync();
    }
}
