using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

/// <summary>
/// Adım 5 matrisindeki ekrandaki işaretler (veritabanı yok). Kaydedilmemiş işaretler, çıktı
/// ekleme/düzenleme/silme sonrası sunucudan yeni durum gelince (Rebase) korunur; sadece silinen
/// çıktıların ve geçersiz soru numaralarının işaretleri atılır.
/// Görev 27: her işaretin rolü (birincil/ikincil), ağırlığı (%), gerekçesi ve kaynağı da tutulur. Bir soruya çıktı eklenip
/// çıkarılınca o sorunun ağırlıkları varsayılana döner (<see cref="OutcomeWeights.Rebalance"/>: B %70 / İ %30, tekse B %100).
/// </summary>
public class OutcomeMatrixDraft
{
    private readonly Dictionary<(int OutcomeId, int QuestionNo), OutcomeLink> _links = [];
    // Çıktıların ekrandaki sırası (varsayılan dağılımda birincil/ikincil sırası için)
    private List<int> _order = [];

    public OutcomeMatrixDraft(OutcomeMatrixState state) => Reset(state);

    /// <summary>Ekrandaki işaretler (çıktı Id, A soru no).</summary>
    public IReadOnlyCollection<(int OutcomeId, int QuestionNo)> Links => _links.Keys;

    /// <summary>Tüm ilişkiler (rol, ağırlık, gerekçe, kaynak ile) — kayıtta sunucuya gider.</summary>
    public IReadOnlyCollection<OutcomeLink> Details => _links.Values;

    /// <summary>Kaydedilmemiş değişiklik var mı.</summary>
    public bool Dirty { get; private set; }

    public bool Contains(int outcomeId, int questionNo) => _links.ContainsKey((outcomeId, questionNo));

    public OutcomeLink? Get(int outcomeId, int questionNo) => _links.GetValueOrDefault((outcomeId, questionNo));

    /// <summary>Bir sorunun ilişkileri (çıktı sırasına göre).</summary>
    public List<OutcomeLink> LinksOf(int questionNo) =>
        _links.Values.Where(l => l.QuestionNo == questionNo).OrderBy(l => OrderOf(l.OutcomeId)).ToList();

    /// <summary>Ağırlık/rol hataları (kaydetmeden önce gösterilir; sunucu da aynı kuralı uygular).</summary>
    public List<string> Errors(Func<int, string>? label = null) => OutcomeWeights.Validate(_links.Values, label);

    public void Set(int outcomeId, int questionNo, bool value)
    {
        bool changed;
        if (value)
        {
            changed = _links.TryAdd((outcomeId, questionNo),
                new OutcomeLink(outcomeId, questionNo, LinksOf(questionNo).Count == 0 ? OutcomeLinkRole.Birincil : OutcomeLinkRole.Ikincil));
        }
        else
            changed = _links.Remove((outcomeId, questionNo));
        if (!changed)
            return;
        Dirty = true;
        Rebalance(questionNo);
    }

    /// <summary>Rol değiştir. Birincil seçilince aynı sorudaki diğer birincil İkincil olur (en fazla bir birincil); ağırlıklar varsayılana döner.</summary>
    public void SetRole(int outcomeId, int questionNo, OutcomeLinkRole role)
    {
        if (Get(outcomeId, questionNo) is not { } link || link.Role == role)
            return;
        if (role == OutcomeLinkRole.Birincil)
        {
            foreach (var other in LinksOf(questionNo).Where(l => l.OutcomeId != outcomeId && l.Role == OutcomeLinkRole.Birincil))
                _links[(other.OutcomeId, questionNo)] = Manual(other with { Role = OutcomeLinkRole.Ikincil });
        }
        _links[(outcomeId, questionNo)] = Manual(link with { Role = role });
        Dirty = true;
        Rebalance(questionNo);
    }

    /// <summary>Ağırlığı elle değiştir (toplam 100 olmalı; olmazsa Errors uyarır).</summary>
    public void SetWeight(int outcomeId, int questionNo, int weight)
    {
        if (Get(outcomeId, questionNo) is not { } link || link.WeightPercent == weight)
            return;
        _links[(outcomeId, questionNo)] = Manual(link with { WeightPercent = weight });
        Dirty = true;
    }

    public void SetRationale(int outcomeId, int questionNo, string? rationale)
    {
        if (Get(outcomeId, questionNo) is not { } link || link.Rationale == rationale)
            return;
        _links[(outcomeId, questionNo)] = Manual(link with { Rationale = rationale });
        Dirty = true;
    }

    /// <summary>Sorunun ağırlıklarını varsayılana döndür (B %70 / İ %30).</summary>
    public void ApplyDefaults(int questionNo)
    {
        Dirty = true;
        Rebalance(questionNo);
    }

    /// <summary>Bir sorunun ilişkilerini verilenlerle değiştir (örn. kaydedilen yapay zekâ önerisi). Dirty değişmez.</summary>
    public void ReplaceQuestion(int questionNo, IEnumerable<OutcomeLink> links)
    {
        foreach (var key in _links.Keys.Where(k => k.QuestionNo == questionNo).ToList())
            _links.Remove(key);
        foreach (var link in links)
            _links[(link.OutcomeId, questionNo)] = link with { QuestionNo = questionNo };
    }

    /// <summary>Kayıtlı duruma dön (sayfa ilk açılışı).</summary>
    public void Reset(OutcomeMatrixState state)
    {
        _order = state.Outcomes.Select(o => o.Id).ToList();
        _links.Clear();
        foreach (var key in state.Links)
            _links[key] = state.Details.TryGetValue(key, out var info) ? info : new OutcomeLink(key.OutcomeId, key.QuestionNo);
        // Ayrıntısı gelmeyen (eski biçim) sorular varsayılan dağılımla
        foreach (var q in state.Links.Where(k => !state.Details.ContainsKey(k)).Select(k => k.QuestionNo).Distinct().ToList())
            Rebalance(q);
        Dirty = false;
    }

    /// <summary>Sunucudan yeni durum geldi: yerel işaretler korunur, geçersiz olanlar atılır.</summary>
    public void Rebase(OutcomeMatrixState state)
    {
        _order = state.Outcomes.Select(o => o.Id).ToList();
        var ids = _order.ToHashSet();
        var removed = _links.Keys.Where(l => !ids.Contains(l.OutcomeId) || l.QuestionNo < 1 || l.QuestionNo > state.QuestionCount).ToList();
        foreach (var key in removed)
            _links.Remove(key);
        foreach (var q in removed.Select(k => k.QuestionNo).Where(q => q >= 1 && q <= state.QuestionCount).Distinct())
            Rebalance(q);
    }

    /// <summary>Çıktı yeni sürüme geçti: eski Id'li işaretler yeni Id'ye taşınır (Görev 24-B; kaydedilmemiş durum korunur).</summary>
    public void Move(int fromOutcomeId, int toOutcomeId)
    {
        var moved = _links.Values.Where(l => l.OutcomeId == fromOutcomeId).ToList();
        foreach (var link in moved)
        {
            _links.Remove((fromOutcomeId, link.QuestionNo));
            _links[(toOutcomeId, link.QuestionNo)] = link with { OutcomeId = toOutcomeId };
        }
    }

    /// <summary>İşaretler kaydedildi.</summary>
    public void MarkSaved() => Dirty = false;

    private int OrderOf(int outcomeId)
    {
        var index = _order.IndexOf(outcomeId);
        return index < 0 ? int.MaxValue : index;
    }

    // Soru değişti: varsayılan ağırlıklar (elle değişiklik kaynağı öğretim elemanı yapar)
    private void Rebalance(int questionNo)
    {
        var current = LinksOf(questionNo);
        var balanced = OutcomeWeights.Rebalance(current);
        for (var i = 0; i < balanced.Count; i++)
        {
            var link = balanced[i];
            _links[(link.OutcomeId, questionNo)] = OutcomeWeights.SameAssignment([link], [current[i]]) ? link : Manual(link);
        }
    }

    private static OutcomeLink Manual(OutcomeLink link) => link with { Source = OutcomeLinkSource.OgretimElemani };
}
