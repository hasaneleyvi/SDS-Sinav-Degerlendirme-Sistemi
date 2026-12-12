using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Görev 36 — kullanıcının fakülte kapsamı (sunucu tarafı; bölüm başkanındaki <see cref="DepartmentScope"/> ile aynı fikir).
/// <list type="bullet">
/// <item><b>Restricted</b> (Unrestricted = false): sadece <see cref="FacultyId"/> fakültesi (Dekanlık = atandığı fakülte).</item>
/// <item><b>Unrestricted</b>: tüm fakülteler — Rektörlük (sadece görüntüleme sayfalarında) ve "tek fakülte uyumluluğu" (aşağıda).</item>
/// </list>
/// </summary>
public readonly record struct FacultyAccess(bool Allowed, int? FacultyId, bool Unrestricted)
{
    public static FacultyAccess Denied => new(false, null, false);

    /// <summary>Kayıt (bölüm, ders, kullanıcı…) bu kapsamda mı?</summary>
    public bool Includes(int? facultyId) => Allowed && (Unrestricted || facultyId == FacultyId);
}

public static class FacultyScope
{
    /// <summary>
    /// Dekanlık (Admin) kapsamı. Kural tek yerde:
    /// <list type="number">
    /// <item>Kullanıcı bir fakültenin Dekanlık hesabıysa (<see cref="Faculty.DeanUserId"/>, her istekte veritabanından) → o fakülte.</item>
    /// <item><b>Tek fakülte uyumluluğu (BİZİM EKLEME):</b> sistemde HİÇBİR fakülteye Dekanlık atanmamışsa ve en fazla bir fakülte varsa
    /// (Görev 36 öncesi kurulum / ilk kurulum) Dekanlık eskisi gibi tüm sistemi yönetir. Bir fakülteye Dekanlık atandığı anda
    /// (migration mevcut Dekanlığı Teknoloji Fakültesi'ne atar) bu kural kapanır.</item>
    /// <item>Diğer durumlar (ör. Dekanlığı başka hesaba verilmiş eski hesap) → yetki yok.</item>
    /// </list>
    /// userId null: sadece 2. madde (servisin kullanıcı bilgisi verilmeden çağrıldığı eski çağrılar/testler).
    /// </summary>
    public static async Task<FacultyAccess> DeanAsync(AppDbContext db, int? userId, UserRole role)
    {
        if (role != UserRole.Admin)
            return FacultyAccess.Denied;
        if (userId is int id && await DeanFacultyOfAsync(db, id) is int own)
            return new FacultyAccess(true, own, false);
        if (await db.Faculties.AnyAsync(f => f.DeanUserId != null) || await db.Users.AnyAsync(u => u.DeputyFacultyId != null))
            return FacultyAccess.Denied;
        var faculties = await db.Faculties.AsNoTracking().OrderBy(f => f.Id).Select(f => f.Id).Take(2).ToListAsync();
        return faculties.Count switch
        {
            0 => new FacultyAccess(true, null, true),
            1 => new FacultyAccess(true, faculties[0], true),
            _ => FacultyAccess.Denied
        };
    }

    /// <summary>
    /// Görev 42-E — hesabın Dekanlık görevi olduğu fakülte (TEK yer): fakültenin ana Dekanlık hesabı (<see cref="Faculty.DeanUserId"/>)
    /// VEYA aktif bir Dekanlık hesabı olarak dekan yardımcısı (<see cref="User.DeputyFacultyId"/>). İkisi de aynı yetkiler. Yoksa null.
    /// </summary>
    public static async Task<int?> DeanFacultyOfAsync(AppDbContext db, int userId) =>
        await db.Faculties.AsNoTracking().Where(f => f.DeanUserId == userId).Select(f => (int?)f.Id).FirstOrDefaultAsync()
        ?? await db.Users.AsNoTracking().Where(u => u.Id == userId && u.Role == UserRole.Admin && u.IsActive).Select(u => u.DeputyFacultyId).FirstOrDefaultAsync();

    /// <summary>
    /// Görüntüleme sayfaları (Fakülte Raporu, İşlem/Hata Kayıtları) için kapsam: Rektörlük → tüm fakülteler; Dekanlık → <see cref="DeanAsync"/>.
    /// </summary>
    public static async Task<FacultyAccess> ViewerAsync(AppDbContext db, int? userId, UserRole role) =>
        role == UserRole.Rektorluk ? new FacultyAccess(true, null, true) : await DeanAsync(db, userId, role);

    /// <summary>
    /// Kullanıcının fakültesi (tanım verileri — optik şablon, notlandırma kuralı — için): Dekanlık → atandığı fakülte;
    /// bölüm başkanı → başkanı olduğu bölümün fakültesi; öğretim elemanı → bölümünün fakültesi. Rektörlük / bulunamazsa null.
    /// </summary>
    public static async Task<int?> OfUserAsync(AppDbContext db, int? userId, UserRole role)
    {
        if (role == UserRole.Admin)
            return (await DeanAsync(db, userId, role)).FacultyId;
        if (userId is not int id || role == UserRole.Rektorluk)
            return null;
        var headed = await DepartmentScope.HeadedDepartmentAsync(db, id, role);
        var departmentId = headed ?? await DepartmentScope.UserDepartmentAsync(db, id);
        return departmentId is null ? null
            : await db.Departments.AsNoTracking().Where(d => d.Id == departmentId).Select(d => (int?)d.FacultyId).FirstOrDefaultAsync();
    }

    /// <summary>Dersin fakültesi (dersin bölümünden). Ders yoksa null.</summary>
    public static Task<int?> OfCourseAsync(AppDbContext db, int courseId) =>
        db.Courses.AsNoTracking().Where(c => c.Id == courseId).Select(c => (int?)c.Department.FacultyId).FirstOrDefaultAsync();

    /// <summary>Bölümün fakültesi. Bölüm yoksa null.</summary>
    public static Task<int?> OfDepartmentAsync(AppDbContext db, int departmentId) =>
        db.Departments.AsNoTracking().Where(d => d.Id == departmentId).Select(d => (int?)d.FacultyId).FirstOrDefaultAsync();

    /// <summary>
    /// İşlem kaydı için fakülte (kayıt anında kopyalanır): bölüm verildiyse onun fakültesi; yoksa işlemi yapanın fakültesi
    /// (Dekanlık hesabı → Dekanlığı olduğu fakülte, diğerleri → bölümünün fakültesi). Rektörlük / bilinmiyorsa null.
    /// </summary>
    public static async Task<int?> ForAuditAsync(AppDbContext db, int? userId, int? departmentId)
    {
        if (departmentId is int d)
            return await OfDepartmentAsync(db, d);
        if (userId is not int id)
            return null;
        if (await DeanFacultyOfAsync(db, id) is int dean)
            return dean;
        return await db.Users.AsNoTracking().Where(u => u.Id == id && u.Department != null)
            .Select(u => (int?)u.Department!.FacultyId).FirstOrDefaultAsync();
    }

    /// <summary>
    /// Tanım verileri (şablon/kural) için varsayılan fakülte: verilmezse ilk fakülte (Id sırası), hiç fakülte yoksa null.
    /// Sadece eski/tek fakülteli çağrılarda kullanılır.
    /// </summary>
    public static Task<int?> FirstFacultyIdAsync(AppDbContext db) =>
        db.Faculties.AsNoTracking().OrderBy(f => f.Id).Select(f => (int?)f.Id).FirstOrDefaultAsync();
}
