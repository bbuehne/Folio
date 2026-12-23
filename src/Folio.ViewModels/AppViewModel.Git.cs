using Folio.Core.Git;
using Folio.ViewModels.Git;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels;

/// <summary>The app's Git status (ADR 0873).</summary>
public sealed partial class AppViewModel
{
    private GitStatusService? _git;

    /// <summary>The Git status once attached, or null.</summary>
    internal GitStatusService? Git => _git;

    /// <summary>
    /// Connects the Git status: from now on every window's shown tab and folder tree say how files stand against Git, and changes since the
    /// last commit can be shown. Call once at startup, after <see cref="AttachSettings"/> and
    /// <see cref="AttachChangeMonitor(Folio.Core.Watching.IFileChangeSource, ILogger?, TimeProvider?)"/>, and before a session is restored.
    /// </summary>
    public void AttachGit(GitReaderOptions? options = null, ILogger? log = null, TimeProvider? time = null) =>
        AttachGit(new GitSource(options), log, time);

    /// <summary>As above with a chosen source, and for tests a UI thread of their own.</summary>
    internal void AttachGit(IGitSource source, ILogger? log = null, TimeProvider? time = null, IUiDispatcher? dispatcher = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_git is not null)
        {
            throw new InvalidOperationException("The Git status is already attached.");
        }

        _git = new GitStatusService(source, dispatcher ?? _dispatcher, time ?? TimeProvider.System, WatchFolderChildren, WhenFolderChildrenListed, log)
        {
            IsEnabled = CurrentSettings.Git.Status,
        };
        foreach (WindowViewModel window in _windows)
        {
            foreach (DocumentTabViewModel tab in window.Tabs)
            {
                tab.Git = _git;
            }

            _git.Follow(window);
        }
    }

    /// <summary>Completes when no Git status is being read or waiting to be (automation waits for it before a capture).</summary>
    public Task WhenGitStatusIdleAsync(CancellationToken cancellationToken = default) => _git?.WhenIdleAsync(cancellationToken) ?? Task.CompletedTask;
}
