using System.ComponentModel;
using Folio.Core.Settings;
using Folio.Core.Watching;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.ViewModels.Issues;

/// <summary>
/// Finds the issues each window's shown Markdown document names and keeps them current (ADR 0880): when another tab is shown, the text
/// changes or the list does. Requests are joined and there is one read at a time in all of Folio, on the thread pool. UI thread only.
/// </summary>
internal sealed class IssueMarksService : IDisposable
{
    /// <summary>How long requests are joined; also the shortest time between two reads for one document.</summary>
    internal static readonly TimeSpan Quiet = TimeSpan.FromSeconds(1);

    private readonly Func<IssueIdSource, IIssueSource?> _sources;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly Func<string, IDisposable?> _watchChildren;
    private readonly ILogger _log;
    private readonly Dictionary<WindowViewModel, Target?> _windows = [];
    private readonly Dictionary<string, IDisposable?> _watches = new(PathPolicy.Comparer);
    private readonly ITimer _timer;
    private TaskCompletionSource? _idle;
    private IIssueSource? _source;
    private IssueIdSource _choice;
    private bool _isReading;
    private bool _disposed;

    public IssueMarksService(
        Func<IssueIdSource, IIssueSource?> sources, IUiDispatcher dispatcher, TimeProvider time, Func<string, IDisposable?> watchChildren, ILogger? log = null)
    {
        _sources = sources ?? throw new ArgumentNullException(nameof(sources));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _watchChildren = watchChildren ?? throw new ArgumentNullException(nameof(watchChildren));
        _log = log ?? NullLogger.Instance;
        _timer = time.CreateTimer(_ => _dispatcher.Post(Run), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>The setting <c>issues.source</c>. Off reads nothing and shows nothing.</summary>
    public IssueIdSource Source
    {
        get => _choice;
        set
        {
            if (_choice == value || _disposed)
            {
                return;
            }

            _choice = value;
            Connect(null);
            Connect(_sources(value));
            foreach (WindowViewModel window in _windows.Keys.ToArray())
            {
                foreach (DocumentTabViewModel tab in window.Tabs)
                {
                    tab.Issues = DocumentIssues.None; // the other source's, also in the tabs that are not shown
                }

                ShowTab(window);
            }
        }
    }

    /// <summary>The folders watched now (for tests).</summary>
    internal IReadOnlyCollection<string> WatchedFolders => _watches.Keys;

    /// <summary>A read has begun and its answer has not been applied yet (for tests).</summary>
    internal bool IsReading => _isReading;

    /// <summary>Follows a window's shown tab.</summary>
    public void Follow(WindowViewModel window)
    {
        if (!_disposed && _windows.TryAdd(window, null))
        {
            window.PropertyChanged += OnWindowPropertyChanged;
            ShowTab(window);
        }
    }

    /// <summary>The window closed.</summary>
    public void Unfollow(WindowViewModel window)
    {
        if (_windows.Remove(window, out Target? target))
        {
            window.PropertyChanged -= OnWindowPropertyChanged;
            target?.Detach();
            SyncWatches();
            Arm();
        }
    }

    /// <summary>A change the monitor reported directly in a watched folder.</summary>
    public void OnFolderChange(FolderEntryChange change)
    {
        if (change.ChildrenOnly && _watches.ContainsKey(change.Root))
        {
            foreach (Target target in Targets().Where(t => PathPolicy.Comparer.Equals(t.Folder, change.Root)).ToArray())
            {
                Request(target, Quiet);
            }
        }
    }

    /// <summary>Completes when nothing is being read or waiting to be (for tests).</summary>
    internal Task WhenIdleAsync(CancellationToken cancellationToken = default) =>
        _disposed || (!_isReading && !Targets().Any(t => t.Due is not null))
            ? Task.CompletedTask
            : (_idle ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task.WaitAsync(cancellationToken);

    /// <inheritdoc />
    public void Dispose()
    {
        if (!_disposed)
        {
            foreach (WindowViewModel window in _windows.Keys.ToArray())
            {
                Unfollow(window);
            }

            Connect(null);
            _disposed = true;
            _timer.Dispose();
            _idle?.TrySetResult();
        }
    }

    private void Connect(IIssueSource? source)
    {
        if (_source is not null)
        {
            _source.Changed -= OnSourceChanged;
        }

        _source = source;
        if (source is not null)
        {
            source.Changed += OnSourceChanged;
        }
    }

    // On any thread.
    private void OnSourceChanged() => _dispatcher.Post(ReadAgain);

    /// <summary>Reads what is shown again.</summary>
    public void ReadAgain()
    {
        foreach (Target target in Targets().ToArray())
        {
            Request(target, TimeSpan.Zero);
        }
    }

    private IEnumerable<Target> Targets() => _windows.Values.OfType<Target>();

    private void OnWindowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is WindowViewModel window && e.PropertyName == nameof(WindowViewModel.ActiveTab))
        {
            ShowTab(window);
        }
    }

    private void ShowTab(WindowViewModel window)
    {
        _windows[window]?.Detach();
        Target? target = _source is not null && window.ActiveTab is { } tab ? new Target(tab, this) : null;
        _windows[window] = target;
        if (target is not null)
        {
            Request(target, TimeSpan.Zero);
        }

        SyncWatches();
        Arm();
    }

    private void Request(Target target, TimeSpan delay)
    {
        if (target.IsDetached || target.Due is not null || _disposed)
        {
            return; // joined, and not put off again: a file written all the time would never be read
        }

        if (target.Tab is not { FilePath: not null, Format.Kind: FormatKind.Markdown or FormatKind.Notebook })
        {
            target.Tab.Issues = DocumentIssues.None;
            return;
        }

        target.Due = _time.GetUtcNow() + delay;
        Arm();
    }

    private void Arm()
    {
        if (_disposed || _isReading)
        {
            return;
        }

        if (Next() is { Due: { } due })
        {
            TimeSpan wait = due - _time.GetUtcNow();
            _timer.Change(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
        else if (_idle is { } idle)
        {
            _idle = null;
            idle.TrySetResult();
        }
    }

    private Target? Next() => Targets().Where(t => t.Due is not null).MinBy(t => t.Due);

    private void Run()
    {
        if (_disposed || _isReading)
        {
            return;
        }

        if (Next() is not { Due: { } due } target || due > _time.GetUtcNow() || _source is not { } source || target.Tab.FilePath is not { } path)
        {
            Arm();
            return;
        }

        _isReading = true;
        target.Due = null;
        _ = ReadAsync(target, source, path, target.Tab.Document.Text);
    }

    private async Task ReadAsync(Target target, IIssueSource source, string path, string text)
    {
        var answer = new IssueAnswer(null, DocumentIssues.None);
        try
        {
            answer = await Task.Run(() => source.Read(path, text)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "The issues of a document could not be read."); // a bug; the document then stays plain
        }

        _dispatcher.Post(() =>
        {
            _isReading = false;
            if (_disposed)
            {
                return;
            }

            if (!target.IsDetached && string.Equals(path, target.Tab.FilePath, StringComparison.Ordinal))
            {
                target.Folder = answer.Folder is { } folder ? PathPolicy.Normalize(folder) : null;
                if (answer.Issues is { } issues)
                {
                    target.Tab.Issues = issues;
                }

                SyncWatches();
            }

            Arm();
        });
    }

    private void SyncWatches()
    {
        var wanted = new HashSet<string>(Targets().Select(t => t.Folder).OfType<string>(), PathPolicy.Comparer);
        foreach (string folder in _watches.Keys.Where(f => !wanted.Contains(f)).ToArray())
        {
            _watches.Remove(folder, out IDisposable? watch);
            watch?.Dispose();
        }

        foreach (string folder in wanted.Where(f => !_watches.ContainsKey(f)).ToArray())
        {
            _watches.Add(folder, _watchChildren(folder));
        }
    }

    /// <summary>The shown tab of one window.</summary>
    private sealed class Target
    {
        private readonly IssueMarksService _owner;

        public Target(DocumentTabViewModel tab, IssueMarksService owner)
        {
            Tab = tab;
            _owner = owner;
            tab.DocumentChanged += OnDocumentChanged;
            tab.PropertyChanged += OnPropertyChanged;
        }

        public DocumentTabViewModel Tab { get; }

        /// <summary>When it is to be read, or null.</summary>
        public DateTimeOffset? Due { get; set; }

        /// <summary>The folder its list is in, normalized.</summary>
        public string? Folder { get; set; }

        public bool IsDetached { get; private set; }

        public void Detach()
        {
            IsDetached = true;
            Due = null;
            Tab.DocumentChanged -= OnDocumentChanged;
            Tab.PropertyChanged -= OnPropertyChanged;
        }

        private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e) => _owner.Request(this, Quiet);

        private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DocumentTabViewModel.FilePath))
            {
                Due = null;
                _owner.Request(this, TimeSpan.Zero);
            }
        }
    }
}
