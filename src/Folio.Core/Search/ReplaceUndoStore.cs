using System.Diagnostics;
using System.Globalization;
using Folio.Core.Documents;
using Folio.Core.IO;
using Folio.Core.Text;

namespace Folio.Core.Search;

/// <summary>
/// The safety net of Replace in Files (folio-5al, ADR 0825): before a file on disk is changed, its original bytes are kept in
/// the app data cache (<c>Cache\ReplaceInFiles\&lt;process id&gt;-&lt;run&gt;\</c>) so that "Undo Replace in Files" can put
/// them back until Folio closes. Disposing the store (Folio closing) deletes what it kept; a store created later deletes what a
/// Folio that is no longer running left behind (a crash).
/// </summary>
/// <remarks>Thread-safe.</remarks>
public sealed class ReplaceUndoStore : IDisposable
{
    private readonly Lock _lock = new();
    private readonly List<ReplaceUndoRun> _runs = [];
    private bool _disposed;

    /// <param name="directory">The store's folder; created when the first run keeps a file.</param>
    public ReplaceUndoStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        Directory = Path.GetFullPath(directory);
        DeleteLeftovers();
    }

    /// <summary>The store's folder.</summary>
    public string Directory { get; }

    /// <summary>
    /// Where a version another program wrote during a replace or its undo is copied (ADR 0853). Set once at start-up; null leaves
    /// such a version in the backup file beside the target.
    /// </summary>
    public KeptVersionStore? KeptVersions { get; set; }

    /// <summary>Starts the undo record of one Replace in Files.</summary>
    public ReplaceUndoRun BeginRun()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            string name = string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}-{Guid.NewGuid():N}");
            var run = new ReplaceUndoRun(this, Path.Combine(Directory, name));
            _runs.Add(run);
            return run;
        }
    }

    /// <summary>Deletes every kept original (Folio is closing); runs cannot be undone afterwards.</summary>
    public void Dispose()
    {
        ReplaceUndoRun[] runs;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            runs = [.. _runs];
            _runs.Clear();
        }

        foreach (ReplaceUndoRun run in runs)
        {
            run.Release();
        }
    }

    internal void Forget(ReplaceUndoRun run)
    {
        lock (_lock)
        {
            _runs.Remove(run);
        }
    }

    /// <summary>Removes the folders of runs whose Folio process is no longer running (it crashed before it could clean up).</summary>
    private void DeleteLeftovers()
    {
        if (!System.IO.Directory.Exists(Directory))
        {
            return;
        }

        try
        {
            foreach (string folder in System.IO.Directory.EnumerateDirectories(Directory))
            {
                string name = Path.GetFileName(folder);
                int dash = name.IndexOf('-', StringComparison.Ordinal);
                if (dash <= 0 || !int.TryParse(name.AsSpan(0, dash), NumberStyles.None, CultureInfo.InvariantCulture, out int pid) || IsRunning(pid))
                {
                    continue;
                }

                TryDeleteFolder(folder);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Leftovers stay until a later start; they hold only copies.
        }
    }

    private static bool IsRunning(int pid)
    {
        if (pid == Environment.ProcessId)
        {
            return true;
        }

        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false; // no such process
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    internal static void TryDeleteFolder(string folder)
    {
        try
        {
            if (System.IO.Directory.Exists(folder))
            {
                System.IO.Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A copy left behind is removed by the next start (DeleteLeftovers).
        }
    }
}

/// <summary>
/// The originals of one Replace in Files, for Undo Replace in Files. Only files written by the run are restored, and only when
/// they still hold exactly the bytes the run wrote; a file changed since (by an agent, or saved from a tab) is left alone and
/// reported. Tabs changed in their buffers are not here: Ctrl+Z in the tab undoes those.
/// </summary>
/// <remarks>Thread-safe.</remarks>
public sealed class ReplaceUndoRun
{
    private readonly ReplaceUndoStore _store;
    private readonly string _folder;
    private readonly Lock _lock = new();
    private readonly List<Entry> _entries = [];
    private int _next;
    private bool _released;

    internal ReplaceUndoRun(ReplaceUndoStore store, string folder)
    {
        _store = store;
        _folder = folder;
    }

    /// <summary>The run's folder in the cache.</summary>
    public string Folder => _folder;

    /// <summary>The files this run wrote, in the order written.</summary>
    public IReadOnlyList<string> Files
    {
        get
        {
            lock (_lock)
            {
                return [.. _entries.Where(e => e.Written is not null).Select(e => e.Path)];
            }
        }
    }

    /// <summary>True while there is something to restore (the run wrote files, and was neither undone nor released).</summary>
    public bool CanUndo
    {
        get
        {
            lock (_lock)
            {
                return !_released && _entries.Any(e => e.Written is not null);
            }
        }
    }

    /// <summary>
    /// Restores every file this run wrote that still holds exactly what the run wrote, with the ADR 0031 save. Others are left
    /// alone and reported. Afterwards the run is released (its copies deleted): Undo works once. Synchronous: call it on the
    /// thread pool. Never throws for a file.
    /// </summary>
    public IReadOnlyList<UndoFileOutcome> Undo()
    {
        Entry[] entries;
        lock (_lock)
        {
            if (_released)
            {
                return [];
            }

            entries = [.. _entries.Where(e => e.Written is not null)];
        }

        var outcomes = new List<UndoFileOutcome>(entries.Length);
        foreach (Entry entry in entries)
        {
            outcomes.Add(Restore(entry));
        }

        Release();
        return outcomes;
    }

    /// <summary>Keeps <paramref name="original"/> (the file's bytes before the write) in a flushed file of the run's folder.</summary>
    /// <exception cref="IOException">The copy could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The cache folder cannot be written.</exception>
    internal Entry Keep(string path, byte[] original, FileFingerprint fingerprint)
    {
        string copy;
        lock (_lock)
        {
            if (_released)
            {
                throw new IOException("Undo for this replace was already used or released.");
            }

            copy = Path.Combine(_folder, string.Create(CultureInfo.InvariantCulture, $"{_next++}.original"));
        }

        System.IO.Directory.CreateDirectory(_folder);
        AtomicFile.CreateFlushed(copy, original);
        var entry = new Entry(path, copy, fingerprint);
        lock (_lock)
        {
            _entries.Add(entry);
        }

        return entry;
    }

    /// <summary>The write of <paramref name="entry"/>'s file succeeded and left <paramref name="written"/> on disk.</summary>
    internal void MarkWritten(Entry entry, DiskState written)
    {
        lock (_lock)
        {
            entry.Written = written;
        }
    }

    /// <summary>The file of <paramref name="entry"/> was not written after all: its copy is dropped.</summary>
    internal void Discard(Entry? entry)
    {
        if (entry is null)
        {
            return;
        }

        lock (_lock)
        {
            _entries.Remove(entry);
        }

        AtomicFile.TryDelete(entry.CopyPath);
    }

    /// <summary>Deletes the copies; Undo is no longer possible (a newer replace, or the panel closing).</summary>
    public void Release()
    {
        lock (_lock)
        {
            if (_released)
            {
                return;
            }

            _released = true;
            _entries.Clear();
        }

        ReplaceUndoStore.TryDeleteFolder(_folder);
        _store.Forget(this);
    }

    /// <summary>See <see cref="ReplaceUndoStore.KeptVersions"/>.</summary>
    internal KeptVersionStore? KeptVersions => _store.KeptVersions;

    private UndoFileOutcome Restore(Entry entry)
    {
        DiskState written = entry.Written!;
        UndoFileOutcome Changed(string reason) => new(entry.Path, UndoFileResult.ChangedSince, reason);
        UndoFileOutcome Fail(string reason) => new(entry.Path, UndoFileResult.Failed, reason);

        ReplacePlanner.FileSnapshot? now;
        try
        {
            now = ReplacePlanner.FileSnapshot.Read(entry.Path, written.Length);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return Changed("It was deleted or moved after Replace in Files, so it was not restored.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail(ReplacePlanner.UnreadableReason(ex));
        }

        if (now is null || !string.Equals(now.Fingerprint.Sha256, written.Sha256, StringComparison.Ordinal))
        {
            return Changed("It changed after Replace in Files, so it was not restored.");
        }

        if (now.ReadOnly)
        {
            return Fail("It is read-only now, so it was not restored.");
        }

        byte[] original;
        try
        {
            original = SharedFile.ReadAllBytesRetrying(entry.CopyPath, pause: null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail($"The copy kept for Undo could not be read: {ex.Message}");
        }

        string hash = ContentHash.Compute(original);
        if (!string.Equals(hash, entry.Original.Sha256, StringComparison.Ordinal))
        {
            return Fail("The copy kept for Undo is damaged, so the file was not restored.");
        }

        try
        {
            WriteResult result = AtomicWriter.Write(
                entry.Path, new EncodedDocument(original, hash), overwrite: true, new SaveGuard([written.Sha256], KeptVersions), CancellationToken.None);
            return new UndoFileOutcome(entry.Path, UndoFileResult.Restored, ReplaceInFilesApplier.DisplacedReason(result));
        }
        catch (DocumentSaveException ex) when (ex.Reason == SaveFailureReason.ChangedOnDisk)
        {
            return Changed("It changed after Replace in Files, so it was not restored.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail(ex.Message);
        }
    }

    /// <summary>One kept original.</summary>
    internal sealed class Entry(string path, string copyPath, FileFingerprint original)
    {
        public string Path { get; } = path;

        public string CopyPath { get; } = copyPath;

        public FileFingerprint Original { get; } = original;

        /// <summary>What the run wrote; null until the write succeeded.</summary>
        public DiskState? Written { get; set; }
    }
}
