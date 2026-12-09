using Folio.Core.Paths;
using Folio.Core.Recent;

namespace Folio.Core.Tests.Recent;

/// <summary>A throwaway data directory wired through <see cref="AppPaths.Resolve"/> so tests never touch real user data.</summary>
internal sealed class TempRecentDir : IDisposable
{
    public TempRecentDir()
    {
        Root = Path.Combine(Path.GetTempPath(), "folio-recent-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Paths = AppPaths.Resolve(
            Root,
            _ => null,
            _ => throw new InvalidOperationException("Real known folders must not be used when an override is given."));
    }

    public string Root { get; }

    public AppPaths Paths { get; }

    public string RecentFile => Paths.RecentFile;

    public string StateDirectory => Path.GetDirectoryName(Paths.RecentFile)!;

    /// <summary>Creates a real file under the temp root and returns its full path.</summary>
    public string CreateFile(string name)
    {
        string path = Path.Combine(Root, "docs", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }

    public string CreateFolder(string name)
    {
        string path = Path.Combine(Root, "docs", name);
        Directory.CreateDirectory(path);
        return path;
    }

    public void WriteRecent(string content)
    {
        Directory.CreateDirectory(StateDirectory);
        File.WriteAllText(RecentFile, content);
    }

    public string[] StateDirectoryFiles() =>
        Directory.Exists(StateDirectory)
            ? [.. Directory.GetFiles(StateDirectory).Select(Path.GetFileName).OfType<string>().Order()]
            : [];

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

/// <summary>Strictly increasing clock so ordering assertions never depend on real time.</summary>
internal sealed class TickingTime : TimeProvider
{
    private long _ticks;

    public override DateTimeOffset GetUtcNow() =>
        new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(Interlocked.Increment(ref _ticks));
}
