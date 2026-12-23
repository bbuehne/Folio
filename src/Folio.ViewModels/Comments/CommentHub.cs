using Folio.Core.Comments;
using Folio.Core.Watching;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.ViewModels.Comments;

/// <summary>Stored comments may have changed.</summary>
/// <param name="fileName">The name of the changed file in the comments folder (<see cref="CommentStore.FileNameFor"/>); null for all.</param>
internal sealed class CommentsChangedEventArgs(string? fileName) : EventArgs
{
    /// <summary>The name of the changed file in the comments folder; null for all.</summary>
    public string? FileName { get; } = fileName;
}

/// <summary>
/// The app's one connection to the review comments (ADR 0869, third addendum): the store, the patterns of files that take none, and the
/// watch on the comments folder, which another process (<c>folio mcp</c>) writes too. Each tab's <see cref="CommentsPanelViewModel"/>
/// reads and writes through it. UI thread only; the store does its file work elsewhere.
/// </summary>
public sealed class CommentHub : IDisposable
{
    private readonly Func<IReadOnlyList<string>> _excludedPatterns;
    private readonly string _root;
    private IDisposable? _watch;

    internal CommentHub(CommentStore store, IUiDispatcher dispatcher, TimeProvider time, Func<IReadOnlyList<string>> excludedPatterns, ILogger? log = null)
    {
        Store = store ?? throw new ArgumentNullException(nameof(store));
        Dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        Time = time ?? throw new ArgumentNullException(nameof(time));
        _excludedPatterns = excludedPatterns ?? throw new ArgumentNullException(nameof(excludedPatterns));
        Log = log ?? NullLogger.Instance;
        _root = PathPolicy.Normalize(store.RootDirectory);
    }

    /// <summary>The stored comments.</summary>
    public CommentStore Store { get; }

    /// <summary>The user's patterns of files that take no comments (<c>history.exclude</c>), besides the built-in list.</summary>
    public IReadOnlyList<string> ExcludedPatterns => _excludedPatterns();

    internal IUiDispatcher Dispatcher { get; }

    internal TimeProvider Time { get; }

    internal ILogger Log { get; }

    /// <summary>Raised when stored comments may have changed. A listener compares the revision before it does anything.</summary>
    internal event EventHandler<CommentsChangedEventArgs>? Changed;

    /// <summary>Follows the comments folder. The folder need not exist: the first comment, whoever writes it, makes it.</summary>
    /// <param name="watchChildren">Watches one folder's direct children; null when there is no change monitor.</param>
    internal void Watch(Func<string, IDisposable?> watchChildren) => _watch ??= watchChildren(_root);

    /// <summary>A change the monitor reported below a folder it watches the children of. False when that is another folder.</summary>
    internal bool OnFolderChange(FolderEntryChange change)
    {
        if (!change.ChildrenOnly || !PathPolicy.Comparer.Equals(change.Root, _root))
        {
            return false;
        }

        // The file is replaced by a rename from a temporary name, so either name may be the document's.
        Raise(Path.GetFileName(change.Path));
        if (change.OldPath is { } old)
        {
            Raise(Path.GetFileName(old));
        }

        return true;
    }

    /// <summary>Settings, Delete all comments: every comment of every file. Open documents lose theirs at once.</summary>
    public async Task<CommentDeleteAllResult> DeleteAllAsync()
    {
        CommentDeleteAllResult result = await Store.DeleteAllAsync().ConfigureAwait(true);
        Raise(null);
        return result;
    }

    private void Raise(string? fileName) => Changed?.Invoke(this, new CommentsChangedEventArgs(fileName));

    /// <inheritdoc />
    public void Dispose()
    {
        _watch?.Dispose();
        _watch = null;
    }
}
