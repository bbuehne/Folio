using Folio.Core.Comments;
using Folio.ViewModels.Comments;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels;

/// <summary>The app's review comments (ADR 0869, third addendum).</summary>
public sealed partial class AppViewModel
{
    private CommentHub? _comments;

    /// <summary>The review comments once attached, or null.</summary>
    internal CommentHub? Comments => _comments;

    /// <summary>
    /// Connects the review comments: from now on every tab shows those of its file and follows what another process writes to
    /// <paramref name="store"/>. Call once at startup, after <see cref="AttachSettings"/> (the names that take no comments come from
    /// there) and <see cref="AttachChangeMonitor(Folio.Core.Watching.IFileChangeSource, ILogger?, TimeProvider?)"/>, and before a session is restored.
    /// </summary>
    public void AttachComments(CommentStore store, ILogger? log = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_comments is not null)
        {
            throw new InvalidOperationException("Comments are already attached.");
        }

        _comments = new CommentHub(store, _dispatcher, time ?? TimeProvider.System, () => CurrentSettings.History.Exclude, log);
        _comments.Watch(WatchFolderChildren, WhenFolderChildrenListed);
        foreach (DocumentTabViewModel tab in _windows.SelectMany(w => w.Tabs))
        {
            tab.CommentHub = _comments;
        }
    }
}
