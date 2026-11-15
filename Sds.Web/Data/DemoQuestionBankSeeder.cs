using Microsoft.EntityFrameworkCore;
using Sds.Web.Data.Entities;

namespace Sds.Web.Data;

/// <summary>
/// Görev 30-A demo verisi (BİZİM EKLEME): soru bankasında gerçekten tekrar eden sorular görünsün diye 2024-2025 Güz ve
/// 2025-2026 Bahar Bulut Bilişim ARA SINAVLARINA A kitapçığı soru metinleri (<see cref="BookletQuestion"/>, onaylanmış) eklenir.
/// <para>Sadece metin eklenir: cevap anahtarı (<see cref="AnswerKeyItem"/>), puanlar ve ÖÇ bağlantıları DEĞİŞMEZ → ortalama 62,74,
/// dönem 63,20 / 62,00, ÖÇ %88,2 / %88,2 / %86,8 aynı kalır. Bahar metinleri SampleFiles/AI/soru-kitapcigi-A ile aynıdır
/// (optik-ornek.txt anahtarı; S7 orada sadece görsel olduğu için burada metinli bir soru).</para>
/// <para>Tekrar edenler (Güz → Bahar): S1 → S1, S4 → S4 (büyük harf / noktalama farkı, otomatik eşleşir), S6 → S6, S10 → S12,
/// S19 → S19, S23 → S23. Güz S14 ile Bahar S14 aynı soru ama metin biraz farklı → otomatik eşleşmez (elle bağlama örneği).</para>
/// </summary>
public static class DemoQuestionBankSeeder
{
    /// <summary>2025-2026 Bahar Ara Sınav (optik-ornek.txt), A kitapçığı S1–S25.</summary>
    public static readonly string[] SpringTexts =
    [
        "Bulut bilişimde sunucu, depolama ve ağ altyapısının hizmet olarak sunulduğu model hangisidir?",
        "Uygulama geliştiricilere çalışma ortamı ve araçlarını hizmet olarak sunan model hangisidir?",
        "Son kullanıcıya hazır yazılımın internet üzerinden sunulduğu model hangisidir?",
        "Kaynakların talebe göre otomatik olarak artırılıp azaltılmasına ne ad verilir?",
        "Ortak gereksinimleri olan birden fazla kurumun paylaştığı bulut dağıtım modeli hangisidir?",
        "Fiziksel sunucu üzerinde birden çok sanal makine çalıştırmayı sağlayan yazılım hangisidir?",
        "Bulut hizmetlerinin kullanıcı tarafından insan müdahalesi olmadan alınabilmesine ne ad verilir?",
        "Konteyner teknolojilerinde, çok sayıda sunucudaki konteynerlerin ölçeklenebilir yönetimi için kullanılan açık kaynak araç hangisidir?",
        "Kullanılan kaynak kadar ödeme yapılan fiyatlandırma modeline ne denir?",
        "Sunucu yönetimi olmadan olay tetiklemeli fonksiyon çalıştırma yaklaşımı hangisidir?",
        "Verinin birden fazla bölgede kopyalanmasının temel amacı nedir?",
        "Ölçeklenebilir bir uygulamada gelen trafiği birden çok sunucuya dağıtan bileşen hangisidir?",
        "Dosyaların anahtar-nesne biçiminde saklandığı depolama türü hangisidir?",
        "Bulut sağlayıcısı ile müşteri arasında hizmet düzeyini tanımlayan sözleşme hangisidir?",
        "İçeriği kullanıcıya en yakın sunucudan dağıtan ağ hangisidir?",
        "Paylaşılan sorumluluk modelinde müşterinin her zaman sorumlu olduğu konu hangisidir?",
        "Uygulamanın küçük ve bağımsız servislere bölündüğü mimari hangisidir?",
        "Altyapının kod ile tanımlanması yaklaşımına ne ad verilir?",
        "Docker görüntüsünden çalıştırılan yalıtılmış ortama ne denir?",
        "Özel bulut ile genel bulutun birlikte kullanıldığı dağıtım modeli hangisidir?",
        "Birden çok müşterinin aynı fiziksel altyapıyı yalıtılmış biçimde paylaşmasına ne denir?",
        "Sanal makine yerine konteyner kullanmanın temel avantajı hangisidir?",
        "Güvenli bir bulut uygulamasında kaynaklara erişimi kullanıcı ve rol bazında yöneten hizmet hangisidir?",
        "Yatay ölçekleme (scale out) neyi ifade eder?",
        "Verinin hem aktarımda hem depolamada korunması için kullanılan yöntem hangisidir?"
    ];

    /// <summary>2024-2025 Güz Ara Sınav (optik-final-ornek.txt), A kitapçığı S1–S25.</summary>
    public static readonly string[] AutumnTexts =
    [
        SpringTexts[0],                                                                              // S1 = Bahar S1
        "Bulut bilişimin temel özelliklerinden biri olan geniş ağ erişimi neyi ifade eder?",
        "Bir sanal makinenin belirli bir andaki durumunun kaydedilmesine ne ad verilir?",
        "KAYNAKLARIN talebe göre otomatik olarak artırılıp azaltılmasına ne ad verilir",               // S4 = Bahar S4 (yazım farkı)
        "Tek bir kurumun kullanımına ayrılmış bulut dağıtım modeli hangisidir?",
        SpringTexts[5],                                                                              // S6 = Bahar S6
        "Sanal makinelerin çalışırken başka bir fiziksel sunucuya taşınmasına ne ad verilir?",
        "Bulut ortamında kullanılan sanal disklerin saklandığı depolama türü hangisidir?",
        "Bulut maliyetlerini izlemek ve azaltmak için yapılan çalışmaya ne ad verilir?",
        SpringTexts[11],                                                                             // S10 = Bahar S12
        "Uygulama kodunun sürekli olarak derlenip test edilmesine ne ad verilir?",
        "Bulut hizmetinin kesintisiz çalıştığı sürenin yüzdesine ne denir?",
        "Bir veritabanının okuma yükünü azaltmak için oluşturulan kopyalara ne ad verilir?",
        "Bulut sağlayıcısı ile müşteri arasındaki hizmet düzeyini tanımlayan sözleşmeye ne ad verilir?", // S14 ≈ Bahar S14 (elle bağlama)
        "Sanal özel ağın (VPN) temel amacı nedir?",
        "Bulut ortamındaki olayların ve ölçümlerin toplanıp izlenmesine ne ad verilir?",
        "Uygulamanın birden fazla bölgede çalıştırılmasının temel faydası nedir?",
        "Konteyner görüntülerinin saklandığı ve paylaşıldığı servise ne ad verilir?",
        SpringTexts[18],                                                                             // S19 = Bahar S19
        "Mesaj kuyruğu kullanmanın bir uygulamaya temel katkısı nedir?",
        "Dikey ölçekleme (scale up) neyi ifade eder?",
        "Bulut kaynaklarına erişimde çok faktörlü kimlik doğrulamanın amacı nedir?",
        SpringTexts[22],                                                                             // S23 = Bahar S23
        "Felaket kurtarma planında kabul edilebilir en fazla veri kaybı süresine ne ad verilir?",
        "Bulutta saklanan verinin silinmeye karşı korunması için kullanılan yöntem hangisidir?"
    ];

    public const string DemoModel = "demo verisi (soru bankası)";

    /// <summary>Sınava A kitapçığı soru metinlerini onaylanmış olarak ekler (cevap = mevcut A anahtarı; anahtar değişmez).</summary>
    public static async Task AddTextsAsync(AppDbContext db, int examId, IReadOnlyList<string> texts)
    {
        var exam = await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId);
        var key = await db.AnswerKeyItems.AsNoTracking()
            .Where(k => k.ExamId == examId && k.Booklet == "A")
            .ToDictionaryAsync(k => k.QuestionNo);
        for (var i = 0; i < texts.Count && i < exam.QuestionCount; i++)
        {
            var questionNo = i + 1;
            key.TryGetValue(questionNo, out var item);
            db.BookletQuestions.Add(new BookletQuestion
            {
                ExamId = examId,
                Booklet = "A",
                QuestionNo = questionNo,
                Text = texts[i],
                AiAnswer = item?.CorrectAnswers ?? string.Empty,
                AiPoints = item?.Points,
                AiStatus = AiParseStatus.Okundu,
                AiModel = DemoModel,
                ApprovedAnswer = item?.CorrectAnswers ?? string.Empty,
                ApprovedPoints = item?.Points,
                ApprovedAt = exam.CompletedAt ?? DateTime.UtcNow,
                ApprovedByUserId = null
            });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>Demo: iki geçmiş dönemin Bulut Bilişim Ara Sınavı (varsa) metinlerini alır.</summary>
    public static async Task SeedAsync(AppDbContext db, int autumnCourseId, int springCourseId)
    {
        async Task<int?> VizeAsync(int courseId) => await db.Exams.AsNoTracking()
            .Where(e => e.CourseId == courseId && e.ExamType == ExamType.Vize && e.Status == ExamStatus.Tamamlandi)
            .Select(e => (int?)e.Id).FirstOrDefaultAsync();

        if (await VizeAsync(autumnCourseId) is int autumn)
            await AddTextsAsync(db, autumn, AutumnTexts);
        if (await VizeAsync(springCourseId) is int spring)
            await AddTextsAsync(db, spring, SpringTexts);
    }
}
