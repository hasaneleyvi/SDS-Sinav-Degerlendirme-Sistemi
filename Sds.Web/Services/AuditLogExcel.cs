using ClosedXML.Excel;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Görev 41-B (BMU Son Kontroller madde 8): İşlem Kayıtları Excel'i. Satırlar <see cref="IAuditService.ExportRowsAsync"/>'tan gelir
/// (ekrandaki filtre + aynı görünürlük kuralı); burada sadece yazılır. Şifre kayıtlarda zaten yoktur.
/// </summary>
public static class AuditLogExcel
{
    public static readonly string[] Headers = ["Zaman", "Kullanıcı", "İşlem", "Açıklama", "Bölüm", "IP"];

    public static string FileName(DateTime now) => $"IslemKayitlari_{now:yyyyMMdd_HHmm}.xlsx";

    public static byte[] Create(IReadOnlyList<AuditLogRow> rows, string filterText)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("İşlem Kayıtları");
        ws.Cell(1, 1).Value = "İşlem Kayıtları";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(2, 1).Value = filterText;
        ws.Cell(3, 1).Value = $"Kayıt sayısı: {rows.Count}" + (rows.Count >= AuditService.MaxExportRows ? $" (en yeni {AuditService.MaxExportRows})" : "");
        const int headerRow = 5;
        for (var c = 0; c < Headers.Length; c++)
        {
            ws.Cell(headerRow, c + 1).Value = Headers[c];
            ws.Cell(headerRow, c + 1).Style.Font.Bold = true;
            ws.Cell(headerRow, c + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#DDEFFD");
        }
        var r = headerRow + 1;
        foreach (var row in rows)
        {
            ws.Cell(r, 1).Value = row.CreatedAt.ToLocalTime();
            ws.Cell(r, 1).Style.DateFormat.Format = "dd.MM.yyyy HH:mm:ss";
            ws.Cell(r, 2).Value = string.IsNullOrEmpty(row.UserName) ? "-" : row.UserName;
            ws.Cell(r, 3).Value = AuditLabels.ActionName(row.Action);
            ws.Cell(r, 4).Value = row.Description;
            ws.Cell(r, 5).Value = row.DepartmentName ?? "-";
            ws.Cell(r, 6).Value = row.IpAddress ?? "-";
            r++;
        }
        ws.Column(1).Width = 20;
        ws.Column(2).Width = 28;
        ws.Column(3).Width = 30;
        ws.Column(4).Width = 90;
        ws.Column(4).Style.Alignment.WrapText = true;
        ws.Column(5).Width = 28;
        ws.Column(6).Width = 16;
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    /// <summary>Adresten filtre: ?bas=yyyy-MM-dd&amp;bit=…&amp;kullanici=&amp;islem=&amp;ders=&amp;bolum=&amp;fakulte=</summary>
    public static AuditLogFilter ParseFilter(IQueryCollection query)
    {
        static int? Int(string? v) => int.TryParse(v, out var i) ? i : null;
        static DateTime? Date(string? v) => DateTime.TryParseExact(v, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var d) ? d : null;
        AuditAction? action = Enum.TryParse<AuditAction>(query["islem"].ToString(), out var a) && Enum.IsDefined(a) ? a : null;
        return new AuditLogFilter(Date(query["bas"]), Date(query["bit"]), Int(query["kullanici"]), action, Int(query["bolum"]),
            FacultyId: Int(query["fakulte"]), CourseId: Int(query["ders"]));
    }

    /// <summary>Ekrandaki filtreden indirme adresi (aynı filtre sunucuda yeniden uygulanır).</summary>
    public static string Url(AuditLogFilter f)
    {
        var parts = new List<string>();
        if (f.From is DateTime from) parts.Add($"bas={from:yyyy-MM-dd}");
        if (f.To is DateTime to) parts.Add($"bit={to:yyyy-MM-dd}");
        if (f.UserId is int u) parts.Add($"kullanici={u}");
        if (f.Action is AuditAction a) parts.Add($"islem={a}");
        if (f.CourseId is int c) parts.Add($"ders={c}");
        if (f.DepartmentId is int d) parts.Add($"bolum={d}");
        if (f.FacultyId is int fa) parts.Add($"fakulte={fa}");
        return "/yonetim/islem-kayitlari/excel" + (parts.Count > 0 ? "?" + string.Join("&", parts) : "");
    }

    public static string Describe(AuditLogFilter f) =>
        "Filtre: " + string.Join(", ", new[]
        {
            f.From is DateTime from ? $"başlangıç {from:dd.MM.yyyy}" : null,
            f.To is DateTime to ? $"bitiş {to:dd.MM.yyyy}" : null,
            f.UserId is int u ? $"kullanıcı #{u}" : null,
            f.Action is AuditAction a ? $"işlem {AuditLabels.ActionName(a)}" : null,
            f.CourseId is int c ? $"ders #{c}" : null,
            f.DepartmentId is int d ? $"bölüm #{d}" : null,
            f.FacultyId is int fa ? $"fakülte #{fa}" : null
        }.Where(x => x is not null).DefaultIfEmpty("yok"));
}
