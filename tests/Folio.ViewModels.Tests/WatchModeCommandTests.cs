using System.ComponentModel;
using Folio.Core.Changes;
using Folio.ViewModels.Commands;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>
/// The watch mode UI glue (folio-q81.2, ADR 0838): the three View / palette commands set the active tab's mode, the status bar and
/// accessibility texts follow it, and the tab's accessible description carries the mode in words.
/// </summary>
public sealed class WatchModeCommandTests
{
    [Theory]
    [InlineData(CommandIds.ViewWatchLive, WatchMode.Live)]
    [InlineData(CommandIds.ViewWatchMonitored, WatchMode.Monitored)]
    [InlineData(CommandIds.ViewWatchStatic, WatchMode.Static)]
    public async Task Each_command_sets_the_active_tabs_mode(string id, WatchMode expected)
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        await window.OpenDocumentAsync(t.Temp.Write("doc.md", "a\n"), Ct);
        window.ActiveTab!.WatchMode = expected == WatchMode.Live ? WatchMode.Static : WatchMode.Live; // start somewhere else

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(id, null, Ct));

        Assert.Equal(expected, window.ActiveTab.WatchMode);
    }

    [Fact]
    public async Task The_command_changes_only_the_active_tab()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        await window.OpenDocumentAsync(t.Temp.Write("a.md", "a\n"), Ct);
        DocumentTabViewModel first = window.ActiveTab!;
        await window.OpenDocumentAsync(t.Temp.Write("b.md", "b\n"), Ct);
        DocumentTabViewModel second = window.ActiveTab!;
        Assert.NotSame(first, second);

        await t.App.Commands.ExecuteAsync(CommandIds.ViewWatchStatic, null, Ct);

        Assert.Equal(WatchMode.Static, second.WatchMode);
        Assert.NotEqual(WatchMode.Static, first.WatchMode);
    }

    [Fact]
    public void The_commands_need_an_open_tab_and_the_palette_lists_them_in_View()
    {
        using var t = new TestApp();
        var palette = new CommandPaletteViewModel(t.App.Commands);

        foreach (string id in new[] { CommandIds.ViewWatchLive, CommandIds.ViewWatchMonitored, CommandIds.ViewWatchStatic })
        {
            Assert.True(t.App.Commands.TryGet(id, out FolioCommand? command));
            Assert.False(command!.IsEnabled, id);
            Assert.Null(command.DefaultGesture);
            Assert.StartsWith("View: Watch for Changes: ", palette.Items.Single(i => i.Id == id).AccessibleName, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Status_bar_texts_and_the_tabs_accessible_description_follow_the_mode()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        string path = t.Temp.Write("doc.md", "a\n");
        await window.OpenDocumentAsync(path, Ct);
        DocumentTabViewModel tab = window.ActiveTab!;
        var changed = new List<string?>();
        ((INotifyPropertyChanged)tab).PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        tab.SetWatchModeCommand.Execute(WatchMode.Static);

        Assert.Equal("Static", tab.WatchModeLabel);
        Assert.Equal("Watch mode: Static", tab.WatchModeAccessibleName);
        Assert.Equal(path + ". Static: not watching for changes", tab.TabAccessibleDescription);
        Assert.Contains(nameof(DocumentTabViewModel.WatchModeLabel), changed);
        Assert.Contains(nameof(DocumentTabViewModel.WatchModeAccessibleName), changed);
        Assert.Contains(nameof(DocumentTabViewModel.TabAccessibleDescription), changed);

        tab.SetWatchModeCommand.Execute(WatchMode.Monitored);
        Assert.Equal("Monitored", tab.WatchModeLabel);
        Assert.EndsWith("Monitored: shows when a newer version is on disk", tab.TabAccessibleDescription, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unsaved_tabs_description_is_unsaved_document_then_the_mode()
    {
        using var t = new TestApp();
        DocumentTabViewModel tab = t.App.NewWindow().NewDocument();

        Assert.Equal("Unsaved document. Live: changes on disk show automatically", tab.TabAccessibleDescription);
    }
}
