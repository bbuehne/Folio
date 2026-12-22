using System.Runtime.ExceptionServices;
using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Preview;
using Folio.Core.Search;
using Folio.Core.Watching;
using Folio.Core.Workspace;

namespace Folio.Core.Links;

/// <summary>
/// The link checker and backlinks index of one workspace folder (folio-d64.10, ADR 0845). Lists the folder with
/// <see cref="WorkspaceFileEnumerator"/> (so .gitignore, the skipped folders and folder links are handled as in the tree, Quick Open
/// and Find in Files), reads every Markdown and HTML document within the <see cref="LinkIndexLimits"/> once (shared read, closed before
/// parsing, ADR 0375), and checks each relative link and <c>#fragment</c> against the listed files and the targets' headings and ids.
/// Links are resolved by the preview's own <see cref="LinkResolver"/>: what it would not open locally (http, https, mailto, any other
/// scheme, root-absolute and drive paths) is not checked, and nothing is ever fetched.
/// </summary>
/// <remarks>
/// <para>Incremental: <see cref="OnFolderChange"/> takes the workspace watch's events (ADR 0523). A content change re-reads only that
/// document; anything that can change the file list (a file created, deleted or renamed, any folder event, an ignore file) re-lists the
/// folder, which is cheap, and re-reads only documents that are new, whose size changed, or that a content change named. Changes are
/// coalesced (a quiet period, at most <c>maxRefreshWait</c> after the first). Updates run one at a time on a thread-pool thread and can be
/// cancelled (<see cref="Dispose"/>); each publishes an immutable <see cref="Snapshot"/>.</para>
/// <para><see cref="Changed"/> is raised on a thread-pool thread; view models marshal it. All public members are thread-safe.</para>
/// </remarks>
public sealed class LinkIndex : IDisposable
{
    private const string IdPrefix = "user-content-";
    private static readonly TimeSpan DefaultRefreshDelay = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan DefaultMaxRefreshWait = TimeSpan.FromSeconds(3);

    private readonly object _gate = new();
    private readonly IWorkspaceFileSystem _fileSystem;
    private readonly WorkspaceFileEnumerator _enumerator;
    private readonly WorkspaceEnumerationOptions _options;
    private readonly TimeSpan _refreshDelay;
    private readonly TimeSpan _maxRefreshWait;
    private readonly Timer _timer;
    private readonly CancellationTokenSource _cts = new();

    // Staged by OnFolderChange until the quiet period ends; then moved to the pending work of the next update.
    private readonly HashSet<string> _stagedDirty = new(PathPolicy.Comparer);
    private bool _stagedRescan;
    private readonly HashSet<string> _pendingDirty = new(PathPolicy.Comparer);
    private bool _pendingRescan;

    private DateTime _firstStagedUtc;
    private bool _refreshPending;
    private bool _running;
    private bool _started;
    private bool _disposed;
    private bool _complete;
    private string? _error;
    private LinkIndexSnapshot _snapshot = LinkIndexSnapshot.Empty;
    private TaskCompletionSource _idle = Completed();
    private int _lastUpdateDocumentsRead;
    private int _totalDocumentsRead;

    // Owned by the update worker (updates never overlap).
    private Dictionary<string, string> _files = new(PathPolicy.Comparer);
    private Dictionary<string, DocumentState> _documents = new(PathPolicy.Comparer);
    private bool _filesCapped;
    private int _documentsOverCap;
    private bool _listed;

    /// <param name="root">The workspace folder.</param>
    /// <param name="fileSystem">Null for the real file system (tests pass one that counts reads).</param>
    /// <param name="options">Null for the tree's defaults (ignore files honoured, node_modules/.git/bin/obj skipped).</param>
    /// <param name="limits">Null for the defaults (<see cref="LinkIndexLimits"/>).</param>
    /// <param name="refreshDelay">Quiet period after a change before the update; default 400 ms.</param>
    /// <param name="maxRefreshWait">An update starts at the latest this long after the first change of a burst; default 3 s.</param>
    public LinkIndex(
        string root,
        IWorkspaceFileSystem? fileSystem = null,
        WorkspaceEnumerationOptions? options = null,
        LinkIndexLimits? limits = null,
        TimeSpan? refreshDelay = null,
        TimeSpan? maxRefreshWait = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        _fileSystem = fileSystem ?? PhysicalWorkspaceFileSystem.Instance;
        _enumerator = new WorkspaceFileEnumerator(_fileSystem);
        _options = options ?? new WorkspaceEnumerationOptions();
        Limits = limits ?? new LinkIndexLimits();
        _refreshDelay = refreshDelay ?? DefaultRefreshDelay;
        _maxRefreshWait = maxRefreshWait ?? DefaultMaxRefreshWait;
        _timer = new Timer(_ => OnTimer(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Raised (on a thread-pool thread) when <see cref="Snapshot"/>, <see cref="IsBuilding"/> or <see cref="Error"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The workspace folder (absolute, no trailing separator).</summary>
    public string Root { get; }

    /// <summary>The bounds this index keeps to.</summary>
    public LinkIndexLimits Limits { get; }

    /// <summary>The latest complete result.</summary>
    public LinkIndexSnapshot Snapshot
    {
        get
        {
            lock (_gate)
            {
                return _snapshot;
            }
        }
    }

    /// <summary>True while an update runs or is scheduled.</summary>
    public bool IsBuilding
    {
        get
        {
            lock (_gate)
            {
                return _running || _refreshPending;
            }
        }
    }

    /// <summary>True once the first update has finished.</summary>
    public bool IsComplete
    {
        get
        {
            lock (_gate)
            {
                return _complete;
            }
        }
    }

    /// <summary>Why the last update failed (the folder cannot be listed, or an unexpected error), or null.</summary>
    public string? Error
    {
        get
        {
            lock (_gate)
            {
                return _error;
            }
        }
    }

    /// <summary>Documents read (parsed) by the last update: the measure that only changed files are re-read (tests).</summary>
    public int LastUpdateDocumentsRead => Volatile.Read(ref _lastUpdateDocumentsRead);

    /// <summary>Documents read since the index started.</summary>
    public int TotalDocumentsRead => Volatile.Read(ref _totalDocumentsRead);

    /// <summary>True for the documents whose links are checked: Markdown (<c>.md</c>, <c>.markdown</c>, <c>.mdx</c>) and HTML (<c>.html</c>, <c>.htm</c>).</summary>
    public static bool IsDocument(string path) => IsMarkdown(path) || IsHtml(path);

    /// <summary>Starts the first build, if none was started. Returns at once.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _started)
            {
                return;
            }

            _started = true;
            _pendingRescan = true;
            StartRunLocked();
        }
    }

    /// <summary>
    /// A change under the workspace folder (the workspace watch, ADR 0523). Content changes of documents are re-read; anything that can
    /// change the list re-lists the folder. Children-only events of expanded skipped folders (folio-y2u.10) are ignored: the index leaves
    /// those folders out, as Quick Open does. Does nothing before <see cref="Start"/>.
    /// </summary>
    public void OnFolderChange(FolderEntryChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (change.ChildrenOnly)
        {
            return;
        }

        lock (_gate)
        {
            if (_disposed || !_started)
            {
                return;
            }

            bool ignoreFile = IsIgnoreFile(change.Path) || (change.OldPath is { } old && IsIgnoreFile(old));
            bool listChanges = ignoreFile || change.IsDirectory || change.Kind != FolderEntryChangeKind.Changed;
            bool document = !change.IsDirectory && IsDocument(change.Path);
            if (!listChanges && !document)
            {
                return; // an image or other file was rewritten: whether it exists did not change
            }

            _stagedRescan |= listChanges;
            if (document)
            {
                _stagedDirty.Add(change.Path);
            }

            DateTime now = DateTime.UtcNow;
            if (!_refreshPending)
            {
                _refreshPending = true;
                _firstStagedUtc = now;
                SetBusyLocked();
            }

            TimeSpan wait = _firstStagedUtc + _maxRefreshWait - now;
            if (wait > _refreshDelay)
            {
                wait = _refreshDelay;
            }

            _timer.Change(wait < TimeSpan.Zero ? TimeSpan.Zero : wait, Timeout.InfiniteTimeSpan);
        }

        RaiseChanged();
    }

    /// <summary>Completes when no update runs and none is scheduled (tests and automation wait on it).</summary>
    public Task WhenIdleAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return _idle.Task.WaitAsync(cancellationToken);
        }
    }

    /// <summary>Cancels a running update and stops scheduling new ones.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _refreshPending = false;
            _idle.TrySetResult();
        }

        _timer.Dispose();
        _cts.Cancel();
    }

    private void OnTimer()
    {
        lock (_gate)
        {
            if (_disposed || !_refreshPending)
            {
                return;
            }

            _refreshPending = false;
            _pendingRescan |= _stagedRescan;
            _pendingDirty.UnionWith(_stagedDirty);
            _stagedRescan = false;
            _stagedDirty.Clear();
            StartRunLocked();
        }
    }

    private void StartRunLocked()
    {
        SetBusyLocked();
        if (_running)
        {
            return; // the running update takes the new work when it finishes
        }

        _running = true;
        _ = Task.Run(RunLoop);
    }

    private void RunLoop()
    {
        CancellationToken ct = _cts.Token;
        ExceptionDispatchInfo? subscriber = null;
        while (true)
        {
            bool rescan;
            string[] dirty;
            lock (_gate)
            {
                if (_disposed)
                {
                    _running = false;
                    return;
                }

                if (!_pendingRescan && _pendingDirty.Count == 0)
                {
                    _running = false;
                    break;
                }

                rescan = _pendingRescan || !_listed;
                dirty = [.. _pendingDirty];
                _pendingRescan = false;
                _pendingDirty.Clear();
            }

            Raise();
            string? error = null;
            LinkIndexSnapshot snapshot;
            int read = 0;
            try
            {
                read = Update(rescan, dirty, ct);
                snapshot = BuildSnapshot(ct);
            }
            catch (OperationCanceledException)
            {
                lock (_gate)
                {
                    _running = false;
                    _idle.TrySetResult();
                }

                return;
            }
            catch (Exception ex)
            {
                // The folder cannot be listed, or anything else: an update that ends without saying so would show as running for ever.
                error = ex.Message;
                _files = new Dictionary<string, string>(PathPolicy.Comparer);
                _documents = new Dictionary<string, DocumentState>(PathPolicy.Comparer);
                _listed = false;
                snapshot = LinkIndexSnapshot.Empty;
            }

            Volatile.Write(ref _lastUpdateDocumentsRead, read);
            Interlocked.Add(ref _totalDocumentsRead, read);
            lock (_gate)
            {
                if (_disposed)
                {
                    _running = false;
                    return;
                }

                _snapshot = snapshot;
                _error = error;
                _complete = true;
            }
        }

        // Subscribers hear of the new snapshot before WhenIdleAsync completes, so a test or automation that waited sees it applied.
        Raise();
        lock (_gate)
        {
            if (!_running && !_refreshPending)
            {
                _idle.TrySetResult();
            }
        }

        subscriber?.Throw();

        // A subscriber that fails must not end the update half way: its exception is thrown when the update is done.
        void Raise()
        {
            try
            {
                RaiseChanged();
            }
            catch (Exception ex)
            {
                subscriber ??= ExceptionDispatchInfo.Capture(ex);
            }
        }
    }

    /// <summary>Brings the file list and the documents up to date. Returns how many documents were read.</summary>
    private int Update(bool rescan, string[] dirty, CancellationToken ct)
    {
        var dirtySet = new HashSet<string>(dirty, PathPolicy.Comparer);
        int read = 0;
        if (rescan)
        {
            var files = new Dictionary<string, string>(PathPolicy.Comparer);
            var listed = new List<WorkspaceFile>();
            bool capped = false;
            int overCap = 0;
            foreach (WorkspaceFile file in _enumerator.Enumerate(Root, _options, null, ct))
            {
                if (files.Count >= Limits.MaxFiles)
                {
                    capped = true;
                    break;
                }

                files[file.FullPath] = file.FullPath;
                if (IsDocument(file.FullPath))
                {
                    if (listed.Count < Limits.MaxDocuments)
                    {
                        listed.Add(file);
                    }
                    else
                    {
                        overCap++;
                    }
                }
            }

            var documents = new Dictionary<string, DocumentState>(PathPolicy.Comparer);
            foreach (WorkspaceFile file in listed)
            {
                ct.ThrowIfCancellationRequested();
                if (_documents.TryGetValue(file.FullPath, out DocumentState? known) && known.Length == file.Length && !dirtySet.Contains(file.FullPath))
                {
                    documents[file.FullPath] = known with { RelativePath = file.RelativePath };
                    continue;
                }

                documents[file.FullPath] = Read(file.FullPath, file.RelativePath, file.Length, ct);
                read++;
            }

            _files = files;
            _documents = documents;
            _filesCapped = capped;
            _documentsOverCap = overCap;
            _listed = true;
            return read;
        }

        foreach (string path in dirtySet)
        {
            ct.ThrowIfCancellationRequested();
            if (_documents.TryGetValue(path, out DocumentState? known))
            {
                _documents[path] = Read(known.FullPath, known.RelativePath, UnknownLength, ct); // its length may have changed too
                read++;
            }
        }

        return read;
    }

    /// <summary>For a document that changed since it was listed: it is read (up to the limit) to know whether it is too large.</summary>
    private const long UnknownLength = -1;

    /// <summary>Reads and scans one document. Whatever goes wrong with it is its own problem: it counts as unreadable, the others go on.</summary>
    private DocumentState Read(string fullPath, string relativePath, long listedLength, CancellationToken ct)
    {
        try
        {
            return ReadAndScan(fullPath, relativePath, listedLength, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new DocumentState(fullPath, relativePath, listedLength, IsMarkdown(fullPath), DocumentStatus.Unreadable, null);
        }
    }

    private DocumentState ReadAndScan(string fullPath, string relativePath, long listedLength, CancellationToken ct)
    {
        bool markdown = IsMarkdown(fullPath);
        if (listedLength > Limits.MaxDocumentBytes)
        {
            return new DocumentState(fullPath, relativePath, listedLength, markdown, DocumentStatus.TooLarge, null);
        }

        byte[] bytes = _fileSystem.ReadFile(fullPath, Limits.MaxDocumentBytes + 1);
        if (bytes.LongLength > Limits.MaxDocumentBytes)
        {
            return new DocumentState(fullPath, relativePath, bytes.LongLength, markdown, DocumentStatus.TooLarge, null);
        }

        if (FindInFilesEngine.LooksBinary(bytes) || !DocumentCodec.TryDecodeText(bytes, out string text, out _))
        {
            return new DocumentState(fullPath, relativePath, bytes.LongLength, markdown, DocumentStatus.Unreadable, null);
        }

        ScannedLinks links = markdown
            ? MarkdownLinkScanner.Scan(text, Limits.MaxLinksPerDocument, ct)
            : HtmlLinkScanner.Scan(text, Limits.MaxLinksPerDocument, ct);
        return new DocumentState(fullPath, relativePath, bytes.LongLength, markdown, DocumentStatus.Read, links);
    }

    private LinkIndexSnapshot BuildSnapshot(CancellationToken ct)
    {
        var problems = new List<LinkProblem>();
        int notKept = 0;
        var backlinks = new Dictionary<string, List<Backlink>>(PathPolicy.Comparer);
        var exists = new Dictionary<string, bool>(PathPolicy.Comparer);
        int read = 0, tooLarge = 0, unreadable = 0, truncated = 0, checkedLinks = 0;

        foreach (DocumentState document in _documents.Values.OrderBy(d => d.RelativePath, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.RelativePath, StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            switch (document.Status)
            {
                case DocumentStatus.TooLarge:
                    tooLarge++;
                    continue;
                case DocumentStatus.Unreadable:
                    unreadable++;
                    continue;
            }

            read++;
            ScannedLinks links = document.Links!;
            bool incomplete = links.LinksTruncated;
            foreach (LinkReference link in links.Links)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    Check(document, link);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    incomplete = true; // a target nothing can be made of: the document counts as not fully checked, the others go on
                }
            }

            truncated += incomplete ? 1 : 0;
        }

        var frozen = new Dictionary<string, IReadOnlyList<Backlink>>(backlinks.Count, PathPolicy.Comparer);
        foreach ((string target, List<Backlink> list) in backlinks)
        {
            frozen[target] = list;
        }

        return new LinkIndexSnapshot(problems, notKept, frozen, read, tooLarge, _documentsOverCap, unreadable, truncated, _filesCapped, checkedLinks);

        void Report(DocumentState source, LinkReference link, LinkProblemKind kind, string message)
        {
            if (problems.Count >= Limits.MaxProblems)
            {
                notKept++;
                return;
            }

            problems.Add(new LinkProblem(source.FullPath, source.RelativePath, link.Line, link.Column, link.Target, kind, message, link.Context));
        }

        void Check(DocumentState source, LinkReference link)
        {
            string target = link.Target.Trim();
            if (target.StartsWith('#'))
            {
                string? fragment = Decode(target[1..]);
                if (string.IsNullOrEmpty(fragment))
                {
                    return; // "#" alone is the top of the page
                }

                checkedLinks++;
                if (!HasAnchor(source, fragment))
                {
                    Report(source, link, LinkProblemKind.MissingAnchor, $"No heading or id \"{fragment}\" in this file.");
                }

                return;
            }

            if (source.Links!.HasBaseElement)
            {
                return; // <base href> changes where relative links point
            }

            LinkTarget resolved = LinkResolver.Resolve(target, source.FullPath);
            if (resolved.Kind != LinkTargetKind.LocalFile || resolved.Path is not { } path)
            {
                // http, https, mailto and other schemes are never checked or fetched. A path form the preview refuses is listed as a
                // note, since clicking it does nothing (folio-d64.10.1); it is not looked up on disk.
                switch (resolved.Refusal)
                {
                    case LinkRefusal.RootAbsolute:
                        Report(source, link, LinkProblemKind.RootAbsoluteLink, $"Folio does not open root-absolute links ({Shown(target)}). Use a path relative to this file.");
                        break;
                    case LinkRefusal.DrivePath:
                        Report(source, link, LinkProblemKind.DrivePathLink, $"Folio does not open links to drive paths ({Shown(target)}). Use a path relative to this file.");
                        break;
                    case LinkRefusal.Network:
                        Report(source, link, LinkProblemKind.NetworkLink, $"Folio does not open network (UNC) links ({Shown(target)}).");
                        break;
                }

                return;
            }

            checkedLinks++;
            path = Path.TrimEndingDirectorySeparator(path);
            bool listed = _files.TryGetValue(path, out string? actual);
            if (!listed && !Exists(path))
            {
                bool image = link.Kind == LinkReferenceKind.Image;
                Report(source, link, image ? LinkProblemKind.MissingImage : LinkProblemKind.MissingFile,
                    image ? $"Image not found: {Shown(target)}" : $"File not found: {Shown(target)}");
                return;
            }

            string targetPath = actual ?? path;
            if (listed && !string.Equals(path, actual, StringComparison.Ordinal) && CaseDiffersUnderRoot(path, actual!))
            {
                string onDisk = actual![(Root.Length + 1)..].Replace('\\', '/');
                Report(source, link, LinkProblemKind.CaseMismatch,
                    $"Letter case differs from the file on disk ({onDisk}): the link works on Windows but would break on a case-sensitive file system.");
            }

            if (!PathPolicy.Comparer.Equals(targetPath, source.FullPath))
            {
                if (!backlinks.TryGetValue(targetPath, out List<Backlink>? list))
                {
                    list = [];
                    backlinks[targetPath] = list;
                }

                list.Add(new Backlink(source.FullPath, source.RelativePath, link.Line, link.Column, link.Target, resolved.Fragment, link.Context));
            }

            if (resolved.Fragment is { Length: > 0 } wanted && _documents.TryGetValue(targetPath, out DocumentState? targetDocument)
                && targetDocument.Status == DocumentStatus.Read && !HasAnchor(targetDocument, wanted))
            {
                Report(source, link, LinkProblemKind.MissingAnchor, $"No heading or id \"{wanted}\" in {targetDocument.RelativePath}.");
            }
        }

        bool Exists(string path)
        {
            if (!exists.TryGetValue(path, out bool found))
            {
                found = _fileSystem.FileExists(path) || _fileSystem.DirectoryExists(path);
                exists[path] = found;
            }

            return found;
        }
    }

    private bool CaseDiffersUnderRoot(string a, string b) =>
        a.Length > Root.Length && b.Length > Root.Length
        && a.StartsWith(Root, StringComparison.OrdinalIgnoreCase) && b.StartsWith(Root, StringComparison.Ordinal)
        && !string.Equals(a[Root.Length..], b[Root.Length..], StringComparison.Ordinal);

    /// <summary>
    /// Whether <paramref name="fragment"/> names a target in the document. Markdown: the preview's rule (ADR 0284,
    /// <c>outline/fragment.ts</c>): a heading slug exactly, the same with the preview's <c>user-content-</c> id prefix, or a slug
    /// ignoring case; or an id or anchor name written in raw HTML. HTML: an <c>id</c> or <c>&lt;a name&gt;</c> exactly, or <c>top</c>.
    /// </summary>
    internal static bool HasAnchor(ScannedLinks links, bool markdown, string fragment)
    {
        string wanted = fragment.Trim();
        if (wanted.Length == 0)
        {
            return true;
        }

        if (!markdown)
        {
            return links.ExplicitIds.Contains(wanted) || string.Equals(wanted, "top", StringComparison.OrdinalIgnoreCase);
        }

        string[] candidates = wanted.StartsWith(IdPrefix, StringComparison.Ordinal) ? [wanted, wanted[IdPrefix.Length..]] : [wanted];
        foreach (string candidate in candidates)
        {
            if (links.ExplicitIds.Contains(candidate) || links.HasSlug(candidate, ignoreCase: false))
            {
                return true;
            }
        }

        return candidates.Any(candidate => links.HasSlug(candidate, ignoreCase: true));
    }

    private static bool HasAnchor(DocumentState document, string fragment) => HasAnchor(document.Links!, document.IsMarkdown, fragment);

    private static string? Decode(string value)
    {
        try
        {
            return Uri.UnescapeDataString(value);
        }
        catch (UriFormatException)
        {
            return null;
        }
    }

    private static string Shown(string target) => target.Length <= 200 ? target : string.Concat(target.AsSpan(0, 199), "\u2026");

    private static bool IsMarkdown(string path) =>
        Path.GetExtension(path) is { } ext
        && (ext.Equals(".md", StringComparison.OrdinalIgnoreCase) || ext.Equals(".markdown", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".mdx", StringComparison.OrdinalIgnoreCase));

    private static bool IsHtml(string path) =>
        Path.GetExtension(path) is { } ext
        && (ext.Equals(".html", StringComparison.OrdinalIgnoreCase) || ext.Equals(".htm", StringComparison.OrdinalIgnoreCase));

    private static bool IsIgnoreFile(string path) =>
        string.Equals(Path.GetFileName(path), ".gitignore", PathIdentity.Comparison)
        || path.EndsWith(Path.Combine(".git", "info", "exclude"), PathIdentity.Comparison);

    private void SetBusyLocked()
    {
        if (_idle.Task.IsCompleted && !_disposed)
        {
            _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    private void RaiseChanged()
    {
        try
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (ObjectDisposedException)
        {
            // A subscriber that went away between the event and the handler: nothing to tell it.
        }
    }

    private static TaskCompletionSource Completed()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        done.SetResult();
        return done;
    }

    private enum DocumentStatus
    {
        Read,
        TooLarge,
        Unreadable,
    }

    private sealed record DocumentState(string FullPath, string RelativePath, long Length, bool IsMarkdown, DocumentStatus Status, ScannedLinks? Links);
}
