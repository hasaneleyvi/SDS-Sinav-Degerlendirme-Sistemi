using ClosedXML.Excel;

namespace Sds.Web.Services;

/// <summary>
/// Dönem Analiz Raporu Excel dosyası (veritabanı yok). Ekrandaki ile AYNI <see cref="TermAnalysis"/> nesnesinden yazılır;
/// bu yüzden değerler ekrandakilerle aynıdır (Yönerge Bölüm 5, kabul kriteri 9). Sayfalar: Özet, Harf Dağılımı,
/// Bileşenler, Öğrenme Çıktıları, Karşılaştırma. Her sayfanın üstünde aynı üst bilgi vardır.
/// </summary>
public static class TermAnalysisExcel
{
    public const string SummarySheet = "Özet";
    public const string LettersSheet = "Harf Dağılımı";
    public const string ComponentsSheet = "Bileşenler";
    public const string OutcomesSheet = "Öğrenme Çıktıları";
    public const string ComparisonSheet = "Karşılaştırma";

    /// <summary>Üst bilgi satır sayısı (tablo başlığı bundan 2 satır sonra başlar).</summary>
    public const int HeaderRows = 8;

    /// <summary>Öğrenme Çıktıları sayfasının sütunları (Görev 27).</summary>
    public static readonly string[] OutcomeHeaders =
        ["ÖÇ", "Metin", "Ölçüldüğü sınavlar", "Ölçen soru sayısı", "Toplam puan (ağırlıklı)", "Başarılı", "Ölçülen", "Başarı (%)", "Durum"];

    /// <summary>"Nasıl hesaplandı?" tablosunun sütunları: her satır bir çıktının bir sınavdaki bir sorusu.</summary>
    public static readonly string[] OutcomeDetailHeaders =
        ["ÖÇ", "Sınav", "Soru", "Rol", "Ağırlık (%)", "Soru puanı", "Katkı (tam puan × ağırlık)", "Ort. alınan", "Ort. katkı",
         "Sınavda başarılı", "Sınavda ölçülen"];

    /// <summary>Eşik ve formül notu (ekrandaki açıklamayla aynı bilgi).</summary>
    public static string OutcomeNote(TermAnalysis analysis) =>
        $"Başarı eşiği: %{analysis.OutcomeThresholdPercent} (Notlandırma Kuralları) · {OutcomeAnalysis.Formula}; ÖÇ puanı ≥ eşik → başarılı · " +
        $"Yetersiz veri: {OutcomeAnalysis.MinStudents} ölçümden az · Sınavlar birleştirilir (başarılı ve ölçülen sayıları toplanır).";

    public static byte[] Create(TermAnalysis analysis)
    {
        var h = analysis.Header!;
        using var workbook = new XLWorkbook();

        // 1. Özet
        var sheet = Start(workbook, SummarySheet, h, "Dönem Analiz Raporu");
        var s = analysis.Summary;
        var row = HeaderRows + 2;
        void Pair(string label, object? value)
        {
            sheet.Cell(row, 1).Value = label;
            sheet.Cell(row, 1).Style.Font.Bold = true;
            Set(sheet.Cell(row, 2), value);
            row++;
        }
        Pair("Toplam öğrenci", s.StudentCount);
        Pair("Değerlendirmeye giren", s.Evaluated);
        Pair("Ağırlıklı ortalama", s.Mean);
        Pair("Medyan", s.Median);
        Pair("Standart sapma (n-1)", s.StdDev);
        Pair("En düşük", s.Min);
        Pair("En yüksek", s.Max);
        Pair("Geçme oranı (%, FF değil)", s.PassRate);
        Finish(sheet);

        // 2. Harf dağılımı
        sheet = Start(workbook, LettersSheet, h, "Harf Notu Dağılımı");
        // Görev 31 (Not 9): DC "Şartlı geçer" ayrı sütunda (harf hücresi aynı kalır) + kısa açıklama tablonun altında
        Table(sheet, ["Harf", "Öğrenci", "Oran (%)", "Açıklama"], analysis.Letters.Select(l => new object?[] { l.Letter, l.Count, l.Percent, GradeRules.LetterNote(l.Letter) }));
        sheet.Cell(HeaderRows + 3 + analysis.Letters.Count + 1, 1).Value = GradeRules.ConditionalNote;
        Finish(sheet);

        // 3. Bileşenler
        sheet = Start(workbook, ComponentsSheet, h, "Bileşen Bazlı Özet");
        Table(sheet, ["Bileşen", "Ağırlık (%)", "Sınav türü", "Listedeki öğrenci", "Giren", "Ortalama", "Geçme oranı (%, ≥50)"],
            analysis.Components.Select(c => new object?[]
            {
                c.Label, c.Weight, c.Format is { } f ? ExamLabels.FormatName(f) : null, c.Listed, c.Attended, c.Mean, c.PassRate
            }));
        Finish(sheet);

        // 4. Öğrenme çıktıları
        sheet = Start(workbook, OutcomesSheet, h, "Öğrenme Çıktıları (Dönem)");
        Table(sheet, OutcomeHeaders,
            analysis.Outcomes.Select(o => new object?[]
            {
                o.Label, o.Text, o.Measured ? string.Join(", ", o.MeasuredIn) : null,
                o.QuestionCount, o.QuestionCount > 0 ? o.WeightedTotal : null,
                o.Measured ? o.Successful : null, o.Measured ? o.Total : null,
                o.Measured ? o.Rate : null, OutcomeAnalysis.StatusName(o.Status)
            }));
        // Görev 27: kullanılan eşik ve "Nasıl hesaplandı?" (ekrandaki ile aynı nesneden)
        var line = HeaderRows + 2 + analysis.Outcomes.Count + 2;
        sheet.Cell(line, 1).Value = OutcomeNote(analysis);
        line += 2;
        sheet.Cell(line, 1).Value = "Nasıl hesaplandı?";
        sheet.Cell(line, 1).Style.Font.Bold = true;
        line++;
        for (var c = 0; c < OutcomeDetailHeaders.Length; c++)
        {
            sheet.Cell(line, c + 1).Value = OutcomeDetailHeaders[c];
            sheet.Cell(line, c + 1).Style.Font.Bold = true;
        }
        foreach (var o in analysis.Outcomes)
            foreach (var part in o.Parts)
                foreach (var d in part.Details)
                {
                    line++;
                    object?[] values =
                    [
                        o.Label, part.Exam, ExamLabels.QuestionLabel(d.QuestionNo, part.OpenFrom), OutcomeWeights.RoleName(d.Role),
                        d.WeightPercent, d.MaxPoints, d.WeightedMax, d.AverageEarned, d.WeightedAverage, part.Successful, part.Total
                    ];
                    for (var c = 0; c < values.Length; c++)
                        Set(sheet.Cell(line, c + 1), values[c]);
                }
        Finish(sheet);

        // 5. Karşılaştırma (+ değişen çıktı tanımları)
        sheet = Start(workbook, ComparisonSheet, h, "Önceki Dönemlerle Karşılaştırma");
        var headers = new List<string> { "Dönem", "Plan", "Öğrenci", "Ortalama", "Geçme oranı (%)" };
        var letters = analysis.Letters.Select(l => l.Letter).ToList();
        headers.AddRange(letters);
        Table(sheet, headers, analysis.Comparison.Select(c =>
        {
            var cells = new List<object?>
            {
                c.IsCurrent ? $"{c.TermName} (bu dönem)" : c.TermName,
                c.PlanText,
                c.Completed ? c.StudentCount : "Tamamlanmadı",
                c.Mean, c.PassRate
            };
            // Her harf ayrı hücrede, sayı olarak (tamamlanmamış dönemde boş)
            foreach (var letter in letters)
            {
                int? count = c.Completed ? c.Letters.FirstOrDefault(x => x.Letter == letter)?.Count : null;
                cells.Add(count);
            }
            return cells.ToArray();
        }));
        if (analysis.OutcomeChanges.Count > 0)
        {
            var next = HeaderRows + 2 + analysis.Comparison.Count + 3;
            sheet.Cell(next, 1).Value = $"Değişen çıktı tanımları ({analysis.OutcomeBaselineTerm} → {h.TermName})";
            sheet.Cell(next, 1).Style.Font.Bold = true;
            next++;
            string[] changeHeaders = ["Durum", "ÖÇ", "Önceki metin", "Yeni metin"];
            for (var c = 0; c < changeHeaders.Length; c++)
            {
                sheet.Cell(next, c + 1).Value = changeHeaders[c];
                sheet.Cell(next, c + 1).Style.Font.Bold = true;
            }
            foreach (var change in analysis.OutcomeChanges)
            {
                next++;
                sheet.Cell(next, 1).Value = change.KindName;
                sheet.Cell(next, 2).Value = change.Label;
                Set(sheet.Cell(next, 3), change.OldText);
                Set(sheet.Cell(next, 4), change.NewText);
            }
        }
        Finish(sheet);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    // Her sayfanın üstünde aynı üst bilgi (HeaderRows satır)
    private static IXLWorksheet Start(XLWorkbook workbook, string name, TermAnalysisHeader h, string title)
    {
        var sheet = workbook.AddWorksheet(name);
        sheet.Cell(1, 1).Value = title;
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        string[,] info =
        {
            { "Öğretim yılı", h.AcademicYear },
            { "Dönem", h.Semester },
            { "Bölüm", h.Department },
            { "Ders", $"{h.CourseCode} {h.CourseName}" },
            { "Öğretim elemanı", ExcelInstructors(h) },
            { "Değerlendirme planı", $"{(h.IsCustomPlan ? "Derse özel" : "Varsayılan")}: {AssessmentPlans.Describe(h.Plan)}" },
            { "Rapor tarihi", h.ReportDate.ToString("dd.MM.yyyy") }
        };
        for (var i = 0; i < info.GetLength(0); i++)
        {
            sheet.Cell(i + 2, 1).Value = info[i, 0];
            sheet.Cell(i + 2, 1).Style.Font.Bold = true;
            sheet.Cell(i + 2, 2).Value = info[i, 1];
        }
        return sheet;
    }

    /// <summary>Üst bilgi ve ekranda aynı metin: "Sorumlu: A, B · Yardımcı: C".</summary>
    public static string ExcelInstructors(TermAnalysisHeader h) =>
        string.Join(" · ", new[]
        {
            h.Responsible.Count > 0 ? $"Sorumlu: {string.Join(", ", h.Responsible)}" : null,
            h.Assistants.Count > 0 ? $"Yardımcı: {string.Join(", ", h.Assistants)}" : null
        }.OfType<string>());

    private static void Table(IXLWorksheet sheet, IReadOnlyList<string> headers, IEnumerable<object?[]> rows)
    {
        var top = HeaderRows + 2;
        for (var c = 0; c < headers.Count; c++)
        {
            sheet.Cell(top, c + 1).Value = headers[c];
            sheet.Cell(top, c + 1).Style.Font.Bold = true;
        }
        var r = top;
        foreach (var values in rows)
        {
            r++;
            for (var c = 0; c < values.Length; c++)
                Set(sheet.Cell(r, c + 1), values[c]);
        }
    }

    // Sayılar sayı hücresi olarak yazılır (ekrandaki değerle aynı); boş değer boş hücre
    private static void Set(IXLCell cell, object? value)
    {
        switch (value)
        {
            case null: break;
            case decimal d: cell.SetValue(d); break;
            case int i: cell.SetValue(i); break;
            default: cell.SetValue(value.ToString() ?? string.Empty); break;
        }
    }

    private static void Finish(IXLWorksheet sheet)
    {
        sheet.Columns().AdjustToContents(HeaderRows + 2, HeaderRows + 40);
        sheet.Column(1).Width = Math.Max(sheet.Column(1).Width, 24);
    }
}
