using System.Text;
using Folio.Core.IO;
using Folio.Core.Paths;
using Folio.Core.Text;

namespace Folio.Core.Preview;

/// <summary>How the user's preview stylesheet looked at the last read.</summary>
public enum UserStyleStatus
{
    /// <summary>There is no <c>preview.css</c>.</summary>
    Missing,

    /// <summary>The file was read (it may be empty).</summary>
    Loaded,

    /// <summary>The file is larger than <see cref="UserStyleStoreOptions.MaxBytes"/> and is not applied.</summary>
    TooLarge,

    /// <summary>The file could not be read (locked, no permission) after the retries.</summary>
    Unreadable,
}

/// <summary>The user's preview stylesheet and why it is, or is not, in effect.</summary>
/// <param name="Css">The CSS to apply; empty when there is none to apply.</param>
/// <param name="Status">How the last read went.</param>
/// <param name="Message">A sentence for the log or a diagnostics view when <paramref name="Status"/> is not <see cref="UserStyleStatus.Loaded"/> or <see cref="UserStyleStatus.Missing"/>.</param>
public sealed record UserStyleSnapshot(string Css, UserStyleStatus Status, string? Message = null)
{
    /// <summary>Nothing to apply.</summary>
    public static UserStyleSnapshot None { get; } = new(string.Empty, UserStyleStatus.Missing);
}

/// <summary>Tuning and test seams for <see cref="UserStyleStore"/>.</summary>
public sealed class UserStyleStoreOptions
{
    /// <summary>Quiet period after the last file-system notification before the file is re-read. Default 150 ms (as for settings, ADR 0052).</summary>
    public TimeSpan Debounce { get; init; } = TimeSpan.FromMilliseconds(150);

    /// <summary>How many times an unreadable file is retried, one debounce apart, before it is reported unreadable. Default 8.</summary>
    public int ReadRetries { get; init; } = 8;

    /// <summary>The largest stylesheet that is applied, in bytes. Default 256 KiB (ADR 0273): the CSS travels in one bridge message and is re-parsed by every open page on each change.</summary>
    public int MaxBytes { get; init; } = DefaultMaxBytes;

    /// <summary>The default for <see cref="MaxBytes"/>.</summary>
    public const int DefaultMaxBytes = 256 * 1024;

    /// <summary>Called when a <c>Changed</c> subscriber throws on the watcher thread. When null the exception is rethrown there (not swallowed).</summary>
    public Action<Exception>? SubscriberFailed { get; init; }
}

/// <summary>
/// The user's preview stylesheet (folio-7aq.11, ADR 0271, 0273): <c>preview.css</c> in the styles folder of the settings
/// root (<see cref="AppPaths.StylesDirectory"/>). Read once at construction; with <see cref="StartWatching"/> it follows
/// edits made by the user or by an agent, for every way programs save a file (in place, temp file renamed over it, delete
/// then create).
/// <para>
/// The file is read with <c>FileShare.ReadWrite | FileShare.Delete</c> and never held open, never written and never created.
/// It is decoded as UTF-8 (a BOM is dropped, invalid bytes become U+FFFD). A file over <see cref="UserStyleStoreOptions.MaxBytes"/>
/// is not applied and says so in the snapshot; Folio reads at most one byte more than the limit to find that out.
/// </para>
/// <para>Threading: <see cref="Current"/> is an immutable snapshot readable from any thread. <see cref="Changed"/> is raised on a
/// thread-pool thread (the shell marshals), only when the snapshot differs.</para>
/// </summary>
public sealed class UserStyleStore : IDisposable
{
    /// <summary>The stylesheet's file name inside <see cref="AppPaths.StylesDirectory"/>.</summary>
    public const string FileName = "preview.css";

    private const string MissingHash = "<missing>";

    private readonly string _directory;
    private readonly string _filePath;
    private readonly UserStyleStoreOptions _options;
    private readonly object _gate = new();

    private UserStyleSnapshot _current = UserStyleSnapshot.None;
    private string? _lastHash;
    private FileSystemWatcher? _watcher;
    private Timer? _timer;
    private bool _disposed;
    private int _retries;

    /// <summary>Reads the file once, synchronously. Does not watch.</summary>
    public UserStyleStore(AppPaths paths, UserStyleStoreOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _options = options ?? new UserStyleStoreOptions();
        if (_options.MaxBytes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "MaxBytes must be at least 1.");
        }

        _directory = paths.StylesDirectory;
        _filePath = Path.Combine(_directory, FileName);
        lock (_gate)
        {
            ProcessDisk(force: true, out _);
        }
    }

    /// <summary>The stylesheet in effect; never null.</summary>
    public UserStyleSnapshot Current => Volatile.Read(ref _current);

    /// <summary>Path of <c>preview.css</c>.</summary>
    public string FilePath => _filePath;

    /// <summary>Raised when <see cref="Current"/> differs from before. See the class remarks for threading.</summary>
    public event EventHandler<UserStyleSnapshot>? Changed;

    /// <summary>
    /// Starts watching the styles folder. Creates the folder if it does not exist (never the file), so a user who looks for
    /// it finds it, and re-reads once to close the gap since construction. Safe to call more than once.
    /// </summary>
    public void StartWatching()
    {
        UserStyleSnapshot? changed;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_watcher is not null)
            {
                return;
            }

            Directory.CreateDirectory(_directory);
            _timer = new Timer(_ => OnDebounceElapsed(), null, Timeout.Infinite, Timeout.Infinite);
            var watcher = new FileSystemWatcher(_directory)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
                InternalBufferSize = 32 * 1024,
            };
            watcher.Created += (_, e) => OnFileEvent(e.Name, null);
            watcher.Changed += (_, e) => OnFileEvent(e.Name, null);
            watcher.Deleted += (_, e) => OnFileEvent(e.Name, null);
            watcher.Renamed += (_, e) => OnFileEvent(e.Name, e.OldName);
            watcher.Error += (_, _) => Schedule(resetRetries: true);
            _watcher = watcher;
            watcher.EnableRaisingEvents = true;

            ProcessDisk(force: false, out changed);
        }

        Raise(changed, onWatcherThread: false);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_watcher is not null)
            {
                _watcher.EnableRaisingEvents = false;
                _watcher.Dispose();
                _watcher = null;
            }

            _timer?.Dispose();
            _timer = null;
        }
    }

    // ---- reading ----

    private sealed record FileRead(UserStyleStatus Status, string Css, string Hash, string? Message);

    private FileRead ReadFile()
    {
        try
        {
            using var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read, SharedFile.Sharing);
            // One byte past the limit is enough to know the file is too large without reading a huge file into memory.
            long wanted = (long)_options.MaxBytes + 1;
            var buffer = new MemoryStream();
            byte[] chunk = new byte[16 * 1024];
            while (buffer.Length < wanted)
            {
                int read = stream.Read(chunk, 0, (int)Math.Min(chunk.Length, wanted - buffer.Length));
                if (read == 0)
                {
                    break;
                }

                buffer.Write(chunk, 0, read);
            }

            byte[] bytes = buffer.ToArray();
            string hash = ContentHash.Compute(bytes);
            if (bytes.Length > _options.MaxBytes)
            {
                return new FileRead(
                    UserStyleStatus.TooLarge, string.Empty, hash,
                    $"preview.css is larger than {_options.MaxBytes} bytes and is not applied.");
            }

            ReadOnlySpan<byte> span = bytes;
            if (span.StartsWith(Encoding.UTF8.Preamble))
            {
                span = span[Encoding.UTF8.Preamble.Length..];
            }

            return new FileRead(UserStyleStatus.Loaded, Encoding.UTF8.GetString(span), hash, null);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new FileRead(UserStyleStatus.Missing, string.Empty, MissingHash, null);
        }
    }

    /// <summary>Re-reads the file and applies it. <paramref name="changed"/> is the new snapshot when it differs from before.</summary>
    private void ProcessDisk(bool force, out UserStyleSnapshot? changed)
    {
        changed = null;
        FileRead read;
        try
        {
            read = ReadFile();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!force && _timer is not null && _retries < _options.ReadRetries)
            {
                _retries++;
                _timer.Change(_options.Debounce, Timeout.InfiniteTimeSpan);
                return;
            }

            _retries = 0;
            // Keep the last good stylesheet: a locked file must not flash the preview unstyled.
            _lastHash = null;
            Apply(new UserStyleSnapshot(Current.Css, UserStyleStatus.Unreadable, $"preview.css could not be read: {ex.Message}"), out changed);
            return;
        }

        _retries = 0;
        if (!force && read.Hash == _lastHash)
        {
            return;
        }

        _lastHash = read.Hash;
        Apply(new UserStyleSnapshot(read.Css, read.Status, read.Message), out changed);
    }

    private void Apply(UserStyleSnapshot next, out UserStyleSnapshot? changed)
    {
        changed = null;
        if (next == Current)
        {
            return;
        }

        Volatile.Write(ref _current, next);
        changed = next;
    }

    // ---- watching ----

    private void OnFileEvent(string? name, string? oldName)
    {
        if (IsStyleFile(name) || IsStyleFile(oldName))
        {
            Schedule(resetRetries: true);
        }
    }

    private static bool IsStyleFile(string? name) => string.Equals(name, FileName, StringComparison.OrdinalIgnoreCase);

    private void Schedule(bool resetRetries)
    {
        lock (_gate)
        {
            if (_disposed || _timer is null)
            {
                return;
            }

            if (resetRetries)
            {
                _retries = 0;
            }

            _timer.Change(_options.Debounce, Timeout.InfiniteTimeSpan);
        }
    }

    private void OnDebounceElapsed()
    {
        UserStyleSnapshot? changed;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            ProcessDisk(force: false, out changed);
        }

        Raise(changed, onWatcherThread: true);
    }

    private void Raise(UserStyleSnapshot? changed, bool onWatcherThread)
    {
        if (changed is null)
        {
            return;
        }

        if (!onWatcherThread)
        {
            Changed?.Invoke(this, changed);
            return;
        }

        try
        {
            Changed?.Invoke(this, changed);
        }
        catch (Exception ex) when (_options.SubscriberFailed is not null)
        {
            _options.SubscriberFailed(ex);
        }
    }
}
