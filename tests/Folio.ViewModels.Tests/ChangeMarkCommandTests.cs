using Folio.ViewModels.Commands;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>
/// View, Next change / Previous change / Clear change marks (folio-d64.2.2, ADR 0834): the commands send the page the same
/// <c>editor.action</c> values F8, Shift+F8 and Esc stand for, and F8 is shown but never bound by the host (the page owns the key).
/// </summary>
public sealed class ChangeMarkCommandTests
{
    [Fact]
    public async Task Each_command_asks_the_page_for_its_action()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        await window.OpenDocumentAsync(t.Temp.Write("doc.md", "a\n\nb\n"), Ct);
        var requested = new List<string>();
        window.ActiveTab!.EditorActionRequested += (_, e) => requested.Add(e.Action);

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.ViewNextChange, null, Ct));
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.ViewPreviousChange, null, Ct));
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.ViewClearChangeMarks, null, Ct));

        Assert.Equal([EditorActions.NextChange, EditorActions.PreviousChange, EditorActions.ClearChangeMarks], requested);
        Assert.Equal(["nextChange", "previousChange", "clearChangeMarks"], requested); // the wire values the page matches
    }

    [Fact]
    public void They_need_an_open_tab()
    {
        using var t = new TestApp();
        foreach (string id in new[] { CommandIds.ViewNextChange, CommandIds.ViewPreviousChange, CommandIds.ViewClearChangeMarks })
        {
            Assert.True(t.App.Commands.TryGet(id, out FolioCommand? command));
            Assert.False(command!.IsEnabled, id);
        }
    }

    [Fact]
    public void F8_is_shown_but_is_not_a_default_gesture_so_the_shell_and_the_page_router_never_take_it()
    {
        using var t = new TestApp();
        FolioCommand next = t.App.Commands.Commands.Single(c => c.Id == CommandIds.ViewNextChange);
        FolioCommand previous = t.App.Commands.Commands.Single(c => c.Id == CommandIds.ViewPreviousChange);
        FolioCommand clear = t.App.Commands.Commands.Single(c => c.Id == CommandIds.ViewClearChangeMarks);

        Assert.Null(next.DefaultGesture);
        Assert.Null(previous.DefaultGesture);
        Assert.Equal("F8", next.ScopedGesture);
        Assert.Equal("Shift+F8", previous.ScopedGesture);
        Assert.Equal(FolioCommand.DocumentScope, next.GestureScope);
        Assert.Null(clear.DefaultGesture);
        Assert.Null(clear.ScopedGesture);
        // Nothing else may take F8 (a forwarded F8 would step twice, and would take it from the diff and version views).
        Assert.DoesNotContain(t.App.Commands.Commands, c => c.DefaultGesture is "F8" or "Shift+F8");
    }

    [Fact]
    public void The_palette_lists_them_in_the_View_category_with_where_the_keys_work()
    {
        using var t = new TestApp();
        var palette = new CommandPaletteViewModel(t.App.Commands);

        PaletteItem next = palette.Items.Single(i => i.Id == CommandIds.ViewNextChange);
        Assert.Equal("F8 (in the document)", next.GestureText);
        Assert.StartsWith("View: Next Change", next.AccessibleName, StringComparison.Ordinal);
        Assert.Equal("Shift+F8 (in the document)", palette.Items.Single(i => i.Id == CommandIds.ViewPreviousChange).GestureText);
        Assert.Equal(string.Empty, palette.Items.Single(i => i.Id == CommandIds.ViewClearChangeMarks).GestureText);
    }
}
