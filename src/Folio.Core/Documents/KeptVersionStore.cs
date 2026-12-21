using System.Globalization;
using Folio.Core.IO;
using Folio.Core.Paths;

namespace Folio.Core.Documents;

/// <summary>
/// Versions of the user's files that another program wrote while Folio was replacing them (ADR 0853): the bytes a save displaced
/// that Folio had never seen. Kept as plain copies under Folio's data folder (<see cref="AppPaths.KeptVersionsDirectory"/>), never
/// beside the user's file, so nothing another program wrote is lost.
/// </summary>
/// <remarks>
/// Bounded: after each new copy the oldest go until at most <see cref="MaxFiles"/> files and <see cref="MaxTotalBytes"/> bytes
/// remain; the copy just written is never removed. Thread-safe within a process; two processes only ever add distinct names.
/// </remarks>
public sealed class KeptVersionStore
{
    /// <summary>Copies kept at most.</summary>
    public const int DefaultMaxFiles = 100;

    /// <summary>Bytes kept at most (512 MiB); one larger copy is still kept, alone.</summary>
    public const long DefaultMaxTotalBytes = 512L * 1024 * 1024;

    private const int MaxNameLength = 80;

    private readonly Lock _lock = new();
    private readonly TimeProvider _clock;

    /// <param name="directory">The folder; created with the first copy.</param>
    /// <param name="clock">The time in the copies' names; null for the system clock.</param>
    public KeptVersionStore(string directory, TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        Directory = Path.GetFullPath(directory);
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>The store's folder.</summary>
    public string Directory { get; }

    /// <summary>See <see cref="DefaultMaxFiles"/>.</summary>
    public int MaxFiles { get; init; } = DefaultMaxFiles;

    /// <summary>See <see cref="DefaultMaxTotalBytes"/>.</summary>
    public long MaxTotalBytes { get; init; } = DefaultMaxTotalBytes;

    /// <summary>
    /// Writes and flushes a copy of <paramref name="bytes"/>, which <paramref name="originalPath"/> held, and returns its path. The
    /// name starts with the UTC time and ends with the file's own name, so the newest sorts last and the type is kept.
    /// </summary>
    /// <exception cref="IOException">The copy could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder cannot be written.</exception>
    public string Keep(string originalPath, ReadOnlySpan<byte> bytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(originalPath);
        lock (_lock)
        {
            System.IO.Directory.CreateDirectory(Directory);
            string name = Path.GetFileName(originalPath);
            if (name.Length > MaxNameLength)
            {
                name = name[^MaxNameLength..]; // the end keeps the extension
            }

            string stamp = _clock.GetUtcNow().ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture);
            string path = Path.Combine(Directory, $"{stamp}-{Guid.NewGuid().ToString("N")[..8]}-{name}");
            AtomicFile.CreateFlushed(path, bytes);
            Trim(path);
            return path;
        }
    }

    /// <summary>Deletes a copy that is kept elsewhere now (local history). A copy that cannot be deleted stays, bounded like the others.</summary>
    public void Release(string keptPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keptPath);
        if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(keptPath)), Directory, StringComparison.OrdinalIgnoreCase))
        {
            AtomicFile.TryDelete(keptPath);
        }
    }

    private void Trim(string newest)
    {
        try
        {
            FileInfo[] files = [.. new DirectoryInfo(Directory).EnumerateFiles().OrderByDescending(f => f.Name, StringComparer.Ordinal)];
            int count = 1;
            long total = new FileInfo(newest).Length;
            foreach (FileInfo file in files)
            {
                if (string.Equals(file.FullName, newest, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                count++;
                total += file.Length;
                if (count > MaxFiles || total > MaxTotalBytes)
                {
                    AtomicFile.TryDelete(file.FullName);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The next copy trims again; the copy just written is what matters.
        }
    }
}
