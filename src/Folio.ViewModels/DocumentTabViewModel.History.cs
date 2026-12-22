using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.History;
using Folio.ViewModels.Editor;
using Folio.ViewModels.History;

namespace Folio.ViewModels;

/// <summary>The tab's side of local history (ADR 0833): capture, the History panel, restore, and the page's version view.</summary>
public sealed partial class DocumentTabViewModel
{
    private HistoryCapture? _history;
    private HistoryPanelViewModel? _historyPanel;
    private bool _isHistoryViewOpen;

    /// <summary>
    /// The text of the last version restored from history into this tab (ADR 0833 panel addendum), until the next save. A save
    /// whose text equals it is recorded as <see cref="HistoryVersionKind.Restored"/>; any other save as
    /// <see cref="HistoryVersionKind.Saved"/>.
    /// </summary>
    private string? _restoredText;

    /// <summary>
    /// Set by <see cref="AppViewModel"/> while the tab is in a window and history is attached: saves, reverts and reopens queue
    /// their versions here, and the History panel lists and reads through it. Null for a lone tab (tests) or before history
    /// is attached.
    /// </summary>
    internal HistoryCapture? History
    {
        get => _history;
        set
        {
            if (ReferenceEquals(_history, value))
            {
                return;
            }

            _history = value;
            _historyPanel?.OnCaptureChanged();
        }
    }

    /// <summary>The tab's History panel (created on first use; closed until opened).</summary>
    public HistoryPanelViewModel HistoryPanel => _historyPanel ??= new HistoryPanelViewModel(this, _dialogs);

    /// <summary>True when the tab's History panel exists and is open (cheap: does not create the panel).</summary>
    public bool IsHistoryPanelOpen => _historyPanel?.IsOpen == true;

    /// <summary>
    /// True while the editor page shows a read-only version view of local history in place of the editor (ADR 0833). An HTML or
    /// LaTeX tab then shows its editor page even in Rendered mode, because the version view lives in the page.
    /// </summary>
    public bool IsHistoryViewOpen
    {
        get => _isHistoryViewOpen;
        private set => SetProperty(ref _isHistoryViewOpen, value);
    }

    /// <summary>The page's history view opened or closed (<see cref="BridgeSession"/>, UI thread).</summary>
    internal void NoteHistoryView(HistoryViewKind? kind, int changeCount, int currentChange)
    {
        IsHistoryViewOpen = kind is not null;
        _historyPanel?.OnPageViewChanged(kind, changeCount, currentChange);
    }

    /// <summary>The panel opened or closed: the shell's View menu check follows (<see cref="IsHistoryPanelOpen"/>).</summary>
    internal void NoteHistoryPanelOpen() => OnPropertyChanged(nameof(IsHistoryPanelOpen));

    /// <summary>
    /// Restore (owner decision q41): makes <paramref name="target"/> (a version's text, in the tab's encoding or, after the user agreed, one that can hold it) the buffer as an
    /// unsaved edit. Nothing is written to disk. With an editor page the change goes to the page first as one
    /// <c>doc.applyEdits</c> batch, which Monaco records as one undo step (Ctrl+Z puts the text back); Core takes it from the
    /// page's echo (ADR 0511), the same path as Replace in Files. Any edit after <paramref name="expectedBase"/> cancels it
    /// (<see cref="PageEditOutcome.Overtaken"/>). UI thread.
    /// </summary>
    internal async Task<PageEditOutcome> RestoreVersionAsync(TextDocument expectedBase, TextDocument target)
    {
        ArgumentNullException.ThrowIfNull(expectedBase);
        ArgumentNullException.ThrowIfNull(target);
        void Commit()
        {
            Replace(target, DocumentChangeCause.Edited);
            _restoredText = target.Text;
        }

        PageEditOutcome outcome;
        if (PageLink is { } page)
        {
            // Reason "revert": the page treats every host edit alike (one undoable batch, no highlight); the wire has no
            // "restore" value and a new one would be a bridge contract change for no difference in behaviour (ADR 0833).
            outcome = await page.ReplaceThroughPageAsync(
                new PageReplacement(expectedBase, target, ApplyEditsReason.Revert, Highlight: false, Commit, WaitWhileBusy: true),
                CancellationToken.None).ConfigureAwait(true);
        }
        else if (!ReferenceEquals(_document, expectedBase))
        {
            outcome = PageEditOutcome.Overtaken;
        }
        else
        {
            Commit();
            outcome = PageEditOutcome.Applied;
        }

        return outcome;
    }

    /// <summary>How a save of <paramref name="saved"/> is recorded: restored when it is the restored version's text.</summary>
    private HistoryVersionKind SavedKind(TextDocument saved) =>
        _restoredText is { } restored && string.Equals(saved.Text, restored, StringComparison.Ordinal)
            ? HistoryVersionKind.Restored
            : HistoryVersionKind.Saved;

    /// <summary>Queues a successful save's bytes (ADR 0833); only queues, never fails the save. Ends the restore marker.</summary>
    private void RecordSave(SaveResult result, TextDocument snapshot)
    {
        History?.Saved(result, SavedKind(snapshot));
        _restoredText = null;
    }
}
