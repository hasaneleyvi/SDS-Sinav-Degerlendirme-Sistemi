using Sds.Web.Data.Entities;

namespace Sds.Web.Services.Reports;

/// <summary>
/// Rapor indirme adresi (Görev 29): GET /rapor/{tür}/{biçim}?sinav=…&amp;ders=…&amp;bolum=…&amp;donem=…&amp;ogrenci=…&amp;esik=…&amp;adet=…
/// Giriş zorunlu; yetki SUNUCUDA, raporu üreten servislerin kendi kontrolleriyle (ekrandaki sayfalarla aynı). Başarılı her indirme
/// İşlem Kayıtları'na yazılır (rapor türü, biçim, ders/bölüm, dosya adı).
/// </summary>
public static class ReportEndpoints
{
    public static void MapReportEndpoints(this IEndpointRouteBuilder app) =>
        app.MapGet("/rapor/{kind}/{format}", async (string kind, string format, HttpContext context, ReportService reports, IAuditService audit) =>
        {
            var reportKind = ReportKinds.Parse(kind);
            var reportFormat = ReportFormats.Parse(format);
            if (reportKind is null || reportFormat is null)
                return Results.NotFound();

            var query = context.Request.Query;
            static int? Int(string? value) => int.TryParse(value, out var v) ? v : null;
            var request = new ReportRequest(reportKind.Value, Int(query["sinav"]), Int(query["ders"]), Int(query["bolum"]), Int(query["donem"]),
                query["ogrenci"].ToString() is { Length: > 0 } s ? s : null, Int(query["esik"]), Int(query["adet"]), Int(query["fakulte"]));

            var user = context.User;
            var result = await reports.BuildAsync(request, user.GetUserId(), user.GetRole());
            switch (result.Status)
            {
                case ReportStatus.NotFound: return Results.NotFound();
                case ReportStatus.Forbidden: return Results.Forbid();
                case ReportStatus.NotAvailable:
                case ReportStatus.Invalid:
                    return Results.BadRequest(result.Message ?? "Rapor oluşturulamadı.");
            }

            var document = result.Document!;
            var content = ReportWriter.Write(document, reportFormat.Value);
            var fileName = document.FileName(reportFormat.Value);
            await LogAsync(audit, user.GetUserId(), result, document, reportFormat.Value, fileName);
            return Results.File(content, ReportFormats.ContentType(reportFormat.Value), fileName);
        }).RequireAuthorization();

    /// <summary>İşlem kaydı: "Rapor indirildi: Sınav Başarı Analiz Raporu (TF-BM-SBA-01) · PDF · 3301767 Bulut Bilişim … (dosya)".</summary>
    public static async Task LogAsync(IAuditService audit, int userId, ReportResult result, ReportDocument document, ReportFormat format, string fileName)
    {
        var header = document.Header;
        string subject;
        int? department = null;
        if (result.AuditTarget == AuditTargets.Exam && result.AuditTargetId is int examId)
            (subject, department) = await audit.DescribeExamAsync(examId);
        else if (result.AuditTarget == AuditTargets.Course && result.AuditTargetId is int courseId)
            (subject, department) = await audit.DescribeCourseAsync(courseId);
        else
        {
            subject = string.Join(" ", new[] { header.Department ?? header.Faculty, header.AcademicYear, header.Semester }.OfType<string>());
            department = result.AuditTarget == AuditTargets.Department ? result.AuditTargetId : null;
        }
        await audit.LogAsync(AuditAction.ReportDownloaded, userId,
            $"Rapor indirildi: {header.Title} · {ReportFormats.Name(format)} · {subject} ({fileName}).",
            result.AuditTarget, result.AuditTargetId, department);
    }
}
