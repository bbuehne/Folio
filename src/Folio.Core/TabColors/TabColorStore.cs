using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Folio.Core.IO;
using Folio.Core.Paths;

namespace Folio.Core.TabColors;

/// <summary>Kinds of problem <see cref="TabColorStore"/> reports.</summary>
public enum TabColorDiagnosticCode
{
    /// <summary>The file is not valid JSON or not an object; it was ignored (and is replaced by the next change, keeping a <c>.corrupt</c> copy).</summary>
    CorruptFile = 0,

    /// <summary>The file could not be read (locked, no access); it is left alone.</summary>
    UnreadableFile,

    /// <summary>One rule was unusable (no absolute path, unknown color) and was skipped.</summary>
    InvalidEntry,

    /// <summary>The file was written by a newer Folio; it was read best-effort.</summary>
    NewerSchema,

    /// <summary>The last write failed; the rules in memory are newer than the file.</summary>
    WriteFailed,
}

/// <summary>One problem found while loading or writing the tab color rules.</summary>
public sealed record TabColorDiagnostic(TabColorDiagnosticCode Code, string Message);

/// <summary>Options for <see cref="TabColorStore"/>.</summary>
public sealed class TabColorStoreOptions
{
    /// <summary>Called when a background write throws something other than an I/O or access error. Null: such exceptions are swallowed.</summary>
    public Action<Exception>? BackgroundFailure { get; init; }

    /// <summary>Waits between attempts to read a file another program holds; <see cref="Thread.Sleep(TimeSpan)"/> when null (tests).</summary>
    internal Action<TimeSpan>? TransientPause { get; init; }
}

/// <summary>
/// The tab color rules on folders and files (folio-7s4, ADR 0823), persisted to <see cref="AppPaths.TabColorsFile"/> in Folio's own
/// data folder, never inside the person's folders.
/// <para>
/// One rule per path (a folder or a file); identity is the normalized path compared without regard to case. Changes apply in memory at once
/// and schedule a coalesced background write; <see cref="Flush"/> (also run by <see cref="Dispose"/>) writes synchronously.
/// Writes are atomic (temp file in the same folder, then replace), so a reader sees the old or the new file. A missing file is no
/// rules. A corrupt file loads as no rules with a diagnostic and is left alone until the next change, which replaces it and keeps
/// a copy as <c>tab-colors.json.corrupt</c>. A file another program holds is read again for a moment; when it still cannot be read,
/// nothing is written until it was read and merged into the rules (<see cref="MergeUnreadFile"/>). Another process using the same data folder is not coordinated with: the last writer wins.
/// </para>
/// <para>
/// File format (schema 1): <c>{ "schemaVersion": 1, "rules": [ { "path": "C:\\repo", "color": "blue" } ] }</c>. The color is a string so a
/// later build can store an arbitrary <c>#RRGGBB</c> beside the palette ids (ADR 0823); this build reads palette ids only.
/// Unknown properties are ignored; a newer schema is read best-effort.
/// </para>
/// <para>Thread safe. <see cref="Changed"/> is raised synchronously on the thread that made the change (a thread-pool thread when a file
/// that was unreadable at start is merged), outside any lock.</para>
/// </summary>
public sealed class TabColorStore : IDisposable
{
    /// <summary>The schema this build writes.</summary>
    public const int SchemaVersion = 1;

    private const string CorruptSuffix = ".corrupt";

    private readonly string? _filePath;
    private readonly TabColorStoreOptions _options;
    private readonly object _gate = new();
    private readonly object _ioGate = new();
    private readonly Dictionary<string, TabColorRule> _rules = new(PathIdentity.Comparer);
    private IReadOnlyList<TabColorDiagnostic> _diagnostics = [];
    private long _version;
    private long _savedVersion;
    private bool _corruptOnDisk;
    private bool _unread; // the file exists and has never been read (guarded by _ioGate after construction)
    private int _flushQueued;
    private bool _disposed;
    private bool _closed; // the last write was tried: a queued one that comes later must not write (guarded by _ioGate)

    /// <summary>Loads <see cref="AppPaths.TabColorsFile"/> once, synchronously. Never throws for file problems; see <see cref="Diagnostics"/>.</summary>
    public TabColorStore(AppPaths paths, TabColorStoreOptions? options = null)
        : this(paths?.TabColorsFile ?? throw new ArgumentNullException(nameof(paths)), options)
    {
    }

    private TabColorStore(string? filePath, TabColorStoreOptions? options)
    {
        _filePath = filePath;
        _options = options ?? new TabColorStoreOptions();
        if (_filePath is not null)
        {
            Load();
        }
    }

    /// <summary>A store that keeps rules in memory only (tests, and an app with no data folder attached).</summary>
    public static TabColorStore InMemory() => new(filePath: null, options: null);

    /// <summary>The persisted file, or null for an in-memory store.</summary>
    public string? FilePath => _filePath;

    /// <summary>All rules, ordered by path. A fresh snapshot each call.</summary>
    public IReadOnlyList<TabColorRule> Rules
    {
        get
        {
            lock (_gate)
            {
                return [.. _rules.Values.OrderBy(r => r.Path, StringComparer.OrdinalIgnoreCase)];
            }
        }
    }

    /// <summary>Problems found while loading or writing. Empty when all is well.</summary>
    public IReadOnlyList<TabColorDiagnostic> Diagnostics => Volatile.Read(ref _diagnostics);

    /// <summary>Raised after the rules change. See the class remarks for threading.</summary>
    public event EventHandler? Changed;

    /// <summary>The rule set on exactly <paramref name="path"/> (a folder or a file, after normalization), or null.</summary>
    public TabColorRule? RuleAt(string? path)
    {
        if (TabColorRules.NormalizePath(path) is not { } key)
        {
            return null;
        }

        lock (_gate)
        {
            return _rules.GetValueOrDefault(key);
        }
    }

    /// <summary>
    /// Colors <paramref name="path"/>: every file inside it for a folder, the file itself for a file. Replaces a rule already on that
    /// path; rules on parents and children stay (a child's rule overrides a parent's only for what is inside the child).
    /// </summary>
    /// <exception cref="ArgumentException">The path is not absolute.</exception>
    public void SetRule(string path, TabColor color)
    {
        string key = TabColorRules.NormalizePath(path) ?? throw new ArgumentException($"A tab color path must be absolute, but was '{path}'.", nameof(path));
        _ = TabColorPalette.Get(color); // validates
        var rule = new TabColorRule(key, color);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_rules.TryGetValue(key, out TabColorRule? existing) && existing == rule)
            {
                return;
            }

            _rules[key] = rule;
            _version++;
        }

        Notify();
    }

    /// <summary>Removes the rule on exactly <paramref name="path"/>. Rules on parents and children stay. Returns false when there was none.</summary>
    public bool RemoveRule(string? path)
    {
        if (TabColorRules.NormalizePath(path) is not { } key)
        {
            return false;
        }

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_rules.Remove(key))
            {
                return false;
            }

            _version++;
        }

        Notify();
        return true;
    }

    /// <summary>
    /// Folio moved or renamed <paramref name="oldPath"/> to <paramref name="newPath"/> (a file or a folder): the rule on it and every
    /// rule inside it move along, so a renamed file keeps its color. A rule already at a target path is replaced. Returns how many moved.
    /// </summary>
    public int MoveRules(string oldPath, string newPath)
    {
        if (TabColorRules.NormalizePath(oldPath) is not { } from || TabColorRules.NormalizePath(newPath) is not { } to
            || PathIdentity.Equals(from, to))
        {
            return 0;
        }

        int moved;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            TabColorRule[] affected = [.. _rules.Values.Where(r => TabColorRules.IsSameOrInside(from, r.Path))];
            foreach (TabColorRule rule in affected)
            {
                _rules.Remove(rule.Path);
            }

            foreach (TabColorRule rule in affected)
            {
                string target = to + rule.Path[from.Length..];
                _rules[target] = rule with { Path = target };
            }

            moved = affected.Length;
            if (moved > 0)
            {
                _version++;
            }
        }

        if (moved > 0)
        {
            Notify();
        }

        return moved;
    }

    /// <summary>The color of a tab with this own color and file under the current rules (<see cref="TabColorRules.Resolve"/>).</summary>
    public TabColorResolution Resolve(TabColor? own, string? filePath)
    {
        if (own is { } color)
        {
            return new TabColorResolution(color, TabColorSource.Tab, null);
        }

        lock (_gate)
        {
            return TabColorRules.Resolve(null, filePath, _rules.Values);
        }
    }

    /// <summary>Writes pending changes now. True when nothing is pending, the store is in memory, or the write worked.</summary>
    public bool Flush()
    {
        if (_filePath is null)
        {
            return true;
        }

        bool merged = false;
        bool written;
        lock (_ioGate)
        {
            written = FlushLocked(_filePath, ref merged);
        }

        if (merged && !Volatile.Read(ref _disposed))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return written;
    }

    private bool FlushLocked(string filePath, ref bool merged)
    {
        lock (_gate)
        {
            if (_version == _savedVersion)
            {
                return true;
            }
        }

        if (_closed)
        {
            return false;
        }

        long version;
        try
        {
            if (_unread)
            {
                merged = MergeUnreadFile(filePath);
            }

            TabColorRule[] rules;
            lock (_gate)
            {
                version = _version;
                rules = [.. _rules.Values.OrderBy(r => r.Path, StringComparer.OrdinalIgnoreCase)];
            }

            WriteFile(filePath, rules);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetDiagnostics(Diagnostics.Where(d => d.Code != TabColorDiagnosticCode.WriteFailed).Append(
                new TabColorDiagnostic(TabColorDiagnosticCode.WriteFailed, $"The tab colors could not be saved: {ex.Message}")));
            return false;
        }

        _savedVersion = version;
        _corruptOnDisk = false;
        SetDiagnostics(Diagnostics.Where(d => d.Code != TabColorDiagnosticCode.WriteFailed));
        return true;
    }

    /// <summary>Flushes pending changes. The store rejects further changes afterwards and writes nothing more.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        Flush();
        lock (_ioGate)
        {
            _closed = true;
        }
    }

    private void Notify()
    {
        ScheduleFlush();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void ScheduleFlush()
    {
        if (_filePath is null || Interlocked.Exchange(ref _flushQueued, 1) != 0)
        {
            return;
        }

        ThreadPool.QueueUserWorkItem(_ =>
        {
            Interlocked.Exchange(ref _flushQueued, 0);
            try
            {
                Flush();
            }
            catch (Exception ex) when (_options.BackgroundFailure is not null)
            {
                _options.BackgroundFailure(ex);
            }
        });
    }

    private void SetDiagnostics(IEnumerable<TabColorDiagnostic> diagnostics) => Volatile.Write(ref _diagnostics, diagnostics.ToArray());

    // ---- load ----

    private void Load()
    {
        byte[] bytes;
        try
        {
            bytes = SharedFile.ReadAllBytesRetrying(_filePath!, _options.TransientPause);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Unreadable is not corrupt: it is not replaced by a backup copy.
            _unread = true;
            SetDiagnostics([new TabColorDiagnostic(TabColorDiagnosticCode.UnreadableFile, $"The tab colors could not be read: {ex.Message}")]);
            return;
        }

        SetDiagnostics(Parse(bytes, _rules));
    }

    /// <summary>
    /// The file could not be read at start and is about to be written: reads it now and adds its rules, so healthy rules are never
    /// replaced by fewer. A path colored since keeps the new color; a rule removed or moved while the file was unreadable is not
    /// known to have been in it and comes back. Returns whether a rule was added.
    /// </summary>
    /// <exception cref="IOException">Still unreadable: nothing may be written.</exception>
    /// <exception cref="UnauthorizedAccessException">Still unreadable: nothing may be written.</exception>
    private bool MergeUnreadFile(string filePath)
    {
        var fromFile = new Dictionary<string, TabColorRule>(PathIdentity.Comparer);
        List<TabColorDiagnostic> problems = [];
        try
        {
            problems = Parse(SharedFile.ReadAllBytesRetrying(filePath, _options.TransientPause), fromFile);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // Deleted since: there is nothing left to keep.
        }

        bool added = false;
        lock (_gate)
        {
            foreach ((string path, TabColorRule rule) in fromFile)
            {
                added |= _rules.TryAdd(path, rule);
            }
        }

        _unread = false;
        SetDiagnostics(problems);
        return added;
    }

    /// <summary>Reads the file's content into <paramref name="rules"/> and says what was wrong with it. Sets <see cref="_corruptOnDisk"/>.</summary>
    private List<TabColorDiagnostic> Parse(byte[] bytes, Dictionary<string, TabColorRule> rules)
    {
        List<TabColorDiagnostic> problems = [];
        JsonNode? root;
        try
        {
            root = TolerantJson.Parse(bytes);
        }
        catch (JsonException ex)
        {
            root = null;
            problems.Add(new TabColorDiagnostic(TabColorDiagnosticCode.CorruptFile, $"The tab colors file is not valid JSON and was ignored: {ex.Message}"));
        }

        if (root is JsonObject obj)
        {
            if (obj["schemaVersion"] is JsonValue v && v.TryGetValue(out int version) && version > SchemaVersion)
            {
                problems.Add(new TabColorDiagnostic(TabColorDiagnosticCode.NewerSchema, $"The tab colors were written by a newer Folio (schema {version}); they were read best-effort."));
            }

            if (obj["rules"] is JsonArray array)
            {
                foreach (JsonNode? node in array)
                {
                    if (ReadRule(node) is { } rule)
                    {
                        rules[rule.Path] = rule;
                    }
                    else
                    {
                        problems.Add(new TabColorDiagnostic(TabColorDiagnosticCode.InvalidEntry, "A tab color rule had no usable absolute path or color and was skipped."));
                    }
                }
            }
            else if (obj["rules"] is not null)
            {
                problems.Add(new TabColorDiagnostic(TabColorDiagnosticCode.InvalidEntry, "'rules' is not an array and was ignored."));
            }
        }
        else if (problems.Count == 0)
        {
            problems.Add(new TabColorDiagnostic(TabColorDiagnosticCode.CorruptFile, "The tab colors file is not a JSON object and was ignored."));
        }

        _corruptOnDisk = problems.Any(p => p.Code == TabColorDiagnosticCode.CorruptFile);
        return problems;
    }

    private static TabColorRule? ReadRule(JsonNode? node)
    {
        if (node is not JsonObject item)
        {
            return null;
        }

        string? path = TabColorRules.NormalizePath(item["path"] is JsonValue p && p.TryGetValue(out string? s) ? s : null);
        TabColor? color = TabColorPalette.ParseOrNull(item["color"] is JsonValue c && c.TryGetValue(out string? t) ? t : null);
        if (path is null || color is null)
        {
            return null;
        }

        return new TabColorRule(path, color.Value);

    }

    // ---- write ----

    private void WriteFile(string filePath, TabColorRule[] rules)
    {
        var array = new JsonArray();
        foreach (TabColorRule rule in rules)
        {
            array.Add(new JsonObject
            {
                ["path"] = rule.Path,
                ["color"] = TabColorPalette.ToId(rule.Color),
            });
        }

        var root = new JsonObject { ["schemaVersion"] = SchemaVersion, ["rules"] = array };
        byte[] data = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            .GetBytes(root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine);

        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        if (_corruptOnDisk)
        {
            try
            {
                File.Copy(filePath, filePath + CorruptSuffix, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The backup is a courtesy.
            }
        }

        AtomicFile.WriteAllBytes(filePath, data);
    }
}
