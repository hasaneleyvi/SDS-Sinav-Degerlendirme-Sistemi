using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Adım 5 matrisi: kaydedilmemiş işaretler çıktı ekleme/düzenleme/silme sonrası kaybolmaz.</summary>
public class OutcomeMatrixDraftTests
{
    private static OutcomeMatrixState State(int questionCount, IEnumerable<int> outcomeIds, params (int, int)[] links) => new()
    {
        Status = ExamFileStatus.Ok,
        QuestionCount = questionCount,
        Outcomes = outcomeIds.Select((id, i) => new OutcomeItem(id, $"ÖÇ{i + 1}", $"Çıktı {id}")).ToList(),
        Links = [.. links]
    };

    [Fact]
    public void Starts_from_saved_links_and_tracks_changes()
    {
        var draft = new OutcomeMatrixDraft(State(4, [1, 2], (1, 1)));

        Assert.True(draft.Contains(1, 1));
        Assert.False(draft.Dirty);

        draft.Set(2, 3, true);
        Assert.True(draft.Contains(2, 3));
        Assert.True(draft.Dirty);

        draft.MarkSaved();
        Assert.False(draft.Dirty);
    }

    [Fact]
    public void Unsaved_links_survive_adding_and_editing_an_outcome()
    {
        var draft = new OutcomeMatrixDraft(State(4, [1, 2]));
        draft.Set(1, 2, true);
        draft.Set(2, 4, true);

        // Yeni çıktı (3) eklendi: sunucudaki kayıtlı ilişki hâlâ boş
        draft.Rebase(State(4, [1, 2, 3]));
        // Çıktı 1'in metni düzenlendi
        draft.Rebase(State(4, [1, 2, 3]));

        Assert.True(draft.Contains(1, 2));
        Assert.True(draft.Contains(2, 4));
        Assert.True(draft.Dirty);
    }

    [Fact]
    public void Deleting_an_outcome_drops_only_its_links()
    {
        var draft = new OutcomeMatrixDraft(State(4, [1, 2, 3]));
        draft.Set(1, 1, true);
        draft.Set(2, 2, true);
        draft.Set(3, 3, true);

        draft.Rebase(State(4, [1, 3]));

        Assert.Equal([(1, 1), (3, 3)], draft.Links.OrderBy(l => l.OutcomeId));
        Assert.True(draft.Dirty);
    }

    [Fact]
    public void Reset_returns_to_saved_links()
    {
        var draft = new OutcomeMatrixDraft(State(4, [1]));
        draft.Set(1, 2, true);

        draft.Reset(State(4, [1], (1, 4)));

        Assert.Equal([(1, 4)], draft.Links);
        Assert.False(draft.Dirty);
    }

    [Fact]
    public void Setting_same_value_does_not_mark_dirty()
    {
        var draft = new OutcomeMatrixDraft(State(4, [1], (1, 1)));
        draft.Set(1, 1, true);
        draft.Set(1, 2, false);
        Assert.False(draft.Dirty);
    }
}
