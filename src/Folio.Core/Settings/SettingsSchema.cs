using ChangeMarksMode = Folio.Core.Bridge.Protocol.ChangeMarksMode;
using WatchMode = Folio.Core.Changes.WatchMode;
using System.Text.Json;
using System.Text.Json.Nodes;
using Folio.Core.IO;

namespace Folio.Core.Settings;

/// <summary>
/// One step that upgrades a settings tree from <see cref="FromVersion"/> to <c>FromVersion + 1</c>.
/// The step edits the JSON tree in place (rename, move or drop keys); the loader stamps the new version.
/// </summary>
public sealed record SettingsMigration(int FromVersion, Action<JsonObject> Apply);

/// <summary>
/// The schema: one descriptor per settings key (its JSON path, how to read, validate and write it),
/// plus the migration chain. Adding a setting means one property on the record and one
/// <c>Add</c> line here. This is the only place that knows the JSON key names.
/// </summary>
internal static class SettingsSchema
{
    public const string SchemaVersionKey = "schemaVersion";

    /// <summary>
    /// A file without <c>schemaVersion</c> is version 0 (hand-written or from before versioning).
    /// Its key layout equals version 1, so the only step is stamping the version.
    /// </summary>
    public static IReadOnlyList<SettingsMigration> DefaultMigrations { get; } = [new SettingsMigration(0, _ => { })];

    /// <summary>The key of the watch mode new tabs start in (ADR 0838).</summary>
    public const string WatchModeDefaultKey = "watchMode.default";

    /// <summary>
    /// The boolean key <see cref="WatchModeDefaultKey"/> replaced (ADR 0838). Settings no longer read it (dropped in 0.9.13,
    /// folio-q81.3); only the start-up migration <see cref="SettingsStore.MigrateLegacyWatchMode"/> converts it once, and
    /// <c>ResetToDefault</c> removes it with the new key (otherwise the migration would revive it at the next start).
    /// </summary>
    public const string LegacyAutoReloadKey = "autoReloadWhenClean";

    public static IReadOnlyList<SettingDescriptor> All { get; } = BuildDescriptors();

    /// <summary>Keys an older Folio wrote for a setting, by the setting's current key: resetting the setting removes them too.</summary>
    public static IReadOnlyDictionary<string, string[][]> LegacyKeys { get; } = new Dictionary<string, string[][]>(StringComparer.Ordinal)
    {
        [WatchModeDefaultKey] = [[LegacyAutoReloadKey]],
    };

    private static List<SettingDescriptor> BuildDescriptors()
    {
        List<SettingDescriptor> list = [];

        list.Add(new SettingDescriptor<ThemeMode>("theme", s => s.Theme, (s, v) => s with { Theme = v }, Parsers.Enum<ThemeMode>, Writers.Enum));
        list.Add(new SettingDescriptor<WatchMode>(WatchModeDefaultKey, s => s.WatchModeDefault, (s, v) => s with { WatchModeDefault = v }, Parsers.Enum<WatchMode>, Writers.Enum));
        list.Add(new SettingDescriptor<bool>("hotExit", s => s.HotExit, (s, v) => s with { HotExit = v }, Parsers.Bool, Writers.Bool));

        list.Add(new SettingDescriptor<DefaultViewMode>("view.defaultMode", s => s.View.DefaultMode, (s, v) => s with { View = s.View with { DefaultMode = v } }, Parsers.Enum<DefaultViewMode>, Writers.Enum));

        list.Add(new SettingDescriptor<double>("display.interfaceScale", s => s.Display.InterfaceScale, (s, v) => s with { Display = s.Display with { InterfaceScale = v } }, Parsers.Double(DisplaySettings.MinInterfaceScale, DisplaySettings.MaxInterfaceScale), Writers.Double));
        list.Add(new SettingDescriptor<bool>("display.colorTabsByRepository", s => s.Display.ColorTabsByRepository, (s, v) => s with { Display = s.Display with { ColorTabsByRepository = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("display.followWindowsTextSize", s => s.Display.FollowWindowsTextSize, (s, v) => s with { Display = s.Display with { FollowWindowsTextSize = v } }, Parsers.Bool, Writers.Bool));

        list.Add(new SettingDescriptor<bool>("git.status", s => s.Git.Status, (s, v) => s with { Git = s.Git with { Status = v } }, Parsers.Bool, Writers.Bool));

        list.Add(new SettingDescriptor<IssueIdSource>("issues.source", s => s.Issues.Source, (s, v) => s with { Issues = s.Issues with { Source = v } }, Parsers.Enum<IssueIdSource>, Writers.Enum));
        list.Add(new SettingDescriptor<string>("issues.otherDocuments", s => s.Issues.OtherDocuments, (s, v) => s with { Issues = s.Issues with { OtherDocuments = v } }, Parsers.Text(IssueSettings.MaxProjectLength, v => v.Length == 0 || Issues.Eponine.EponineList.IsProject(v) ? null : "expected the id of a project"), Writers.Text));

        list.Add(new SettingDescriptor<bool>("autosave.enabled", s => s.Autosave.Enabled, (s, v) => s with { Autosave = s.Autosave with { Enabled = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<int>("autosave.delayMs", s => s.Autosave.DelayMs, (s, v) => s with { Autosave = s.Autosave with { DelayMs = v } }, Parsers.Int(AutosaveSettings.MinDelayMs, AutosaveSettings.MaxDelayMs), Writers.Int));

        list.Add(new SettingDescriptor<bool>("markdown.allowRemoteContent", s => s.Markdown.AllowRemoteContent, (s, v) => s with { Markdown = s.Markdown with { AllowRemoteContent = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("markdown.customCss", s => s.Markdown.CustomCss, (s, v) => s with { Markdown = s.Markdown with { CustomCss = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("html.scriptsEnabledByDefault", s => s.Html.ScriptsEnabledByDefault, (s, v) => s with { Html = s.Html with { ScriptsEnabledByDefault = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("html.allowRemoteContent", s => s.Html.AllowRemoteContent, (s, v) => s with { Html = s.Html with { AllowRemoteContent = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<StringListSetting>("html.openLinksWithoutAsking", s => s.Html.OpenLinksWithoutAsking, (s, v) => s with { Html = s.Html with { OpenLinksWithoutAsking = v } }, Parsers.StringList(Folio.Core.Preview.ExternalLink.MaxSites, Folio.Core.Preview.ExternalLink.MaxSiteLength, Folio.Core.Preview.ExternalLink.ValidateSite, StringComparer.OrdinalIgnoreCase), Writers.StringList));

        list.Add(new SettingDescriptor<bool>("editor.wordWrap", s => s.Editor.WordWrap, (s, v) => s with { Editor = s.Editor with { WordWrap = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("editor.minimap", s => s.Editor.Minimap, (s, v) => s with { Editor = s.Editor with { Minimap = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("editor.lineNumbers", s => s.Editor.LineNumbers, (s, v) => s with { Editor = s.Editor with { LineNumbers = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<int>("editor.fontSize", s => s.Editor.FontSize, (s, v) => s with { Editor = s.Editor with { FontSize = v } }, Parsers.Int(EditorSettings.MinFontSize, EditorSettings.MaxFontSize), Writers.Int));
        list.Add(new SettingDescriptor<double>("editor.zoom", s => s.Editor.Zoom, (s, v) => s with { Editor = s.Editor with { Zoom = v } }, Parsers.Double(EditorSettings.MinZoom, EditorSettings.MaxZoom), Writers.Double));
        list.Add(new SettingDescriptor<ChangeMarksMode>("editor.changeMarks", s => s.Editor.ChangeMarks, (s, v) => s with { Editor = s.Editor with { ChangeMarks = v } }, Parsers.Enum<ChangeMarksMode>, Writers.Enum));

        list.Add(new SettingDescriptor<long>("largeFile.previewThresholdBytes", s => s.LargeFile.PreviewThresholdBytes, (s, v) => s with { LargeFile = s.LargeFile with { PreviewThresholdBytes = v } }, Parsers.Long(LargeFileSettings.MinPreviewThresholdBytes, LargeFileSettings.MaxPreviewThresholdBytes), Writers.Long));

        list.Add(new SettingDescriptor<bool>("fileAssociations.markdown", s => s.FileAssociations.Markdown, (s, v) => s with { FileAssociations = s.FileAssociations with { Markdown = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("fileAssociations.html", s => s.FileAssociations.Html, (s, v) => s with { FileAssociations = s.FileAssociations with { Html = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("fileAssociations.latex", s => s.FileAssociations.Latex, (s, v) => s with { FileAssociations = s.FileAssociations with { Latex = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("fileAssociations.text", s => s.FileAssociations.Text, (s, v) => s with { FileAssociations = s.FileAssociations with { Text = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("fileAssociations.folders", s => s.FileAssociations.Folders, (s, v) => s with { FileAssociations = s.FileAssociations with { Folders = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("fileAssociations.askToMakeDefault", s => s.FileAssociations.AskToMakeDefault, (s, v) => s with { FileAssociations = s.FileAssociations with { AskToMakeDefault = v } }, Parsers.Bool, Writers.Bool));

        list.Add(new SettingDescriptor<PrintPageSize>("print.pageSize", s => s.Print.PageSize, (s, v) => s with { Print = s.Print with { PageSize = v } }, Parsers.Enum<PrintPageSize>, Writers.Enum));
        list.Add(new SettingDescriptor<PrintOrientation>("print.orientation", s => s.Print.Orientation, (s, v) => s with { Print = s.Print with { Orientation = v } }, Parsers.Enum<PrintOrientation>, Writers.Enum));
        list.Add(new SettingDescriptor<int>("print.marginMm", s => s.Print.MarginMm, (s, v) => s with { Print = s.Print with { MarginMm = v } }, Parsers.Int(PrintSettings.MinMarginMm, PrintSettings.MaxMarginMm), Writers.Int));
        list.Add(new SettingDescriptor<bool>("print.backgrounds", s => s.Print.Backgrounds, (s, v) => s with { Print = s.Print with { Backgrounds = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("print.headerAndFooter", s => s.Print.HeaderAndFooter, (s, v) => s with { Print = s.Print with { HeaderAndFooter = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<PrintTheme>("print.theme", s => s.Print.Theme, (s, v) => s with { Print = s.Print with { Theme = v } }, Parsers.Enum<PrintTheme>, Writers.Enum));

        list.Add(new SettingDescriptor<bool>("updates.checkOnStartup", s => s.Updates.CheckOnStartup, (s, v) => s with { Updates = s.Updates with { CheckOnStartup = v } }, Parsers.Bool, Writers.Bool));

        list.Add(new SettingDescriptor<bool>("shell.folioOnPath", s => s.Shell.FolioOnPath, (s, v) => s with { Shell = s.Shell with { FolioOnPath = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("shell.explorerPreview", s => s.Shell.ExplorerPreview, (s, v) => s with { Shell = s.Shell with { ExplorerPreview = v } }, Parsers.Bool, Writers.Bool));

        list.Add(new SettingDescriptor<bool>("history.enabled", s => s.History.Enabled, (s, v) => s with { History = s.History with { Enabled = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<int>("history.maxAgeDays", s => s.History.MaxAgeDays, (s, v) => s with { History = s.History with { MaxAgeDays = v } }, Parsers.Int(HistorySettings.MinMaxAgeDays, HistorySettings.MaxMaxAgeDays), Writers.Int));
        list.Add(new SettingDescriptor<int>("history.maxVersionsPerFile", s => s.History.MaxVersionsPerFile, (s, v) => s with { History = s.History with { MaxVersionsPerFile = v } }, Parsers.Int(HistorySettings.MinMaxVersionsPerFile, HistorySettings.MaxMaxVersionsPerFile), Writers.Int));
        list.Add(new SettingDescriptor<long>("history.maxTotalBytes", s => s.History.MaxTotalBytes, (s, v) => s with { History = s.History with { MaxTotalBytes = v } }, Parsers.Long(HistorySettings.MinMaxTotalBytes, HistorySettings.MaxMaxTotalBytes), Writers.Long));

        list.Add(new SettingDescriptor<StringListSetting>("history.exclude", s => s.History.Exclude, (s, v) => s with { History = s.History with { Exclude = v } }, Parsers.StringList(HistorySettings.MaxExcludePatterns, HistorySettings.MaxExcludePatternLength, Folio.Core.History.HistoryExclusions.ValidatePattern, StringComparer.OrdinalIgnoreCase), Writers.StringList));

        list.Add(new SettingDescriptor<StringListSetting>("search.excludedFolders", s => s.Search.ExcludedFolders, (s, v) => s with { Search = s.Search with { ExcludedFolders = v } }, Parsers.StringList(Folio.Core.Workspace.WorkspaceDefaults.MaxExcludedFolders, Folio.Core.Workspace.WorkspaceDefaults.MaxExcludedFolderNameLength, Folio.Core.Workspace.WorkspaceDefaults.ValidateFolderName, StringComparer.OrdinalIgnoreCase), Writers.StringList));

        list.Add(new SettingDescriptor<bool>("connections.claudeSessions", s => s.Connections.ClaudeSessions, (s, v) => s with { Connections = s.Connections with { ClaudeSessions = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("connections.inboxToasts", s => s.Connections.InboxToasts, (s, v) => s with { Connections = s.Connections with { InboxToasts = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<bool>("connections.openRequests", s => s.Connections.OpenRequests, (s, v) => s with { Connections = s.Connections with { OpenRequests = v } }, Parsers.Bool, Writers.Bool));
        list.Add(new SettingDescriptor<StringListSetting>("connections.openRequestFolders", s => s.Connections.OpenRequestFolders, (s, v) => s with { Connections = s.Connections with { OpenRequestFolders = v } }, Parsers.StringList(Folio.Core.OpenRequests.OpenRequestFolders.MaxCount, Folio.Core.OpenRequests.OpenFileRequestFormat.MaxPathLength, Folio.Core.OpenRequests.OpenRequestFolders.Validate, Folio.Core.OpenRequests.OpenRequestFolders.Comparer), Writers.StringList));

        // One value for all commands: command ids contain dots, so they are names inside this object and never parts of the path (ADR 0866).
        list.Add(new SettingDescriptor<ShortcutOverrides>("keyboard.shortcuts", s => s.Keyboard.Shortcuts, (s, v) => s with { Keyboard = s.Keyboard with { Shortcuts = v } }, ShortcutOverrides.TryParse, ShortcutOverrides.ToJson));

        return list;
    }

    /// <summary>Result of parsing and migrating a file into a JSON tree (no settings applied yet).</summary>
    internal sealed record TreeResult(JsonObject? Root, SettingsDiagnostic? Fatal, List<SettingsDiagnostic> Notes);

    /// <summary>Result of turning a file's bytes into settings. <see cref="Fatal"/> set means keep the last good settings.</summary>
    internal sealed record ParseResult(FolioSettings? Settings, JsonObject? Root, SettingsDiagnostic? Fatal, IReadOnlyList<SettingsDiagnostic> Diagnostics);

    /// <summary>Parses (tolerating comments and trailing commas), then migrates to the current schema version.</summary>
    public static TreeResult LoadTree(ReadOnlySpan<byte> bytes, IReadOnlyList<SettingsMigration> migrations)
    {
        List<SettingsDiagnostic> notes = [];
        ReadOnlySpan<byte> utf8Bom = [0xEF, 0xBB, 0xBF];
        if (bytes.StartsWith(utf8Bom))
        {
            bytes = bytes[utf8Bom.Length..];
        }

        if (IsBlank(bytes))
        {
            return Fail(SettingsDiagnosticCode.InvalidJson, "The settings file is empty.", notes);
        }

        JsonNode? node;
        try
        {
            node = TolerantJson.Parse(bytes);
        }
        catch (JsonException ex)
        {
            return Fail(SettingsDiagnosticCode.InvalidJson, $"The settings file is not valid JSON: {ex.Message}", notes);
        }

        if (node is not JsonObject root)
        {
            return Fail(SettingsDiagnosticCode.InvalidJson, "The settings file must contain a JSON object at the top level.", notes);
        }

        int version = FolioSettings.CurrentSchemaVersion;
        JsonNode? versionNode = root[SchemaVersionKey];
        if (versionNode is null)
        {
            version = 0;
        }
        else if (Parsers.Int(0, int.MaxValue)(NodeToElement(versionNode), out int parsed, out _))
        {
            version = parsed;
        }
        else
        {
            notes.Add(new SettingsDiagnostic(SettingsDiagnosticSeverity.Warning, SettingsDiagnosticCode.InvalidValue, SchemaVersionKey,
                $"'{SchemaVersionKey}' must be a non-negative integer; assuming version {FolioSettings.CurrentSchemaVersion}."));
        }

        if (version > FolioSettings.CurrentSchemaVersion)
        {
            notes.Add(new SettingsDiagnostic(SettingsDiagnosticSeverity.Info, SettingsDiagnosticCode.NewerSchema, SchemaVersionKey,
                $"The file uses schema version {version}, newer than this Folio ({FolioSettings.CurrentSchemaVersion}); unknown keys are kept and known keys are read as-is."));
        }

        while (version < FolioSettings.CurrentSchemaVersion)
        {
            SettingsMigration? step = migrations.FirstOrDefault(m => m.FromVersion == version);
            if (step is null)
            {
                return Fail(SettingsDiagnosticCode.MigrationFailed, $"No migration exists from settings schema version {version}.", notes);
            }

            try
            {
                step.Apply(root);
            }
            catch (Exception ex)
            {
                return Fail(SettingsDiagnosticCode.MigrationFailed, $"Migrating settings from version {version} failed: {ex.Message}", notes);
            }

            version++;
            root[SchemaVersionKey] = version;
        }

        return new TreeResult(root, null, notes);
    }

    /// <summary>Parses bytes (null means the file does not exist) into validated settings.</summary>
    public static ParseResult Parse(ReadOnlySpan<byte> bytes, bool exists, IReadOnlyList<SettingsMigration> migrations)
    {
        if (!exists)
        {
            return new ParseResult(FolioSettings.Defaults, null, null, []);
        }

        TreeResult tree = LoadTree(bytes, migrations);
        if (tree.Root is null)
        {
            return new ParseResult(null, null, tree.Fatal, tree.Fatal is null ? [] : [tree.Fatal]);
        }

        List<SettingsDiagnostic> diagnostics = [.. tree.Notes];
        FolioSettings settings = FolioSettings.Defaults;
        try
        {
            foreach (SettingDescriptor descriptor in All)
            {
                settings = descriptor.Read(settings, tree.Root, diagnostics);
            }
        }
        catch (Exception ex)
        {
            // Not expected (TolerantJson has checked the tree), but this runs in the store's constructor and in its watcher's timer
            // callback, where an exception would end the process: a file Folio cannot read is a diagnostic, whatever the reason.
            TreeResult failed = Fail(SettingsDiagnosticCode.InvalidJson, $"The settings file could not be read: {ex.Message}", []);
            return new ParseResult(null, null, failed.Fatal, [failed.Fatal!]);
        }

        return new ParseResult(settings, tree.Root, null, diagnostics);
    }

    /// <summary>True when <paramref name="legacy"/> (the old <see cref="LegacyAutoReloadKey"/> value) is a usable boolean.</summary>
    internal static bool TryReadLegacyAutoReload(JsonNode legacy, out bool autoReload) =>
        Parsers.Bool(NodeToElement(legacy), out autoReload, out _);

    /// <summary>Writes <paramref name="value"/> at the descriptor's path, replacing a non-object parent if the user left junk there.</summary>
    public static void SetValue(JsonObject root, string[] segments, JsonNode value)
    {
        JsonObject current = root;
        for (int i = 0; i < segments.Length - 1; i++)
        {
            if (current[segments[i]] is JsonObject child)
            {
                current = child;
            }
            else
            {
                child = [];
                current[segments[i]] = child;
                current = child;
            }
        }

        current[segments[^1]] = value;
    }

    /// <summary>
    /// Removes the value at <paramref name="segments"/> if it is there; an object left empty by the removal is removed too
    /// (up to, not including, the root). Junk on the path (a parent that is not an object) is left alone. True when something
    /// was removed.
    /// </summary>
    public static bool RemoveValue(JsonObject root, string[] segments)
    {
        var chain = new List<JsonObject>(segments.Length) { root };
        for (int i = 0; i < segments.Length - 1; i++)
        {
            if (chain[^1][segments[i]] is not JsonObject child)
            {
                return false;
            }

            chain.Add(child);
        }

        if (!chain[^1].Remove(segments[^1]))
        {
            return false;
        }

        for (int i = chain.Count - 1; i > 0 && chain[i].Count == 0; i--)
        {
            chain[i - 1].Remove(segments[i - 1]);
        }

        return true;
    }

    internal static JsonElement NodeToElement(JsonNode node) => JsonSerializer.SerializeToElement(node);

    private static TreeResult Fail(SettingsDiagnosticCode code, string message, List<SettingsDiagnostic> notes) =>
        new(null, new SettingsDiagnostic(SettingsDiagnosticSeverity.Error, code, null, message), notes);

    private static bool IsBlank(ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
        {
            if (b is not (0x20 or 0x09 or 0x0A or 0x0D))
            {
                return false;
            }
        }

        return true;
    }
}

internal delegate bool TryParse<T>(JsonElement element, out T value, out string problem);

internal abstract class SettingDescriptor(string path)
{
    public string Path { get; } = path;

    public string[] Segments { get; } = path.Split('.');

    /// <summary>Applies this key from <paramref name="root"/> onto <paramref name="settings"/>; a missing key leaves the value as-is, an invalid one adds a diagnostic.</summary>
    public abstract FolioSettings Read(FolioSettings settings, JsonObject root, List<SettingsDiagnostic> diagnostics);

    public abstract bool Differs(FolioSettings a, FolioSettings b);

    public abstract JsonNode ToJson(FolioSettings settings);

    /// <summary>Null when the value held by <paramref name="settings"/> would be accepted when read back; otherwise the problem.</summary>
    public abstract string? Validate(FolioSettings settings);
}

internal sealed class SettingDescriptor<T>(
    string path,
    Func<FolioSettings, T> get,
    Func<FolioSettings, T, FolioSettings> set,
    TryParse<T> parse,
    Func<T, JsonNode> write) : SettingDescriptor(path)
{
    public override FolioSettings Read(FolioSettings settings, JsonObject root, List<SettingsDiagnostic> diagnostics)
    {
        JsonObject current = root;
        for (int i = 0; i < Segments.Length - 1; i++)
        {
            JsonNode? child = current[Segments[i]];
            if (child is null)
            {
                return settings;
            }

            if (child is not JsonObject childObject)
            {
                string parentPath = string.Join('.', Segments.Take(i + 1));
                if (!diagnostics.Any(d => d.Key == parentPath))
                {
                    diagnostics.Add(new SettingsDiagnostic(SettingsDiagnosticSeverity.Warning, SettingsDiagnosticCode.InvalidValue, parentPath,
                        $"'{parentPath}' must be an object; its keys use their defaults."));
                }

                return settings;
            }

            current = childObject;
        }

        JsonNode? raw = current[Segments[^1]];
        if (raw is null)
        {
            return settings;
        }

        if (!parse(SettingsSchema.NodeToElement(raw), out T value, out string problem))
        {
            diagnostics.Add(new SettingsDiagnostic(SettingsDiagnosticSeverity.Warning, SettingsDiagnosticCode.InvalidValue, Path,
                $"'{Path}': {problem}; using the default."));
            return settings;
        }

        return set(settings, value);
    }

    public override bool Differs(FolioSettings a, FolioSettings b) => !EqualityComparer<T>.Default.Equals(get(a), get(b));

    public override JsonNode ToJson(FolioSettings settings) => write(get(settings));

    public override string? Validate(FolioSettings settings)
    {
        try
        {
            return parse(SettingsSchema.NodeToElement(ToJson(settings)), out _, out string problem) ? null : $"'{Path}': {problem}";
        }
        catch (ArgumentException)
        {
            return $"'{Path}': the value cannot be represented in JSON";
        }
    }
}

internal static class Parsers
{
    private static string Kind(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.True or JsonValueKind.False => "a boolean",
        JsonValueKind.Number => "a number",
        JsonValueKind.String => "a string",
        JsonValueKind.Object => "an object",
        JsonValueKind.Array => "an array",
        _ => "a null",
    };

    public static bool Bool(JsonElement element, out bool value, out string problem)
    {
        value = false;
        problem = "";
        switch (element.ValueKind)
        {
            case JsonValueKind.True:
                value = true;
                return true;
            case JsonValueKind.False:
                return true;
            default:
                problem = $"expected true or false, found {Kind(element)}";
                return false;
        }
    }

    public static TryParse<int> Int(int min, int max) => (JsonElement e, out int value, out string problem) =>
    {
        value = 0;
        problem = $"expected a whole number from {min} to {max}";
        if (e.ValueKind != JsonValueKind.Number || !e.TryGetDouble(out double d) || d != Math.Floor(d) || d < min || d > max)
        {
            return false;
        }

        value = (int)d;
        problem = "";
        return true;
    };

    public static TryParse<long> Long(long min, long max) => (JsonElement e, out long value, out string problem) =>
    {
        value = 0;
        problem = $"expected a whole number from {min} to {max}";
        if (e.ValueKind != JsonValueKind.Number)
        {
            return false;
        }

        if (!e.TryGetInt64(out long l))
        {
            if (!e.TryGetDouble(out double d) || d != Math.Floor(d) || Math.Abs(d) > long.MaxValue / 2.0)
            {
                return false;
            }

            l = (long)d;
        }

        if (l < min || l > max)
        {
            return false;
        }

        value = l;
        problem = "";
        return true;
    };

    public static TryParse<double> Double(double min, double max) => (JsonElement e, out double value, out string problem) =>
    {
        value = 0;
        problem = $"expected a number from {min} to {max}";
        if (e.ValueKind != JsonValueKind.Number || !e.TryGetDouble(out double d) || double.IsNaN(d) || d < min || d > max)
        {
            return false;
        }

        value = d;
        problem = "";
        return true;
    };

    /// <summary>A string of at most <paramref name="maxLength"/> characters that <paramref name="validate"/> accepts (it returns the problem, or null).</summary>
    public static TryParse<string> Text(int maxLength, Func<string, string?> validate) => (JsonElement e, out string value, out string problem) =>
    {
        value = string.Empty;
        problem = $"expected a string, found {Kind(e)}";
        if (e.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        string text = e.GetString() ?? string.Empty;
        problem = text.Length > maxLength ? $"is longer than {maxLength} characters" : validate(text) ?? string.Empty;
        if (problem.Length > 0)
        {
            return false;
        }

        value = text;
        return true;
    };

    /// <summary>
    /// A JSON array of strings. The whole value is refused (the setting uses its default, with a diagnostic naming the first
    /// problem) when it is not an array, has more than <paramref name="maxCount"/> entries, or an entry is not a string or fails
    /// <paramref name="validateItem"/> (which returns the problem, or null). Entries equal under <paramref name="duplicates"/> are
    /// kept once (the first), silently: a repeated entry changes nothing.
    /// </summary>
    public static TryParse<StringListSetting> StringList(int maxCount, int maxLength, Func<string?, string?> validateItem, StringComparer duplicates) =>
        (JsonElement e, out StringListSetting value, out string problem) =>
        {
            value = StringListSetting.Empty;
            problem = $"expected an array of up to {maxCount} strings";
            if (e.ValueKind != JsonValueKind.Array || e.GetArrayLength() > maxCount)
            {
                if (e.ValueKind == JsonValueKind.Array)
                {
                    problem = $"has {e.GetArrayLength()} entries; at most {maxCount} are allowed";
                }

                return false;
            }

            List<string> items = [];
            HashSet<string> seen = new(duplicates);
            int index = 0;
            foreach (JsonElement item in e.EnumerateArray())
            {
                index++;
                if (item.ValueKind != JsonValueKind.String)
                {
                    problem = $"entry {index} must be a string, found {Kind(item)}";
                    return false;
                }

                string text = item.GetString() ?? string.Empty;
                if (text.Length > maxLength)
                {
                    problem = $"entry {index} is longer than {maxLength} characters";
                    return false;
                }

                if (validateItem(text) is { } itemProblem)
                {
                    problem = $"entry {index} (\"{text}\"): {itemProblem}";
                    return false;
                }

                if (seen.Add(text))
                {
                    items.Add(text);
                }
            }

            value = StringListSetting.From(items);
            problem = "";
            return true;
        };

    /// <summary>Matches enum names case-insensitively; numeric strings are not accepted.</summary>
    public static bool Enum<TEnum>(JsonElement element, out TEnum value, out string problem)
        where TEnum : struct, Enum
    {
        value = default;
        string[] names = System.Enum.GetNames<TEnum>();
        problem = $"expected one of {string.Join(", ", names.Select(n => $"\"{n.ToLowerInvariant()}\""))}";
        if (element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        string? text = element.GetString();
        foreach (string name in names)
        {
            if (string.Equals(name, text, StringComparison.OrdinalIgnoreCase))
            {
                value = System.Enum.Parse<TEnum>(name);
                problem = "";
                return true;
            }
        }

        return false;
    }
}

internal static class Writers
{
    public static JsonNode Bool(bool value) => JsonValue.Create(value);

    public static JsonNode Int(int value) => JsonValue.Create(value);

    public static JsonNode Long(long value) => JsonValue.Create(value);

    public static JsonNode Double(double value) => JsonValue.Create(value);

    public static JsonNode Text(string value) => JsonValue.Create(value);

    public static JsonNode StringList(StringListSetting value) => new JsonArray([.. value.Select(v => (JsonNode?)JsonValue.Create(v))]);

    public static JsonNode Enum<TEnum>(TEnum value)
        where TEnum : struct, Enum => JsonValue.Create(value.ToString().ToLowerInvariant());
}
