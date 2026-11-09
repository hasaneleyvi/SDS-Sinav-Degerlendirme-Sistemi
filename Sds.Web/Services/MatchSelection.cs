namespace Sds.Web.Services;

/// <summary>
/// Adım 3 manuel eşleştirmede ekrandaki seçim (veritabanı yok).
/// Optik tarafı: checkbox ile birden fazla satır işaretlenebilir (toplu göz ardı için).
/// Sınıf listesi tarafı: tek seçim (radio). Eşleştirme için tam 1 optik + 1 öğrenci gerekir.
/// </summary>
public class MatchSelection
{
    private readonly HashSet<int> _checkedOptik = [];

    public IReadOnlyCollection<int> CheckedOptik => _checkedOptik;
    public string? SelectedStudent { get; private set; }

    /// <summary>"Seçili Kayıtları Eşleştir" aktif mi?</summary>
    public bool CanMatch => _checkedOptik.Count == 1 && SelectedStudent is not null;

    /// <summary>Bir şey seçilmiş ama eşleştirme koşulu sağlanmamışsa ipucu gösterilir.</summary>
    public bool ShowHint => !CanMatch && (_checkedOptik.Count > 0 || SelectedStudent is not null);

    public bool IsChecked(int optikRecordId) => _checkedOptik.Contains(optikRecordId);

    public void SetChecked(int optikRecordId, bool value)
    {
        if (value) _checkedOptik.Add(optikRecordId);
        else _checkedOptik.Remove(optikRecordId);
    }

    public void ToggleChecked(int optikRecordId) => SetChecked(optikRecordId, !IsChecked(optikRecordId));

    /// <summary>Son tıklanan öğrenci seçilir (aç/kapa değil): ekranda görünen seçim her zaman budur.</summary>
    public void SelectStudent(string studentNumber) => SelectedStudent = studentNumber;

    public void Clear()
    {
        _checkedOptik.Clear();
        SelectedStudent = null;
    }

    /// <summary>
    /// Seçili optik satırını seçili öğrenciyle taslakta eşleştirir; başarılıysa iki seçim de temizlenir.
    /// </summary>
    public bool TryMatch(MatchingDraft draft)
    {
        if (!CanMatch || !draft.Match(_checkedOptik.Single(), SelectedStudent!)) return false;
        Clear();
        return true;
    }
}
