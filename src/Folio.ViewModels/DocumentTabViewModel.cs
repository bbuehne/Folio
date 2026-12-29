using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Session;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels;

/// <summary>Why a tab's document snapshot was replaced.</summary>
public enum DocumentChangeCause
{
    /// <summary>The user (or a bridge message) edited the text.</summary>
    Edited = 0,

    /// <summary>Saved to the path it already had.</summary>
    Saved,

    /// <summary>Saved to a new path (Save As, or the first save of an untitled tab).</summary>
    SavedAs,

    /// <summary>Reloaded from disk by Revert.</summary>
    Reverted,

    /// <summary>Re-read from disk and decoded with an encoding the user chose ("Reopen with Encoding", ADR 0220).</summary>
    Reopened,

    /// <summary>Every line ending converted by the user ("Change Line Endings", ADR 0221). Only terminators differ from before.</summary>
    LineEndingsChanged,

    /// <summary>The encoding the next save uses was changed by the user ("Save with Encoding", ADR 0220). The text is unchanged.</summary>
    EncodingChanged,

    /// <summary>
    /// The text was replaced by what another program wrote to the file and Folio reloaded it on its own (SPEC 5.4, the
    /// change monitor's reload of a clean document). The bridge sends it as <c>doc.applyEdits</c> with <c>reason: reload</c>
    /// and <c>highlight: true</c>, so the page briefly marks the changed regions and offers "What changed" (ADR 0352).
    /// </summary>
    ExternalReload,

    /// <summary>
    /// Folio renamed or moved the file (the workspace tree's Rename, ADR 0524): only the path changed. The text, encoding and
    /// unsaved state are the same as before; the tab now belongs to the new path.
    /// </summary>
    Moved,
}

/// <summary>Why autosave leaves a tab alone (ADR 0160).</summary>
public enum AutosaveBlock
{
    /// <summary>Nothing blocks autosave.</summary>
    None = 0,

    /// <summary>
    /// The file changed on disk, or undo went back past another program's change (<see cref="DocumentTabViewModel.UndidOutsideChange"/>);
    /// autosave never overwrites it. Resolve it (reload or redo, or save by hand and confirm).
    /// </summary>
    ExternalChange,

    /// <summary>The buffer was restored without a known disk baseline; save or revert it by hand first.</summary>
    UnknownBaseline,

    /// <summary>The last autosave failed (the error was shown once); save by hand to resume autosave.</summary>
    SaveFailed,
}

/// <summary>Result of one save attempt on a file-backed tab.</summary>
internal enum SaveOutcome
{
    /// <summary>The file was written.</summary>
    Saved,

    /// <summary>The tab was clean and not flagged; nothing needed writing.</summary>
    NothingToSave,

    /// <summary>The user declined the overwrite prompt.</summary>
    Declined,

    /// <summary>Not attempted (read-only, untitled, or blocked for autosave); nothing was written.</summary>
    Skipped,

    /// <summary>The attempt failed (an error was shown, or the editor and Core disagreed); the buffer is untouched.</summary>
    Failed,
}

/// <summary>Raised whenever <see cref="DocumentTabViewModel.Document"/> is replaced.</summary>
public sealed class DocumentChangedEventArgs(TextDocument previous, TextDocument current, DocumentChangeCause cause) : EventArgs
{
    /// <summary>The snapshot before the change.</summary>
    public TextDocument Previous { get; } = previous;

    /// <summary>The snapshot now held by the tab.</summary>
    public TextDocument Current { get; } = current;

    /// <summary>What replaced the snapshot.</summary>
    public DocumentChangeCause Cause { get; } = cause;
}

/// <summary>
/// One open document (SPEC 5.1). Holds an immutable <see cref="TextDocument"/> snapshot; Core owns the
/// buffer (ADR 0014) and every text change arrives here as an edit batch applied to the snapshot.
/// </summary>
/// <remarks>
/// <para>
/// <b>Dirty</b> means the current snapshot's <see cref="TextDocument.Text"/> or
/// <see cref="TextDocument.Encoding"/> differs (ordinal comparison) from the <em>baseline</em>: the
/// snapshot as last loaded from or saved to disk, or an empty UTF-8 document for an untitled tab. Editing
/// back to the baseline text (undo) makes the tab clean again. Only bytes matter: the same characters
/// with a different internal line structure encode to the same file and are not dirty.
/// </para>
/// <para>
/// Saves never replace the buffer on failure: the snapshot, the dirty state and the file on disk stay as
/// they were and the error goes to <see cref="IDialogService.ShowErrorAsync"/>. Edits that arrive while a
/// save is in flight are kept; the tab stays dirty if they differ from what was written.
/// </para>
/// <para>Like every view model here, a tab is touched only on the UI thread (<see cref="IUiDispatcher"/>).</para>
/// </remarks>
public sealed partial class DocumentTabViewModel : ObservableObject
{
    private static readonly DocumentEncoding UntitledEncoding = DocumentEncoding.Utf8;

    private readonly IDialogService _dialogs;
    private readonly SemaphoreSlim _ioGate = new(1, 1);
    private readonly int? _untitledNumber;

    private TextDocument _document;
    private TextDocument _baseline;
    private bool _baselineUnknown;
    private TabViewState _viewState = TabViewState.Empty;
    private string _title = string.Empty;
    private string? _filePath;
    private FormatInfo _format;
    private ViewMode _viewMode;
    private double _splitShare = Layout.SplitShare.Default;
    private bool _isDirty;
    private bool _isExternallyChanged;
    private bool _isBusy;
    private string _encodingDisplay = string.Empty;
    private string _lineEndingDisplay = string.Empty;
    private ReadOnlyReason _readOnlyReason;
    private FileProtection _fileProtection;
    private readonly Lock _attributeReadGate = new();
    private (string? Path, Task<FileProtection?> Protection) _newestAttributeRead = (null, Task.FromResult<FileProtection?>(null));
    private bool _lookAtFileAgain;
    private int? _pendingRevealLine;
    private int? _pendingRevealColumn;
    private (int Line, int Column)? _pendingRevealEnd;
    private bool _remoteContentAllowed;
    private bool? _htmlScriptsOverride;
    private bool _autosaveFailed;

    /// <summary>
    /// Creates a tab for an existing snapshot. A snapshot with <see cref="TextDocument.Disk"/> becomes a
    /// file-backed tab (clean); one without becomes an untitled tab numbered <paramref name="untitledNumber"/>.
    /// </summary>
    /// <param name="document">The snapshot to show.</param>
    /// <param name="dialogs">Dialog seam used for errors and prompts.</param>
    /// <param name="untitledNumber">Number in "Untitled-N"; required when the document has no file.</param>
    /// <param name="viewMode">Initial view mode (session restore); must be available for the format.</param>
    public DocumentTabViewModel(TextDocument document, IDialogService dialogs, int? untitledNumber = null, ViewMode viewMode = ViewMode.Raw)
        : this(document, document, baselineUnknown: false, dialogs, untitledNumber, viewMode, id: null)
    {
    }

    private DocumentTabViewModel(
        TextDocument document,
        TextDocument? baseline,
        bool baselineUnknown,
        IDialogService dialogs,
        int? untitledNumber,
        ViewMode viewMode,
        Guid? id)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(dialogs);
        if (document.Disk is null && untitledNumber is null)
        {
            throw new ArgumentException("An untitled document needs an untitled number.", nameof(untitledNumber));
        }

        Id = id ?? Guid.NewGuid();
        _dialogs = dialogs;
        _document = document;
        _baseline = document.Disk is null || baseline is null ? EmptyUntitled(document) : baseline;
        _baselineUnknown = document.Disk is not null && baselineUnknown;
        _untitledNumber = document.Disk is null ? untitledNumber : null;
        _filePath = document.Disk?.Path;
        _format = _filePath is null ? FormatInfo.Untitled : FormatInfo.Of(document, _filePath);
        if (!_format.AvailableViewModes.Contains(viewMode))
        {
            throw new ArgumentException($"View mode {viewMode} is not available for {_format.DisplayName}.", nameof(viewMode));
        }

        _viewMode = viewMode;
        _title = ComputeTitle();
        ExternalChange = new ExternalChanges.ExternalChangeViewModel(this);
        RefreshDerived();
        ScheduleWordCount();
    }

    /// <summary>Creates a new empty untitled tab.</summary>
    public static DocumentTabViewModel CreateUntitled(int number, IDialogService dialogs) =>
        new(TextDocument.Create(string.Empty, UntitledEncoding, LineEnding.Lf), dialogs, number);

    /// <summary>
    /// Recreates a tab from session restore or hot exit (ADR 0080, 0100). <paramref name="document"/> is the restored
    /// buffer (its <see cref="TextDocument.Disk"/> names the file it belongs to, if any). Dirty state is computed as
    /// usual against a baseline (ADR 0063):
    /// <list type="bullet">
    /// <item>untitled: the empty document, so restored text is dirty;</item>
    /// <item>a file with <paramref name="diskBaseline"/>: that snapshot (the file as read from disk at restore);</item>
    /// <item>a file without a baseline (it changed, vanished or could not be read while Folio was closed): the tab is
    /// dirty until it is saved or reverted, because nothing shows the buffer equals the file
    /// (<see cref="IsBaselineUnknown"/>).</item>
    /// </list>
    /// A view mode the format does not offer falls back to <see cref="FormatInfo.NearestViewMode"/>.
    /// </summary>
    /// <param name="document">The restored buffer.</param>
    /// <param name="diskBaseline">The file as currently on disk; ignored for untitled documents.</param>
    /// <param name="dialogs">Dialog seam.</param>
    /// <param name="id">The tab id from the session, or null for a new one.</param>
    /// <param name="untitledNumber">The "Untitled-N" number; required when the document has no file.</param>
    /// <param name="viewMode">The view mode to restore.</param>
    public static DocumentTabViewModel CreateRestored(
        TextDocument document,
        TextDocument? diskBaseline,
        IDialogService dialogs,
        Guid? id,
        int? untitledNumber,
        ViewMode viewMode)
    {
        ArgumentNullException.ThrowIfNull(document);
        FormatInfo format = document.Disk is null ? FormatInfo.Untitled : FormatInfo.Of(document, document.Disk.Path);
        ViewMode mode = format.NearestViewMode(viewMode);
        return new DocumentTabViewModel(document, diskBaseline, baselineUnknown: diskBaseline is null, dialogs, untitledNumber, mode, id);
    }

    /// <summary>Recreates a clean file tab from session restore with its saved id and view mode (unavailable modes fall back to <see cref="FormatInfo.NearestViewMode"/>).</summary>
    public static DocumentTabViewModel CreateRestoredClean(TextDocument loaded, IDialogService dialogs, Guid? id, ViewMode viewMode)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        if (loaded.Disk is null)
        {
            throw new ArgumentException("A clean restored tab needs a document loaded from a file.", nameof(loaded));
        }

        ViewMode mode = FormatInfo.Of(loaded, loaded.Disk.Path).NearestViewMode(viewMode);
        return new DocumentTabViewModel(loaded, loaded, baselineUnknown: false, dialogs, untitledNumber: null, mode, id);
    }

    /// <summary>
    /// Set by the owning window: finds another tab (not the one passed) showing a path, activates it and
    /// returns it. Null when the tab is not in a window (tests of a lone tab).
    /// </summary>
    internal Func<string, DocumentTabViewModel?, DocumentTabViewModel?>? OtherTabLocator { get; set; }

    /// <summary>Whose keyboard the keys named in messages are from (ADR 0871); set when the tab joins a window.</summary>
    internal ShortcutPlatform ShortcutPlatform { get; set; }

    /// <summary>
    /// Test seam: replaces the write performed by Save (default: <see cref="DocumentFile.SaveAsync"/>) so a test
    /// can hold a save mid-flight deterministically. Production code never sets it.
    /// </summary>
    internal Func<TextDocument, CancellationToken, Task<SaveResult>>? SaveWriter { get; set; }

    /// <summary>Test seam for Save As, like <see cref="SaveWriter"/> (default: <see cref="DocumentFile.SaveAsAsync"/> with overwrite).</summary>
    internal Func<TextDocument, string, CancellationToken, Task<SaveResult>>? SaveAsWriter { get; set; }

    /// <summary>
    /// Test seam: replaces the read of the file's read-only attribute (default: <see cref="ReadProtection"/>) so a test can
    /// make overlapping reads finish in a chosen order. Production code never sets it.
    /// </summary>
    internal Func<string, FileProtection?>? AttributeReader { get; set; }

    /// <summary>
    /// Set by the editor's <see cref="Editor.BridgeSession"/> while a page shows this tab: the pre-save consistency check
    /// (<c>doc.flush</c> + LF hash, ARCHITECTURE 4.2). Save and Save As run it before taking the snapshot to write and
    /// write nothing when it returns false. Null when no page is attached (Core's text is all there is).
    /// </summary>
    internal Func<CancellationToken, Task<bool>>? SaveVerifier { get; set; }

    private async Task<bool> VerifyEditorAsync(CancellationToken cancellationToken) =>
        SaveVerifier is not { } verify || await verify(cancellationToken).ConfigureAwait(true);

    private Task<SaveResult> SaveToFileAsync(TextDocument snapshot, SaveGuard guard, CancellationToken cancellationToken) =>
        SaveWriter is { } writer ? writer(snapshot, cancellationToken) : DocumentFile.SaveAsync(snapshot, SelfSaveRegistry, guard, cancellationToken);

    private Task<SaveResult> SaveAsToFileAsync(TextDocument snapshot, string target, bool overwrite, SaveGuard? guard, CancellationToken cancellationToken) =>
        SaveAsWriter is { } writer
            ? writer(snapshot, target, cancellationToken)
            : DocumentFile.SaveAsAsync(snapshot, target, overwrite, SelfSaveRegistry, guard, cancellationToken);

    /// <summary>Raised after <see cref="Document"/> was replaced, with the cause. Used by the bridge session and hot exit.</summary>
    public event EventHandler<DocumentChangedEventArgs>? DocumentChanged;

    /// <summary>
    /// Stable identity of the tab, unaffected by Save As or moves between windows. It is the session tab id, so a
    /// restored tab keeps it across restarts.
    /// </summary>
    public Guid Id { get; }

    /// <summary>The number in "Untitled-N" for an untitled tab; null once the tab has a file.</summary>
    public int? UntitledNumber => _filePath is null ? _untitledNumber : null;

    /// <summary>
    /// Caret, scroll and opaque per-view state for session restore (SPEC 5.1). Restored from the session; the editor
    /// and preview integrations update it and read it when they first show the tab. Not part of the dirty state.
    /// </summary>
    public TabViewState ViewState
    {
        get => _viewState;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            double? zoomBefore = ContentZoom;
            double effectiveBefore = EffectiveZoom;
            if (SetProperty(ref _viewState, value) && !Nullable.Equals(zoomBefore, ContentZoom))
            {
                RaiseZoomChanged(effectiveBefore); // ADR 0734: the tab's own zoom travels in the view state
            }
        }
    }

    /// <summary>
    /// True for a tab restored with unsaved text whose file changed, vanished or could not be read while Folio was
    /// closed: nothing shows the text equals the file, so the tab stays dirty until it is saved or reverted.
    /// </summary>
    public bool IsBaselineUnknown => _baselineUnknown;

    /// <summary>The current snapshot.</summary>
    public TextDocument Document => _document;

    /// <summary>File name, or "Untitled-N".</summary>
    public string Title => _title;

    /// <summary>Full path, or null for an untitled tab.</summary>
    public string? FilePath => _filePath;

    /// <summary>
    /// The text shown when the pointer rests on the tab (folio-8gx.6): the full path, or "Unsaved document" for a tab that
    /// has never been saved. Also the tab's UI Automation help text. Raised with <see cref="FilePath"/>.
    /// </summary>
    public string TabToolTip => _filePath ?? "Unsaved document";

    /// <summary>True for a tab that has never been saved.</summary>
    public bool IsUntitled => _filePath is null;

    /// <summary>True when the text differs from the last loaded or saved state (see the class remarks).</summary>
    public bool IsDirty => _isDirty;

    /// <summary>
    /// True when the document cannot be edited or saved in place: its content cannot be preserved (ADR 0016) or the
    /// file has the Windows read-only attribute (ADR 0180).
    /// </summary>
    public bool IsReadOnly => _readOnlyReason != ReadOnlyReason.None || IsReadOnlyFile;

    /// <summary>Why the document content is read-only, or <see cref="ReadOnlyReason.None"/>. Not set by the file attribute: see <see cref="IsReadOnlyFile"/>.</summary>
    public ReadOnlyReason ReadOnlyReason => _readOnlyReason;

    /// <summary>
    /// False for a picture (ADR 0875). Such a tab has nothing to edit, save, search, compare, comment on or encode: every command that
    /// works on text is off. Raised together with <see cref="Format"/>.
    /// </summary>
    public bool IsText => _document.IsText;

    /// <summary>
    /// True when the file on disk has the read-only attribute, or is locked on a Mac (ADR 0180). Unlike <see cref="ReadOnlyReason"/> this is a
    /// property of the file, not of the text, so Save As stays available and the state follows the file
    /// (<see cref="RefreshFileAttributesAsync"/>).
    /// </summary>
    public bool IsReadOnlyFile => _fileProtection != FileProtection.None;

    /// <summary>
    /// Set by the app for a document that is Folio's own copy (the release notes, ADR 0822): its read-only attribute is Folio's
    /// doing, not the user's, so the notice says that instead of advising to clear the attribute. The editing lock is unchanged.
    /// Null for every user file (ADR 0180's text applies).
    /// </summary>
    public string? AppOwnedReadOnlyMessage
    {
        get => _appOwnedReadOnlyMessage;
        internal set
        {
            if (_appOwnedReadOnlyMessage != value)
            {
                _appOwnedReadOnlyMessage = value;
                OnPropertyChanged(nameof(ReadOnlyMessage));
            }
        }
    }

    private string? _appOwnedReadOnlyMessage;

    /// <summary>What a file that may not be written says. A Mac has no attribute for that: there it is the file's permissions, or a lock.</summary>
    private string ReadOnlyFileMessage => _fileProtection == FileProtection.Locked
        ? "This file is locked, so editing is disabled. Clear Locked in Finder (File > Get Info) to edit it, or use Save As to keep a copy."
        : SystemWords.IsMac
        ? "You do not have permission to write to this file, so editing is disabled. Change that in Finder (File > Get Info, Sharing & Permissions) to edit it, or use Save As to keep a copy."
        : "This file has the read-only attribute set, so editing is disabled. Clear the attribute in the file's properties to edit it, or use Save As to keep a copy.";

    /// <summary>The notice to show for a read-only document, or null.</summary>
    public string? ReadOnlyMessage => _readOnlyReason switch
    {
        ReadOnlyReason.None => IsReadOnlyFile
            ? _appOwnedReadOnlyMessage ?? ReadOnlyFileMessage
            : null,
        ReadOnlyReason.NotText => null, // nobody expects to type into a picture
        ReadOnlyReason.InvalidEncodedData => "This file contains bytes Folio cannot read as text; editing is disabled so they are not changed.",
        ReadOnlyReason.NotRoundTrippable => "This file contains bytes Folio cannot preserve; editing is disabled.",
        _ => "This file is read-only.",
    };

    /// <summary>
    /// Re-reads the file's read-only attribute (ADR 0180) and updates <see cref="IsReadOnly"/>. Cheap (one stat, off the
    /// UI thread); called when the tab is opened, becomes the active tab, is reverted or saved, and when its window comes to the front. The M3 change monitor can
    /// call it when it sees an attribute-only change. Failures to read the attribute leave the state as it was.
    /// </summary>
    public async Task RefreshFileAttributesAsync()
    {
        // Only the newest read may set the state (folio-hks): reads overlap (the tab became active, then a save or the change
        // monitor asked again) and finish in any order, so an older read that saw the attribute before it changed must not
        // land after a newer one and put the old state back. An overtaken call waits for the newest read and sets its answer, so
        // every caller goes on with a settled state (folio-0cqx).
        Func<string, FileProtection?> reader = AttributeReader ?? ReadProtection;
        (string? Path, Task<FileProtection?> Protection) read;
        lock (_attributeReadGate)
        {
            read = _filePath is { } path ? (path, Task.Run(() => reader(path))) : (null, Task.FromResult<FileProtection?>(FileProtection.None));
            _newestAttributeRead = read;
            _lookAtFileAgain = false; // this read starts after whatever asked for it
        }

        FileProtection? protection;
        while (true)
        {
            protection = await read.Protection.ConfigureAwait(true);
            lock (_attributeReadGate)
            {
                if (read.Protection == _newestAttributeRead.Protection)
                {
                    if (!_lookAtFileAgain || _filePath is not { } path) break;
                    _newestAttributeRead = (path, Task.Run(() => reader(path)));
                    _lookAtFileAgain = false;
                }

                read = _newestAttributeRead;
            }
        }

        if (protection is { } value && string.Equals(_filePath, read.Path, StringComparison.Ordinal))
        {
            SetFileProtection(value);
        }
    }

    /// <summary>
    /// The file may have been locked, unlocked or made writable while the person was elsewhere: its tab or its window comes to the
    /// front. Looks again, but never starts a second read of the same file beside one under way: that one is followed by one more,
    /// so a network share that does not answer collects no waiting reads (folio-kgc.56).
    /// </summary>
    internal void NoteFileMayHaveChanged()
    {
        lock (_attributeReadGate)
        {
            if (!_newestAttributeRead.Protection.IsCompleted && string.Equals(_newestAttributeRead.Path, _filePath, StringComparison.Ordinal))
            {
                _lookAtFileAgain = true;
                return;
            }
        }

        _ = RefreshFileAttributesAsync();
    }

    /// <summary>What protects the file at <paramref name="path"/>, or null when it cannot be read (missing, no access).</summary>
    internal static FileProtection? ReadProtection(string path)
    {
        try
        {
            return FileProtections.Read(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    internal void SetFileReadOnly(bool value) => SetFileProtection(value ? FileProtection.ReadOnly : FileProtection.None);

    internal void SetFileProtection(FileProtection value)
    {
        if (_fileProtection == value)
        {
            return;
        }

        bool before = IsReadOnly;
        _fileProtection = value;
        OnPropertyChanged(nameof(IsReadOnlyFile));
        OnPropertyChanged(nameof(ReadOnlyMessage));
        OnPropertyChanged(nameof(CanChangeEncoding));
        if (before != IsReadOnly)
        {
            OnPropertyChanged(nameof(IsReadOnly));
            OnPropertyChanged(nameof(CanSave));
            OnPropertyChanged(nameof(CanChangeLineEndings));
            OnPropertyChanged(nameof(CanReplace));
            OnPropertyChanged(nameof(ReplaceUnavailableReason));
        }
    }

    /// <summary>
    /// Marker for "the file changed on disk after it was loaded" (SPEC 5.4). Set and cleared by the change
    /// monitor integration (M3); this view model only holds the state. Cleared by a successful save or revert,
    /// and saving while it is set asks before overwriting.
    /// </summary>
    public bool IsExternallyChanged
    {
        get => _isExternallyChanged;
        set
        {
            if (SetProperty(ref _isExternallyChanged, value))
            {
                OnPropertyChanged(nameof(AutosaveBlock));
            }
        }
    }

    /// <summary>Why autosave will not write this tab right now (ADR 0160), or <see cref="AutosaveBlock.None"/>.</summary>
    public AutosaveBlock AutosaveBlock =>
        _autosaveFailed ? AutosaveBlock.SaveFailed
        : _isExternallyChanged || UndidOutsideChange ? AutosaveBlock.ExternalChange
        : _baselineUnknown ? AutosaveBlock.UnknownBaseline
        : AutosaveBlock.None;

    /// <summary>
    /// A 1-based line the editor should reveal when it next shows this tab (from <c>--line N</c>, SPEC 5.9), or null.
    /// The shell sets it when it opens a path with a line; the editor integration (Monaco, folio-7aq.3) consumes it
    /// and sets it back to null. Not persisted.
    /// </summary>
    public int? PendingRevealLine
    {
        get => _pendingRevealLine;
        set
        {
            if (value is < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "A line number is 1 or greater.");
            }

            _pendingRevealColumn = null;
            _pendingRevealEnd = null;
            SetProperty(ref _pendingRevealLine, value);
        }
    }

    /// <summary>
    /// The 1-based UTF-16 column that goes with <see cref="PendingRevealLine"/>, or null for the start of the line. Set together
    /// with the line by <see cref="RequestReveal"/>; setting <see cref="PendingRevealLine"/> directly clears it.
    /// </summary>
    public int? PendingRevealColumn => _pendingRevealColumn;

    /// <summary>
    /// The end (exclusive, 1-based line and UTF-16 column) of the range to select from <see cref="PendingRevealLine"/>,
    /// <see cref="PendingRevealColumn"/>, or null to move only the caret (folio-y2u.11, ADR 0532). Set by
    /// <see cref="RequestReveal(int, int, int, int)"/>; setting <see cref="PendingRevealLine"/> directly clears it.
    /// </summary>
    public (int Line, int Column)? PendingRevealEnd => _pendingRevealEnd;

    /// <summary>
    /// Asks the editor to put the caret at <paramref name="line"/>, <paramref name="column"/> and scroll it into view when it
    /// next shows this tab (folio-y2u.6, ADR 0506). Replaces a reveal that is still pending.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The line or column is less than 1.</exception>
    public void RequestReveal(int line, int column = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(line, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(column, 1);
        SetPendingReveal(line, column, end: null);
    }

    /// <summary>
    /// Asks the editor to select the range from <paramref name="line"/>, <paramref name="column"/> to <paramref name="endLine"/>,
    /// <paramref name="endColumn"/> (exclusive) and centre it when it next shows this tab: a Find in Files match (folio-y2u.11,
    /// ADR 0532). The caret ends at the range's end. Replaces a reveal that is still pending.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A line or column is less than 1, or the end lies before the start.</exception>
    public void RequestReveal(int line, int column, int endLine, int endColumn)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(line, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(column, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(endLine, line);
        ArgumentOutOfRangeException.ThrowIfLessThan(endColumn, endLine == line ? column : 1);
        SetPendingReveal(line, column, (endLine, endColumn));
    }

    /// <summary>
    /// Makes the editor visible for a line reveal: a tab that shows only the rendered view switches to Split, so the revealed line
    /// is seen next to the rendered document (ADR 0506 for Find in Files, ADR 0733 for every line reveal). Raw and Split are kept.
    /// Callers that were asked for a specific view mode skip this: an explicit mode wins.
    /// </summary>
    public void ShowEditorForReveal()
    {
        if (_viewMode == ViewMode.Rendered && _format.AvailableViewModes.Contains(ViewMode.Split))
        {
            ViewMode = ViewMode.Split;
        }
    }

    private void SetPendingReveal(int line, int column, (int Line, int Column)? end)
    {
        _pendingRevealColumn = column;
        _pendingRevealEnd = end;
        _pendingRevealLine = line;
        OnPropertyChanged(nameof(PendingRevealLine)); // always, so a repeat of the same position is revealed again
    }

    /// <summary>
    /// The user chose "Load for this document" in the preview's remote-content bar (folio-7aq.5, ADR 0234): remote
    /// images of this tab load even when <c>markdown.allowRemoteContent</c> is off. For this session only; it is not
    /// saved with the session and a new tab starts blocked.
    /// </summary>
    public bool RemoteContentAllowed
    {
        get => _remoteContentAllowed;
        set => SetProperty(ref _remoteContentAllowed, value);
    }

    /// <summary>
    /// The per-document "Disable scripts" choice of an HTML document (SPEC 5.6, ADR 0405): null follows the
    /// <c>html.scriptsEnabledByDefault</c> setting, true runs scripts, false does not. Unlike <see cref="RemoteContentAllowed"/>
    /// it is kept with the session (ADR 0405 addendum, folio-7kw.8): <c>SessionCoordinator</c> stores it for HTML tabs and sets
    /// it on the restored tab before its view loads.
    /// </summary>
    public bool? HtmlScriptsOverride
    {
        get => _htmlScriptsOverride;
        set => SetProperty(ref _htmlScriptsOverride, value);
    }

    /// <summary>The document format derived from the extension (untitled tabs are Markdown).</summary>
    public FormatInfo Format => _format;

    /// <summary>The view modes this tab offers: all three for formats with a rendered view, otherwise raw only.</summary>
    public IReadOnlyList<ViewMode> AvailableViewModes => _format.AvailableViewModes;

    /// <summary>The current view mode. Setting a mode the format does not offer throws.</summary>
    /// <exception cref="InvalidOperationException">The mode is not in <see cref="AvailableViewModes"/>.</exception>
    public ViewMode ViewMode
    {
        get => _viewMode;
        set
        {
            if (!_format.AvailableViewModes.Contains(value))
            {
                throw new InvalidOperationException($"View mode {value} is not available for {_format.DisplayName}.");
            }

            SetProperty(ref _viewMode, value);
        }
    }

    /// <summary>
    /// The editor's share of the width in Split, for a tab whose two sides the shell lays out (HTML, LaTeX; ADR 0877). It stays
    /// with the tab when the tab changes its view or its window, and is not saved.
    /// </summary>
    public double SplitShare
    {
        get => _splitShare;
        set => SetProperty(ref _splitShare, Layout.SplitShare.Clamp(value));
    }

    /// <summary>Encoding for the status bar, for example "UTF-8 with BOM".</summary>
    public string EncodingDisplay => _encodingDisplay;

    /// <summary>
    /// Line endings for the status bar: "LF", "CRLF", "CR" or "Mixed". A document with no line break yet
    /// shows the ending that inserted breaks will use.
    /// </summary>
    public string LineEndingDisplay => _lineEndingDisplay;

    /// <summary>True while a save, save as or revert is running.</summary>
    public bool IsBusy => _isBusy;

    /// <summary>True when Save is meaningful: the document is editable and no I/O is running.</summary>
    public bool CanSave => !IsReadOnly && !_isBusy;

    /// <summary>True when Save As is possible (read-only documents need an explicit encoding conversion first; not built yet).</summary>
    public bool CanSaveAs => _readOnlyReason == ReadOnlyReason.None && !_isBusy;

    /// <summary>True when Revert is possible: the tab has a file to reload.</summary>
    public bool CanRevert => _filePath is not null && !_isBusy;

    /// <summary>
    /// Applies an edit batch (ADR 0015: ranges refer to the current snapshot) and raises
    /// <see cref="DocumentChanged"/> with <see cref="DocumentChangeCause.Edited"/>. An empty batch does nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The document is read-only.</exception>
    /// <exception cref="ArgumentException">A range is invalid or ranges overlap; the snapshot is unchanged.</exception>
    public void ApplyEdits(IReadOnlyList<TextEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        if (edits.Count == 0)
        {
            return;
        }

        TextDocument previous = _document;
        Replace(previous.ApplyEdits(edits), DocumentChangeCause.Edited);
    }

    /// <summary>
    /// Swaps the snapshot for <paramref name="next"/> (what the file on disk now holds) and raises <see cref="DocumentChanged"/>
    /// with <see cref="DocumentChangeCause.ExternalReload"/>, which the bridge turns into a highlighted reload edit for the page
    /// (folio-e33.7). Only the swap and the event: the decision to reload and the baseline, dirty and disk-state bookkeeping that
    /// goes with it belong to the change-monitor state machine (folio-e33.3), which calls this.
    /// </summary>
    internal void ReplaceForExternalReload(TextDocument next)
    {
        ArgumentNullException.ThrowIfNull(next);
        Replace(next, DocumentChangeCause.ExternalReload);
    }

    /// <summary>
    /// Saves to the current path (untitled tabs go to Save As). Returns true when the document is saved or
    /// needed no saving; false when it was not saved (cancelled, read-only, or failed: the error was shown
    /// and the buffer is untouched).
    /// </summary>
    public async Task<bool> SaveAsync(CancellationToken cancellationToken = default)
    {
        if (IsReadOnly)
        {
            return false;
        }

        if (_filePath is null)
        {
            return await SaveAsAsync(cancellationToken).ConfigureAwait(true);
        }

        SaveOutcome outcome = await SaveToPathAsync(autosave: false, cancellationToken).ConfigureAwait(true);
        return outcome is SaveOutcome.Saved or SaveOutcome.NothingToSave;
    }

    /// <summary>
    /// The save used by autosave (ADR 0160): the same path as <see cref="SaveAsync"/> (editor consistency check, then the
    /// atomic write) but it never asks anything. An untitled, read-only, externally changed or unknown-baseline tab is
    /// <see cref="SaveOutcome.Skipped"/> (nothing is written); a failed write is shown once and sets
    /// <see cref="AutosaveBlock"/> to <see cref="AutosaveBlock.SaveFailed"/> so autosave does not try again until a manual
    /// save or revert succeeds.
    /// </summary>
    internal async Task<SaveOutcome> AutosaveAsync(CancellationToken cancellationToken = default)
    {
        if (IsReadOnly || _filePath is null || _isExternallyChanged || UndidOutsideChange || _baselineUnknown || _autosaveFailed)
        {
            return SaveOutcome.Skipped;
        }

        SaveOutcome outcome;
        try
        {
            outcome = await SaveToPathAsync(autosave: true, cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Nobody awaits an autosave, so an unexpected failure (for example the editor bridge) is shown here once.
            SetAutosaveFailed(true);
            await _dialogs.ShowErrorAsync($"Could not autosave \"{_title}\"", ex.Message).ConfigureAwait(true);
            return SaveOutcome.Failed;
        }

        if (outcome == SaveOutcome.Failed)
        {
            SetAutosaveFailed(true);
        }

        return outcome;
    }

    private async Task<SaveOutcome> SaveToPathAsync(bool autosave, CancellationToken cancellationToken)
    {
        await _ioGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            if (IsReadOnly)
            {
                return SaveOutcome.Skipped;
            }

            // Every save first checks that the editor and Core hold the same text (this also brings in edits the
            // page had not sent yet, which can make a clean tab dirty).
            if (!await VerifyEditorAsync(cancellationToken).ConfigureAwait(true))
            {
                return SaveOutcome.Failed;
            }

            while (true)
            {
                if ((!_isDirty && !_isExternallyChanged) || _filePath is not { } path)
                {
                    return SaveOutcome.NothingToSave; // Do not touch the file's timestamp for agents watching it.
                }

                // The change monitor reports late (debounce, polling) or never (a watch that failed, a Static tab), so every save looks
                // at the file itself (ADR 0853). A version Folio did not read or write marks the tab (the change view model treats it
                // like Keep mine): a manual save asks below, autosave pauses with its "changed on disk" notice until the user resolves it.
                DiskVersion disk = await ReadDiskVersionAsync(path, cancellationToken).ConfigureAwait(true);
                if (!_isDirty && !_isExternallyChanged)
                {
                    return SaveOutcome.NothingToSave; // the file turned out to hold what the tab shows (reported while it was read)
                }

                bool conflict = ConflictsWith(disk, autosave);
                if (conflict && (autosave || disk.Status != DiskVersionStatus.Unreadable))
                {
                    IsExternallyChanged = true; // a file that is only locked right now is asked about, not marked as changed
                }

                if (autosave)
                {
                    // Re-checked after the editor round trip: the file may have been flagged as changed meanwhile.
                    if (_isExternallyChanged || UndidOutsideChange || _baselineUnknown || !_isDirty)
                    {
                        return SaveOutcome.Skipped;
                    }
                }
                else if (!await MaySaveAsync(disk, conflict).ConfigureAwait(true))
                {
                    return SaveOutcome.Declined;
                }

                bool confirmedOlderText = UndidOutsideChange;
                SetBusy(true);
                TextDocument snapshot = _document;
                SaveResult result;
                Task<bool>? displacedInHistory;
                try
                {
                    result = await SaveToFileAsync(snapshot, GuardFor(disk), cancellationToken).ConfigureAwait(true);
                    displacedInHistory = RecordSaveAndReplaced(result, snapshot, disk);
                    CompleteSave(snapshot, result.Document, DocumentChangeCause.Saved);
                    if (confirmedOlderText)
                    {
                        TrackOutsideUndo(static u => u.Forget()); // agreed once: from here on saving is normal again
                    }
                }
                catch (DocumentSaveException ex) when (ex.Reason is SaveFailureReason.ChangedOnDisk or SaveFailureReason.TargetExists)
                {
                    // Another program wrote the file after the check and the writer saw it in time: nothing was overwritten.
                    IsExternallyChanged = true;
                    if (autosave)
                    {
                        return SaveOutcome.Skipped;
                    }

                    continue; // ask about the version that is there now
                }
                catch (Exception ex) when (IsSaveFailure(ex))
                {
                    await ReportSaveFailureAsync(ex).ConfigureAwait(true);
                    return SaveOutcome.Failed;
                }
                finally
                {
                    SetBusy(false);
                }

                if (result.Displaced is { } displaced && displacedInHistory is not null)
                {
                    await ReportDisplacedAsync(displaced, displacedInHistory).ConfigureAwait(true);
                }

                return SaveOutcome.Saved;
            }
        }
        finally
        {
            _ioGate.Release();
        }
    }

    /// <summary>
    /// Asks for a path and saves there; the tab then belongs to that file. Returns true when saved, false
    /// when cancelled, read-only or failed (the error was shown; the tab keeps its old identity and buffer).
    /// </summary>
    public async Task<bool> SaveAsAsync(CancellationToken cancellationToken = default)
    {
        if (_readOnlyReason != ReadOnlyReason.None)
        {
            return false;
        }

        await _ioGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            if (_readOnlyReason != ReadOnlyReason.None)
            {
                return false;
            }

            string suggested = _filePath is null ? _title + _format.DefaultExtension : Path.GetFileName(_filePath);
            string? initialDirectory = _filePath is null ? null : Path.GetDirectoryName(_filePath);
            string? target = await _dialogs.PickSaveFileAsync(new SaveFileRequest(suggested, initialDirectory, _format.SaveFilters)).ConfigureAwait(true);
            if (target is null)
            {
                return false;
            }

            // Text under a picture's name would open as a broken picture from then on (ADR 0875).
            if (RasterImage.IsRasterPath(target))
            {
                await _dialogs.ShowErrorAsync(
                    $"Could not save \"{_title}\"",
                    $"\"{Path.GetFileName(target)}\" is the name of an image file, and this document is text. Save it under another name. Nothing was written.").ConfigureAwait(true);
                return false;
            }

            // Two tabs must never show one file (ADR 0063 amendment): refuse and show the tab that has it.
            if (OtherTabLocator is { } locate
                && WindowViewModel.IdentityOf(target) is { } identity
                && !(_filePath is not null && WindowViewModel.PathsEqual(_filePath, identity))
                && locate(identity, this) is { } other)
            {
                await _dialogs.ShowErrorAsync(
                    $"Could not save \"{_title}\"",
                    $"\"{other.Title}\" is already open in another tab for {identity}. Close that tab first, or save under a different name. Nothing was written.").ConfigureAwait(true);
                return false;
            }

            if (!await VerifyEditorAsync(cancellationToken).ConfigureAwait(true))
            {
                return false;
            }

            // The dialog already asked about overwriting an existing file, but not whether the tab's own file changed since it was
            // loaded. What the file holds now is what the user agreed to replace; anything newer is protected (ADR 0853).
            DiskVersion disk = await ReadDiskVersionAsync(target, cancellationToken).ConfigureAwait(true);
            bool ownFile = _filePath is not null && WindowViewModel.IdentityOf(target) is { } targetIdentity && WindowViewModel.PathsEqual(_filePath, targetIdentity);
            if (ownFile && disk.Status != DiskVersionStatus.Missing)
            {
                bool conflict = ConflictsWith(disk, autosave: false);
                if (conflict && disk.Status != DiskVersionStatus.Unreadable)
                {
                    IsExternallyChanged = true;
                }

                if (!await MaySaveAsync(disk, conflict).ConfigureAwait(true))
                {
                    return false;
                }
            }

            bool forgetUndo = !ownFile || UndidOutsideChange; // another file, or agreed just now
            SaveGuard? guard = ownFile ? GuardFor(disk) : disk.Sha256 is { } replacing ? new SaveGuard([replacing], KeptVersions) : null;
            SetBusy(true);
            TextDocument snapshot = _document;
            SaveResult result;
            Task<bool>? displacedInHistory;
            try
            {
                // A name that was free stays protected: a file that appears there meanwhile is not replaced.
                result = await SaveAsToFileAsync(snapshot, target, overwrite: disk.Status != DiskVersionStatus.Missing, guard, cancellationToken).ConfigureAwait(true);
                displacedInHistory = RecordSaveAndReplaced(result, snapshot, ownFile ? disk : null);
                CompleteSave(snapshot, result.Document, DocumentChangeCause.SavedAs);
                if (forgetUndo)
                {
                    TrackOutsideUndo(static u => u.Forget());
                }
            }
            catch (Exception ex) when (IsSaveFailure(ex))
            {
                await ReportSaveFailureAsync(ex).ConfigureAwait(true);
                return false;
            }
            finally
            {
                SetBusy(false);
            }

            if (result.Displaced is { } displaced && displacedInHistory is not null)
            {
                await ReportDisplacedAsync(displaced, displacedInHistory).ConfigureAwait(true);
            }

            return true;
        }
        finally
        {
            _ioGate.Release();
        }
    }

    /// <summary>
    /// Discards the buffer and reloads the file from disk. With unsaved edits the user is asked first.
    /// Returns true when the tab now shows the disk content; false when cancelled, the tab is untitled, or
    /// reloading failed (the error was shown and the buffer is untouched).
    /// </summary>
    public async Task<bool> RevertAsync(CancellationToken cancellationToken = default)
    {
        if (_filePath is null)
        {
            return false;
        }

        await _ioGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            string path = _filePath;
            if (_isDirty && !await _dialogs.ConfirmAsync(new ConfirmRequest(
                    "Revert",
                    $"Discard your changes to \"{_title}\" and reload it from disk?",
                    "Revert")).ConfigureAwait(true))
            {
                return false;
            }

            // What the user agreed to discard (ADR 0511): the text as it is now. The question is modal, so every edit Core holds
            // at this point was typed before it was asked; anything that arrives later cancels the revert and is kept.
            TextDocument confirmed = _document;
            SetBusy(true);
            try
            {
                DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: cancellationToken).ConfigureAwait(true);
                History?.Opened(load); // the bytes just read are a version Folio saw (ADR 0833)
                switch (load.Status)
                {
                    case DocumentLoadStatus.Loaded when load.Document is not null:
                        return await ReplaceFromDiskAsync(confirmed, load.Document, DocumentChangeCause.Reverted, "Revert").ConfigureAwait(true);
                    case DocumentLoadStatus.Binary:
                        await _dialogs.ShowErrorAsync("Cannot revert", $"\"{_title}\" is now a binary file, so it was not reloaded.").ConfigureAwait(true);
                        return false;
                    default:
                        await _dialogs.ShowErrorAsync("Cannot revert", $"\"{_title}\" is too large to reload.").ConfigureAwait(true);
                        return false;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await _dialogs.ShowErrorAsync("Cannot revert", $"\"{_title}\" could not be reloaded: {ex.Message}").ConfigureAwait(true);
                return false;
            }
            finally
            {
                SetBusy(false);
            }
        }
        finally
        {
            _ioGate.Release();
        }
    }

    /// <summary>
    /// Decides whether the tab may close. A clean tab may; a dirty tab triggers the unsaved-changes prompt
    /// for this one document: Save (saving must succeed), Don't save, or Cancel. The tab is not removed
    /// here; the window does that when this returns true.
    /// </summary>
    public async Task<bool> ConfirmCloseAsync(CancellationToken cancellationToken = default) =>
        await CloseGuard.ConfirmAsync([this], _dialogs, cancellationToken).ConfigureAwait(true);

    private void CompleteSave(TextDocument savedSnapshot, TextDocument saved, DocumentChangeCause cause)
    {
        _baseline = saved;
        SetBaselineKnown();
        // Keep any edit made while the save was running; only bind it to the new disk state.
        TextDocument next = ReferenceEquals(_document, savedSnapshot) || saved.Disk is null
            ? saved
            : _document.WithDisk(saved.Disk);

        if (cause == DocumentChangeCause.SavedAs && saved.Disk is not null)
        {
            _filePath = saved.Disk.Path;
            _format = FormatInfo.Of(saved, _filePath);
            _viewMode = _format.NearestViewMode(_viewMode);
            _title = ComputeTitle();
            OnPropertyChanged(nameof(FilePath));
            OnPropertyChanged(nameof(TabToolTip));
            OnPropertyChanged(nameof(IsUntitled));
            OnPropertyChanged(nameof(UntitledNumber));
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(Format));
            OnPropertyChanged(nameof(AvailableViewModes));
            OnPropertyChanged(nameof(ViewMode));
            OnPropertyChanged(nameof(CanRevert));
        }

        Replace(next, cause);
        IsExternallyChanged = false;
        lock (_attributeReadGate)
        {
            // A read that looked before this write must not bring back what it saw.
            _newestAttributeRead = (_filePath, Task.FromResult<FileProtection?>(FileProtection.None));
            _lookAtFileAgain = false;
        }

        SetFileReadOnly(false); // A write only succeeds on a file without the attribute.
    }

    private void SetAutosaveFailed(bool failed)
    {
        if (_autosaveFailed != failed)
        {
            _autosaveFailed = failed;
            OnPropertyChanged(nameof(AutosaveBlock));
        }
    }

    private void Replace(TextDocument next, DocumentChangeCause cause)
    {
        if (cause != DocumentChangeCause.Edited)
        {
            SetAutosaveFailed(false); // A save or revert that worked ends the pause after a failed autosave.
            if (cause is DocumentChangeCause.ExternalReload or DocumentChangeCause.Reverted or DocumentChangeCause.Reopened)
            {
                TrackOutsideUndo(static u => u.MatchesFile()); // the text is the file's again
            }
        }

        ClearWhatChangedText();
        TextDocument previous = _document;
        _document = next;
        if (previous.IsText != next.IsText)
        {
            // The file was renamed to or from an image's name, and is now read as what the name says (ADR 0875).
            _format = _filePath is null ? _format : FormatInfo.Of(next, _filePath);
            _viewMode = _format.NearestViewMode(_viewMode);
            foreach (string property in new[]
            {
                nameof(IsText), nameof(Format), nameof(AvailableViewModes), nameof(ViewMode), nameof(CanFind),
                nameof(CanChangeEncoding), nameof(CanReopenWithEncoding),
            })
            {
                OnPropertyChanged(property);
            }

            ScheduleWordCount();
        }

        RefreshDerived();
        if (!ReferenceEquals(previous.Text, next.Text))
        {
            ScheduleWordCount();
        }

        OnPropertyChanged(nameof(Document));
        DocumentChanged?.Invoke(this, new DocumentChangedEventArgs(previous, next, cause));
    }

    private void SetBaselineKnown()
    {
        if (_baselineUnknown)
        {
            _baselineUnknown = false;
            OnPropertyChanged(nameof(IsBaselineUnknown));
            OnPropertyChanged(nameof(AutosaveBlock));
        }
    }

    private void RefreshDerived()
    {
        // Text (with its terminators), encoding and BOM, and whether the content is a lossy read-only view: a buffer that
        // was converted from a lossy view writes different bytes than the file holds even when the text is the same
        // (folio-75j: a restored converted buffer must not compare as clean).
        bool dirty = _baselineUnknown
            || !string.Equals(_document.Text, _baseline.Text, StringComparison.Ordinal)
            || !_document.Encoding.Equals(_baseline.Encoding)
            || _document.IsReadOnly != _baseline.IsReadOnly;
        SetProperty(ref _isDirty, dirty, nameof(IsDirty));

        if (SetProperty(ref _readOnlyReason, _document.ReadOnlyReason, nameof(ReadOnlyReason)))
        {
            OnPropertyChanged(nameof(IsReadOnly));
            OnPropertyChanged(nameof(ReadOnlyMessage));
            OnPropertyChanged(nameof(CanSave));
            OnPropertyChanged(nameof(CanSaveAs));
            OnPropertyChanged(nameof(CanChangeLineEndings));
            OnPropertyChanged(nameof(CanReplace));
            OnPropertyChanged(nameof(ReplaceUnavailableReason));
        }

        SetProperty(ref _encodingDisplay, IsText ? _document.Encoding.DisplayName : string.Empty, nameof(EncodingDisplay));
        SetProperty(ref _lineEndingDisplay, IsText ? DescribeLineEndings(_document) : string.Empty, nameof(LineEndingDisplay));
    }

    private void SetBusy(bool busy)
    {
        if (SetProperty(ref _isBusy, busy, nameof(IsBusy)))
        {
            OnPropertyChanged(nameof(CanSave));
            OnPropertyChanged(nameof(CanSaveAs));
            OnPropertyChanged(nameof(CanRevert));
            OnPropertyChanged(nameof(CanChangeLineEndings));
            OnPropertyChanged(nameof(CanChangeEncoding));
            OnPropertyChanged(nameof(CanReopenWithEncoding));
        }
    }

    private string ComputeTitle() =>
        _filePath is null ? $"Untitled-{_untitledNumber}" : Path.GetFileName(_filePath);

    private static TextDocument EmptyUntitled(TextDocument document) =>
        TextDocument.Create(string.Empty, document.Encoding, document.NewLineEnding);

    private static string DescribeLineEndings(TextDocument document) => document.LineEndingStyle switch
    {
        LineEndingStyle.Lf => "LF",
        LineEndingStyle.CrLf => "CRLF",
        LineEndingStyle.Cr => "CR",
        LineEndingStyle.Mixed => "Mixed",
        _ => document.NewLineEnding switch
        {
            LineEnding.CrLf => "CRLF",
            LineEnding.Cr => "CR",
            _ => "LF",
        },
    };

    private static bool IsSaveFailure(Exception ex) =>
        ex is DocumentSaveException or DocumentEncodingException or IOException or UnauthorizedAccessException;

    private Task ReportSaveFailureAsync(Exception ex)
    {
        string detail = ex switch
        {
            DocumentEncodingException enc => $"The text contains a character that {_document.Encoding.DisplayName} cannot store (line {enc.Line}, column {enc.Column}). Nothing was written.",
            DocumentSaveException save => $"{save.Message} ({save.Reason}). Your changes are still in Folio and the file was not replaced.",
            _ => $"{ex.Message} Your changes are still in Folio.",
        };

        return _dialogs.ShowErrorAsync($"Could not save \"{_title}\"", detail);
    }
}
