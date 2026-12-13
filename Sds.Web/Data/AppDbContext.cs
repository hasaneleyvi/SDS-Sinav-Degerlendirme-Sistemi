using Microsoft.EntityFrameworkCore;
using Sds.Web.Data.Entities;

namespace Sds.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<AcademicTerm> AcademicTerms => Set<AcademicTerm>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CourseInstructor> CourseInstructors => Set<CourseInstructor>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<Exam> Exams => Set<Exam>();
    public DbSet<OptikRecord> OptikRecords => Set<OptikRecord>();
    public DbSet<ClassListEntry> ClassListEntries => Set<ClassListEntry>();
    public DbSet<AnswerKeyItem> AnswerKeyItems => Set<AnswerKeyItem>();
    public DbSet<OptikFormSetting> OptikFormSettings => Set<OptikFormSetting>();
    public DbSet<OptikTemplate> OptikTemplates => Set<OptikTemplate>();
    public DbSet<StudentMatch> StudentMatches => Set<StudentMatch>();
    public DbSet<ExamScore> ExamScores => Set<ExamScore>();
    public DbSet<ScoreAdjustment> ScoreAdjustments => Set<ScoreAdjustment>();
    public DbSet<PasswordResetRequest> PasswordResetRequests => Set<PasswordResetRequest>();
    public DbSet<BookletQuestionMap> BookletQuestionMaps => Set<BookletQuestionMap>();
    public DbSet<LearningOutcome> LearningOutcomes => Set<LearningOutcome>();
    public DbSet<OutcomeQuestion> OutcomeQuestions => Set<OutcomeQuestion>();
    public DbSet<ExamQuestion> ExamQuestions => Set<ExamQuestion>();
    public DbSet<QuestionScore> QuestionScores => Set<QuestionScore>();
    public DbSet<GradingRule> GradingRules => Set<GradingRule>();
    public DbSet<LetterGradeThreshold> LetterGradeThresholds => Set<LetterGradeThreshold>();
    public DbSet<DefaultPlanItem> DefaultPlanItems => Set<DefaultPlanItem>();
    public DbSet<CoursePlanItem> CoursePlanItems => Set<CoursePlanItem>();
    public DbSet<Faculty> Faculties => Set<Faculty>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ErrorLog> ErrorLogs => Set<ErrorLog>();
    public DbSet<GradeChangeLog> GradeChangeLogs => Set<GradeChangeLog>();
    public DbSet<AiRequestLog> AiRequestLogs => Set<AiRequestLog>();
    public DbSet<ExamQuestionFile> ExamQuestionFiles => Set<ExamQuestionFile>();
    public DbSet<BookletQuestion> BookletQuestions => Set<BookletQuestion>();
    public DbSet<OutcomeSuggestion> OutcomeSuggestions => Set<OutcomeSuggestion>();
    public DbSet<ImprovementSuggestion> ImprovementSuggestions => Set<ImprovementSuggestion>();
    public DbSet<ExamEvaluation> ExamEvaluations => Set<ExamEvaluation>();
    public DbSet<ImprovementAction> ImprovementActions => Set<ImprovementAction>();
    public DbSet<QuestionBankLink> QuestionBankLinks => Set<QuestionBankLink>();
    public DbSet<ReportSubmission> ReportSubmissions => Set<ReportSubmission>();
    /// <summary>Görev 42-C: yapay zekâ sağlayıcı ayarı (tek satır; API anahtarı DataProtection ile şifreli).</summary>
    public DbSet<AiProviderSetting> AiProviderSettings => Set<AiProviderSetting>();
    public DbSet<UserTourView> UserTourViews => Set<UserTourView>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(e =>
        {
            e.HasIndex(x => x.Email).IsUnique();
            // Sicil no da benzersizdir (kullanıcı yönetimi sunucuda ayrıca kontrol eder)
            e.HasIndex(x => x.EmployeeNumber).IsUnique();
            e.Property(x => x.Role).HasConversion<string>();
            e.Property(x => x.Title).HasMaxLength(50);
            e.Property(x => x.FirstName).HasMaxLength(100);
            e.Property(x => x.LastName).HasMaxLength(100);
            // Kullanıcılar ve bölümler silinmez; Restrict yanlışlıkla toplu silmeyi engeller
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            // Görev 42-E: dekan yardımcısı (ek Dekanlık hesabı) — fakülte silinmez
            e.HasOne(x => x.DeputyFaculty).WithMany().HasForeignKey(x => x.DeputyFacultyId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Faculty>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(150);
            e.HasIndex(x => x.Name).IsUnique();
            // Görev 36: bir hesap en fazla bir fakültenin Dekanlığıdır (NULL değerler benzersizlik kuralına takılmaz)
            e.HasIndex(x => x.DeanUserId).IsUnique();
            e.HasOne(x => x.DeanUser).WithMany().HasForeignKey(x => x.DeanUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Department>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(150);
            e.Property(x => x.Code).HasMaxLength(10);
            // Bir fakültede aynı ad veya kod iki kez kullanılamaz
            e.HasIndex(x => new { x.FacultyId, x.Name }).IsUnique();
            e.HasIndex(x => new { x.FacultyId, x.Code }).IsUnique();
            // Bir kişi en fazla bir bölümün başkanıdır (NULL değerler benzersizlik kuralına takılmaz)
            e.HasIndex(x => x.HeadUserId).IsUnique();
            e.HasOne(x => x.Faculty).WithMany(f => f.Departments).HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.HeadUser).WithMany().HasForeignKey(x => x.HeadUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AcademicTerm>(e =>
        {
            e.HasIndex(x => new { x.Year, x.Semester }).IsUnique();
            e.Property(x => x.Semester).HasConversion<string>();
        });

        modelBuilder.Entity<Course>(e =>
        {
            e.HasIndex(x => new { x.Code, x.AcademicTermId, x.EducationType }).IsUnique();
            e.Property(x => x.EducationType).HasConversion<string>();
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.AcademicTerm)
                .WithMany(t => t.Courses)
                .HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CourseInstructor>(e =>
        {
            e.HasKey(x => new { x.CourseId, x.UserId });
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Course).WithMany(c => c.CourseInstructors).HasForeignKey(x => x.CourseId);
            e.HasOne(x => x.User).WithMany(u => u.CourseInstructors).HasForeignKey(x => x.UserId);
        });

        modelBuilder.Entity<Student>(e =>
        {
            e.HasIndex(x => x.StudentNumber).IsUnique();
        });

        modelBuilder.Entity<Exam>(e =>
        {
            // Bir derste aynı bileşen + sıra no'dan (örn. Kısa Sınav 2) yalnızca bir sınav olabilir
            e.HasIndex(x => new { x.CourseId, x.ExamType, x.Sequence }).IsUnique();
            e.Property(x => x.Sequence).HasDefaultValue(1);
            e.Property(x => x.ExamType).HasConversion<string>();
            e.Property(x => x.Format).HasConversion<string>();
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.OptikFileName).HasMaxLength(260);
            e.Property(x => x.ClassListFileNames).HasMaxLength(2000);
            e.Property(x => x.ClassListSheetName).HasMaxLength(31);
            e.Property(x => x.ClassListHeaders).HasMaxLength(500);
            // Sınavın kullandığı optik şablon sürümü (sürümler silinmez)
            e.HasOne(x => x.OptikFormSetting).WithMany().HasForeignKey(x => x.OptikFormSettingId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Course)
                .WithMany()
                .HasForeignKey(x => x.CourseId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Optik şablonu işaret karakterleri (Görev 25-A); mevcut kayıtlar varsayılanı alır (boşluk ve '-', çift '*')
        modelBuilder.Entity<OptikFormSetting>(e =>
        {
            e.Property(x => x.BlankChars).HasMaxLength(20).HasDefaultValue(" -");
            e.Property(x => x.DoubleMarkChar).HasMaxLength(1).HasDefaultValue("*");
            // Görev 34: mevcut şablonlara varsayılan anahtar numarası (boş numaralı satırlar zaten anahtar sayılıyordu)
            e.Property(x => x.KeyLineStudentNo).HasMaxLength(50).HasDefaultValue(OptikFormSetting.DefaultKeyLineStudentNo);
            // Görev 25-C: şablon sürümleri silinmez (Restrict)
            e.Property(x => x.Version).HasDefaultValue(1);
            e.Ignore(x => x.IsCurrent);
            e.HasIndex(x => new { x.OptikTemplateId, x.Version }).IsUnique();
            e.HasOne(x => x.OptikTemplate).WithMany(t => t.Versions).HasForeignKey(x => x.OptikTemplateId).OnDelete(DeleteBehavior.Restrict);
        });

        // Görev 25-B: optik şablonları (silinmez, pasif yapılır)
        modelBuilder.Entity<OptikTemplate>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            // Görev 36: ad fakülte içinde benzersiz (her fakültenin kendi "Fakülte Formu (2026)" şablonu olabilir)
            e.HasIndex(x => new { x.FacultyId, x.Name }).IsUnique();
            e.HasOne(x => x.Faculty).WithMany().HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Restrict);
        });

        // Sınav silinirse ona bağlı dosya ve anahtar kayıtları da silinir
        modelBuilder.Entity<OptikRecord>(e =>
        {
            e.HasIndex(x => x.ExamId);
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ClassListEntry>(e =>
        {
            e.HasIndex(x => x.ExamId);
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AnswerKeyItem>(e =>
        {
            e.HasIndex(x => new { x.ExamId, x.Booklet, x.QuestionNo }).IsUnique();
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        // Bir optik satırı ve bir liste öğrencisi en fazla bir kez eşleşebilir
        modelBuilder.Entity<StudentMatch>(e =>
        {
            e.HasIndex(x => new { x.ExamId, x.OptikRecordId }).IsUnique();
            e.HasIndex(x => new { x.ExamId, x.StudentNumber }).IsUnique();
            e.Property(x => x.Method).HasConversion<string>();
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.OptikRecord).WithMany().HasForeignKey(x => x.OptikRecordId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExamScore>(e =>
        {
            e.HasIndex(x => new { x.ExamId, x.StudentNumber }).IsUnique();
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ScoreAdjustment>(e =>
        {
            e.HasIndex(x => new { x.ExamId, x.StudentNumber }).IsUnique();
            e.Property(x => x.ManualNote).HasMaxLength(200);
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        // Bir kitapçıkta her soru ve her A karşılığı en fazla bir kez kullanılır (tekrar yok)
        modelBuilder.Entity<BookletQuestionMap>(e =>
        {
            e.HasIndex(x => new { x.ExamId, x.Booklet, x.QuestionNo }).IsUnique();
            e.HasIndex(x => new { x.ExamId, x.Booklet, x.AQuestionNo }).IsUnique();
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LearningOutcome>(e =>
        {
            e.HasIndex(x => new { x.CourseId, x.Code });
            e.Property(x => x.Text).HasMaxLength(500);
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(20).HasDefaultValue(OutcomeSource.Manuel);
            e.Property(x => x.Version).HasDefaultValue(1);
            e.Ignore(x => x.IsCurrent);
            e.HasOne(x => x.Course).WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Cascade);
        });

        // Çıktı silinince sınavlardaki ilişkileri de silinir
        modelBuilder.Entity<OutcomeQuestion>(e =>
        {
            e.HasIndex(x => new { x.ExamId, x.LearningOutcomeId, x.QuestionNo }).IsUnique();
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20).HasDefaultValue(OutcomeLinkRole.Birincil);
            e.Property(x => x.WeightPercent).HasDefaultValue(100);
            e.Property(x => x.Rationale).HasMaxLength(500);
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(20).HasDefaultValue(OutcomeLinkSource.OgretimElemani);
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.LearningOutcome).WithMany().HasForeignKey(x => x.LearningOutcomeId).OnDelete(DeleteBehavior.Cascade);
        });

        // Açık uçlu sınav: soru puanları ve öğrenci × soru puanları (sınav silinince silinir)
        modelBuilder.Entity<ExamQuestion>(e =>
        {
            e.HasIndex(x => new { x.ExamId, x.QuestionNo }).IsUnique();
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<QuestionScore>(e =>
        {
            e.HasIndex(x => new { x.ExamId, x.StudentNumber, x.QuestionNo }).IsUnique();
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        // Her dönemin tek notlandırma kuralı vardır; dönemler silinmediği için Restrict
        modelBuilder.Entity<GradingRule>(e =>
        {
            // Görev 36: her fakültenin her dönem için tek kuralı (fakülte bazlı notlandırma kuralları)
            e.HasIndex(x => new { x.AcademicTermId, x.FacultyId }).IsUnique();
            e.HasOne(x => x.Faculty).WithMany().HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        });

        // Değerlendirme planı satırları: varsayılan (dönemin kuralına bağlı) ve derse özel. Bileşen + sıra no benzersiz.
        modelBuilder.Entity<DefaultPlanItem>(e =>
        {
            e.HasIndex(x => new { x.GradingRuleId, x.Component, x.Sequence }).IsUnique();
            e.Property(x => x.Component).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.GradingRule).WithMany(r => r.PlanItems).HasForeignKey(x => x.GradingRuleId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CoursePlanItem>(e =>
        {
            e.HasIndex(x => new { x.CourseId, x.Component, x.Sequence }).IsUnique();
            e.Property(x => x.Component).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Course).WithMany(c => c.PlanItems).HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LetterGradeThreshold>(e =>
        {
            e.HasIndex(x => new { x.GradingRuleId, x.Letter }).IsUnique();
            e.Property(x => x.Letter).HasMaxLength(2);
            e.HasOne(x => x.GradingRule).WithMany(r => r.Letters).HasForeignKey(x => x.GradingRuleId).OnDelete(DeleteBehavior.Cascade);
        });

        // İşlem kaydı: kullanıcıya/bölüme yabancı anahtar YOK (kayıt, hedef değişse de olduğu gibi kalır);
        // filtrelenen sütunlarda indeks var
        modelBuilder.Entity<AuditLog>(e =>
        {
            e.Property(x => x.Action).HasConversion<string>().HasMaxLength(50);
            e.Property(x => x.UserName).HasMaxLength(200);
            e.Property(x => x.TargetType).HasMaxLength(50);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.Action);
            e.HasIndex(x => x.DepartmentId);
            e.HasIndex(x => x.FacultyId);
        });

        // Not değişikliği geçmişi: sınava bağlı (sınav silinince silinir); geri alma satırı eskisini gösterir
        modelBuilder.Entity<GradeChangeLog>(e =>
        {
            e.HasIndex(x => new { x.ExamId, x.StudentNumber });
            e.HasIndex(x => x.OperationGroupId);
            e.HasIndex(x => x.RevertedLogId);
            e.Property(x => x.Field).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.UserName).HasMaxLength(200);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        // Soru dosyası (Görev 26): kitapçık başına bir dosya; sınav silinince silinir
        modelBuilder.Entity<ExamQuestionFile>(e =>
        {
            e.HasIndex(x => new { x.ExamId, x.Booklet }).IsUnique();
            e.Property(x => x.Booklet).HasMaxLength(1);
            e.Property(x => x.FileName).HasMaxLength(255);
            e.Property(x => x.ContentType).HasMaxLength(100);
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        // Kitapçık soruları: metin + seçenekler + yapay zekâ önerisi + onay (Görev 26)
        modelBuilder.Entity<BookletQuestion>(e =>
        {
            e.HasIndex(x => new { x.ExamId, x.Booklet, x.QuestionNo }).IsUnique();
            e.Property(x => x.Booklet).HasMaxLength(1);
            e.Property(x => x.AiStatus).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.AiAnswer).HasMaxLength(5);
            e.Property(x => x.ApprovedAnswer).HasMaxLength(5);
            e.Property(x => x.AiNote).HasMaxLength(500);
            e.Property(x => x.AiModel).HasMaxLength(150);
            e.Ignore(x => x.Options);
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        // Yapay zekâ soru–çıktı önerisi (Görev 27): taslak + öğretim elemanı kararı; sınav silinince silinir
        // Öğrenme çıktısı başarı eşiği (Görev 27): eski kurallar %50 ile başlar (önceki sabit değer)
        modelBuilder.Entity<GradingRule>().Property(x => x.OutcomeThresholdPercent).HasDefaultValue(50);
        modelBuilder.Entity<GradingRule>().Property(x => x.RepeatDropThresholdPoints).HasDefaultValue(10);

        modelBuilder.Entity<OutcomeSuggestion>(e =>
        {
            e.HasIndex(x => new { x.ExamId, x.QuestionNo }).IsUnique();
            e.Property(x => x.SuggestedLinks).HasMaxLength(500);
            e.Property(x => x.SuggestedSummary).HasMaxLength(500);
            e.Property(x => x.Rationale).HasMaxLength(500);
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.AiModel).HasMaxLength(150);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.AppliedLinks).HasMaxLength(500);
            e.Property(x => x.CorrectionLabel).HasMaxLength(1000);
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        // Yapay zekâ iyileştirme önerisi (Görev 28): sınav silinince silinir; tür/öncelik/durum adıyla saklanır
        modelBuilder.Entity<ImprovementSuggestion>(e =>
        {
            e.HasIndex(x => new { x.ExamId, x.OrderNo });
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.AiText).HasMaxLength(1000);
            e.Property(x => x.Rationale).HasMaxLength(1000);
            e.Property(x => x.EvidenceJson).HasMaxLength(2000);
            e.Property(x => x.AiModel).HasMaxLength(150);
            e.Property(x => x.DataFingerprint).HasMaxLength(64);
            e.Property(x => x.EditedText).HasMaxLength(1000);
            e.Property(x => x.DecidedByName).HasMaxLength(200);
            e.Ignore(x => x.FinalText);
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        // Sınavın Değerlendirmesi (Görev 28-B): sınav başına bir metin
        modelBuilder.Entity<ExamEvaluation>(e =>
        {
            e.HasIndex(x => x.ExamId).IsUnique();
            e.Property(x => x.Text).HasMaxLength(8000);
            e.Property(x => x.UpdatedByName).HasMaxLength(200);
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.AiDraftText).HasMaxLength(8000);
            e.Property(x => x.AiModel).HasMaxLength(200);
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        // Sürekli iyileştirme eylemi (Görev 28-C): ders ve dönem silinmez (Restrict); kaynak sınav silinirse bağlantı boşalır
        modelBuilder.Entity<ImprovementAction>(e =>
        {
            e.HasIndex(x => x.CourseId);
            e.Property(x => x.Text).HasMaxLength(1000);
            e.Property(x => x.OutcomeCode).HasMaxLength(20);
            e.Property(x => x.QuestionNos).HasMaxLength(100);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Responsible).HasMaxLength(200);
            e.Property(x => x.Notes).HasMaxLength(2000);
            e.Property(x => x.Source).HasMaxLength(300);
            e.Property(x => x.CreatedByName).HasMaxLength(200);
            e.Property(x => x.UpdatedByName).HasMaxLength(200);
            e.HasOne(x => x.Course).WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ApplyTerm).WithMany().HasForeignKey(x => x.ApplyTermId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Exam>().WithMany().HasForeignKey(x => x.SourceExamId).OnDelete(DeleteBehavior.SetNull);
        });

        // Görev 41-D: rapor gönderimi — ders kaydı (ders + dönem) başına bir satır; ders dönemden kaldırılırsa silinir
        modelBuilder.Entity<ReportSubmission>(e =>
        {
            e.HasIndex(x => x.CourseId).IsUnique();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.RevisionNote).HasMaxLength(2000);
            e.HasOne(x => x.Course).WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.SubmittedByUser).WithMany().HasForeignKey(x => x.SubmittedByUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.RevisionRequestedByUser).WithMany().HasForeignKey(x => x.RevisionRequestedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        // Soru bankası elle bağlama / ayırma (Görev 30-A): sınav + A soru no başına en fazla bir satır; sınav silinince silinir
        modelBuilder.Entity<QuestionBankLink>(e =>
        {
            e.HasIndex(x => new { x.ExamId, x.QuestionNo }).IsUnique();
            e.Property(x => x.BankKey).HasMaxLength(64);
            e.Property(x => x.CreatedByName).HasMaxLength(200);
            e.HasOne(x => x.Exam).WithMany().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        // Hızlı Tur görüldü kaydı (Görev 33, 44-A): kullanıcı + tur başına bir satır; kullanıcı silinirse satır da silinir
        modelBuilder.Entity<UserTourView>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.TourKey }).IsUnique();
            e.Property(x => x.TourKey).HasMaxLength(40);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // Yapay zekâ istek kaydı (Görev 26): sınava/kullanıcıya yabancı anahtar YOK (sınav silinse de kayıt kalır)
        modelBuilder.Entity<AiRequestLog>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.UserName).HasMaxLength(200);
            e.Property(x => x.ExamLabel).HasMaxLength(300);
            e.Property(x => x.Purpose).HasMaxLength(100);
            e.Property(x => x.Provider).HasMaxLength(50);
            e.Property(x => x.ModelName).HasMaxLength(100);
            e.Property(x => x.ModelVersion).HasMaxLength(50);
            e.Property(x => x.MaskedSummary).HasMaxLength(200);
            e.Property(x => x.ErrorMessage).HasMaxLength(1000);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.ExamId);
        });

        modelBuilder.Entity<ErrorLog>(e =>
        {
            e.Property(x => x.Path).HasMaxLength(500);
            e.Property(x => x.Message).HasMaxLength(2000);
            e.Property(x => x.Level).HasMaxLength(20);
            e.HasIndex(x => x.CreatedAt);
        });

        // Talep eden ve işlemi yapan aynı tablodaki iki ayrı kullanıcıdır
        modelBuilder.Entity<PasswordResetRequest>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.Status });
            e.Property(x => x.Status).HasConversion<string>();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.ProcessedBy).WithMany().HasForeignKey(x => x.ProcessedByUserId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
