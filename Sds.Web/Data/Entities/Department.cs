namespace Sds.Web.Data.Entities;

/// <summary>Bölüm (örn. Bilgisayar Mühendisliği). Her bölümün en fazla bir başkanı olur.</summary>
public class Department
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Kısa kod, örn. "BM".</summary>
    public string Code { get; set; } = string.Empty;

    public int FacultyId { get; set; }
    public Faculty Faculty { get; set; } = null!;

    /// <summary>Bölüm başkanı (yoksa null). Yetki kontrolü bu alana bakar, cookie'deki role değil.</summary>
    public int? HeadUserId { get; set; }
    public User? HeadUser { get; set; }
}
