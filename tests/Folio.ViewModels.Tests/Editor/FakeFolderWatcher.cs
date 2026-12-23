using Folio.Core.Preview;
using Folio.Core.Watching;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>A folder watcher that reports what the test raises. Not thread-safe: raise and watch on one thread.</summary>
internal sealed class FakeFolderWatcher : IFolderEntryWatcher
{
    private readonly List<(string Folder, Action<string> Callback)> _all = [];

    public List<(string Folder, Action<string> Callback)> Active { get; } = [];

    public IDisposable WatchChildren(string folder, Action<string> onChanged)
    {
        var entry = (PathPolicy.Normalize(folder), onChanged);
        Active.Add(entry);
        _all.Add(entry);
        return new Handle(() => Active.Remove(entry));
    }

    /// <summary>What a watch's first listing waits for; done unless a test sets it.</summary>
    public Task Listed { get; set; } = Task.CompletedTask;

    public Task WhenListedAsync(string folder) => Listed;

    public void Raise(string path)
    {
        string folder = Path.GetDirectoryName(PathPolicy.Normalize(path))!;
        foreach ((_, Action<string> callback) in Active.Where(a => string.Equals(a.Folder, folder, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            callback(path);
        }
    }

    public void RaiseOnAll(string path)
    {
        foreach ((_, Action<string> callback) in _all.ToList())
        {
            callback(path);
        }
    }

    private sealed class Handle(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }
}
