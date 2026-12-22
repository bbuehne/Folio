using System.Globalization;
using Folio.Core.IO;

namespace Folio.Core.Session;

/// <summary>
/// Hot-exit buffers that could not be loaded at a restore (ADR 0855): damaged, written by a newer Folio, or blocked by another
/// program for longer than the restore waits. They hold unsaved text, so they are moved here instead of being cleaned up.
/// </summary>
/// <remarks>
/// Bounded: files older than <see cref="MaxAge"/> go, then the oldest until at most <see cref="MaxFiles"/> files and
/// <see cref="MaxTotalBytes"/> bytes remain; the file just moved is never removed. A file that cannot be moved now is noted by a
/// marker (<c>&lt;name&gt;.keep</c>), so no later write, also of another process run, deletes it before it was moved.
/// </remarks>
internal sealed class UnreadableBufferStore(string directory, TimeProvider clock)
{
    private const string MarkerExtension = ".keep";
    private const string StampFormat = "yyyyMMdd-HHmmssfff";

    /// <summary>Files that could not be moved, for the case that no marker could be written either.</summary>
    private readonly HashSet<string> _held = new(StringComparer.OrdinalIgnoreCase);

    public int MaxFiles { get; init; } = 100;

    public long MaxTotalBytes { get; init; } = 1024L * 1024 * 1024;

    public TimeSpan MaxAge { get; init; } = TimeSpan.FromDays(30);

    /// <summary>Moves <paramref name="path"/> here and returns its new path; the old one when it cannot be moved now (then it is held).</summary>
    public string Keep(string path)
    {
        string name = Path.GetFileName(path);
        try
        {
            Directory.CreateDirectory(directory);
            string stamp = clock.GetUtcNow().ToString(StampFormat, CultureInfo.InvariantCulture);
            string target = Path.Combine(directory, $"{stamp}-{name}");
            AtomicFile.RetryTransient(() => File.Move(path, target, overwrite: true));
            _held.Remove(name);
            AtomicFile.TryDelete(MarkerPath(name));
            Trim(target);
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Hold(name);
            return path;
        }
    }

    /// <summary>True when the buffer file <paramref name="name"/> could not be moved here earlier: it must not be deleted.</summary>
    public bool IsHeld(string name) => _held.Contains(name) || File.Exists(MarkerPath(name));

    /// <summary>The newest kept file of the buffer with content hash <paramref name="sha"/>, or null.</summary>
    public string? Find(string sha)
    {
        try
        {
            return Directory.Exists(directory)
                ? Directory.EnumerateFiles(directory, $"*-{sha}.*").Order(StringComparer.Ordinal).LastOrDefault()
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private string MarkerPath(string name) => Path.Combine(directory, name + MarkerExtension);

    private void Hold(string name)
    {
        _held.Add(name);
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(MarkerPath(name), []);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Held for this run only.
        }
    }

    private void Trim(string newest)
    {
        try
        {
            int count = 0;
            long total = 0;
            foreach (FileInfo file in new DirectoryInfo(directory).EnumerateFiles().OrderByDescending(f => f.Name, StringComparer.Ordinal).ToArray())
            {
                // Only files named by this store; the age is when it was kept, not when the text was written.
                if (file.Name.Length <= StampFormat.Length || !DateTime.TryParseExact(
                    file.Name[..StampFormat.Length], StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime keptAt))
                {
                    continue;
                }

                count++;
                total += file.Length;
                if (!string.Equals(file.FullName, newest, StringComparison.OrdinalIgnoreCase)
                    && (count > MaxFiles || total > MaxTotalBytes || clock.GetUtcNow().UtcDateTime - keptAt > MaxAge))
                {
                    AtomicFile.TryDelete(file.FullName);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Trimmed the next time a file is kept.
        }
    }
}
