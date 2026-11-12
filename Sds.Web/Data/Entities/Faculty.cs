namespace Sds.Web.Data.Entities;

/// <summary>Fakülte (örn. Teknoloji Fakültesi). Şimdilik tek fakülte var; tasarım birden fazlasına uygundur.</summary>
public class Faculty
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;

    public List<Department> Departments { get; set; } = [];
}
