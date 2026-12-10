namespace Folio.Core.Watching;

internal enum RawEventKind
{
    Created = 0,
    Changed,
    Deleted,
    Renamed,
}

/// <summary>One notification from a directory watcher, already turned into full paths.</summary>
/// <param name="OldPath">For <see cref="RawEventKind.Renamed"/>: the previous full path.</param>
internal readonly record struct RawEvent(RawEventKind Kind, string Path, string? OldPath = null);

/// <summary>Receives a watcher's notifications. Implementations must only enqueue: they run on the watcher's thread.</summary>
internal interface IDirectoryWatcherSink
{
    void OnEvent(long watcherId, RawEvent rawEvent);

    /// <param name="overflow">True for <see cref="InternalBufferOverflowException"/>: events were lost but the watcher still works.</param>
    void OnError(long watcherId, bool overflow, Exception error);
}

/// <summary>Creates directory watchers. Tests use a fake that fires events by hand.</summary>
internal interface IDirectoryWatcherFactory
{
    /// <summary>Starts watching. Throws <see cref="IOException"/>, <see cref="ArgumentException"/> or
    /// <see cref="UnauthorizedAccessException"/> (for example when the folder does not exist): the caller then polls.</summary>
    IDisposable Start(long watcherId, string directory, bool includeSubdirectories, int bufferBytes, IDirectoryWatcherSink sink);
}

/// <summary><see cref="FileSystemWatcher"/>-backed watchers. Callbacks run on thread-pool threads and only call the sink.</summary>
internal sealed class FileSystemWatcherFactory : IDirectoryWatcherFactory
{
    public static FileSystemWatcherFactory Instance { get; } = new();

    public IDisposable Start(long watcherId, string directory, bool includeSubdirectories, int bufferBytes, IDirectoryWatcherSink sink)
    {
        var watcher = new FileSystemWatcher(directory)
        {
            IncludeSubdirectories = includeSubdirectories,
            InternalBufferSize = bufferBytes,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
        };
        try
        {
            watcher.Created += (_, e) => sink.OnEvent(watcherId, new RawEvent(RawEventKind.Created, e.FullPath));
            watcher.Changed += (_, e) => sink.OnEvent(watcherId, new RawEvent(RawEventKind.Changed, e.FullPath));
            watcher.Deleted += (_, e) => sink.OnEvent(watcherId, new RawEvent(RawEventKind.Deleted, e.FullPath));
            watcher.Renamed += (_, e) => sink.OnEvent(watcherId, new RawEvent(RawEventKind.Renamed, e.FullPath, e.OldFullPath));
            watcher.Error += (_, e) =>
            {
                Exception error = e.GetException();
                sink.OnError(watcherId, error is InternalBufferOverflowException, error);
            };
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch
        {
            watcher.Dispose();
            throw;
        }
    }
}
