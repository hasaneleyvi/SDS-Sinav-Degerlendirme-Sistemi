using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Tests;

/// <summary>Testlerde bölüm oluşturma. Course.DepartmentId zorunlu olduğu için her ders bir bölüme bağlanır.</summary>
internal static class TestDepartments
{
    /// <summary>Kaydedilmemiş yeni bölüm (her çağrıda yeni fakülte nesnesi; kendi veritabanına eklenir).</summary>
    public static Department New(string name = "Bilgisayar Mühendisliği", string code = "BM", Faculty? faculty = null) =>
        new() { Name = name, Code = code, Faculty = faculty ?? new Faculty { Name = "Teknoloji Fakültesi" } };

    /// <summary>
    /// Kullanıcıyı bölümün başkanı yapar ve kaydeder. Bölüm ve kullanıcı daha önce kaydedilmiş olmalıdır
    /// (bölüm ↔ başkan karşılıklı bağlı olduğu için aynı SaveChanges'te eklenemez).
    /// </summary>
    public static void MakeHead(AppDbContext db, Department department, User head)
    {
        department.HeadUserId = head.Id;
        db.SaveChanges();
    }
}
