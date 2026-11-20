namespace Sds.Web.Data.Entities;

/// <summary>
/// Fakülte (örn. Teknoloji Fakültesi). Görev 36 (Yönerge §6 "çok fakülteli kullanıma uygun"): fakülteleri Rektörlük ekler/adlandırır
/// ve her fakülteye bir Dekanlık hesabı atar. Fakülteler silinmez.
/// </summary>
public class Faculty
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Fakültenin Dekanlık hesabı (yoksa null). Dekanlığın yetki kapsamı cookie'den değil, her istekte bu alandan okunur
    /// (bölüm başkanındaki <see cref="Department.HeadUserId"/> gibi): hesap değiştirilince eski hesap fakültenin yetkilerini hemen kaybeder.
    /// Hesap fonksiyoneldir: dekan değişince ya şifresi sıfırlanıp yeni dekana verilir ya da başka bir Dekanlık hesabı atanır.
    /// </summary>
    public int? DeanUserId { get; set; }
    public User? DeanUser { get; set; }

    public List<Department> Departments { get; set; } = [];
}
