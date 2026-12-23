using Folio.Core.Issues.Eponine;
using Folio.Core.Secrets;
using Folio.Core.Settings;
using Folio.ViewModels.Issues;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels;

/// <summary>Issue ids in documents (ADR 0880, 0882).</summary>
public sealed partial class AppViewModel
{
    private IssueMarksService? _issues;
    private EponineIssues? _eponineIssues;

    /// <summary>The issues of the shown documents once attached, or null.</summary>
    internal IssueMarksService? Issues => _issues;

    /// <summary>The lists of the person's Eponine server once attached, or null.</summary>
    internal EponineIssues? EponineIssues => _eponineIssues;

    /// <summary>
    /// Connects the issue ids: from now on every window's shown document marks the ids its issue list knows, when the setting
    /// <c>issues.source</c> names a list. Call once at startup, after <see cref="AttachSettings"/> and
    /// <see cref="AttachChangeMonitor(Folio.Core.Watching.IFileChangeSource, ILogger?, TimeProvider?)"/>, and before a session is restored.
    /// </summary>
    /// <param name="secrets">Keeps the key for the Eponine server.</param>
    /// <param name="copiesFolder">For the copies of its lists; everything in it may be deleted.</param>
    /// <param name="log">The log.</param>
    public void AttachIssues(ISecretStore secrets, string copiesFolder, ILogger? log = null) =>
        AttachIssues(new EponineIssues(secrets, copiesFolder, new EponineClient(), TimeProvider.System, () => CurrentSettings.Issues.OtherDocuments, log), log);

    /// <summary>As above with a chosen Eponine source, and for tests a clock and a UI thread of their own.</summary>
    internal void AttachIssues(EponineIssues eponine, ILogger? log = null, TimeProvider? time = null, IUiDispatcher? dispatcher = null)
    {
        var file = new RepositoryIssueSource();
        eponine.SetChosen(CurrentSettings.Issues.Source == IssueIdSource.Eponine); // also deletes what a source that is off left behind
        AttachIssues(
            choice =>
            {
                eponine.SetChosen(choice == IssueIdSource.Eponine);
                return choice switch
                {
                    IssueIdSource.RepositoryFile => file,
                    IssueIdSource.Eponine => eponine,
                    _ => null,
                };
            },
            log,
            time,
            dispatcher);
        _eponineIssues = eponine;
    }

    /// <summary>As above with chosen sources.</summary>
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
