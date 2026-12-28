using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Comments;
using Folio.Core.Documents;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.Comments;

/// <summary>Where the Comments panel should put the keyboard after something the person did.</summary>
public enum CommentFocusTarget
{
    /// <summary>The panel: its first comment, or its Close button.</summary>
    Panel = 0,

    /// <summary>The box of a new comment.</summary>
    Draft,

    /// <summary>One comment.</summary>
    Comment,

    /// <summary>The reply box of one comment.</summary>
    Reply,
}

/// <summary>A request to put the keyboard somewhere in the panel. Only ever raised for something the person did.</summary>
/// <param name="target">Where.</param>
/// <param name="item">The comment, for <see cref="CommentFocusTarget.Comment"/> and <see cref="CommentFocusTarget.Reply"/>.</param>
/// <param name="enters">The person asked for the panel from elsewhere, so the keyboard comes into it. False after an action in the panel.</param>
public sealed class CommentFocusEventArgs(CommentFocusTarget target, CommentItemViewModel? item, bool enters) : EventArgs
{
    /// <summary>
    /// True when the person asked for the panel (a command, a mark). False for the place after an action in the panel: the view follows
    /// only while the keyboard is still there, because a write can take a moment and the person may be typing elsewhere by then.
    /// </summary>
    public bool Enters { get; } = enters;

    /// <summary>Where.</summary>
    public CommentFocusTarget Target { get; } = target;

    /// <summary>The comment, when it is about one.</summary>
    public CommentItemViewModel? Item { get; } = item;
}

/// <summary>
/// The review comments of one tab's document (ADR 0869, third addendum): the open ones in document order, then the resolved ones, with
/// what the person can do to them, a new comment being written, and the marks in the editor page. It belongs to the tab, not to the
/// panel, so what is being written survives a tab switch, a closed panel, a refresh and a write that failed.
/// </summary>
/// <remarks>
/// UI thread only. One pass at a time reads the store when it may have changed, brings the stored places up to date with saved text, and
/// finds the passages in a snapshot of the tab's text on the thread pool. A change of the text starts it again after
/// <see cref="EditDelay"/>; a change of the store after <see cref="StoreDelay"/>. Nothing it does by itself moves the keyboard focus.
/// </remarks>
public sealed class CommentsPanelViewModel : ObservableObject
{
    /// <summary>How long the text must rest before the passages are looked for again. The page moves the marks meanwhile.</summary>
    internal static readonly TimeSpan EditDelay = TimeSpan.FromMilliseconds(400);

    /// <summary>One write is several events in the folder; they become one read.</summary>
    internal static readonly TimeSpan StoreDelay = TimeSpan.FromMilliseconds(150);

    private const int MaxAttempts = 3;

    private readonly DocumentTabViewModel _tab;
    private readonly IDialogService _dialogs;
    private readonly ObservableCollection<CommentItemViewModel> _open = [];
    private readonly ObservableCollection<CommentItemViewModel> _resolved = [];
    private readonly Dictionary<string, CommentItemViewModel> _rows = new(StringComparer.Ordinal);

    private CommentHub? _hub;
    private CancellationTokenSource _attached = new();
    private ITimer? _timer;
    private int _timerGeneration;

    // The pass.
    private Task _run = Task.CompletedTask;
    private Task _actions = Task.CompletedTask;
    private bool _running;
    private bool _again;
    private bool _reloadWanted = true;
    private CancellationTokenSource? _placing;
    private string? _savedText;

    // What was read.
    private IReadOnlyList<ReviewComment> _comments = [];
    private string? _loadedPath;
    private string _revision = string.Empty;
    private CommentStatus _listStatus;
    private string? _listReason;
    private TextDocument? _placedIn;
    private IReadOnlyList<ReviewComment>? _placedFor;
    private IReadOnlyList<PlacedComment> _marks = [];
    private bool _hasMarks; // the page was given marks, so an empty set must reach it
    private bool _marksSent;

    // A new comment.
    private CommentAnchor? _draftAnchor;
    private string _draftText = string.Empty;
    private string _draftError = string.Empty;
    private bool _isSavingDraft;
    private int _draftGeneration;

    private string _statusText = string.Empty;
    private string _noteText = string.Empty;
    private string _emptyText = string.Empty;
    private bool _isResolvedExpanded;

    internal CommentsPanelViewModel(DocumentTabViewModel tab, IDialogService dialogs)
    {
        _tab = tab ?? throw new ArgumentNullException(nameof(tab));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        Open = new ReadOnlyObservableCollection<CommentItemViewModel>(_open);
        Resolved = new ReadOnlyObservableCollection<CommentItemViewModel>(_resolved);
        SaveDraftCommand = new AsyncRelayCommand(() => Track(SaveDraftAsync()), () => CanSaveDraft);
        CancelDraftCommand = new RelayCommand(CancelDraft, () => IsComposing && !_isSavingDraft);
        _tab.DocumentChanged += OnDocumentChanged;
        _tab.PropertyChanged += OnTabPropertyChanged;
        UpdateTexts();
    }

    /// <summary>Raised when the shell should put the keyboard somewhere in the panel, because of something the person did.</summary>
    public event EventHandler<CommentFocusEventArgs>? FocusRequested;

    /// <summary>Raised before the lists change by a refresh, so the view can remember where the keyboard is.</summary>
    public event EventHandler? Refreshing;

    /// <summary>Raised after the lists changed.</summary>
    public event EventHandler? Refreshed;

    // ---- what the panel shows ----------------------------------------------------------------------------------------

    /// <summary>The open comments in document order; those whose passage was not found come last.</summary>
    public ReadOnlyObservableCollection<CommentItemViewModel> Open { get; }

    /// <summary>The resolved comments, in the same order.</summary>
    public ReadOnlyObservableCollection<CommentItemViewModel> Resolved { get; }

    /// <summary>True when there is any comment.</summary>
    public bool HasComments => _open.Count + _resolved.Count > 0;

    /// <summary>True when there are resolved comments.</summary>
    public bool HasResolved => _resolved.Count > 0;

    /// <summary>"Resolved (2)", the title of the part that opens and closes.</summary>
    public string ResolvedHeading => $"Resolved ({_resolved.Count})";

    /// <summary>Whether the resolved comments are shown. Closed at the start.</summary>
    public bool IsResolvedExpanded
    {
        get => _isResolvedExpanded;
        set => SetProperty(ref _isResolvedExpanded, value);
    }

    /// <summary>What the panel says without comments: how to add one, or why this document takes none.</summary>
    public string EmptyText
    {
        get => _emptyText;
        private set => SetProperty(ref _emptyText, value);
    }

    /// <summary>A standing note: the stored comments cannot be read, or this file takes no new ones. Empty when none.</summary>
    public string NoteText
    {
        get => _noteText;
        private set => SetProperty(ref _noteText, value);
    }

    /// <summary>The outcome of the last action in the panel, announced politely. Empty when none.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    // ---- a new comment -----------------------------------------------------------------------------------------------

    /// <summary>True while a new comment is being written.</summary>
    public bool IsComposing => _draftAnchor is not null;

    /// <summary>The passage the new comment is about; empty when none is being written.</summary>
    public string DraftQuote => _draftAnchor?.DisplayQuote ?? string.Empty;

    /// <summary>"Line 12": where the passage was when the comment was started.</summary>
    public string DraftPlace => _draftAnchor is { } anchor ? CommentsText.Lines(anchor.StartLine, anchor.EndLine) : string.Empty;

    /// <summary>The text of the new comment.</summary>
    public string DraftText
    {
        get => _draftText;
        set
        {
            if (SetProperty(ref _draftText, value ?? string.Empty))
            {
                SaveDraftCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Why the new comment was not saved; the text stays in the box. Empty when nothing went wrong.</summary>
    public string DraftError
    {
        get => _draftError;
        private set => SetProperty(ref _draftError, value);
    }

    /// <summary>True while the new comment is being saved; the box is read-only then.</summary>
    public bool IsSavingDraft
    {
        get => _isSavingDraft;
        private set
        {
            if (SetProperty(ref _isSavingDraft, value))
            {
                SaveDraftCommand.NotifyCanExecuteChanged();
                CancelDraftCommand.NotifyCanExecuteChanged();
            }
        }
    }

    private bool CanSaveDraft => IsComposing && !_isSavingDraft && !string.IsNullOrWhiteSpace(_draftText);

    /// <summary>Saves the new comment (Ctrl+Enter in its box).</summary>
    public IAsyncRelayCommand SaveDraftCommand { get; }

    /// <summary>Drops the new comment.</summary>
    public IRelayCommand CancelDraftCommand { get; }

    /// <summary>
    /// Add Comment: takes the passage of the selection and opens an empty text box for it. A comment that is being written already is
    /// not touched: its text belongs to its own passage.
    /// </summary>
    /// <returns>Why there can be no comment, in plain words; null when the box is there.</returns>
    internal async Task<string?> StartDraftAsync()
    {
        ClearMessages();
        if (WhyNoComments() is { } reason)
        {
            return reason;
        }

        if (IsComposing && !string.IsNullOrWhiteSpace(_draftText))
        {
            StatusText = "Save or cancel this comment before you start another one.";
            return null;
        }

        if (_tab.PageLink is not { } page)
        {
            return new CommentPassage(CommentPassageStatus.NotReady, Folio.Core.Bridge.Protocol.EditPane.Editor).Message;
        }

        int generation = ++_draftGeneration;
        CommentPassage passage = await page.GetCommentPassageAsync(CancellationToken.None).ConfigureAwait(true);
        if (passage is not { Status: CommentPassageStatus.Found, Document: { } document, Range: { } range })
        {
            return passage.Message;
        }

        CommentAnchor? anchor = await Task.Run(() => CommentAnchors.Create(document.Text, range)).ConfigureAwait(true);
        if (generation != _draftGeneration || (IsComposing && !string.IsNullOrWhiteSpace(_draftText)))
        {
            return null; // asked again meanwhile, or the person typed into the box that was open
        }

        if (anchor is null)
        {
            return "This passage cannot take a comment. Select other text.";
        }

        SetDraft(anchor);
        return null;
    }

    private void SetDraft(CommentAnchor? anchor)
    {
        _draftAnchor = anchor;
        DraftText = string.Empty;
        DraftError = string.Empty;
        OnPropertyChanged(nameof(IsComposing));
        OnPropertyChanged(nameof(DraftQuote));
        OnPropertyChanged(nameof(DraftPlace));
        SaveDraftCommand.NotifyCanExecuteChanged();
        CancelDraftCommand.NotifyCanExecuteChanged();
    }

    private void CancelDraft()
    {
        ClearMessages();
        SetDraft(null);
        RequestFocus(CommentFocusTarget.Panel);
    }

    private async Task SaveDraftAsync()
    {
        if (!CanSaveDraft || _draftAnchor is not { } anchor)
        {
            return;
        }

        ClearMessages();
        DraftError = string.Empty;
        if (WhyNoComments() is { } reason)
        {
            DraftError = reason;
            return;
        }

        IsSavingDraft = true;
        CommentChangeResult result;
        try
        {
            result = await _hub!.Store.AddAsync(_tab.FilePath!, anchor, _draftText, _hub.ExcludedPatterns).ConfigureAwait(true);
        }
        finally
        {
            IsSavingDraft = false;
        }

        if (!result.Succeeded)
        {
            DraftError = CommentsText.Explain(result.Status, result.Reason);
            return;
        }

        SetDraft(null);
        await ReloadNowAsync().ConfigureAwait(true);
        StatusText = "Comment added.";
        RequestFocus(CommentFocusTarget.Comment, RowOf(result.Comment!.Id));
    }

    // ---- what can be done to a comment -------------------------------------------------------------------------------

    /// <summary>Shows the comment's passage, or what stands in its place, in the editor. The keyboard stays in the panel.</summary>
    internal Task GoToAsync(CommentItemViewModel row) => Track(GoToCoreAsync(row));

    private async Task GoToCoreAsync(CommentItemViewModel row)
    {
        ClearMessages();
        for (int attempt = 0; attempt < MaxAttempts; attempt++)
        {
            TextDocument document = _tab.Document;
            AnchorMatch? match = row.Match;
            if (match is null || !IsSameText(_placedIn, document))
            {
                // The text changed since the passages were looked for: the old place may be another line by now.
                CommentAnchor anchor = row.Comment.Anchor;
                match = await Task.Run(() => CommentAnchors.Find(document.Text, anchor)).ConfigureAwait(true);
                if (!IsSameText(document, _tab.Document))
                {
                    continue;
                }
            }

            if (match is not { State: not AnchorState.Lost, Range: { } range })
            {
                StatusText = "The passage of this comment is not in the text any more.";
                return;
            }

            _tab.ShowEditorForReveal(); // the place is in the source, so Rendered becomes Split (ADR 0733)
            _tab.RequestReveal(range.StartLine, range.StartColumn, range.EndLine, range.EndColumn);
            return;
        }

        StatusText = "The document is changing. Try again.";
    }

    internal void StartReply(CommentItemViewModel row)
    {
        ClearMessages();
        row.IsReplying = true;
        RequestFocus(CommentFocusTarget.Reply, row);
    }

    internal void CancelReply(CommentItemViewModel row)
    {
        ClearMessages();
        CloseReply(row);
        if (row.IsGone)
        {
            CommentItemViewModel? next = NextOf(row);
            Sync();
            FocusAfter(next);
            return;
        }

        RequestFocus(CommentFocusTarget.Comment, row);
    }

    private static void CloseReply(CommentItemViewModel row)
    {
        row.IsReplying = false;
        row.ReplyText = string.Empty;
        row.ReplyError = string.Empty;
    }

    internal Task SendReplyAsync(CommentItemViewModel row) => Track(SendReplyCoreAsync(row));

    private async Task SendReplyCoreAsync(CommentItemViewModel row)
    {
        ClearMessages();
        row.ReplyError = string.Empty;
        if (_hub is not { } hub || _tab.FilePath is not { } path)
        {
            row.ReplyError = Unavailable;
            return;
        }

        row.IsSending = true;
        CommentChangeResult result;
        try
        {
            result = await hub.Store.ReplyAsync(path, row.Id, row.ReplyText, CommentAuthor.You).ConfigureAwait(true);
        }
        finally
        {
            row.IsSending = false;
        }

        if (!result.Succeeded)
        {
            row.ReplyError = CommentsText.Explain(result.Status, result.Reason);
            if (result.Status == CommentStatus.NotFound)
            {
                await ReloadNowAsync().ConfigureAwait(true); // it stays as "deleted somewhere else", with the text
            }

            return;
        }

        CloseReply(row);
        await ReloadNowAsync().ConfigureAwait(true);
        StatusText = "Reply added.";
        RequestFocus(CommentFocusTarget.Comment, row);
    }

    internal Task ResolveAsync(CommentItemViewModel row) =>
        Track(ChangeAsync(row, (store, path) => store.ResolveAsync(path, row.Id, CommentAuthor.You), "Comment resolved.", keepsFocus: false));

    internal Task ReopenAsync(CommentItemViewModel row) =>
        Track(ChangeAsync(row, (store, path) => store.ReopenAsync(path, row.Id), "Comment opened again.", keepsFocus: true));

    internal Task DeleteAsync(CommentItemViewModel row) => Track(DeleteCoreAsync(row));

    private async Task DeleteCoreAsync(CommentItemViewModel row)
    {
        ClearMessages();
        if (!row.IsGone)
        {
            string replies = row.Comment.Replies.Count > 0 ? " and its replies" : string.Empty;
            bool confirmed = await _dialogs.ConfirmAsync(new ConfirmRequest(
                "Delete this comment?",
                $"The comment{replies} will be deleted. This cannot be undone.\n\n\"{CommentsText.Short(row.Text)}\"",
                "Delete")).ConfigureAwait(true);
            if (!confirmed)
            {
                return;
            }
        }

        if (row.IsGone)
        {
            CancelReply(row);
            return;
        }

        await ChangeAsync(
            row,
            async (store, path) =>
            {
                CommentChangeResult result = await store.DeleteAsync(path, row.Id).ConfigureAwait(true);
                if (result.Status is CommentStatus.Done or CommentStatus.NotFound)
                {
                    CloseReply(row); // the person asked for the comment to go, a reply being written included
                    return result with { Status = CommentStatus.Done }; // gone already is what was asked for
                }

                return result;
            },
            "Comment deleted.",
            keepsFocus: false).ConfigureAwait(true);
    }

    private async Task ChangeAsync(CommentItemViewModel row, Func<CommentStore, string, Task<CommentChangeResult>> change, string done, bool keepsFocus)
    {
        ClearMessages();
        if (_hub is not { } hub || _tab.FilePath is not { } path)
        {
            StatusText = Unavailable;
            return;
        }

        CommentItemViewModel? next = keepsFocus ? row : NextOf(row);
        CommentChangeResult result = await change(hub.Store, path).ConfigureAwait(true);
        if (result.Succeeded || result.Status == CommentStatus.NotFound)
        {
            await ReloadNowAsync().ConfigureAwait(true);
        }

        if (!result.Succeeded)
        {
            StatusText = CommentsText.Explain(result.Status, result.Reason);
            return;
        }

        StatusText = done;
        FocusAfter(next);
    }

    /// <summary>The comment the keyboard goes to when <paramref name="row"/> leaves its list: the next one, else the one before.</summary>
    private CommentItemViewModel? NextOf(CommentItemViewModel row)
    {
        ObservableCollection<CommentItemViewModel> list = _open.Contains(row) ? _open : _resolved;
        int at = list.IndexOf(row);
        return at < 0 ? null : at + 1 < list.Count ? list[at + 1] : at > 0 ? list[at - 1] : null;
    }

    private void FocusAfter(CommentItemViewModel? next)
    {
        if (next is not null && (_open.Contains(next) || _resolved.Contains(next)))
        {
            RequestFocus(CommentFocusTarget.Comment, next);
        }
        else
        {
            RequestFocus(CommentFocusTarget.Panel);
        }
    }

    // ---- opening the panel, marks, the clipboard ---------------------------------------------------------------------

    /// <summary>The panel was opened or its tab came to the front: read again, should a change of the folder have been missed.</summary>
    internal void OnShown()
    {
        RefreshTimes();
        RequestReload(TimeSpan.Zero);
    }

    /// <summary>The person opened the panel.</summary>
    internal void FocusPanel()
    {
        ClearMessages();
        RequestFocus(IsComposing ? CommentFocusTarget.Draft : CommentFocusTarget.Panel, enters: true);
    }

    /// <summary>Add Comment opened the panel: the keyboard goes to the box.</summary>
    internal void FocusDraft() => RequestFocus(CommentFocusTarget.Draft, enters: true);

    /// <summary>The person activated a mark in the editor page: the panel shows its comments, the first one with the keyboard.</summary>
    internal void Show(IReadOnlyList<string> ids)
    {
        ClearMessages();
        CommentItemViewModel[] rows = [.. ids.Select(RowOf).OfType<CommentItemViewModel>()];
        if (rows.Length == 0)
        {
            RequestFocus(CommentFocusTarget.Panel, enters: true);
            return;
        }

        if (rows.Length > 1)
        {
            StatusText = $"{rows.Length} comments are at this place.";
        }

        RequestFocus(CommentFocusTarget.Comment, rows[0], enters: true);
    }

    /// <summary>Copy Open Comments: puts them on the clipboard as plain text.</summary>
    /// <returns>What happened, for the status bar.</returns>
    internal async Task<string> CopyOpenAsync(IClipboard clipboard)
    {
        ClearMessages();
        if (_tab.FilePath is null)
        {
            return Untitled;
        }

        if (_hub is null)
        {
            return Unavailable;
        }

        await ReloadNowAsync().ConfigureAwait(true);
        if (_listStatus != CommentStatus.Done)
        {
            return NoteText;
        }

        TextDocument document = _tab.Document;
        ReviewComment[] open = [.. _comments.Where(c => c.IsOpen)];
        if (open.Length == 0)
        {
            return "This document has no open comments.";
        }

        bool dirty = _tab.IsDirty;
        string path = _tab.FilePath;
        IReadOnlyList<AnchorMatch> places = await Task.Run(() => CommentAnchors.FindAll(document.Text, [.. open.Select(c => c.Anchor)])).ConfigureAwait(true);
        (ReviewComment Comment, AnchorMatch? Match)[] ordered =
            [.. open.Zip(places, (c, m) => (Comment: c, Match: (AnchorMatch?)m)).OrderBy(p => OrderOf(p.Comment, p.Match))];
        try
        {
            await clipboard.SetTextAsync(CommentsText.ForClipboard(path, dirty, ordered)).ConfigureAwait(true);
        }
        catch (IOException)
        {
            return "Another program is using the clipboard. Nothing was copied. Try again.";
        }

        return open.Length == 1 ? "1 open comment copied." : $"{open.Length} open comments copied.";
    }

    private void RequestFocus(CommentFocusTarget target, CommentItemViewModel? item = null, bool enters = false)
    {
        if (item is null && target is CommentFocusTarget.Comment or CommentFocusTarget.Reply)
        {
            target = CommentFocusTarget.Panel;
        }

        if (item is not null && _resolved.Contains(item))
        {
            IsResolvedExpanded = true;
        }

        FocusRequested?.Invoke(this, new CommentFocusEventArgs(target, item, enters));
    }

    private CommentItemViewModel? RowOf(string id) => _rows.GetValueOrDefault(id);

    // ---- where the comments come from --------------------------------------------------------------------------------

    /// <summary>Connects the tab to the store, or disconnects it (the tab left its window). What is being written stays.</summary>
    internal void SetHub(CommentHub? hub)
    {
        if (ReferenceEquals(_hub, hub))
        {
            return;
        }

        if (_hub is not null)
        {
            _hub.Changed -= OnStoreChanged;
            _attached.Cancel();
            _attached.Dispose();
            _attached = new CancellationTokenSource();
            StopTimer();
        }

        _hub = hub;
        if (hub is not null)
        {
            hub.Changed += OnStoreChanged;
            NoteSavedText(); // the file as it was read at open
            RequestReload(TimeSpan.Zero);
        }

        UpdateTexts();
    }

    /// <summary>An editor page took the tab over: it has no marks yet.</summary>
    internal void OnPageAttached()
    {
        _hasMarks = _marksSent = false;
        RequestPass(TimeSpan.Zero);
    }

    /// <summary>Completes when no read, search or action is running (tests).</summary>
    internal async Task WhenIdleAsync()
    {
        while (!_run.IsCompleted || !_actions.IsCompleted)
        {
            await Task.WhenAll(_run, _actions).ConfigureAwait(true);
        }
    }

    private void OnStoreChanged(object? sender, CommentsChangedEventArgs e)
    {
        if (e.DeletedAll)
        {
            ClearMessages(); // "Comment added." is about a comment that is gone
        }

        if (e.FileName is null)
        {
            RequestReload(TimeSpan.Zero);
        }
        else if (string.Equals(e.FileName, CommentStore.FileNameFor(_tab.FilePath), StringComparison.OrdinalIgnoreCase))
        {
            RequestReload(StoreDelay);
        }
    }

    private void OnTabPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DocumentTabViewModel.FilePath))
        {
            UpdateTexts();
            RequestReload(TimeSpan.Zero); // Save As or a move: the comments stay with the old path
        }
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        _placing?.Cancel(); // the text it looks in is gone; the pass asked for below starts over
        _tab.DropPassingCommentNotice();

        if (_comments.Count > 0 || _reloadWanted)
        {
            if (e.Cause != DocumentChangeCause.Edited)
            {
                NoteSavedText(); // only when a pass follows: it uses the text and lets go of it
            }

            RequestPass(EditDelay);
        }
    }

    /// <summary>
    /// Remembers the tab's text when it is the file's: only a passage found in saved text gets a new stored place (ADR 0869). Later edits
    /// do not matter, because this text stays what it was.
    /// </summary>
    private void NoteSavedText()
    {
        if (_tab is { FilePath: not null, IsDirty: false, IsBaselineUnknown: false })
        {
            _savedText = _tab.Document.Text;
        }
    }

    private void RequestReload(TimeSpan delay)
    {
        _reloadWanted = true;
        RequestPass(delay);
    }

    private Task ReloadNowAsync()
    {
        _reloadWanted = true;
        StopTimer();
        return RunAsync();
    }

    private void RequestPass(TimeSpan delay)
    {
        if (_hub is not { } hub)
        {
            return;
        }

        StopTimer();
        if (delay == TimeSpan.Zero)
        {
            _ = RunAsync();
            return;
        }

        if (_reloadWanted && delay > StoreDelay)
        {
            delay = StoreDelay; // typing does not hold back what somebody else wrote
        }

        int generation = _timerGeneration;
        _timer = hub.Time.CreateTimer(
            _ => hub.Dispatcher.Post(() =>
            {
                if (generation == _timerGeneration)
                {
                    StopTimer();
                    _ = RunAsync();
                }
            }),
            null, delay, Timeout.InfiniteTimeSpan);
    }

    private void StopTimer()
    {
        _timerGeneration++;
        _timer?.Dispose();
        _timer = null;
    }

    /// <summary>Runs a pass, or makes the running one start over. Completes when nothing is left to do.</summary>
    private Task RunAsync()
    {
        if (_running)
        {
            _again = true;
            _placing?.Cancel();
            return _run;
        }

        _running = true;
        return _run = LoopAsync();
    }

    private async Task LoopAsync()
    {
        try
        {
            do
            {
                _again = false;
                try
                {
                    await PassAsync(_attached.Token).ConfigureAwait(true);
                }
                catch (OperationCanceledException)
                {
                    // Something newer is wanted (then _again is set), or the tab was closed.
                }
            }
            while (_again && _hub is not null);
        }
        finally
        {
            _running = false;
        }
    }

    private async Task PassAsync(CancellationToken attached)
    {
        if (_hub is not { } hub)
        {
            return;
        }

        if (_tab.FilePath is not { } path)
        {
            _reloadWanted = false;
            Take(string.Empty, new CommentListResult(CommentStatus.Done, [], string.Empty, null));
            _marks = [];
            _marksSent = false;
            SendMarks(_tab.Document);
            return;
        }

        if (_reloadWanted)
        {
            await ReadAsync(hub, path, attached).ConfigureAwait(true);
        }

        if (_savedText is { } saved && _listStatus == CommentStatus.Done)
        {
            _savedText = null;
            if (_comments.Count > 0)
            {
                CommentChangeResult refreshed = await hub.Store.RefreshAnchorsAsync(path, saved, attached).ConfigureAwait(true);
                if (!refreshed.Succeeded)
                {
                    // Nothing is lost: the old places still work, and the next save tries again.
                    hub.Log.LogInformation("Comments: the places were not brought up to date ({Status})", refreshed.Status);
                }

                await ReadAsync(hub, path, attached).ConfigureAwait(true);
            }
        }

        await PlaceAsync(attached).ConfigureAwait(true);
    }

    private async Task ReadAsync(CommentHub hub, string path, CancellationToken attached)
    {
        _reloadWanted = false;
        CommentListResult list = await hub.Store.ListAsync(path, attached).ConfigureAwait(true);
        attached.ThrowIfCancellationRequested();
        if (!string.Equals(path, _tab.FilePath, StringComparison.Ordinal))
        {
            _reloadWanted = _again = true;
            throw new OperationCanceledException();
        }

        Take(path, list);
    }

    private void Take(string path, CommentListResult list)
    {
        bool samePath = string.Equals(path, _loadedPath, StringComparison.Ordinal);
        if (samePath && list.Status == _listStatus && list.Revision == _revision)
        {
            return;
        }

        _listStatus = list.Status;
        _listReason = list.Reason;
        _revision = list.Revision;
        if (list.Status == CommentStatus.Done)
        {
            if (samePath)
            {
                AnnounceReplies(_comments, list.Comments);
            }

            _comments = list.Comments;
            _loadedPath = path;
        }
        else if (!samePath)
        {
            _comments = []; // for the same file the last comments read stay on screen, with the note above them
            _loadedPath = null;
        }

        DateTimeOffset now = Now;
        foreach (ReviewComment comment in _comments)
        {
            if (_rows.TryGetValue(comment.Id, out CommentItemViewModel? row))
            {
                row.Take(comment, now);
            }
            else
            {
                _rows[comment.Id] = new CommentItemViewModel(this, comment, now);
            }
        }

        Sync();
        UpdateTexts();
    }

    /// <summary>An agent's new replies are said in the status bar, wherever the keyboard is; nothing else happens.</summary>
    private void AnnounceReplies(IReadOnlyList<ReviewComment> before, IReadOnlyList<ReviewComment> after)
    {
        var known = before.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var news = new List<(ReviewComment Comment, CommentReply Reply, bool Resolved)>();
        foreach (ReviewComment comment in after)
        {
            if (known.TryGetValue(comment.Id, out ReviewComment? old))
            {
                foreach (CommentReply reply in comment.Replies.Skip(old.Replies.Count).Where(r => r.Author.Kind == CommentAuthorKind.Agent))
                {
                    news.Add((comment, reply, old.IsOpen && !comment.IsOpen));
                }
            }
        }

        if (news.Count == 1)
        {
            (ReviewComment comment, CommentReply reply, bool resolved) = news[0];
            _tab.SetCommentNotice($"{CommentsText.Author(reply.Author)} replied to your comment \"{CommentsText.Short(comment.Text)}\"{(resolved ? " and resolved it" : string.Empty)}.", isReply: true);
        }
        else if (news.Count > 1)
        {
            _tab.SetCommentNotice($"{news.Count} new replies from agents to your comments.", isReply: true);
        }
    }

    // ---- places ------------------------------------------------------------------------------------------------------

    private async Task PlaceAsync(CancellationToken attached)
    {
        TextDocument document = _tab.Document;
        IReadOnlyList<ReviewComment> comments = _comments;
        if (ReferenceEquals(document, _placedIn) && ReferenceEquals(comments, _placedFor))
        {
            SendMarks(document); // nothing moved; a page that is new still needs them
            return;
        }

        IReadOnlyList<AnchorMatch> places = [];
        if (comments.Count > 0)
        {
            using var placing = CancellationTokenSource.CreateLinkedTokenSource(attached);
            _placing = placing;
            try
            {
                places = await Task.Run(() => CommentAnchors.FindAll(document.Text, [.. comments.Select(c => c.Anchor)], placing.Token), placing.Token).ConfigureAwait(true);
                placing.Token.ThrowIfCancellationRequested();
            }
            finally
            {
                _placing = null;
            }
        }

        for (int i = 0; i < places.Count; i++)
        {
            _rows[comments[i].Id].Place(places[i]);
        }

        _placedIn = document;
        _placedFor = comments;
        _marks = [.. comments.Zip(places).Where(p => p.First.IsOpen).Select(p => new PlacedComment(p.First.Id, p.Second))];
        _marksSent = false;
        Sync();
        SendMarks(document);
    }

    /// <summary>Marks for the open comments. When the text moved on, the page refuses them, and the change of the text has asked for the next pass.</summary>
    private void SendMarks(TextDocument document)
    {
        if (!_marksSent && (_marks.Count > 0 || _hasMarks) && _tab.PageLink is { } page && page.SetCommentMarks(document, _marks))
        {
            _marksSent = true;
            _hasMarks = _marks.Count > 0;
        }
    }

    /// <summary>Document order; what was not found comes after everything else, by the line it was on.</summary>
    private static (bool Lost, int Line, int Column, DateTimeOffset Time) OrderOf(ReviewComment comment, AnchorMatch? match) => match switch
    {
        null => (false, comment.Anchor.StartLine, 0, comment.Time),
        { State: not AnchorState.Lost, Range: { } range } => (false, range.StartLine, range.StartColumn, comment.Time),
        _ => (true, comment.Anchor.StartLine, 0, comment.Time),
    };

    /// <summary>Brings both lists to the comments as they are now. Rows that stay are not touched, so the view keeps its place.</summary>
    private void Sync()
    {
        var stored = _comments.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (CommentItemViewModel row in _rows.Values.Where(r => !stored.Contains(r.Id)).ToArray())
        {
            if (row.HasDraft)
            {
                row.MarkGone();
            }
            else
            {
                _rows.Remove(row.Id);
            }
        }

        CommentItemViewModel[] ordered = [.. _rows.Values.OrderBy(r => r.IsGone).ThenBy(r => OrderOf(r.Comment, r.Match))];
        CommentItemViewModel[] open = [.. ordered.Where(r => r.IsOpen || r.IsGone)];
        CommentItemViewModel[] resolved = [.. ordered.Where(r => !r.IsOpen && !r.IsGone)];
        if (open.SequenceEqual(_open) && resolved.SequenceEqual(_resolved))
        {
            return;
        }

        if (resolved.Any(r => r.HasDraft && _open.Contains(r)))
        {
            IsResolvedExpanded = true; // an agent resolved it while the person was writing: the box stays in sight
        }

        Refreshing?.Invoke(this, EventArgs.Empty);
        Bring(_open, open);
        Bring(_resolved, resolved);
        OnPropertyChanged(nameof(HasComments));
        OnPropertyChanged(nameof(HasResolved));
        OnPropertyChanged(nameof(ResolvedHeading));
        Refreshed?.Invoke(this, EventArgs.Empty);
    }

    private static void Bring(ObservableCollection<CommentItemViewModel> rows, CommentItemViewModel[] items) => ListSync.Update(
        rows,
        items,
        [new ListSyncKey<CommentItemViewModel, CommentItemViewModel>(r => r, i => i)],
        samePlace: (_, _) => true,
        create: i => i,
        update: (_, _) => { });

    // ---- texts -------------------------------------------------------------------------------------------------------

    private const string Untitled = "Save this document first. Folio keeps comments for saved files only.";
    private const string Unavailable = "Comments are not available for this tab.";

    private DateTimeOffset Now => (_hub?.Time ?? TimeProvider.System).GetUtcNow();

    /// <summary>Why this document takes no new comment, or null when it does.</summary>
    private string? WhyNoComments() =>
        _tab.FilePath is not { } path ? Untitled
        : _hub is not { } hub ? Unavailable
        : CommentStore.WhyExcluded(path, hub.ExcludedPatterns);

    private void UpdateTexts()
    {
        string? why = WhyNoComments();
        NoteText = _listStatus != CommentStatus.Done
            ? CommentsText.Explain(_listStatus, _listReason)
            : HasComments ? why ?? string.Empty : string.Empty;
        EmptyText = _listStatus != CommentStatus.Done
            ? string.Empty
            : why ?? "No comments yet. Select some text and choose Add Comment in the Edit menu.";
    }

    private void RefreshTimes()
    {
        DateTimeOffset now = Now;
        foreach (CommentItemViewModel row in _rows.Values)
        {
            row.RefreshTime(now);
        }
    }

    private void ClearMessages()
    {
        StatusText = string.Empty;
        _tab.ClearCommentNotice();
    }

    private Task Track(Task task)
    {
        _actions = _actions.IsCompleted ? task : Task.WhenAll(_actions, task);
        return task;
    }

    private static bool IsSameText(TextDocument? a, TextDocument b) =>
        a is not null && (ReferenceEquals(a, b) || string.Equals(a.Text, b.Text, StringComparison.Ordinal));
}
