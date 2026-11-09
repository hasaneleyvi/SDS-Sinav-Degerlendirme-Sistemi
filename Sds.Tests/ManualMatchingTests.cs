using Sds.Web.Data.Entities;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>Adım 3 manuel eşleştirme taslağı (veritabanı yok).</summary>
public class ManualMatchingTests
{
    // 1: otomatik eşleşti, 2 ve 3: eşleşmedi, 4: kayıtlı göz ardı; listede 2 öğrenci eşleşmemiş
    private static MatchingState State(params MatchRow[] extra) => new()
    {
        Status = ExamFileStatus.Ok,
        Rows =
        [
            new(1, 3, "233011001", "Ahmet Yılmaz", "233011001", "Ahmet Yılmaz", MatchRowStatus.Matched, false, MatchMethod.Exact),
            new(2, 4, "999999999", "Ayşe Demir", null, null, MatchRowStatus.Unmatched, false),
            new(3, 5, "888888888", "Çağrı Öztürk", null, null, MatchRowStatus.Unmatched, false),
            new(4, 6, "777777777", "Boş Satır", null, null, MatchRowStatus.Ignored, false),
            .. extra
        ],
        Absent = [new("233011002", "Ayşe Demir"), new("233011003", "Çağrı Öztürk")]
    };

    [Fact]
    public void Manual_match_moves_both_records_to_pending()
    {
        var draft = new MatchingDraft(State());

        Assert.True(draft.Match(2, "233011002"));

        var pending = Assert.Single(draft.PendingMatches);
        Assert.Equal((2, "233011002"), (pending.Optik.OptikRecordId, pending.Student.StudentNumber));
        Assert.Equal([3], draft.UnmatchedOptik.Select(r => r.OptikRecordId));
        Assert.Equal(["233011003"], draft.UnmatchedStudents.Select(s => s.StudentNumber));
        Assert.Equal([new ManualMatchPair(2, "233011002")], draft.ToDecisions().Matches);
    }

    [Fact]
    public void Undo_returns_both_records_to_unmatched_tables()
    {
        var draft = new MatchingDraft(State());
        draft.Match(2, "233011002");

        Assert.True(draft.UndoMatch(2));

        Assert.Empty(draft.PendingMatches);
        Assert.Equal([2, 3], draft.UnmatchedOptik.Select(r => r.OptikRecordId));
        Assert.Equal(2, draft.UnmatchedStudents.Count);
        Assert.False(draft.HasChanges);
    }

    [Fact]
    public void Same_record_cannot_be_matched_twice()
    {
        var draft = new MatchingDraft(State());
        draft.Match(2, "233011002");

        Assert.False(draft.Match(2, "233011003"));   // aynı optik satırı
        Assert.False(draft.Match(3, "233011002"));   // aynı öğrenci
        Assert.False(draft.Match(1, "233011003"));   // otomatik eşleşmiş satır
        Assert.False(draft.Match(3, "233011001"));   // otomatik eşleşmiş öğrenci
        Assert.False(draft.Match(4, "233011003"));   // göz ardı edilmiş satır
        Assert.Single(draft.PendingMatches);
    }

    [Fact]
    public void Ignore_and_undo_ignore()
    {
        var draft = new MatchingDraft(State());

        Assert.Equal(2, draft.Ignore([2, 3, 1]));   // eşleşmiş satır (1) göz ardı edilemez
        Assert.Equal([2, 3, 4], draft.IgnoredRows.Select(r => r.OptikRecordId));
        Assert.Empty(draft.UnmatchedOptik);

        Assert.True(draft.Unignore(2));             // bekleyen göz ardı geri alındı
        Assert.True(draft.Unignore(4));             // kayıtlı göz ardı geri alınacak
        Assert.False(draft.Unignore(1));

        Assert.Equal([2, 4], draft.UnmatchedOptik.Select(r => r.OptikRecordId));
        var decisions = draft.ToDecisions();
        Assert.Equal([3], decisions.IgnoreIds);
        Assert.Equal([4], decisions.UnignoreIds);
    }

    [Fact]
    public void Restored_row_can_be_matched_manually()
    {
        var draft = new MatchingDraft(State());
        draft.Unignore(4);

        Assert.True(draft.Match(4, "233011003"));
        Assert.Equal([4], draft.ToDecisions().UnignoreIds);
    }

    [Fact]
    public void Absent_are_students_without_optik_or_pending_match()
    {
        var draft = new MatchingDraft(State());
        draft.Match(3, "233011003");

        var absent = draft.Overview().Where(r => r.Status == MatchDisplayStatus.Absent).ToList();

        Assert.Equal(["233011002"], absent.Select(a => a.ListNo));
        Assert.All(absent, a => Assert.Null(a.OptikNo));
    }

    [Fact]
    public void All_processed_only_when_every_row_is_matched_or_ignored()
    {
        var draft = new MatchingDraft(State());
        Assert.False(draft.AllProcessed);

        draft.Match(2, "233011002");
        Assert.False(draft.AllProcessed);

        draft.Ignore([3]);
        Assert.True(draft.AllProcessed);

        draft.UndoMatch(2);
        Assert.False(draft.AllProcessed);
    }

    [Fact]
    public void Pending_suggestion_blocks_all_processed()
    {
        var suggestion = new MatchRow(5, 7, "033011004", "Ali", "233011004", "Ali", MatchRowStatus.Suggested, false, MatchMethod.Suggested);
        var draft = new MatchingDraft(State(suggestion));
        draft.Ignore([2, 3]);

        Assert.DoesNotContain(draft.UnmatchedOptik, r => r.OptikRecordId == 5);
        Assert.False(draft.AllProcessed);
    }

    [Fact]
    public void Overview_uses_color_codes()
    {
        var accepted = new MatchRow(5, 7, "033011004", "Ali", "233011004", "Ali", MatchRowStatus.Matched, false, MatchMethod.Suggested);
        var draft = new MatchingDraft(State(accepted));
        draft.Match(2, "233011002");

        var statuses = draft.Overview().Select(r => (r.OptikNo ?? r.ListNo, r.Status, r.Pending)).ToList();

        Assert.Equal(
        [
            ("233011001", MatchDisplayStatus.Auto, false),
            ("999999999", MatchDisplayStatus.Manual, true),
            ("888888888", MatchDisplayStatus.Unprocessed, false),
            ("777777777", MatchDisplayStatus.Ignored, false),
            ("033011004", MatchDisplayStatus.Suggested, false),
            ("233011003", MatchDisplayStatus.Absent, false)
        ], statuses);
    }

    [Fact]
    public void Rebase_keeps_still_valid_decisions()
    {
        var draft = new MatchingDraft(State());
        draft.Match(2, "233011002");
        draft.Ignore([3]);

        // Yeni durumda 2 numaralı satır artık eşleşmiş (başka yerden kaydedildi)
        var fresh = State();
        fresh.Rows[1] = fresh.Rows[1] with { Status = MatchRowStatus.Matched, ListNo = "233011002", Method = MatchMethod.Manual };
        var rebased = draft.Rebase(fresh);

        Assert.Empty(rebased.PendingMatches);
        Assert.Equal([3], rebased.ToDecisions().IgnoreIds);
    }

    // ---- Ekrandaki seçim (MatchSelection) ----

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(0, true, false)]
    [InlineData(1, false, false)]
    [InlineData(1, true, true)]
    [InlineData(2, false, false)]
    [InlineData(2, true, false)]
    public void Match_button_needs_exactly_one_optik_and_one_student(int checkedOptik, bool studentSelected, bool canMatch)
    {
        var selection = new MatchSelection();
        for (var id = 2; id < 2 + checkedOptik; id++) selection.SetChecked(id, true);
        if (studentSelected) selection.SelectStudent("233011002");

        Assert.Equal(canMatch, selection.CanMatch);
        // İpucu: bir şey seçilmiş ama eşleştirme yapılamıyorsa görünür
        Assert.Equal(!canMatch && (checkedOptik > 0 || studentSelected), selection.ShowHint);
    }

    [Fact]
    public void Last_clicked_student_is_matched_not_an_earlier_one()
    {
        // Hata senaryosu: önce başka öğrenciye, sonra doğru öğrenciye tıklandı
        var draft = new MatchingDraft(State());
        var selection = new MatchSelection();
        selection.SetChecked(3, true);
        selection.SelectStudent("233011002");
        selection.SelectStudent("233011003");
        selection.SelectStudent("233011003");   // aynı satıra ikinci tık seçimi kaldırmaz

        Assert.True(selection.TryMatch(draft));

        var pending = Assert.Single(draft.PendingMatches);
        Assert.Equal((3, "233011003"), (pending.Optik.OptikRecordId, pending.Student.StudentNumber));
        // İki seçim de temizlendi; kayıtlar iki tablodan da düştü
        Assert.Null(selection.SelectedStudent);
        Assert.Empty(selection.CheckedOptik);
        Assert.DoesNotContain(draft.UnmatchedOptik, r => r.OptikRecordId == 3);
        Assert.DoesNotContain(draft.UnmatchedStudents, s => s.StudentNumber == "233011003");
    }

    [Fact]
    public void Clear_removes_every_selection_and_disables_match()
    {
        var selection = new MatchSelection();
        selection.SetChecked(2, true);
        selection.SelectStudent("233011002");

        selection.Clear();   // arama değişince / liste yenilenince sayfa bunu çağırır

        Assert.False(selection.CanMatch);
        Assert.False(selection.ShowHint);
        Assert.Null(selection.SelectedStudent);
    }

    [Fact]
    public void Failed_match_keeps_draft_unchanged()
    {
        var draft = new MatchingDraft(State());
        var selection = new MatchSelection();
        selection.SetChecked(1, true);                 // zaten otomatik eşleşmiş satır
        selection.SelectStudent("233011002");

        Assert.False(selection.TryMatch(draft));
        Assert.Empty(draft.PendingMatches);
    }

    [Fact]
    public void Row_click_toggles_optik_checkbox()
    {
        var selection = new MatchSelection();

        selection.ToggleChecked(2);
        Assert.True(selection.IsChecked(2));
        selection.ToggleChecked(2);
        Assert.False(selection.IsChecked(2));
    }

    [Theory]
    [InlineData("cagri", true)]
    [InlineData("ÇAĞRI", true)]
    [InlineData("öztürk", true)]
    [InlineData("OZTURK", true)]
    [InlineData("8888", true)]
    [InlineData("ayse", false)]
    public void Search_ignores_turkish_characters_and_case(string term, bool found)
    {
        Assert.Equal(found, TextSearch.Matches(term, "888888888", "Çağrı Öztürk"));
    }

    [Fact]
    public void Search_handles_dotted_and_dotless_i()
    {
        Assert.True(TextSearch.Matches("ibrahim", "İbrahim Koç"));
        Assert.True(TextSearch.Matches("IŞIK", "Furkan Işık"));
        Assert.True(TextSearch.Matches("", "Herkes"));
    }
}
