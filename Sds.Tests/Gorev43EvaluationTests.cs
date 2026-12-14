using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;
using Sds.Web.Services;
using Sds.Web.Services.Reports;

namespace Sds.Tests;

/// <summary>
/// Görev 43-C (madde 10): sınavın genel değerlendirmesi. Yapay zekâ (Demo) taslağı başlıkları ve sayıları analizle aynı; taslak kaydedilmez;
/// kaynak satırı sunucuda (değiştirilmeden / düzenlendi / öğretim elemanı); kaydedilen metin Sınav Başarı Analiz Raporu'nda (PDF/Excel/Word).
/// Veri: 2025-2026 Bahar Bulut Bilişim Ara Sınav (ortalama 62,74) — dönem AÇIK tutulur (kapalı dönemde değerlendirme yazılmaz).
/// </summary>
public sealed partial class ReportTests
{
    /// <summary>Sadece 2025-2026 Bahar Ara Sınav; dönem aktif (açık) kalır.</summary>
    private async Task<int> SeedOpenPastAsync()
    {
        await ActivateAsync(_pastTerm);
        return await DemoPastTermSeeder.CreateCompletedVizeAsync(_scope.ServiceProvider, _pastCourseId, _ownerId, SampleDir);
    }

    private ExamEvaluationService Evaluations => Get<ExamEvaluationService>();

    [Fact]
    public async Task Ai_evaluation_draft_covers_required_headings_with_report_numbers_and_is_not_saved()
    {
        var examId = await SeedOpenPastAsync();
        var report = await Get<IExamReportService>().GetReportAsync(examId, _ownerId, Role);

        var preview = await Evaluations.PreviewAiAsync(examId, _ownerId, Role);
        Assert.Equal(ExamFileStatus.Ok, preview.Status);
        Assert.DoesNotContain("Ahmet", preview.MaskedText);          // öğrenci adı gitmez
        Assert.DoesNotContain("233011001", preview.MaskedText);      // öğrenci numarası gitmez

        var draft = await Evaluations.DraftWithAiAsync(examId, _ownerId, Role);
        Assert.True(draft.Ok, string.Join(" ", draft.Errors));
        Assert.Equal($"{DemoEvaluationWriter.ModelName} {DemoEvaluationWriter.ModelVersion}", draft.Model);
        var headings = EvaluationHeadings.Main.Append(EvaluationHeadings.Questions).ToList();
        for (var i = 0; i < headings.Count; i++)
            Assert.Contains(EvaluationHeadings.Line(i + 1, headings[i]), draft.Text);
        Assert.Contains("Ortalama 62,74", draft.Text);                                         // analizle aynı sayı
        Assert.Contains($"başarı oranı (≥ 50) {ImprovementRules.Percent(report.PassRate)}", draft.Text);
        foreach (var q in report.Questions.Where(q => q.Rate is not null && !q.IsCancelled))              // soru bazlı kısa değerlendirme
            Assert.Contains($"S{q.QuestionNo}: {ImprovementRules.Percent(q.Rate!.Value)}", draft.Text);

        // Taslak kaydedilmez: değerlendirme hâlâ yok; istek AiRequestLog'da
        var info = await Evaluations.GetAsync(examId, _ownerId, Role);
        Assert.False(info.HasText);
        var log = await _db.AiRequestLogs.AsNoTracking().SingleAsync(l => l.Purpose == AiPurposes.ExamEvaluation);
        Assert.Equal(AiRequestStatus.Basarili, log.Status);
        Assert.True(log.Anonymized);
        Assert.Equal(DemoEvaluationWriter.ModelName, log.ModelName);

        // Rapor: kaydedilmemiş taslak rapora girmez
        var document = await BuildAsync(new ReportRequest(ReportKind.Sinav, ExamId: examId));
        var section = document.Sections.Single(s => s.Title == "Sınavın Genel Değerlendirmesi");
        Assert.Contains(section.Blocks.OfType<ReportParagraph>(), p => p.Text == "Henüz değerlendirme yazılmadı.");
    }

    [Fact]
    public async Task Saved_evaluation_records_source_and_appears_in_exam_report_pdf_excel_word()
    {
        var examId = await SeedOpenPastAsync();
        var draft = (await Evaluations.DraftWithAiAsync(examId, _ownerId, Role)).Text!;

        // 1) Taslak değiştirilmeden kaydedildi (satır sonu / boşluk farkı önemsiz)
        Assert.True((await Evaluations.SaveAsync(examId, draft.Replace("\n", "\r\n") + "  ", _ownerId, Role)).Ok);
        var info = await Evaluations.GetAsync(examId, _ownerId, Role);
        Assert.Equal(ExamEvaluationSource.YapayZeka, info.Source);
        Assert.Equal("demo-degerlendirme 1.0", info.AiModel);

        // 2) Öğretim elemanı düzenledi (ekleme + bir başlığı silme)
        var edited = draft.Replace(EvaluationHeadings.Line(4, EvaluationHeadings.Missing), "4. Eksik kalan kazanımlar (gözden geçirildi)")
                     + "\n\nÖğretim elemanının notu: ÖÇ3 için ek uygulama yapılacak.";
        Assert.True((await Evaluations.SaveAsync(examId, edited, _ownerId, Role)).Ok);
        info = await Evaluations.GetAsync(examId, _ownerId, Role);
        Assert.Equal(ExamEvaluationSource.YapayZekaDuzenlendi, info.Source);
        Assert.Equal("Yapay zekâ taslağı, öğretim elemanı tarafından düzenlendi", info.SourceLabel);

        // Rapor: bölüm + kaynak satırı + metin; PDF, Excel ve Word aynı
        var document = await BuildAsync(new ReportRequest(ReportKind.Sinav, ExamId: examId));
        var section = document.Sections.Single(s => s.Title == "Sınavın Genel Değerlendirmesi");
        Assert.Contains(section.Blocks.OfType<ReportHeading>(), h => h.Text == EvaluationHeadings.Line(1, EvaluationHeadings.General));
        foreach (var text in new[]
                 {
                     PdfText(ReportWriter.Write(document, ReportFormat.Pdf)),
                     ExcelText(ReportWriter.Write(document, ReportFormat.Excel)),
                     WordText(ReportWriter.Write(document, ReportFormat.Word))
                 })
        {
            var flat = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            Assert.Contains("Sınavın Genel Değerlendirmesi", flat);
            Assert.Contains("Yapay zekâ taslağı, öğretim elemanı tarafından düzenlendi", flat);
            Assert.Contains("ÖÇ3 için ek uygulama yapılacak.", flat);
            Assert.Contains("Ortalama 62,74", flat);
        }

        // 3) Tamamen kendisi yazdı → kaynak öğretim elemanı (taslak saklı olsa da)
        Assert.True((await Evaluations.SaveAsync(examId, "Sınav genel olarak başarılı geçti; S12 tekrar anlatılacak.", _ownerId, Role)).Ok);
        info = await Evaluations.GetAsync(examId, _ownerId, Role);
        Assert.Equal(ExamEvaluationSource.OgretimElemani, info.Source);
        Assert.Null(info.AiModel);
        Assert.Contains(await _db.AuditLogs.AsNoTracking().Where(a => a.Action == AuditAction.ExamEvaluationSaved).Select(a => a.Description).ToListAsync(),
            d => d.Contains("kaynak: Öğretim elemanı tarafından yazıldı"));
    }

    [Fact]
    public async Task Ai_evaluation_draft_requires_edit_access_and_open_term()
    {
        var examId = await SeedOpenPastAsync();
        Assert.Equal(ExamFileStatus.Forbidden, (await Evaluations.DraftWithAiAsync(examId, _otherId, Role)).Status);
        Assert.Equal(ExamFileStatus.Forbidden, (await Evaluations.PreviewAiAsync(examId, _otherId, Role)).Status);
        // Bölüm başkanı eğitmeni olmadığı derste sadece görür
        Assert.NotEqual(ExamFileStatus.Ok, (await Evaluations.DraftWithAiAsync(examId, _headId, UserRole.BolumBaskani)).Status);
        Assert.Empty(await _db.AiRequestLogs.AsNoTracking().ToListAsync());

        await ActivateAsync(_activeTerm);   // 2025-2026 Bahar kapandı
        var closed = await Evaluations.DraftWithAiAsync(examId, _ownerId, Role);
        Assert.False(closed.Ok);
        Assert.Contains(TermClosedText.Message, closed.Errors);
    }

    [Fact]
    public void Evaluation_source_is_determined_on_server()
    {
        const string draft = "1. Genel başarı durumu\n39 öğrenci sınava girdi. Ortalama 62,74, medyan 62.\n\n2. Öğrencilerin zorlandığı konular / sorular\nS12 %50 altında kaldı ve tekrar edilmeli.";
        Assert.Equal(ExamEvaluationSource.OgretimElemani, ExamEvaluationService.DetermineSource("Kendi metnim.", null));
        Assert.Equal(ExamEvaluationSource.YapayZeka, ExamEvaluationService.DetermineSource(draft.Replace("\n", "\r\n") + "\n", draft));
        Assert.Equal(ExamEvaluationSource.YapayZeka, ExamEvaluationService.DetermineSource(draft.Replace("medyan 62", "medyan  62"), draft));
        Assert.Equal(ExamEvaluationSource.YapayZekaDuzenlendi,
            ExamEvaluationService.DetermineSource(draft.Split("\n\n")[0] + "\n\nEk: laboratuvar saati artırılacak.", draft));
        // Sadece başlıklar (kısa satırlar) kullanıldıysa → öğretim elemanı yazdı
        Assert.Equal(ExamEvaluationSource.OgretimElemani,
            ExamEvaluationService.DetermineSource(EvaluationHeadings.EmptyTemplate() + "\nSınıf iyi.", draft));
        Assert.Equal(ExamEvaluationSource.OgretimElemani, ExamEvaluationService.DetermineSource("Tamamen farklı bir değerlendirme metni yazdım burada.", draft));
    }

    [Fact]
    public void Demo_evaluation_writer_uses_only_given_numbers_and_rules()
    {
        var data = new AiImprovementRequest("Ara Sınav", "Çoktan seçmeli", 20, 55.5m, 56m, 12.3m, 70m, 50,
            [
                new AiImprovementQuestion(1, "S1", false, false, 90m, "Kolay", 0.35m, "A", [new('A', 90m, true), new('B', 10m, false)], 0m, ["ÖÇ1"]),
                new AiImprovementQuestion(2, "S2", false, false, 30m, "Zor", 0.10m, "C", [new('C', 30m, true), new('D', 45m, false)], 5m, ["ÖÇ2"]),
                new AiImprovementQuestion(3, "S3", false, true, null, null, null, "B", [], null, [])
            ],
            [
                new AiImprovementOutcome("ÖÇ1", "Bulut", "Ölçüldü", 85m, 17, 20, [1]),
                new AiImprovementOutcome("ÖÇ2", "Ağ", "Ölçüldü", 30m, 6, 20, [2]),
                new AiImprovementOutcome("ÖÇ3", "Güvenlik", "Ölçülmedi", null, 0, 0, [])
            ]);
        var result = DemoEvaluationWriter.Write(new AiEvaluationRequest(data, []));
        Assert.Equal(EvaluationHeadings.Main, result.Sections.Select(s => s.Heading));
        var text = string.Join("\n", result.Sections.Select(s => s.Text));
        Assert.Contains("Ortalama 55,5", text);
        Assert.Contains("S2 %30 (ÖÇ2), en çok D şıkkı seçildi (%45)", text);        // zorlanılan soru + çeldirici
        Assert.Contains("ÖÇ1 %85 (17/20 öğrenci)", result.Sections[2].Text);          // başarılı ÖÇ (≥ eşik %50, Görev 51-A)
        Assert.Contains("öğrenme çıktısı başarı eşiği %50", result.Sections[2].Text);
        Assert.Contains("ÖÇ2 %30", result.Sections[3].Text);                          // eksik kazanım
        Assert.Contains("ölçülmeyen: ÖÇ3", result.Sections[3].Text);
        Assert.Contains("ayırt ediciliği düşük (D = 0,10)", result.Sections[4].Text); // kabul edilen öneri yok → kurallardan
        Assert.Equal(["S1", "S2", "S3"], result.QuestionNotes.Select(q => q.Heading));
        // Görev 51-B: etiketler Madde Güçlük ve Ayırt Edicilik tablosuyla aynı (ItemQuality)
        Assert.Equal("%90 — Çok Kolay; ayırt edicilik 0,35 (İyi).", result.QuestionNotes[0].Text);
        Assert.Equal("İptal edildi (puanlanmadı).", result.QuestionNotes[2].Text);

        // Kabul edilen öneriler varsa onlar kullanılır
        var accepted = DemoEvaluationWriter.Write(new AiEvaluationRequest(data, ["S2 sorusu yeniden yazılacak."]));
        Assert.Equal("- S2 sorusu yeniden yazılacak.", accepted.Sections[4].Text);
        Assert.Contains("6. Soru bazlı kısa değerlendirme\nS1: %90", ExamEvaluationService.FormatDraft(result));
    }
}
