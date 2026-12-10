using Folio.Core.Bridge.Protocol;
using Folio.Core.Session;
using Folio.ViewModels.Editor;
using Xunit;

namespace Folio.ViewModels.Tests.Editor;

/// <summary><see cref="LfText"/>, <see cref="EditorShortcuts"/> and <see cref="EditorViewStates"/> (ADR 0131, 0132).</summary>
public sealed class EditorHelpersTests
{
    [Theory]
    [InlineData("a\r\nb\rc\n", "a\nb\nc\n")]
    [InlineData("", "")]
    [InlineData("\r\r\n", "\n\n")]
    public void Normalize_turns_every_terminator_into_lf(string input, string expected) =>
        Assert.Equal(expected, LfText.Normalize(input));

    [Fact]
    public void Diff_of_equal_texts_is_null() => Assert.Null(LfText.Diff("same\n", "same\n"));

    [Theory]
    [InlineData("abc\ndef\n", "abc\nXdef\n")]
    [InlineData("abc\ndef\n", "abc\n")]
    [InlineData("", "new\ntext")]
    [InlineData("one\ntwo\nthree", "one\nthree")]
    [InlineData("x😀y", "x😁y")] // a changed astral character is replaced whole, never half a surrogate pair
    public void Diff_is_one_edit_that_turns_old_into_new(string oldLf, string newLf)
    {
        Folio.Core.Documents.TextEdit edit = LfText.Diff(oldLf, newLf)!;
        Assert.Equal(newLf, Apply(oldLf, edit));
        Assert.False(char.IsLowSurrogate(edit.Text.FirstOrDefault()));
    }

    [Theory]
    [InlineData("Ctrl+S", "Ctrl+KeyS")]
    [InlineData("Ctrl+Shift+P", "Ctrl+Shift+KeyP")]
    [InlineData("Ctrl+1", "Ctrl+Digit1")]
    [InlineData("Ctrl+Tab", "Ctrl+Tab")]
    [InlineData("Alt+Up", "Alt+ArrowUp")]
    [InlineData("F5", "F5")]
    [InlineData("Ctrl+Plus", "Ctrl+Equal")]
    public void Gestures_map_to_keyboard_event_code_chords(string gesture, string chord) =>
        Assert.Equal(chord, EditorShortcuts.ToChord(gesture));

    [Fact]
    public void The_view_commands_are_forwarded_from_the_editor_so_Ctrl_Shift_V_never_reaches_Monaco_as_paste()
    {
        // ADR 0170: the page forwards every chord of this table before Monaco sees it (and cancels the key's default
        // action), so Ctrl+Shift+V cycles the view instead of pasting as plain text.
        using var t = new TestApp();
        IReadOnlyList<ForwardedShortcut> table = EditorShortcuts.FromCommands(t.App.Commands.Commands);
        Assert.Contains(table, s => s.Chord == "Ctrl+Shift+KeyV" && s.CommandId == Commands.CommandIds.ViewCycle);
        Assert.Contains(table, s => s.Chord == "Ctrl+Digit1" && s.CommandId == Commands.CommandIds.ViewRaw);
        Assert.Contains(table, s => s.Chord == "Ctrl+Digit2" && s.CommandId == Commands.CommandIds.ViewRendered);
        Assert.Contains(table, s => s.Chord == "Ctrl+Digit3" && s.CommandId == Commands.CommandIds.ViewSplit);
    }

    [Theory]
    [InlineData("A")] // plain typing stays in the editor
    [InlineData("Shift+A")]
    [InlineData("Win+E")]
    public void Typing_keys_and_win_chords_are_not_forwarded(string gesture) =>
        Assert.Null(EditorShortcuts.ToChord(gesture));

    [Fact]
    public void View_state_round_trips_through_the_tab_blob()
    {
        var state = new EditorViewState
        {
            Cursor = new Position { Line = 7, Column = 3 },
            Selections = [new Selection { Anchor = new Position { Line = 7, Column = 1 }, Active = new Position { Line = 7, Column = 3 } }],
            FirstVisibleLine = 4,
            ScrollTop = 57.5,
            Zoom = 1.25,
            ViewMode = ViewMode.Raw,
        };

        TabViewState tab = EditorViewStates.ToTabViewState(state, new TabViewState());
        Assert.Equal(7, tab.CaretLine);
        Assert.Equal(3, tab.CaretColumn);
        Assert.Equal(4, tab.FirstVisibleLine);

        EditorViewState back = EditorViewStates.ToEditorViewState(tab, 1.0)!;
        Assert.Equal(57.5, back.ScrollTop);
        Assert.Equal(1.25, back.Zoom);
        Assert.Equal(7, back.Selections[0].Active.Line);
    }

    [Fact]
    public void An_empty_tab_state_at_default_zoom_restores_nothing() =>
        Assert.Null(EditorViewStates.ToEditorViewState(new TabViewState(), 1.0));

    private static string Apply(string text, Folio.Core.Documents.TextEdit edit)
    {
        int start = Offset(text, edit.StartLine, edit.StartColumn);
        int end = Offset(text, edit.EndLine, edit.EndColumn);
        return string.Concat(text.AsSpan(0, start), edit.Text, text.AsSpan(end));
    }

    private static int Offset(string text, long line, long column)
    {
        int offset = 0;
        for (long l = 1; l < line; l++)
        {
            offset = text.IndexOf('\n', offset) + 1;
        }

        return offset + (int)column - 1;
    }
}
