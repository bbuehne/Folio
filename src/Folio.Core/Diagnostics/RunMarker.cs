using System.Globalization;
using System.Text.Json;
using Folio.Core.IO;
using Folio.Core.Paths;

namespace Folio.Core.Diagnostics;

/// <summary>What the marker says about a previous run that did not end cleanly (ADR 0800).</summary>
/// <param name="StartedAt">When that run started, or null when the marker could not be read.</param>
/// <param name="ProcessId">Its process id, or null when unknown.</param>
/// <param name="Version">Its version, or null when unknown.</param>
/// <param name="CrashReportPath">The newest crash report written since it started, or null when none was (a hard kill, power loss).</param>
/// <param name="LogFilePath">The newest log file of that process, or null when none is found.</param>
public sealed record UncleanExit(DateTimeOffset? StartedAt, int? ProcessId, string? Version, string? CrashReportPath, string? LogFilePath);

/// <summary>
/// Detects that the previous primary did not exit cleanly (ADR 0800). The primary calls <see cref="Begin"/> once it has
/// won the single-instance election (only one primary per data directory exists, ADR 0041/0042) and
/// <see cref="EndClean"/> after its last store was written. A marker still present at the next <see cref="Begin"/>
/// means the process died: an unhandled exception, a hard kill, a power loss or a Windows restart that did not let it
/// exit. Unlike the abandoned single-instance mutex, the marker survives power loss.
/// </summary>
/// <remarks>Never throws for file problems: a marker that cannot be written only means a later crash goes unnoticed (logged by the caller).</remarks>
public sealed class RunMarker
{
    /// <summary>File name of the marker in <see cref="AppPaths.StateDirectory"/>.</summary>
    public const string FileName = "running.json";

    private readonly string _stateDirectory;
    private readonly string _crashDirectory;
    private readonly string _logsDirectory;

    /// <summary>Creates the marker for <paramref name="paths"/>. Does no I/O.</summary>
    public RunMarker(AppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _stateDirectory = paths.StateDirectory;
        _crashDirectory = paths.CrashDirectory;
        _logsDirectory = paths.LogsDirectory;
    }

    /// <summary>Full path of the marker file.</summary>
    public string MarkerPath => Path.Combine(_stateDirectory, FileName);

    /// <summary>Why the last <see cref="Begin"/> could not write the marker, or null.</summary>
    public string? WriteProblem { get; private set; }

    /// <summary>
    /// Reads the previous run's marker (if any) and writes this run's. Returns what is known about the previous run when
    /// it did not end cleanly, otherwise null.
    /// </summary>
    public UncleanExit? Begin(int processId, string version, DateTimeOffset now)
    {
        UncleanExit? previous = ReadPrevious();
        WriteProblem = null;
        try
        {
            Directory.CreateDirectory(_stateDirectory);
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                writer.WriteNumber("pid", processId);
                writer.WriteString("version", version);
                writer.WriteString("startedAt", now.ToString("O", CultureInfo.InvariantCulture));
                writer.WriteEndObject();
            }

            AtomicFile.WriteAllBytes(MarkerPath, stream.ToArray());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            WriteProblem = ex.Message;
        }

        return previous;
    }

    /// <summary>Removes the marker: this run ended cleanly. False when it could not be removed (the next start then reports a crash).</summary>
    public bool EndClean() => AtomicFile.TryDelete(MarkerPath);

    private UncleanExit? ReadPrevious()
    {
        string path = MarkerPath;
        byte[] bytes;
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            bytes = SharedFile.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Present but unreadable: still a run that did not end cleanly.
            return new UncleanExit(null, null, null, null, null);
        }

        DateTimeOffset? started = null;
        int? pid = null;
        string? version = null;
        try
        {
            using JsonDocument json = JsonDocument.Parse(bytes);
            JsonElement root = json.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("pid", out JsonElement p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out int id) && id > 0)
                {
                    pid = id;
                }

                if (root.TryGetProperty("version", out JsonElement v) && v.ValueKind == JsonValueKind.String)
                {
                    version = v.GetString();
                }

                if (root.TryGetProperty("startedAt", out JsonElement s) && s.ValueKind == JsonValueKind.String
                    && DateTimeOffset.TryParse(s.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset at))
                {
                    started = at;
                }
            }
        }
        catch (Exception ex) when (TolerantJson.IsMalformed(ex))
        {
            // A torn or foreign marker: the run still did not end cleanly; details unknown.
        }

        return new UncleanExit(started, pid, version, FindCrashReport(started), FindLogFile(pid));
    }

    private string? FindCrashReport(DateTimeOffset? since)
    {
        try
        {
            if (since is null || !Directory.Exists(_crashDirectory))
            {
                return null;
            }

            return new DirectoryInfo(_crashDirectory)
                .EnumerateFiles(CrashReport.FilePattern)
                .Where(f => f.LastWriteTimeUtc >= since.Value.UtcDateTime.AddSeconds(-2))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => f.FullName)
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private string? FindLogFile(int? pid)
    {
        try
        {
            if (pid is null || !Directory.Exists(_logsDirectory))
            {
                return null;
            }

            return new DirectoryInfo(_logsDirectory)
                .EnumerateFiles($"*-p{pid.Value.ToString(CultureInfo.InvariantCulture)}-*.log")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => f.FullName)
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
