using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Folio.Core.IO;
using Folio.Core.Paths;

namespace Folio.Core.Session;

/// <summary>
/// Where the app's auxiliary windows (the Settings window; see <see cref="Settings"/>) were last, by name, in
/// <see cref="AppPaths.WindowPlacementsFile"/> (folio-5vt). The main windows' placements stay in the session file
/// (ADR 0080, 0081); this is the same <see cref="WindowPlacement"/> model (DIPs, normal bounds, maximized state, the
/// monitor's work area) for windows that are not part of a session. Restoring goes through
/// <see cref="WindowPlacement.FitTo"/>, so a saved placement is always fully visible on a monitor that exists now.
/// <para>
/// Reading is tolerant: a missing, unreadable or corrupt file, or an entry without valid bounds, is "no placement".
/// Writing is atomic (<see cref="AtomicFile"/>) and never throws: a failed write returns false and the window simply
/// opens at its default placement next time. A file that exists but cannot be read is read again for a moment and then left alone:
/// writing would drop the other windows' entries (folio-yzu.4). Entries of other names and unknown fields are preserved on write.
/// Last writer wins across processes (the same data directory is not coordinated, as for the recent files, ADR 0060).
/// Thread safe.
/// </para>
/// </summary>
public sealed class WindowPlacementStore
{
    /// <summary>Name under which the Settings window's placement is kept.</summary>
    public const string Settings = "settings";

    private const int SchemaVersion = 1;

    private readonly string _filePath;
    private readonly object _gate = new();
    private readonly Action<TimeSpan>? _transientPause;

    public WindowPlacementStore(AppPaths paths)
        : this(paths, null)
    {
    }

    /// <param name="paths">Where the file is.</param>
    /// <param name="transientPause">Waits between attempts to read a file another program holds; null sleeps (tests pass their own).</param>
    internal WindowPlacementStore(AppPaths paths, Action<TimeSpan>? transientPause)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _transientPause = transientPause;
        _filePath = paths.WindowPlacementsFile;
    }

    /// <summary>Path of the persisted file.</summary>
    public string FilePath => _filePath;

    /// <summary>The stored placement of <paramref name="name"/>, or null when there is none (or it is invalid).</summary>
    public WindowPlacement? Get(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        lock (_gate)
        {
            return ReadWindows() is { } windows && windows[name] is JsonObject entry
                ? SessionJson.PlacementFromJson(entry)
                : null;
        }
    }

    /// <summary>The stored placement of <paramref name="name"/> fitted onto <paramref name="workAreas"/> (primary first), or null when none.</summary>
    public WindowPlacement? GetFitted(string name, IReadOnlyList<PlacementRect> workAreas)
    {
        ArgumentNullException.ThrowIfNull(workAreas);
        return Get(name)?.FitTo(workAreas);
    }

    /// <summary>Stores <paramref name="placement"/> for <paramref name="name"/>. Returns false when the placement is invalid or the write failed.</summary>
    public bool Set(string name, WindowPlacement placement)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(placement);
        if (!placement.Bounds.IsValid)
        {
            return false;
        }

        lock (_gate)
        {
            try
            {
                JsonObject windows = ReadWindowsForUpdate();
                windows[name] = SessionJson.PlacementToJson(placement);
                var root = new JsonObject { ["schemaVersion"] = SchemaVersion, ["windows"] = windows };
                Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
                byte[] bytes = Encoding.UTF8.GetBytes(root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                return AtomicFile.WriteAllBytes(_filePath, bytes);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>The stored entries; none when there is no file or it is not usable JSON (the next write replaces it).</summary>
    /// <exception cref="IOException">The file is there but cannot be read: nothing may be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The file is there but cannot be read: nothing may be written.</exception>
    private JsonObject ReadWindowsForUpdate()
    {
        try
        {
            return Windows(SharedFile.ReadAllBytesRetrying(_filePath, _transientPause)) ?? [];
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            return [];
        }
    }

    // Detached: the caller re-parents it.
    private static JsonObject? Windows(byte[] content) =>
        TolerantJson.Parse(content) is JsonObject root && root["windows"] is JsonObject windows ? (JsonObject)windows.DeepClone() : null;

    private JsonObject? ReadWindows()
    {
        try
        {
            return Windows(SharedFile.ReadAllBytes(_filePath));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
