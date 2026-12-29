using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using WebKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// Every tab's editor: made when the tab is first shown, at most <see cref="MaxLive"/> kept (the least recently shown hidden ones
/// go; Core keeps the text). Main thread.
/// </summary>
internal sealed class EditorPages
{
    /// <summary>As on Windows (ADR 0130).</summary>
    private const int MaxLive = 8;

    private const string BlockRules = """[{"trigger":{"url-filter":"^https?://"},"action":{"type":"block"}},{"trigger":{"url-filter":"^wss?://"},"action":{"type":"block"}}]""";

    private readonly Dictionary<DocumentTabViewModel, TabEditor> _live = [];
    private readonly Dictionary<DocumentTabViewModel, Task> _closing = [];
    private long _clock;

    public required string WebRoot { get; init; }

    public required string BuildId { get; init; }

    public required bool Private { get; init; }

    public required WKContentRuleList NetworkBlock { get; init; }

    /// <summary>What the rendered view of HTML files runs in.</summary>
    public required UserContentWeb UserWeb { get; init; }

    public required EditorHostContext Context { get; init; }

    public required ICommandRegistry Commands { get; init; }

    public required IDialogService Dialogs { get; init; }

    public required IUiDispatcher Dispatcher { get; init; }

    public required ILogger Log { get; init; }

    /// <summary>The rule that keeps the pages off the network. Without it no page is made: the caller must not go on.</summary>
    public static async Task<WKContentRuleList> CompileNetworkBlockAsync()
    {
        var done = new TaskCompletionSource<WKContentRuleList>();
        WKContentRuleListStore.DefaultStore.CompileContentRuleList("folio-no-network", BlockRules, (list, error) =>
        {
            if (list is not null) done.TrySetResult(list);
            else done.TrySetException(new InvalidOperationException("WebKit refused the network rule: " + error?.LocalizedDescription));
        });
        return await done.Task.ConfigureAwait(true);
    }

    /// <summary>
    /// Shows the editor of <paramref name="tab"/> in <paramref name="place"/>: the one it has there, or a new one. An earlier editor of
    /// the tab first hands over its last edits. Null when the tab is no longer <paramref name="wanted"/> after that wait. When
    /// <paramref name="takeKeyboard"/> says no, also after that wait, the keyboard stays where the user has it.
    /// </summary>
    public async Task<TabEditor?> ShowAsync(DocumentTabViewModel tab, Layout place, Action<TabEditor> failureChanged, Func<bool> wanted, Func<bool> takeKeyboard)
    {
        if (_live.TryGetValue(tab, out TabEditor? editor) && editor.Panes.Parent != place)
        {
            await ReleaseAsync(tab, drain: true).ConfigureAwait(true); // moved to another window
        }

        if (_closing.TryGetValue(tab, out Task? closing)) await closing.ConfigureAwait(true);
        if (!wanted()) return null;
        if (!_live.TryGetValue(tab, out editor))
        {
            editor = new TabEditor(tab, this);
            editor.FailureChanged += failureChanged;
            _live[tab] = editor;
            place.Add(editor.Panes);
        }

        editor.LastShown = ++_clock;
        editor.Show(takeKeyboard());
        foreach (TabEditor old in _live.Values.Where(e => e != editor && !e.Panes.IsVisible).OrderByDescending(e => e.LastShown).Skip(MaxLive - 1).ToArray())
        {
            _ = ReleaseAsync(old.Tab, drain: true);
        }

        return editor;
    }

    public TabEditor? Find(DocumentTabViewModel tab) => _live.GetValueOrDefault(tab);

    /// <summary>Ends the editor of <paramref name="tab"/>; <paramref name="drain"/> when the tab stays open. Never throws.</summary>
    public Task ReleaseAsync(DocumentTabViewModel tab, bool drain)
    {
        if (!_live.Remove(tab, out TabEditor? editor)) return _closing.GetValueOrDefault(tab) ?? Task.CompletedTask;
        editor.Hide();
        Task closing = CloseAsync(editor, drain);
        if (!closing.IsCompleted) _closing[tab] = closing;
        return closing;
    }

    private async Task CloseAsync(TabEditor editor, bool drain)
    {
        try
        {
            await editor.CloseAsync(drain).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Log.LogWarning(ex, "Closing an editor failed");
        }

        _closing.Remove(editor.Tab);
    }
}
