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
    private bool _isDiffViewOpen;
    private string _whatChangedText = string.Empty;
    private int _whatChangedGeneration;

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
        if (kind is null)
        {
            ClearWhatChangedText(); // it may say why the comparison that closed was read-only
        }

        _historyPanel?.OnPageViewChanged(kind, changeCount, currentChange);
    }

    /// <summary>
    /// True while the editor page shows its diff view in place of the editor: the text on disk, before a reload, or an older version
    /// against the buffer (ADR 0351, 0868). An HTML or LaTeX tab shows its editor page then, as for <see cref="IsHistoryViewOpen"/>.
    /// </summary>
    public bool IsDiffViewOpen
    {
        get => _isDiffViewOpen;
        private set => SetProperty(ref _isDiffViewOpen, value);
    }

    /// <summary>True while the open diff compares the buffer with an older version (the History panel closes that one with itself).</summary>
    internal bool IsComparisonOpen { get; private set; }

    /// <summary>The page's diff view opened, counted its changes or closed (<see cref="BridgeSession"/>, UI thread).</summary>
    /// <param name="kind">What is compared with the buffer, or null once closed.</param>
    /// <param name="changeCount">The number of changes, or null while the page has not counted them.</param>
    internal void NoteDiffView(DiffKind? kind, int? changeCount)
    {
        IsComparisonOpen = kind is DiffKind.History;
        IsDiffViewOpen = kind is not null;
        _historyPanel?.OnComparisonChanged(IsComparisonOpen, changeCount);
    }

    /// <summary>
    /// What Show What Changed has to say, for the status bar: why there is nothing to show, or why the comparison is read-only. Empty
    /// when it showed the changes, and again once the document or what is shown changes.
    /// </summary>
    public string WhatChangedText
    {
        get => _whatChangedText;
        private set => SetProperty(ref _whatChangedText, value);
    }

    internal void ClearWhatChangedText() => WhatChangedText = string.Empty;

    /// <summary>
    /// Changes, Show What Changed (ADR 0868): the version before the newest outside write in local history against the buffer, as
    /// Activity's Show changes, at any time. Never a dialog: <see cref="WhatChangedText"/> says why when there is nothing to show.
    /// </summary>
    internal async Task ShowWhatChangedAsync()
    {
        int generation = ++_whatChangedGeneration;
        _ = HistoryPanel; // follows the history settings, which end what the text says
        ClearWhatChangedText();
        string text = await OpenWhatChangedAsync(() => generation == _whatChangedGeneration).ConfigureAwait(true);
        if (generation == _whatChangedGeneration)
        {
            WhatChangedText = text;
        }
    }

    private async Task<string> OpenWhatChangedAsync(Func<bool> isWanted)
    {
        if (FilePath is not { } path)
        {
            return "Save this document first: Folio keeps the history of saved files only.";
        }

        if (History is not { } capture)
        {
            return "Local history is not available for this tab.";
        }

        if (IsOnHold && ExternalChange.HasNewerVersionOnDisk)
        {
            // The last outside write is not in the text yet (ADR 0872): compare with what is on disk, as the bar's button does.
            if (ExternalChange.ShowChangesCommand.CanExecute(null))
            {
                await ExternalChange.ShowChangesCommand.ExecuteAsync(null).ConfigureAwait(true);
                return string.Empty;
            }

            return ExternalChange.Message ?? string.Empty;
        }

        OutsideWrite write = await OutsideWrite.FindAsync(capture, path).ConfigureAwait(true);
        if (!isWanted())
        {
            return string.Empty;
        }

        switch (write.Status)
        {
            case OutsideWriteStatus.Unreadable:
                return "The history of this file could not be read: " + write.Error;
            case OutsideWriteStatus.NoWrite when !capture.IsEnabled:
                return "Local history is off (Settings, Files), so earlier text is not kept.";
            case OutsideWriteStatus.NoWrite when HistoryPanel.Exclusion is { } exclusion:
                return $"History is off for files named like {exclusion.Pattern}, so earlier text is not kept.";
            case OutsideWriteStatus.NoWrite:
                return "No change from outside Folio is in this file's history yet.";
            case OutsideWriteStatus.BeforeNotKept:
                return "The text before the last change from outside Folio is not in this file's history.";
        }

        BufferComparisonResult result = await BufferComparison.OpenAsync(this, write.Before, write.BeforeLabel, isWanted).ConfigureAwait(true);
        return result.Status == BufferComparisonStatus.Shown ? result.Note : "The editor could not show the changes. Try again once the document has loaded.";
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
