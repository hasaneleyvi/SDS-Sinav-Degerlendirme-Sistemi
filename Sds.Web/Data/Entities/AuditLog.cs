namespace Sds.Web.Data.Entities;

/// <summary>
/// Denetim kaydına yazılan işlem türleri (Yönerge Bölüm 6). Veritabanında adıyla (string) saklanır,
/// böylece yeni tür eklemek migration gerektirmez. Türkçe adları <c>AuditLabels.ActionName</c> verir.
/// </summary>
public enum AuditAction
{
    LoginSucceeded,
    LoginFailed,
    Logout,
    PasswordChanged,
    PasswordReset,
    PasswordRequestApproved,
    PasswordRequestRejected,
    UserCreated,
    UserUpdated,
    UserDeactivated,
    UserActivated,
    UserRoleChanged,
    DepartmentCreated,
    DepartmentUpdated,
    DepartmentHeadAssigned,
    CourseInstructorAssigned,
    CourseInstructorRemoved,
    AssistantAssigned,
    AssistantRemoved,
    TermCreated,
    TermActivated,
    CoursesTransferred,
    GradingRuleChanged,
    OptikSettingsChanged,
    ExamCreated,
    ExamCompleted,
    ExamEdited,
    ExamDeleted,
    ObisExcelDownloaded,
    GradeChanged,
    GradeChangeReverted,
    AssessmentPlanChanged,
    TermAnalysisExcelDownloaded,
    BolognaImported,
    // Görev 25: optik şablonları (OptikSettingsChanged = şablonun yerinde düzenlenmesi)
    OptikTemplateCreated,
    OptikTemplateVersionCreated,
    OptikTemplateDeactivated,
    OptikTemplateActivated,
    OptikTemplateDefaultChanged,
    // Görev 26: soru dosyası ve yapay zekâ ile cevap anahtarı
    QuestionFileUploaded,
    QuestionFileReplaced,
    QuestionFileDeleted,
    AiRequestSent,
    AnswerKeyApprovedFromAi,
    // Görev 27: yapay zekâ soru–çıktı önerisinin kabulü / düzenlenmesi / silinmesi
    OutcomeSuggestionsApplied,
    // Görev 28: iyileştirme önerileri, sınavın değerlendirmesi, sürekli iyileştirme (MÜDEK)
    ImprovementSuggested,
    ImprovementDecided,
    ExamEvaluationSaved,
    ImprovementActionCreated,
    ImprovementActionUpdated,
    // Görev 29: rapor indirme (PDF / Excel / Word)
    ReportDownloaded,
    // Görev 30: soru bankası elle bağlama / ayırma; yedekleme ve geri yükleme (Yönerge §5, §6)
    QuestionBankLinked,
    QuestionBankUnlinked,
    BackupCreated,
    BackupDownloaded,
    BackupRestored,
    BackupRestoreFailed,
    // Görev 35: çok rollü kullanıcının görünüm (rol) değiştirmesi — yetkiyi değiştirmez
    RoleViewSwitched,
    // Görev 36: fakülte yönetimi (Rektörlük)
    FacultyCreated,
    FacultyUpdated,
    FacultyDeanAssigned,
    // Görev 31 (Not 12, 19): dersi dönemden kaldırma; sınav işlemleri denetim kaydı (taslak sınav dahil)
    CourseRemovedFromTerm,
    OptikFileUploaded,
    ClassListUploaded,
    GradeFileImported,
    AnswerKeySaved,
    AnswerKeyReset,
    AnswerKeySettingsChanged,
    CancelledQuestionsChanged,
    BonusChanged,
    ManualScoreChanged,
    OutcomeMappingSaved,
    /// <summary>Görev 41-B: İşlem Kayıtları Excel indirme.</summary>
    AuditLogExported,
    /// <summary>Görev 41-D: raporların Bölüm Başkanlığına gönderimi.</summary>
    ReportSubmitted,
    ReportRevisionRequested,
    ReportResubmitted,
    /// <summary>Görev 42-C: Yapay Zekâ Ayarları değişikliği (sağlayıcı, model, anahtar eklendi/değişti/silindi — anahtarın kendisi ASLA yazılmaz).</summary>
    AiSettingsChanged,
    /// <summary>Görev 42-C: "Bağlantıyı test et" (sonuç; anahtar yazılmaz).</summary>
    AiConnectionTested
}

/// <summary>
/// İşlem (denetim) kaydı: kim, ne zaman, ne yaptı. Kayıtlar silinmez ve değiştirilmez.
/// Şifre, geçici şifre veya hash ASLA yazılmaz.
/// </summary>
public class AuditLog
{
    public int Id { get; set; }
    /// <summary>İşlem zamanı (UTC); ekranda yerel saate çevrilir.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>İşlemi yapan kullanıcı. Başarısız girişte (kullanıcı bilinmiyorsa) null.</summary>
    public int? UserId { get; set; }
    /// <summary>İşlem anındaki ad (kopyalanır: kullanıcının adı sonradan değişse de kayıt aynı kalır).</summary>
    public string UserName { get; set; } = string.Empty;
    public AuditAction Action { get; set; }
    /// <summary>İşlemin hedefi, örn. "Kullanici", "Sinav" (<c>AuditTargets</c>).</summary>
    public string? TargetType { get; set; }
    public int? TargetId { get; set; }
    /// <summary>İşlemin ilgili olduğu bölüm (filtre için). Fakülte geneli işlemlerde null.</summary>
    public int? DepartmentId { get; set; }
    /// <summary>
    /// Görev 36: işlemin fakültesi (filtre için; kayıt anında kopyalanır): bölüm verildiyse bölümün fakültesi, yoksa işlemi yapanın
    /// fakültesi. Rektörlük ve fakültesi olmayan işlemlerde null (sadece Rektörlük görür).
    /// </summary>
    public int? FacultyId { get; set; }
    /// <summary>Okunur Türkçe açıklama, örn. "Kullanıcı eklendi: Dr. Elif Karataş (ekaratas@selcuk.edu.tr)".</summary>
    public string Description { get; set; } = string.Empty;
    public string? IpAddress { get; set; }
}
