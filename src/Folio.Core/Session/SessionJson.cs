using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Folio.Core.Session;

/// <summary>
/// Reads and writes <c>session.json</c> (ADR 0080). Reading is tolerant: it never throws for file content, skips
/// malformed entries with a diagnostic, and ignores unknown fields, so a newer or damaged file never stops startup.
/// </summary>
internal static class SessionJson
{
    /// <summary>Value of <c>bufferCommit</c> for <see cref="SessionModel.BuffersCommittedAfterSession"/>.</summary>
    private const string BufferCommitAfterSession = "afterSession";

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public static byte[] Write(SessionModel model)
    {
        var windows = new JsonArray();
        foreach (SessionWindow window in model.Windows)
        {
            var tabs = new JsonArray();
            foreach (SessionTab tab in window.Tabs)
            {
                tabs.Add(TabToJson(tab));
            }

            windows.Add(new JsonObject
            {
                ["placement"] = window.Placement is { } placement ? PlacementToJson(placement) : null,
                ["activeTab"] = window.ActiveTabIndex,
                ["workspaceRoot"] = window.WorkspaceRoot,
                ["tabs"] = tabs,
            });
        }

        var root = new JsonObject
        {
            ["schemaVersion"] = SessionModel.CurrentSchemaVersion,
            ["savedAtUtc"] = model.SavedAtUtc?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            ["hotExit"] = model.HotExitEnabled,
            ["bufferCommit"] = model.BuffersCommittedAfterSession ? BufferCommitAfterSession : null,
            ["activeWindow"] = model.ActiveWindowIndex,
            ["windows"] = windows,
        };

        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            .GetBytes(root.ToJsonString(WriteOptions) + "\n");
    }

    /// <summary>
    /// Parses session bytes. Returns null (with a <see cref="SessionDiagnosticCode.CorruptSessionFile"/> diagnostic)
    /// when nothing usable is there. Never throws.
    /// </summary>
    public static SessionModel? Read(ReadOnlySpan<byte> bytes, List<SessionDiagnostic> diagnostics)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(bytes, nodeOptions: null, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
        }
        catch (JsonException ex)
        {
            diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.CorruptSessionFile, $"The session file is not valid JSON and was ignored: {ex.Message}"));
            return null;
        }

        if (root is not JsonObject obj)
        {
            diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.CorruptSessionFile, "The session file is not a JSON object and was ignored."));
            return null;
        }

        int schema = Int(obj["schemaVersion"]) ?? 0;
        if (schema > SessionModel.CurrentSchemaVersion)
        {
            diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.NewerSchema,
                $"The session was written by a newer Folio (schema {schema}); it was read best-effort."));
        }
        else if (schema < 1)
        {
            diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.InvalidEntry, "The session file has no valid schemaVersion; it was read best-effort."));
        }

        DateTimeOffset? savedAt = Str(obj["savedAtUtc"]) is { } text
            && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset parsed)
            ? parsed
            : null;
        bool hotExit = Bool(obj["hotExit"]) ?? true;

        var windows = new List<SessionWindow>();
        if (obj["windows"] is JsonArray windowArray)
        {
            foreach (JsonNode? node in windowArray)
            {
                if (node is not JsonObject windowJson)
                {
                    diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.InvalidEntry, "A window entry is not an object and was skipped."));
                    continue;
                }

                windows.Add(ReadWindow(windowJson, diagnostics));
            }
        }
        else if (obj["windows"] is not null)
        {
            diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.InvalidEntry, "'windows' is not an array and was ignored."));
        }

        int activeWindow = ClampIndex(Int(obj["activeWindow"]) ?? 0, windows.Count);
        return new SessionModel(schema, savedAt, hotExit, windows, activeWindow)
        {
            BuffersCommittedAfterSession = string.Equals(Str(obj["bufferCommit"]), BufferCommitAfterSession, StringComparison.Ordinal),
        };
    }

    private static SessionWindow ReadWindow(JsonObject json, List<SessionDiagnostic> diagnostics)
    {
        WindowPlacement? placement = null;
        if (json["placement"] is JsonObject placementJson)
        {
            placement = PlacementFromJson(placementJson);
            if (placement is null)
            {
                diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.InvalidEntry, "A window placement was invalid and was ignored."));
            }
        }

        var tabs = new List<SessionTab>();
        int savedActive = Int(json["activeTab"]) ?? 0;
        int active = 0;
        if (json["tabs"] is JsonArray tabArray)
        {
            for (int i = 0; i < tabArray.Count; i++)
            {
                SessionTab? tab = tabArray[i] is JsonObject tabJson ? ReadTab(tabJson, diagnostics) : null;
                if (tab is null)
                {
                    diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.InvalidEntry, "A tab entry had neither a usable path nor a buffer and was skipped."));
                    continue;
                }

                if (i <= savedActive)
                {
                    // The selected tab, or the nearest kept tab before it when it was skipped.
                    active = tabs.Count;
                }

                tabs.Add(tab);
            }
        }

        return new SessionWindow(placement, tabs, ClampIndex(active, tabs.Count))
        {
            WorkspaceRoot = ReadWorkspaceRoot(json, diagnostics),
        };
    }

    /// <summary>
    /// The window's workspace folder (ADR 0525 addendum, folio-y2u.8). Optional: missing or null means none (older sessions);
    /// a value that is not a string or not an absolute path is ignored with a diagnostic, and the window opens without a folder.
    /// </summary>
    private static string? ReadWorkspaceRoot(JsonObject json, List<SessionDiagnostic> diagnostics)
    {
        JsonNode? node = json["workspaceRoot"];
        if (node is null)
        {
            return null;
        }

        if (Str(node) is { Length: > 0 } root && Path.IsPathFullyQualified(root))
        {
            return root;
        }

        diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.InvalidEntry, "A window's workspace folder was not an absolute path and was ignored."));
        return null;
    }

    private static SessionTab? ReadTab(JsonObject json, List<SessionDiagnostic> diagnostics)
    {
        string tabId = Str(json["id"]) is { Length: > 0 } id ? id : Guid.NewGuid().ToString("N");
        string? path = Str(json["path"]);
        if (path is not null && !Path.IsPathFullyQualified(path))
        {
            diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.InvalidEntry, "A tab path was not absolute and was ignored.", tabId));
            path = null;
        }

        HotExitReference? buffer = null;
        if (json["buffer"] is JsonObject bufferJson && Str(bufferJson["file"]) is { } file)
        {
            // Kept even when malformed: restore validates it and reports the lost buffer instead of silently dropping it.
            buffer = new HotExitReference(file, Str(bufferJson["sha256"]) ?? string.Empty, Long(bufferJson["length"]) ?? -1);
        }

        if (path is null && buffer is null)
        {
            return null;
        }

        Folio.Core.Documents.DiskState? disk = null;
        if (json["disk"] is JsonObject diskJson)
        {
            disk = HotExitBufferFormat.DiskFromJson(diskJson);
            if (disk is null)
            {
                diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.InvalidEntry, "A tab's disk state was invalid and was ignored.", tabId));
            }
        }

        int? untitled = Int(json["untitledNumber"]) is { } n && n >= 1 ? n : null;
        return new SessionTab(tabId)
        {
            Path = path,
            UntitledNumber = path is null ? untitled : null,
            ViewMode = Str(json["viewMode"]),
            ViewState = json["viewState"] is JsonObject viewJson ? ReadViewState(viewJson) : TabViewState.Empty,
            Color = Str(json["color"]) is { Length: > 0 and <= 32 } color ? color : null,
            WatchMode = ParseWatchMode(Str(json["watchMode"])),
            UndidOutsideChange = Bool(json["undidOutsideChange"]) ?? false, // ADR 0853
            HtmlScriptsOverride = Bool(json["htmlScripts"]), // ADR 0405 addendum; absent (older session) or not a boolean: follow the setting
            Disk = disk,
            Buffer = buffer,
        };
    }

    /// <summary>The stored name of a watch mode (<c>live</c>, <c>monitored</c>, <c>static</c>; ADR 0838).</summary>
    internal static string WatchModeName(Changes.WatchMode mode) => mode switch
    {
        Changes.WatchMode.Monitored => "monitored",
        Changes.WatchMode.Static => "static",
        _ => "live",
    };

    /// <summary>Parses a stored watch mode name; a missing or unknown name is null (the tab starts with the default).</summary>
    internal static Changes.WatchMode? ParseWatchMode(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "live" => Changes.WatchMode.Live,
        "monitored" => Changes.WatchMode.Monitored,
        "static" => Changes.WatchMode.Static,
        _ => null,
    };

    private static TabViewState ReadViewState(JsonObject json)
    {
        var blobs = new Dictionary<string, string>(StringComparer.Ordinal);
        if (json["blobs"] is JsonObject blobJson)
        {
            foreach (KeyValuePair<string, JsonNode?> pair in blobJson)
            {
                if (Str(pair.Value) is { } value)
                {
                    blobs[pair.Key] = value;
                }
            }
        }

        return new TabViewState
        {
            CaretLine = Positive(Int(json["caretLine"])),
            CaretColumn = Positive(Int(json["caretColumn"])),
            FirstVisibleLine = Positive(Int(json["firstVisibleLine"])),
            Blobs = blobs,
        };
    }

    private static JsonObject TabToJson(SessionTab tab)
    {
        var blobs = new JsonObject();
        foreach (KeyValuePair<string, string> pair in tab.ViewState.Blobs.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            blobs[pair.Key] = pair.Value;
        }

        return new JsonObject
        {
            ["id"] = tab.TabId,
            ["path"] = tab.Path,
            ["untitledNumber"] = tab.UntitledNumber,
            ["viewMode"] = tab.ViewMode,
            ["viewState"] = new JsonObject
            {
                ["caretLine"] = tab.ViewState.CaretLine,
                ["caretColumn"] = tab.ViewState.CaretColumn,
                ["firstVisibleLine"] = tab.ViewState.FirstVisibleLine,
                ["blobs"] = blobs,
            },
            ["color"] = tab.Color,
            ["watchMode"] = tab.WatchMode is { } watch ? WatchModeName(watch) : null,
            ["htmlScripts"] = tab.HtmlScriptsOverride,
            ["undidOutsideChange"] = tab.UndidOutsideChange ? true : null,
            ["disk"] = tab.Disk is { } disk ? HotExitBufferFormat.DiskToJson(disk) : null,
            ["buffer"] = tab.Buffer is { } buffer
                ? new JsonObject { ["file"] = buffer.FileName, ["sha256"] = buffer.Sha256, ["length"] = buffer.Length }
                : null,
        };
    }

    internal static JsonObject PlacementToJson(WindowPlacement placement) => new()
    {
        ["bounds"] = RectToJson(placement.Bounds),
        ["maximized"] = placement.IsMaximized,
        ["workArea"] = placement.WorkArea is { } area ? RectToJson(area) : null,
    };

    private static JsonObject RectToJson(PlacementRect rect) => new()
    {
        ["left"] = rect.Left,
        ["top"] = rect.Top,
        ["width"] = rect.Width,
        ["height"] = rect.Height,
    };

    internal static WindowPlacement? PlacementFromJson(JsonObject json)
    {
        if (json["bounds"] is not JsonObject boundsJson || RectFromJson(boundsJson) is not { } bounds)
        {
            return null;
        }

        PlacementRect? workArea = json["workArea"] is JsonObject areaJson ? RectFromJson(areaJson) : null;
        return new WindowPlacement(bounds, Bool(json["maximized"]) ?? false, workArea);
    }

    private static PlacementRect? RectFromJson(JsonObject json)
    {
        if (Double(json["left"]) is not { } left || Double(json["top"]) is not { } top
            || Double(json["width"]) is not { } width || Double(json["height"]) is not { } height)
        {
            return null;
        }

        var rect = new PlacementRect(left, top, width, height);
        return rect.IsValid ? rect : null;
    }

    internal static int ClampIndex(int index, int count) => count == 0 ? 0 : Math.Clamp(index, 0, count - 1);

    private static int? Positive(int? value) => value is > 0 ? value : null;

    private static string? Str(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    private static bool? Bool(JsonNode? node) => node is JsonValue v && v.TryGetValue(out bool b) ? b : null;

    private static int? Int(JsonNode? node) => node is JsonValue v && v.TryGetValue(out int i) ? i : null;

    private static long? Long(JsonNode? node) => node is JsonValue v && v.TryGetValue(out long l) ? l : null;

    private static double? Double(JsonNode? node) => node is JsonValue v && v.TryGetValue(out double d) && double.IsFinite(d) ? d : null;
}
