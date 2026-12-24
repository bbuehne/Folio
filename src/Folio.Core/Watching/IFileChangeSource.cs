using System.Threading.Channels;

namespace Folio.Core.Watching;

/// <summary>
/// The part of <see cref="FileChangeMonitor"/> that open documents use (ADR 0348): watch a file, read the confirmed changes,
/// and announce Folio's own saves. A seam so the view models can be tested without the file system.
/// </summary>
public interface IFileChangeSource : ISelfSaveRegistry
{
    /// <summary>Confirmed changes, in order. Single reader. Completes when the source is disposed.</summary>
    ChannelReader<ChangeEvent> Events { get; }

    /// <summary>Watches a file until the returned handle is disposed (see <see cref="FileChangeMonitor.WatchFile"/>).</summary>
    /// <param name="path">The file.</param>
    /// <param name="knownSha256">The hash of the content the caller holds, so a change since it was read is reported.</param>
    IDisposable WatchFile(string path, string? knownSha256 = null);
}

/// <summary>
/// The folder half of <see cref="FileChangeMonitor"/> (the workspace tree, folio-y2u.1, ADR 0523): watch a folder tree and get
/// <see cref="FolderEntryChange"/> events on the same <see cref="IFileChangeSource.Events"/> channel as file changes.
/// </summary>
public interface IFolderChangeSource
{
    /// <summary>Watches a folder tree until the returned handle is disposed (see <see cref="FileChangeMonitor.WatchFolder"/>).</summary>
    /// <param name="root">The folder.</param>
    /// <param name="exclude">Optional filter on full paths; an excluded folder is not descended into. Runs on the monitor's loop.</param>
    IDisposable WatchFolder(string root, Func<string, bool>? exclude = null);

    /// <summary>
    /// Watches only the folder's direct children until the returned handle is disposed (see
    /// <see cref="FileChangeMonitor.WatchFolderChildren"/>): an expanded always-skipped folder in the tree (folio-y2u.10).
    /// </summary>
    /// <param name="folder">The folder.</param>
    IDisposable WatchFolderChildren(string folder);

    /// <summary>
    /// Completes when that watch reports every later change (see <see cref="FileChangeMonitor.WhenFolderChildrenListed"/>); what changed
    /// before is not reported, so a caller that read the folder earlier reads it again. Completed for a source without a first listing.
    /// </summary>
    /// <param name="folder">The folder.</param>
    Task WhenFolderChildrenListed(string folder) => Task.CompletedTask;

    /// <summary>The same for <see cref="WatchFolder"/> (see <see cref="FileChangeMonitor.WhenFolderListed"/>).</summary>
    /// <param name="root">The folder.</param>
    Task WhenFolderListed(string root) => Task.CompletedTask;
}
