using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public static class TermLabels
{
    public static string SemesterName(Semester semester) => semester switch
    {
        Semester.Guz => "Güz",
        Semester.Bahar => "Bahar",
        Semester.Yaz => "Yaz",
        _ => semester.ToString()
    };

    /// <summary>"2026-2027 Güz"</summary>
    public static string Format(string year, Semester semester) => $"{year} {SemesterName(semester)}";
}
