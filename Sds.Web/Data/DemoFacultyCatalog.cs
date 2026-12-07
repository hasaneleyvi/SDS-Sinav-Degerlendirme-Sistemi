using Sds.Web.Data.Entities;

namespace Sds.Web.Data;

/// <summary>
/// Görev 38-E (SADECE Development demo verisi, görünüm için): Selçuk Üniversitesi'nin diğer fakülteleri ve Teknoloji Fakültesi'nin
/// iki bölümü BOŞ olarak eklenir — Dekanlık hesabı, bölüm, ders, kullanıcı yok. Rektörlük → Fakülteler listesi ve Teknoloji
/// Fakültesi → Bölümler listesi gerçeğe yakın görünsün diye. Referans değerler (Teknoloji/BM/EEM raporları) etkilenmez.
/// </summary>
public static class DemoFacultyCatalog
{
    public static readonly string[] EmptyFacultyNames =
    [
        "Eczacılık Fakültesi", "Ziraat Fakültesi", "Tıp Fakültesi", "Sağlık Bilimleri Fakültesi", "Eğitim Fakültesi",
        "Akşehir Mühendislik ve Mimarlık Fakültesi", "İletişim Fakültesi", "Diş Hekimliği Fakültesi", "Güzel Sanatlar Fakültesi",
        "Fen Fakültesi", "Veteriner Fakültesi", "İktisadi ve İdari Bilimler Fakültesi", "Hemşirelik Fakültesi", "Hukuk Fakültesi",
        "Edebiyat Fakültesi", "Spor Bilimleri Fakültesi", "Turizm Fakültesi", "Beyşehir Ali Akkanat Turizm Fakültesi",
        "Akşehir İktisadi ve İdari Bilimler Fakültesi", "Beyşehir Ali Akkanat İşletme Fakültesi", "İlahiyat Fakültesi",
        "Kulu Sağlık Bilimleri Fakültesi"
    ];

    /// <summary>Teknoloji Fakültesi'nin boş bölümleri (başkan, ders, kullanıcı yok). Kodlar BİZİM EKLEME (2–10 harf kuralına uygun).</summary>
    public static readonly (string Name, string Code)[] EmptyTechnologyDepartments =
    [
        ("Biyomedikal Mühendisliği", "BYM"),
        ("Metalurji ve Malzeme Mühendisliği", "MTM")
    ];

    /// <summary>Boş fakülteleri ve Teknoloji Fakültesi'nin boş bölümlerini ekler (kaydetmez). Eklenen fakülte ve bölümleri döner.</summary>
    public static (List<Faculty> Faculties, List<Department> Departments) Add(AppDbContext db, Faculty technology)
    {
        var faculties = EmptyFacultyNames.Select(name => new Faculty { Name = name }).ToList();
        db.Faculties.AddRange(faculties);
        var departments = EmptyTechnologyDepartments
            .Select(d => new Department { Name = d.Name, Code = d.Code, Faculty = technology }).ToList();
        db.Departments.AddRange(departments);
        return (faculties, departments);
    }
}
