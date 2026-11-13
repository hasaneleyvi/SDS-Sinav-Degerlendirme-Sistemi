namespace Sds.Web.Services;

/// <summary>
/// Adım 5 matrisindeki ekrandaki işaretler (veritabanı yok). Kaydedilmemiş işaretler, çıktı
/// ekleme/düzenleme/silme sonrası sunucudan yeni durum gelince (Rebase) korunur; sadece silinen
/// çıktıların ve geçersiz soru numaralarının işaretleri atılır.
/// </summary>
public class OutcomeMatrixDraft
{
    private readonly HashSet<(int OutcomeId, int QuestionNo)> _links = [];

    public OutcomeMatrixDraft(OutcomeMatrixState state) => Reset(state);

    /// <summary>Ekrandaki işaretler (çıktı Id, A soru no).</summary>
    public IReadOnlyCollection<(int OutcomeId, int QuestionNo)> Links => _links;

    /// <summary>Kaydedilmemiş değişiklik var mı.</summary>
    public bool Dirty { get; private set; }

    public bool Contains(int outcomeId, int questionNo) => _links.Contains((outcomeId, questionNo));

    public void Set(int outcomeId, int questionNo, bool value)
    {
        var changed = value ? _links.Add((outcomeId, questionNo)) : _links.Remove((outcomeId, questionNo));
        Dirty |= changed;
    }

    /// <summary>Kayıtlı duruma dön (sayfa ilk açılışı).</summary>
    public void Reset(OutcomeMatrixState state)
    {
        _links.Clear();
        _links.UnionWith(state.Links);
        Dirty = false;
    }

    /// <summary>Sunucudan yeni durum geldi: yerel işaretler korunur, geçersiz olanlar atılır.</summary>
    public void Rebase(OutcomeMatrixState state)
    {
        var ids = state.Outcomes.Select(o => o.Id).ToHashSet();
        _links.RemoveWhere(l => !ids.Contains(l.OutcomeId) || l.QuestionNo < 1 || l.QuestionNo > state.QuestionCount);
    }

    /// <summary>Çıktı yeni sürüme geçti: eski Id'li işaretler yeni Id'ye taşınır (Görev 24-B; kaydedilmemiş durum korunur).</summary>
    public void Move(int fromOutcomeId, int toOutcomeId)
    {
        var moved = _links.Where(l => l.OutcomeId == fromOutcomeId).ToList();
        foreach (var link in moved)
        {
            _links.Remove(link);
            _links.Add((toOutcomeId, link.QuestionNo));
        }
    }

    /// <summary>İşaretler kaydedildi.</summary>
    public void MarkSaved() => Dirty = false;
}
