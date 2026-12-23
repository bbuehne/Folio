using Folio.Core.Git;

namespace Folio.ViewModels.Git;

/// <param name="StateFolders">The folders to watch for changes of the repository (<see cref="GitRepository.StateFolders"/>); null without a repository.</param>
/// <param name="Value">What was read; null when there is nothing to say.</param>
internal readonly record struct GitAnswer<T>(IReadOnlyList<string>? StateFolders, T? Value)
    where T : class;

/// <summary>Where <see cref="GitStatusService"/> reads from. Every member does disk work and is called on the thread pool.</summary>
internal interface IGitSource
{
    /// <summary>The status of one file.</summary>
    GitAnswer<GitFileStatus> ReadFile(string path, CancellationToken cancellationToken);

    /// <summary>The status of everything below a folder.</summary>
    GitAnswer<GitTreeSnapshot> ReadFolder(string folder, CancellationToken cancellationToken);

    /// <summary>The file in the last commit; no value without a repository.</summary>
    GitAnswer<GitHeadVersion> ReadHead(string path, int maxBytes, CancellationToken cancellationToken);
}

/// <summary>The repositories on this computer. Keeps a reader per repository, because a reader remembers what it compared.</summary>
internal sealed class GitSource(GitReaderOptions? options = null) : IGitSource
{
    private const int MaxReaders = 8;
    private readonly Lock _gate = new();
    private readonly List<GitReader> _readers = []; // the last used one last

    public GitAnswer<GitFileStatus> ReadFile(string path, CancellationToken cancellationToken) =>
        Read(path, reader => reader.StatusOf(path, cancellationToken));

    public GitAnswer<GitTreeSnapshot> ReadFolder(string folder, CancellationToken cancellationToken) =>
        Read(folder, reader => reader.Scan(folder, cancellationToken));

    public GitAnswer<GitHeadVersion> ReadHead(string path, int maxBytes, CancellationToken cancellationToken) =>
        Read(path, reader => reader.ReadHead(path, maxBytes, cancellationToken));

    // The repository is looked for each time: it can appear, go, or change its kind while Folio runs.
    private GitAnswer<T> Read<T>(string path, Func<GitReader, T?> read)
        where T : class
    {
        if (GitRepository.Find(path) is not { } repository)
        {
            return default;
        }

        IReadOnlyList<string> folders = repository.StateFolders(); // before the reading: what changes after it is reported
        GitReader? reader;
        lock (_gate)
        {
            reader = _readers.Find(r => r.Repository == repository);
            if (reader is not null)
            {
                _readers.Remove(reader);
            }
            else
            {
                try
                {
                    reader = new GitReader(repository, options);
                }
                catch (IOException)
                {
                    return new GitAnswer<T>(folders, null);
                }
            }

            _readers.Add(reader);
            if (_readers.Count > MaxReaders)
            {
                _readers.RemoveAt(0);
            }
        }

        return new GitAnswer<T>(folders, read(reader));
    }
}
