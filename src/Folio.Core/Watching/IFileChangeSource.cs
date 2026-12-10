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
