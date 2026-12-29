using System.Text.RegularExpressions;
using Xunit;

namespace Folio.Architecture.Tests;

/// <summary>
/// Source check for the keys the Mac window keeps while the shown tab's earlier page is still closing (ADR 0905). What they do was tried by
/// hand; these are the places where a later change would lose keys, or give them to the wrong tab, without a word.
/// </summary>
public class MacHeldKeysRulesTests
{
    [Fact]
    public void Keys_are_held_whenever_the_shown_tab_has_to_wait_for_its_page()
    {
        string show = Method("private async void ShowActive()");
        int start = show.IndexOf("_pages!.ShowAsync(", StringComparison.Ordinal);
        int hold = show.IndexOf("if (!showing.IsCompleted) HoldKeys();", StringComparison.Ordinal);
        int wait = show.IndexOf("await showing", StringComparison.Ordinal);

        Assert.True(start >= 0 && start < hold && hold < wait, show);
    }

    [Fact]
    public void Held_keys_go_only_to_the_tab_that_is_still_shown()
    {
        string show = Method("private async void ShowActive()");
        int check = show.IndexOf("if (editor is null || !ReferenceEquals(_shown, tab)) return;", StringComparison.Ordinal);
        int give = show.IndexOf("editor.TypeFirst(text)", StringComparison.Ordinal);

        Assert.True(check >= 0 && check < give, show);
        Assert.Contains("if (!ReferenceEquals(tab, _shown)) DropHeldKeys();", Method("private void Follow("), StringComparison.Ordinal);
    }

    /// <summary>Follow Changes can show a tab while the user types in a panel.</summary>
    [Fact]
    public void Held_keys_take_the_keyboard_only_when_the_text_may_have_it()
    {
        Assert.Contains("if (_textTakesKeyboard && _between is null) _held.Take();", Method("private void HoldKeys()"), StringComparison.Ordinal);

        string leave = Method("public void LeaveKeyboard()");
        Assert.Contains("_textTakesKeyboard = false;", leave, StringComparison.Ordinal);
        Assert.Contains("held.Release();", leave, StringComparison.Ordinal);
    }

    /// <summary>Without this, keys typed into a tab that was just moved to a new window were lost.</summary>
    [Fact]
    public void A_new_window_places_held_keys_once_it_has_a_view()
    {
        Assert.Contains("PlaceHeldKeys();", Method("protected override void OnHandlerChanged()"), StringComparison.Ordinal);
    }

    private static string Method(string signature)
    {
        string path = Path.Combine(ArchitectureRules.FindRepoRoot(), "src", "Folio.App.Maui", "Views", "FolioWindowPage.cs");
        string text = File.ReadAllText(path).ReplaceLineEndings("\n");
        Match found = Regex.Match(text, Regex.Escape(signature) + @".*?\n    \}\n", RegexOptions.Singleline);
        Assert.True(found.Success, signature);
        return found.Value;
    }
}
