namespace Sds.Web.Data.Entities;

public enum UserRole
{
    Admin,
    BolumBaskani,
    OgretimUyesi,
    /// <summary>
    /// Görev 36: Üniversite Yönetimi (Rektörlük) — Dekanlığın üstü. Fakülteleri ve Dekanlık hesaplarını yönetir, fakülte
    /// raporlarını ve kayıtları görür, yedeklemeyi yapar. Ders, sınav, not ve Bologna işlemi YAPAMAZ (sunucuda engellenir).
    /// </summary>
    Rektorluk
}
