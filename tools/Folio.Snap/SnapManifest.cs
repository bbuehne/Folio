using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Folio.Core.Ipc;

namespace Folio.Snap;

/// <summary>One input file of a shot: a fixture to copy, or bytes to write (for inputs that are not fixtures, such as
/// a deliberately damaged file). Exactly one of <see cref="Path"/> and <see cref="Base64"/> is set.</summary>
internal sealed class SnapFileSpec
{
    /// <summary>File to copy; relative paths resolve against the manifest's folder. The original is only read.</summary>
    public string? Path { get; init; }

    /// <summary>File name of the copy (default: the original's name, or required with <see cref="Base64"/>).</summary>
    public string? Name { get; init; }

    /// <summary>Exact bytes of a generated input.</summary>
    public string? Base64 { get; init; }
}

/// <summary>Seeds the session Folio restores at startup so its restore notice appears (the shot captures that dialog, not
/// a window). Each list adds tabs to the saved session; the notice is built by Folio from what it finds on restore.</summary>
internal sealed class SnapRestoreNoticeSpec
{
    /// <summary>File names (in the shot's input folder) of clean tabs whose files no longer exist when Folio starts.</summary>
    public string[]? MissingFiles { get; init; }

    /// <summary>Files with unsaved changes whose hot-exit buffer is damaged, so the changes cannot be restored.</summary>
    public SnapFileSpec[]? LostBuffers { get; init; }

    /// <summary>Files with unsaved changes (intact buffer) that were changed on disk while Folio was closed.</summary>
    public SnapFileSpec[]? ChangedFiles { get; init; }
}

internal sealed class SnapShotSpec
{
    public required string Name { get; init; }

    public SnapFileSpec[]? Files { get; init; }

    /// <summary>
    /// Files copied beside the opened files but not opened: data a document reads by relative path (a chart's
    /// <c>data/cars.csv</c>). <see cref="SnapFileSpec.Name"/> may be a relative path with <c>/</c> separators.
    /// </summary>
    public SnapFileSpec[]? SupportFiles { get; init; }

    public SnapRestoreNoticeSpec? RestoreNotice { get; init; }

    public string? ViewMode { get; init; }

    public int? Width { get; init; }

    public int? Height { get; init; }

    public string[]? Themes { get; init; }
}

internal sealed class SnapDefaultsSpec
{
    public int? Width { get; init; }

    public int? Height { get; init; }

    public string[]? Themes { get; init; }
}

internal sealed class SnapManifestSpec
{
    public required int Version { get; init; }

    public SnapDefaultsSpec? Defaults { get; init; }

    public required SnapShotSpec[] Shots { get; init; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(SnapManifestSpec))]
internal sealed partial class SnapJsonContext : JsonSerializerContext;

/// <summary>A resolved input: copy <see cref="SourcePath"/> or write <see cref="Bytes"/> as <see cref="FileName"/>.</summary>
internal sealed record SnapInput(string FileName, string? SourcePath, byte[]? Bytes);

/// <summary>A validated restore-notice seed: see <see cref="SnapRestoreNoticeSpec"/>.</summary>
internal sealed record SnapRestoreNotice(
    IReadOnlyList<string> MissingFiles, IReadOnlyList<SnapInput> LostBuffers, IReadOnlyList<SnapInput> ChangedFiles);

/// <summary>A validated shot. A shot with a <see cref="RestoreNotice"/> captures the restore dialog of its own Folio
/// process (its data directory is seeded with a session) instead of a window.</summary>
internal sealed record SnapShot(
    string Name, IReadOnlyList<SnapInput> Inputs, AutomationViewMode? ViewMode, int Width, int Height, IReadOnlyList<AutomationTheme> Themes)
{
    public SnapRestoreNotice? RestoreNotice { get; init; }

    /// <summary>Copied into the shot's folder (<see cref="SnapInput.FileName"/> is a relative path there), never opened.</summary>
    public IReadOnlyList<SnapInput> SupportFiles { get; init; } = [];
}

/// <summary>
/// The shot list for one Folio.Snap run (ADR 0113). JSON, comments allowed, unknown properties rejected:
/// <code>
/// { "version": 1,
///   "defaults": { "width": 1280, "height": 800, "themes": ["light", "dark"] },
///   "shots": [ { "name": "markdown-alerts", "files": [ { "path": "../../fixtures/markdown/alerts.md" } ], "viewMode": "raw" } ] }
/// </code>
/// </summary>
internal sealed partial class SnapManifest
{
    public const int SupportedVersion = 1;
    public const int DefaultWidth = 1280;
    public const int DefaultHeight = 800;

    private SnapManifest(IReadOnlyList<SnapShot> shots)
    {
        Shots = shots;
    }

    public IReadOnlyList<SnapShot> Shots { get; }

    /// <exception cref="SnapException">The file is missing, not valid JSON, or invalid.</exception>
    public static SnapManifest Load(string manifestPath)
    {
        string fullPath = System.IO.Path.GetFullPath(manifestPath);
        string json;
        try
        {
            json = File.ReadAllText(fullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SnapException($"Cannot read the manifest '{fullPath}': {ex.Message}");
        }

        return Parse(json, System.IO.Path.GetDirectoryName(fullPath)!);
    }

    /// <param name="baseDirectory">Folder that relative file paths resolve against (the manifest's folder).</param>
    public static SnapManifest Parse(string json, string baseDirectory)
    {
        SnapManifestSpec spec;
        try
        {
            spec = JsonSerializer.Deserialize(json, SnapJsonContext.Default.SnapManifestSpec)
                ?? throw new SnapException("The manifest is empty (null).");
        }
        catch (JsonException ex)
        {
            throw new SnapException($"The manifest is not valid: {ex.Message}");
        }

        if (spec.Version != SupportedVersion)
        {
            throw new SnapException($"Manifest version {spec.Version} is not supported; use {SupportedVersion}.");
        }

        if (spec.Shots.Length == 0)
        {
            throw new SnapException("The manifest lists no shots.");
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var shots = new List<SnapShot>(spec.Shots.Length);
        foreach (SnapShotSpec shot in spec.Shots)
        {
            if (shot is null)
            {
                throw new SnapException("shots must not contain null.");
            }

            if (!ShotName().IsMatch(shot.Name))
            {
                throw new SnapException($"Shot name '{shot.Name}' must be lowercase letters, digits and dashes (it becomes a file name).");
            }

            if (!names.Add(shot.Name))
            {
                throw new SnapException($"Shot name '{shot.Name}' is used twice.");
            }

            string where = $"shot '{shot.Name}'";
            SnapFileSpec[] files = shot.Files ?? [];
            if (files.Length > AutomationProtocol.MaxPaths)
            {
                throw new SnapException($"{where}: at most {AutomationProtocol.MaxPaths} files.");
            }

            var inputs = new List<SnapInput>(files.Length);
            var fileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SnapFileSpec file in files)
            {
                SnapInput input = ResolveInput(file, baseDirectory, where);
                if (!fileNames.Add(input.FileName))
                {
                    throw new SnapException($"{where}: two files are named '{input.FileName}'.");
                }

                inputs.Add(input);
            }

            var supportFiles = new List<SnapInput>();
            foreach (SnapFileSpec support in shot.SupportFiles ?? [])
            {
                SnapInput input = ResolveSupportFile(support, baseDirectory, where);
                if (!fileNames.Add(input.FileName))
                {
                    throw new SnapException($"{where}: two files are named '{input.FileName}'.");
                }

                supportFiles.Add(input);
            }

            SnapRestoreNotice? restoreNotice = null;
            if (shot.RestoreNotice is { } noticeSpec)
            {
                if (files.Length > 0 || supportFiles.Count > 0 || shot.ViewMode is not null)
                {
                    throw new SnapException($"{where}: a restoreNotice shot captures a dialog; it takes no files or viewMode.");
                }

                restoreNotice = ResolveRestoreNotice(noticeSpec, baseDirectory, where);
            }

            AutomationViewMode? viewMode = shot.ViewMode switch
            {
                null => null,
                "raw" => AutomationViewMode.Raw,
                "rendered" => AutomationViewMode.Rendered,
                "split" => AutomationViewMode.Split,
                _ => throw new SnapException($"{where}: viewMode '{shot.ViewMode}' is not one of raw, rendered, split."),
            };

            int width = shot.Width ?? spec.Defaults?.Width ?? DefaultWidth;
            int height = shot.Height ?? spec.Defaults?.Height ?? DefaultHeight;
            if (width is < AutomationProtocol.MinWindowWidth or > AutomationProtocol.MaxWindowWidth
                || height is < AutomationProtocol.MinWindowHeight or > AutomationProtocol.MaxWindowHeight)
            {
                throw new SnapException(
                    $"{where}: size {width}x{height} is outside {AutomationProtocol.MinWindowWidth}x{AutomationProtocol.MinWindowHeight}.." +
                    $"{AutomationProtocol.MaxWindowWidth}x{AutomationProtocol.MaxWindowHeight}.");
            }

            string[] themeNames = shot.Themes ?? spec.Defaults?.Themes ?? ["light", "dark"];
            if (themeNames.Length == 0)
            {
                throw new SnapException($"{where}: themes is empty.");
            }

            var themes = new List<AutomationTheme>();
            foreach (string theme in themeNames)
            {
                AutomationTheme parsed = theme switch
                {
                    "light" => AutomationTheme.Light,
                    "dark" => AutomationTheme.Dark,
                    _ => throw new SnapException($"{where}: theme '{theme}' is not light or dark."),
                };
                if (themes.Contains(parsed))
                {
                    throw new SnapException($"{where}: theme '{theme}' is listed twice.");
                }

                themes.Add(parsed);
            }

            shots.Add(new SnapShot(shot.Name, inputs, viewMode, width, height, themes) { RestoreNotice = restoreNotice, SupportFiles = supportFiles });
        }

        return new SnapManifest(shots);
    }

    /// <summary>The output file of a shot in a theme: <c>&lt;name&gt;-light.png</c> / <c>&lt;name&gt;-dark.png</c>.</summary>
    public static string OutputFileName(string shotName, AutomationTheme theme) =>
        $"{shotName}-{(theme == AutomationTheme.Dark ? "dark" : "light")}.png";

    /// <summary>
    /// A support file: copied from <see cref="SnapFileSpec.Path"/> to <see cref="SnapFileSpec.Name"/> (default: the
    /// original's name), a relative path below the shot's folder whose every <c>/</c>-separated segment is a plain file
    /// name, so nothing is written outside the folder.
    /// </summary>
    private static SnapInput ResolveSupportFile(SnapFileSpec? file, string baseDirectory, string where)
    {
        if (file is null)
        {
            throw new SnapException($"{where}: supportFiles must not contain null.");
        }

        if (file.Path is null || file.Base64 is not null)
        {
            throw new SnapException($"{where}: each support file needs a 'path' (and no 'base64').");
        }

        string source = System.IO.Path.GetFullPath(file.Path, baseDirectory);
        if (!File.Exists(source))
        {
            throw new SnapException($"{where}: the file '{source}' does not exist.");
        }

        string name = file.Name ?? System.IO.Path.GetFileName(source);
        string[] segments = name.Split('/');
        if (segments.Any(s => s.Length == 0 || s is "." or ".." || s.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0))
        {
            throw new SnapException($"{where}: '{name}' is not a valid relative file path for a support file.");
        }

        return new SnapInput(string.Join(System.IO.Path.DirectorySeparatorChar, segments), source, null);
    }

    private static SnapRestoreNotice ResolveRestoreNotice(SnapRestoreNoticeSpec spec, string baseDirectory, string where)
    {
        string[] missing = spec.MissingFiles ?? [];
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in missing)
        {
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 || name is "." or "..")
            {
                throw new SnapException($"{where}: '{name}' is not a valid file name in restoreNotice.missingFiles.");
            }

            if (!names.Add(name))
            {
                throw new SnapException($"{where}: two restoreNotice files are named '{name}'.");
            }
        }

        SnapInput[] Resolve(SnapFileSpec[]? files)
        {
            var inputs = new List<SnapInput>();
            foreach (SnapFileSpec file in files ?? [])
            {
                SnapInput input = ResolveInput(file, baseDirectory, where);
                if (!names.Add(input.FileName))
                {
                    throw new SnapException($"{where}: two restoreNotice files are named '{input.FileName}'.");
                }

                inputs.Add(input);
            }

            return [.. inputs];
        }

        SnapInput[] lost = Resolve(spec.LostBuffers);
        SnapInput[] changed = Resolve(spec.ChangedFiles);
        if (names.Count == 0)
        {
            throw new SnapException($"{where}: restoreNotice lists nothing (give missingFiles, lostBuffers or changedFiles).");
        }

        if (names.Count > AutomationProtocol.MaxPaths)
        {
            throw new SnapException($"{where}: at most {AutomationProtocol.MaxPaths} restoreNotice files.");
        }

        return new SnapRestoreNotice(missing, lost, changed);
    }

    private static SnapInput ResolveInput(SnapFileSpec file, string baseDirectory, string where)
    {
        if (file is null)
        {
            throw new SnapException($"{where}: files must not contain null.");
        }

        if ((file.Path is null) == (file.Base64 is null))
        {
            throw new SnapException($"{where}: each file needs exactly one of 'path' and 'base64'.");
        }

        if (file.Name is not null && (file.Name.Length == 0 || file.Name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 || file.Name is "." or ".."))
        {
            throw new SnapException($"{where}: '{file.Name}' is not a valid file name.");
        }

        if (file.Base64 is not null)
        {
            if (file.Name is null)
            {
                throw new SnapException($"{where}: a 'base64' file needs a 'name'.");
            }

            try
            {
                return new SnapInput(file.Name, null, Convert.FromBase64String(file.Base64));
            }
            catch (FormatException)
            {
                throw new SnapException($"{where}: the base64 of '{file.Name}' is not valid.");
            }
        }

        string source = System.IO.Path.GetFullPath(file.Path!, baseDirectory);
        if (!File.Exists(source))
        {
            throw new SnapException($"{where}: the file '{source}' does not exist.");
        }

        return new SnapInput(file.Name ?? System.IO.Path.GetFileName(source), source, null);
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex ShotName();
}

/// <summary>A Folio.Snap failure with a message for the user (exit code 1, or 2 for usage errors).</summary>
internal sealed class SnapException : Exception
{
    public SnapException()
    {
    }

    public SnapException(string message)
        : base(message)
    {
    }

    public SnapException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
