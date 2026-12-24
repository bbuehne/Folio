using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Folio.Core.Changes;
using Folio.Core.IO;
using Folio.Core.Paths;
using Folio.Core.Text;

namespace Folio.Core.Settings;

/// <summary>
/// The live settings store (SPEC 5.10, ADR 0050 to 0052). Loads <see cref="AppPaths.SettingsFile"/>,
/// validates it key by key, writes UI changes back atomically, and re-reads the file when it is edited
/// outside Folio.
/// <para>
/// File contract: a missing file means defaults and is not created until a setting changes. Comments and
/// trailing commas are accepted when reading. Writing edits only the changed keys of the parsed JSON tree
/// and keeps every other key, known or unknown, in order; comments are NOT preserved on write (the JSON
/// DOM does not keep them). A file that is not valid JSON is never overwritten: the last good settings stay
/// in effect, <see cref="Diagnostics"/> explains why, and <see cref="Update"/> refuses until the user fixes it.
/// </para>
/// <para>
/// Threading: <see cref="Current"/> and <see cref="Diagnostics"/> are immutable snapshots, safe to read from
/// any thread with no locking. <see cref="Update"/> may be called from any thread; it serializes internally and
/// raises <see cref="Changed"/> on the calling thread. Changes found by the file watcher raise
/// <see cref="Changed"/> and <see cref="DiagnosticsChanged"/> on a thread-pool thread, never the UI thread: the
/// shell must marshal. Handlers must not call back into <see cref="Update"/> synchronously from the same
/// event on a path that could loop. The store never keeps a file handle open between operations and opens
/// the file with <c>FileShare.ReadWrite | FileShare.Delete</c>, so agents and editors can save over it atomically.
/// </para>
/// </summary>
public sealed class SettingsStore : IDisposable
{
    private const string MissingHash = "<missing>";
    // People read and edit this file: "Ctrl+S", not "Ctrl\u002BS" (ADR 0866). The relaxed encoder only stops escaping what matters inside HTML.
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _filePath;
    private readonly string _directory;
    private readonly string _fileName;
    private readonly SettingsStoreOptions _options;
    private readonly IReadOnlyList<SettingsMigration> _migrations;
    private readonly object _gate = new();

    private FolioSettings _current = FolioSettings.Defaults;
    private IReadOnlyList<SettingsDiagnostic> _diagnostics = [];
    private string? _lastHash;
    private FileSystemWatcher? _watcher;
    private Timer? _timer;
    private bool _disposed;
    private int _retries;
    private int _fileReads;
    private int _unchangedSkips;

    /// <summary>Loads the settings file once, synchronously. Does not watch; call <see cref="StartWatching"/> for live reload.</summary>
    public SettingsStore(AppPaths paths, SettingsStoreOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _options = options ?? new SettingsStoreOptions();
        _migrations = _options.Migrations ?? SettingsSchema.DefaultMigrations;
        _filePath = paths.SettingsFile;
        _directory = Path.GetDirectoryName(_filePath)!;
        _fileName = Path.GetFileName(_filePath);

        List<Action> ignored = [];
        lock (_gate)
        {
            ProcessDisk(SettingsChangeSource.ExternalEdit, force: true, ignored);
        }
    }

    /// <summary>The effective settings. A cheap, immutable snapshot; never null.</summary>
    public FolioSettings Current => Volatile.Read(ref _current);

    /// <summary>Problems found in the last load (invalid keys, unreadable or invalid file). Empty when everything is fine.</summary>
    public IReadOnlyList<SettingsDiagnostic> Diagnostics => Volatile.Read(ref _diagnostics);

    /// <summary>Path of the settings file (from <see cref="AppPaths.SettingsFile"/>).</summary>
    public string FilePath => _filePath;

    public SettingsStoreStatistics Statistics => new(Volatile.Read(ref _fileReads), Volatile.Read(ref _unchangedSkips));

    /// <summary>Raised when the effective settings differ from before, from <see cref="Update"/> or an external edit. See the class remarks for threading.</summary>
    public event EventHandler<SettingsChangedEventArgs>? Changed;

    /// <summary>Raised when <see cref="Diagnostics"/> changes. Raised on the watcher thread for external edits.</summary>
    public event EventHandler<SettingsDiagnosticsChangedEventArgs>? DiagnosticsChanged;

    /// <summary>
    /// Starts watching the settings folder for external edits. Creates the folder if it does not exist (never the
    /// file). Re-reads once immediately to close the gap since construction. Safe to call more than once.
    /// </summary>
    public void StartWatching()
    {
        List<Action> pending = [];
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

            ProcessDisk(SettingsChangeSource.ExternalEdit, force: false, pending);
        }

        RaiseAll(pending, onWatcherThread: false);
    }

    /// <summary>
    /// Applies <paramref name="change"/> to the current settings and writes only the keys that changed. Returns a result
    /// instead of throwing for validation, sharing or invalid-file problems. Nothing is written when no key changed.
    /// <paramref name="change"/> runs under the store's lock: keep it a pure function of its argument.
    /// </summary>
    public SettingsUpdateResult Update(Func<FolioSettings, FolioSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        List<Action> pending = [];
        SettingsUpdateResult result;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            result = UpdateLocked(change, pending);
        }

        RaiseAll(pending, onWatcherThread: false);
        return result;
    }

    /// <summary>Every settings key (a dotted JSON path such as <c>editor.fontSize</c>), in schema order. <c>schemaVersion</c> is not a setting.</summary>
    public static IReadOnlyList<string> Keys { get; } = [.. SettingsSchema.All.Select(d => d.Path)];

    /// <summary>
    /// True when <paramref name="settings"/> holds the default value for <paramref name="key"/> (the value <see cref="FolioSettings.Defaults"/>
    /// has), whether or not the file names the key. Used by the settings window's "changed from default" marker (ADR 0808).
    /// </summary>
    public static bool IsDefault(FolioSettings settings, string key)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return !Descriptor(key).Differs(settings, FolioSettings.Defaults);
    }

    /// <summary>
    /// Puts <paramref name="keys"/> back to their defaults by removing them from the settings file (ADR 0808), so the file stays
    /// minimal (ADR 0050) instead of holding default values. Every other key, known or unknown, is kept in order, as
    /// <see cref="Update"/> keeps them; an object that only held removed keys is removed too, and <c>schemaVersion</c> is
    /// stamped as <see cref="Update"/> stamps it. The write is atomic with the same optimistic check as <see cref="Update"/>.
    /// Nothing is written when none of the keys is in the file (a missing file stays missing). An unusable file is never
    /// written (ADR 0052): the result says why. Unknown keys throw <see cref="ArgumentException"/> before anything is read.
    /// </summary>
    public SettingsUpdateResult ResetToDefault(params string[] keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        SettingDescriptor[] descriptors = [.. keys.Distinct(StringComparer.Ordinal).Select(Descriptor)];
        List<Action> pending = [];
        SettingsUpdateResult result;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            result = ResetLocked(descriptors, pending);
        }

        RaiseAll(pending, onWatcherThread: false);
        return result;
    }

    /// <summary>
    /// ADR 0838 addendum (owner decision q59): when the file has the old boolean <c>autoReloadWhenClean</c> and no
    /// <c>watchMode.default</c>, writes <c>watchMode.default</c> once (true: live, false: monitored) through the same atomic,
    /// optimistic write as <see cref="Update"/>, so every other key, unknown keys and their order are kept. The old key stays in
    /// the file. Nothing is written (the file and its timestamp are not touched) when the file is missing, already has the
    /// new key, has no old key, or holds an old value that is not a boolean. A file that cannot be read, written or used is
    /// left as it is and the result says why; there is no retry. Calling it again is a no-op because the new key is then present.
    /// </summary>
    public SettingsUpdateResult MigrateLegacyWatchMode()
    {
        List<Action> pending = [];
        SettingsUpdateResult result;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            result = MigrateLegacyWatchModeLocked(pending);
        }

        RaiseAll(pending, onWatcherThread: false);
        return result;
    }

    private SettingsUpdateResult MigrateLegacyWatchModeLocked(List<Action> pending)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            FileRead read;
            try
            {
                read = ReadFile();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return SettingsUpdateResult.Fail($"The settings file could not be read: {ex.Message}");
            }

            if (!read.Exists)
            {
                return SettingsUpdateResult.Ok(written: false);
            }

            SettingsSchema.TreeResult tree = SettingsSchema.LoadTree(read.Bytes, _migrations);
            if (tree.Root is null)
            {
                return SettingsUpdateResult.Fail(
                    $"The settings file was left untouched because it cannot be used: {tree.Fatal!.Message}");
            }

            JsonObject root = tree.Root;
            if ((root["watchMode"] as JsonObject)?["default"] is not null || root[SettingsSchema.LegacyAutoReloadKey] is not { } legacy
                || !SettingsSchema.TryReadLegacyAutoReload(legacy, out bool autoReload))
            {
                return SettingsUpdateResult.Ok(written: false);
            }

            SettingDescriptor descriptor = Descriptor(SettingsSchema.WatchModeDefaultKey);
            FolioSettings value = FolioSettings.Defaults with { WatchModeDefault = autoReload ? WatchMode.Live : WatchMode.Monitored };
            SettingsSchema.SetValue(root, descriptor.Segments, descriptor.ToJson(value));
            if (Commit(root, read, pending) is { } done)
            {
                return done;
            }
        }

        return SettingsUpdateResult.Fail("The settings file kept changing while it was being updated; try again.");
    }

    private static SettingDescriptor Descriptor(string key) =>
        SettingsSchema.All.FirstOrDefault(d => d.Path == key)
            ?? throw new ArgumentException($"'{key}' is not a settings key.", nameof(key));

    /// <summary>
    /// Whether the settings file on disk holds <paramref name="key"/> (a schema key such as <c>shell.folioOnPath</c>), with
    /// any value: true means the user (or Folio on their behalf) wrote it; false means the file is missing or does not
    /// contain it, so the default applies. Null when the file exists but cannot be read or used (ADR 0052). Reads the file
    /// each time; used by one-time migrations (ADR 0731), not on hot paths.
    /// </summary>
    public bool? IsSetInFile(string key)
    {
        SettingDescriptor descriptor = Descriptor(key);
        FileRead read;
        try
        {
            read = ReadFile();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        if (!read.Exists)
        {
            return false;
        }

        SettingsSchema.TreeResult tree = SettingsSchema.LoadTree(read.Bytes, _migrations);
        if (tree.Root is null)
        {
            return null;
        }

        JsonNode? node = tree.Root;
        foreach (string segment in descriptor.Segments)
        {
            node = node is JsonObject obj ? obj[segment] : null;
            if (node is null)
            {
                return false;
            }
        }

        return true;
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

    // ---- update ----

    private SettingsUpdateResult UpdateLocked(Func<FolioSettings, FolioSettings> change, List<Action> pending)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            FileRead read;
            try
            {
                read = ReadFile();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return SettingsUpdateResult.Fail($"The settings file could not be read: {ex.Message}");
            }

            JsonObject root;
            if (read.Exists)
            {
                SettingsSchema.TreeResult tree = SettingsSchema.LoadTree(read.Bytes, _migrations);
                if (tree.Root is null)
                {
                    return SettingsUpdateResult.Fail(
                        $"The settings file was left untouched because it cannot be used: {tree.Fatal!.Message} Fix or delete it, then try again.");
                }

                root = tree.Root;
            }
            else
            {
                root = [];
            }

            FolioSettings before = _current;
            FolioSettings after = change(before) ?? throw new InvalidOperationException("The settings change function returned null.");
            List<SettingDescriptor> changed = [.. SettingsSchema.All.Where(d => d.Differs(before, after))];
            List<string> problems = [.. changed.Select(d => d.Validate(after)).OfType<string>()];
            if (problems.Count > 0)
            {
                return SettingsUpdateResult.Fail("Invalid setting value: " + string.Join("; ", problems));
            }

            if (changed.Count == 0)
            {
                return SettingsUpdateResult.Ok(written: false);
            }

            foreach (SettingDescriptor d in changed)
            {
                SettingsSchema.SetValue(root, d.Segments, d.ToJson(after));
            }

            if (Commit(root, read, pending) is { } done)
            {
                return done;
            }
        }

        return SettingsUpdateResult.Fail("The settings file kept changing while it was being updated; try again.");
    }

    private SettingsUpdateResult ResetLocked(SettingDescriptor[] descriptors, List<Action> pending)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            FileRead read;
            try
            {
                read = ReadFile();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return SettingsUpdateResult.Fail($"The settings file could not be read: {ex.Message}");
            }

            if (!read.Exists)
            {
                return SettingsUpdateResult.Ok(written: false); // no file: every key already has its default
            }

            SettingsSchema.TreeResult tree = SettingsSchema.LoadTree(read.Bytes, _migrations);
            if (tree.Root is null)
            {
                return SettingsUpdateResult.Fail(
                    $"The settings file was left untouched because it cannot be used: {tree.Fatal!.Message} Fix or delete it, then try again.");
            }

            bool removed = false;
            foreach (SettingDescriptor d in descriptors)
            {
                removed |= SettingsSchema.RemoveValue(tree.Root, d.Segments);
                if (SettingsSchema.LegacyKeys.TryGetValue(d.Path, out string[][]? legacy))
                {
                    // An older key that still sets this value (ADR 0838) would otherwise survive the reset.
                    foreach (string[] segments in legacy)
                    {
                        removed |= SettingsSchema.RemoveValue(tree.Root, segments);
                    }
                }
            }

            if (!removed)
            {
                return SettingsUpdateResult.Ok(written: false);
            }

            if (Commit(tree.Root, read, pending) is { } done)
            {
                return done;
            }
        }

        return SettingsUpdateResult.Fail("The settings file kept changing while it was being updated; try again.");
    }

    /// <summary>
    /// Stamps the schema version, writes <paramref name="root"/> atomically if the file still is what <paramref name="read"/>
    /// saw, and applies it. Null when another program saved in between (the caller merges again).
    /// </summary>
    private SettingsUpdateResult? Commit(JsonObject root, FileRead read, List<Action> pending)
    {
        if (!(root[SettingsSchema.SchemaVersionKey] is JsonValue v && v.TryGetValue(out int existing) && existing > FolioSettings.CurrentSchemaVersion))
        {
            root[SettingsSchema.SchemaVersionKey] = FolioSettings.CurrentSchemaVersion;
        }

        byte[] data = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            .GetBytes(root.ToJsonString(WriteOptions) + Environment.NewLine);

        Directory.CreateDirectory(_directory);
        bool committed;
        try
        {
            // Optimistic check: another program may have saved since we merged into its content.
            committed = AtomicFile.WriteAllBytes(_filePath, data, beforeCommit: () => ReadFile().Hash == read.Hash);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return SettingsUpdateResult.Fail($"The settings file could not be written: {ex.Message}");
        }

        if (!committed)
        {
            return null;
        }

        _lastHash = ContentHash.Compute(data);
        SettingsSchema.ParseResult parsed = SettingsSchema.Parse(data, exists: true, _migrations);
        Apply(parsed, SettingsChangeSource.Update, pending);
        return SettingsUpdateResult.Ok(written: true);
    }

    // ---- reading ----

    private sealed record FileRead(bool Exists, byte[] Bytes, string Hash);

    /// <summary>Reads the file. By default it tries again for about 0.15 s while another program, such as a virus scanner looking at what was
    /// just saved, holds it: a change of a setting must not be refused for that (folio-ij6).</summary>
    private FileRead ReadFile(bool retry = true)
    {
        try
        {
            byte[] bytes = retry ? SharedFile.ReadAllBytesRetrying(_filePath, _options.TransientPause) : SharedFile.ReadAllBytes(_filePath);
            return new FileRead(true, bytes, ContentHash.Compute(bytes));
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new FileRead(false, [], MissingHash);
        }
    }

    /// <summary>Re-reads the file and applies it. Returns true when the read failed and a retry was scheduled.</summary>
    private bool ProcessDisk(SettingsChangeSource source, bool force, List<Action> pending)
    {
        FileRead read;
        try
        {
            read = ReadFile(retry: force || _timer is null); // the timer comes back by itself, and nobody waits for the gate meanwhile
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!force && _timer is not null && _retries < _options.ReadRetries)
            {
                _retries++;
                _timer.Change(_options.Debounce, Timeout.InfiniteTimeSpan);
                return true;
            }

            _retries = 0;
            SetDiagnostics(
                [new SettingsDiagnostic(SettingsDiagnosticSeverity.Error, SettingsDiagnosticCode.UnreadableFile, null,
                    $"The settings file could not be read: {ex.Message}")],
                pending);
            return false;
        }

        _retries = 0;
        Interlocked.Increment(ref _fileReads);
        if (!force && read.Hash == _lastHash)
        {
            Interlocked.Increment(ref _unchangedSkips);
            return false;
        }

        _lastHash = read.Hash;
        Apply(SettingsSchema.Parse(read.Bytes, read.Exists, _migrations), source, pending);
        return false;
    }

    private void Apply(SettingsSchema.ParseResult parsed, SettingsChangeSource source, List<Action> pending)
    {
        if (parsed.Settings is not null)
        {
            FolioSettings old = _current;
            FolioSettings next = parsed.Settings;
            if (old != next)
            {
                Volatile.Write(ref _current, next);
                string[] keys = [.. SettingsSchema.All.Where(d => d.Differs(old, next)).Select(d => d.Path)];
                var args = new SettingsChangedEventArgs(old, next, source, keys);
                pending.Add(() => Changed?.Invoke(this, args));
            }
        }

        SetDiagnostics(parsed.Diagnostics, pending);
    }

    private void SetDiagnostics(IReadOnlyList<SettingsDiagnostic> diagnostics, List<Action> pending)
    {
        if (_diagnostics.SequenceEqual(diagnostics))
        {
            return;
        }

        Volatile.Write(ref _diagnostics, diagnostics);
        var args = new SettingsDiagnosticsChangedEventArgs(diagnostics);
        pending.Add(() => DiagnosticsChanged?.Invoke(this, args));
    }

    // ---- watching ----

    private void OnFileEvent(string? name, string? oldName)
    {
        if (IsSettingsFile(name) || IsSettingsFile(oldName))
        {
            Schedule(resetRetries: true);
        }
    }

    private bool IsSettingsFile(string? name) => PathIdentity.Equals(name, _fileName);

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
        List<Action> pending = [];
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            ProcessDisk(SettingsChangeSource.ExternalEdit, force: false, pending);
        }

        RaiseAll(pending, onWatcherThread: true);
    }

    private void RaiseAll(List<Action> pending, bool onWatcherThread)
    {
        foreach (Action raise in pending)
        {
            if (!onWatcherThread)
            {
                raise();
                continue;
            }

            try
            {
                raise();
            }
            catch (Exception ex) when (_options.SubscriberFailed is not null)
            {
                _options.SubscriberFailed(ex);
            }
        }
    }
}
