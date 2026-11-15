namespace Sds.Web.Data.Entities;

/// <summary>
/// Soru bankası elle düzeltmesi (Görev 30-A). Normalde bir sorunun banka kimliği metninin parmak izidir
/// (<see cref="Sds.Web.Services.QuestionBankKeys.Fingerprint"/>); bu satır bir sınavdaki bir sorunun (A kitapçığı numarası)
/// banka kimliğini elle belirler:
/// <list type="bullet">
/// <item>Bağla: <see cref="BankKey"/> = başka bir banka sorusunun kimliği ("aynı soru", metinler farklı olsa da).</item>
/// <item>Ayır: <see cref="BankKey"/> = bu soruya özel kimlik ("x:{sınav}:{soru}"; otomatik eşleşme yanlışsa).</item>
/// </list>
/// Satır silinince soru otomatik eşleşmeye döner. Sınav silinince satır da silinir.
/// </summary>
public class QuestionBankLink
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    /// <summary>A kitapçığı soru numarası.</summary>
    public int QuestionNo { get; set; }
    public string BankKey { get; set; } = string.Empty;
    public int CreatedByUserId { get; set; }
    /// <summary>Kayıt anındaki ad (kopya).</summary>
    public string CreatedByName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
