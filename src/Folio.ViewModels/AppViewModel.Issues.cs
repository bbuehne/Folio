using Folio.Core.Settings;
using Folio.ViewModels.Issues;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels;

/// <summary>Issue ids in documents (ADR 0880).</summary>
public sealed partial class AppViewModel
{
    private IssueMarksService? _issues;

    /// <summary>The issues of the shown documents once attached, or null.</summary>
    internal IssueMarksService? Issues => _issues;

    /// <summary>
    /// Connects the issue ids: from now on every window's shown document marks the ids its issue list knows, when the setting
    /// <c>issues.source</c> names a list. Call once at startup, after <see cref="AttachSettings"/> and
    /// <see cref="AttachChangeMonitor(Folio.Core.Watching.IFileChangeSource, ILogger?, TimeProvider?)"/>, and before a session is restored.
    /// </summary>
    public void AttachIssues(ILogger? log = null)
    {
        var file = new RepositoryIssueSource();
        AttachIssues(choice => choice == IssueIdSource.RepositoryFile ? file : null, log);
    }

    /// <summary>As above with chosen sources, and for tests a clock and a UI thread of their own.</summary>
    internal void AttachIssues(Func<IssueIdSource, IIssueSource?> sources, ILogger? log = null, TimeProvider? time = null, IUiDispatcher? dispatcher = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_issues is not null)
        {
            throw new InvalidOperationException("The issue ids are already attached.");
        }

        _issues = new IssueMarksService(sources, dispatcher ?? _dispatcher, time ?? TimeProvider.System, WatchFolderChildren, log) { Source = CurrentSettings.Issues.Source };
        foreach (WindowViewModel window in _windows)
        {
            _issues.Follow(window);
        }
    }
}
