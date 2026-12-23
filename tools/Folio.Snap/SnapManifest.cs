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

/// <summary>
/// Makes the shot's Folio start after a run that crashed (ADR 0800): the previous session holds these files with unsaved
/// changes (intact hot-exit buffers), the run marker is left behind and a crash report exists, so the recovery notice shows.
/// The restored tabs open in a window of their own; the shot captures its own window, where the notice shows too.
/// </summary>
internal sealed class SnapCrashedRunSpec
{
    /// <summary>Files restored with unsaved changes.</summary>
    public SnapFileSpec[]? UnsavedFiles { get; init; }
}

/// <summary>
/// One <c>afterLoad</c> step as written in the manifest. <see cref="Step"/> picks the kind; the other properties belong to
/// particular kinds (validated in <see cref="SnapManifest.Parse"/>, which rejects a property a step does not use).
/// </summary>
internal sealed class SnapStepSpec
{
    public required string Step { get; init; }

    /// <summary>writeFile, editFile, deleteFile: a plain file name inside the shot's input folder.</summary>
    public string? File { get; init; }

    /// <summary>writeFile: the new content as UTF-8 text (no BOM; write <c>\r\n</c> for CRLF). setValue: the value to set.</summary>
    public string? Text { get; init; }

    /// <summary>writeFile: the new content as exact bytes.</summary>
    public string? Base64 { get; init; }

    /// <summary>writeFile: the new content is a copy of this file (relative to the manifest; only read).</summary>
    public string? Path { get; init; }

    /// <summary>editFile: text that must occur exactly once in the file.</summary>
    public string? Find { get; init; }

    /// <summary>editFile: what replaces <see cref="Find"/>.</summary>
    public string? ReplaceWith { get; init; }

    /// <summary>waitElement, invoke, setValue: the element's AutomationId (at least one of id, name, nameContains). command: the
    /// registry command id (<c>view.toggleOutline</c>).</summary>
    public string? Id { get; init; }

    /// <summary>waitElement, invoke: the element's exact accessible name. selectTab: the tab's title.</summary>
    public string? Name { get; init; }

    /// <summary>waitElement, invoke: the element's accessible name must contain this.</summary>
    public string? NameContains { get; init; }

    /// <summary>waitElement, invoke: look inside the web page (the editor, diff view and "What changed" bar) instead of the WPF shell.</summary>
    public bool? InPage { get; init; }

    /// <summary>resizeWindow: the new width in DIPs (Folio's device-independent pixels, not screen pixels).</summary>
    public int? Width { get; init; }

    /// <summary>resizeWindow: the new height in DIPs.</summary>
    public int? Height { get; init; }

    /// <summary>waitElement, invoke, selectTab, waitRendered: seconds to wait (default: the run's step timeout).</summary>
    public int? TimeoutSeconds { get; init; }
}

/// <summary>One item of a <see cref="SnapShotSpec.InboxItems"/> session (Inbox shots, folio-zsd).</summary>
internal sealed class SnapInboxItemSpec
{
    public required string Id { get; init; }

    /// <summary><c>question</c> (the default), <c>task</c> or <c>note</c>.</summary>
    public string? Kind { get; init; }

    public required string Title { get; init; }

    public string? Body { get; init; }

    public string[]? Options { get; init; }

    public string? Recommend { get; init; }

    public string? Because { get; init; }

    /// <summary><c>low</c>, <c>medium</c> (the default) or <c>high</c>.</summary>
    public string? Priority { get; init; }
}

/// <summary>One review comment of a <see cref="SnapShotSpec.Comments"/> shot (folio-d64.6.3).</summary>
internal sealed class SnapCommentSpec
{
    /// <summary>File name of the commented file in the shot (default: the first of <c>files</c>).</summary>
    public string? File { get; init; }

    /// <summary>The passage: text on one line that occurs exactly once in the file.</summary>
    public required string Quote { get; init; }

    public required string Text { get; init; }

    public SnapCommentReplySpec[]? Replies { get; init; }

    public bool? Resolved { get; init; }
}

/// <summary>A reply: by the agent named <see cref="Agent"/>, or by the person when that is left out.</summary>
internal sealed class SnapCommentReplySpec
{
    public string? Agent { get; init; }

    public required string Text { get; init; }
}

internal sealed class SnapShotSpec
{
    public required string Name { get; init; }

    /// <summary>Settings written to the shot's own settings file before Folio starts, as flat dotted keys
    /// (<c>"watchMode.default": "monitored"</c>, <c>"editor.minimap": false</c>). See <see cref="SnapManifest.SettingKinds"/>.</summary>
    public Dictionary<string, JsonElement>? Settings { get; init; }

    /// <summary>Steps run in order after the window's first render has completed.</summary>
    public SnapStepSpec[]? AfterLoad { get; init; }

    public SnapFileSpec[]? Files { get; init; }

    /// <summary>
    /// Files copied beside the opened files but not opened: data a document reads by relative path (a chart's
    /// <c>data/cars.csv</c>). <see cref="SnapFileSpec.Name"/> may be a relative path with <c>/</c> separators.
    /// </summary>
    public SnapFileSpec[]? SupportFiles { get; init; }

    public SnapRestoreNoticeSpec? RestoreNotice { get; init; }

    /// <summary>
    /// A Claude session that connects to the shot's Folio over its instance pipe after the first render and adds these items (what
    /// <c>folio bridge</c> does), so the Inbox panel has something to show: follow it with <c>command view.inbox</c> and a
    /// <c>waitElement</c> for the panel. The shot's settings must switch <c>connections.claudeSessions</c> on. The session stays
    /// connected until the capture is taken. Folio runs with a temporary data directory, so nothing here reaches a real session.
    /// </summary>
    public SnapInboxItemSpec[]? InboxItems { get; init; }

    /// <summary>
    /// Review comments that are in the shot's data directory before Folio starts (ADR 0869), written with Core's own store. Follow it
    /// with <c>command view.comments</c> and a <c>waitElement</c> for a <c>CommentRow</c>.
    /// </summary>
    public SnapCommentSpec[]? Comments { get; init; }

    /// <summary>Start after a crashed run (ADR 0800); see <see cref="SnapCrashedRunSpec"/>.</summary>
    public SnapCrashedRunSpec? CrashedRun { get; init; }

    /// <summary>
    /// Start as the first run after an update (ADR 0822): the path (relative to the manifest) of a Markdown file used as the
    /// build's bundled release notes, so the "What's new" notice and Settings' button show. The run's last-run version is seeded
    /// as 0.0.1. The file is copied beside the Folio.exe under test as <c>release-notes.md</c> for the run and removed again.
    /// </summary>
    public string? WhatsNewNotes { get; init; }

    /// <summary>
    /// The LaTeX engine is installed for the run (folio-7kw.4, ADR 0203): the pinned Tectonic and its TeX package cache are copied
    /// from the Folio data dir named by <c>FOLIO_LATEX_TEST_DATA_DIR</c> (as Core's real-compile tests use) into the run's data dir
    /// before Folio starts, so the PDF view compiles without downloading anything. Without the variable the shot fails with a
    /// message saying so.
    /// </summary>
    public bool? LatexEngine { get; init; }

    /// <summary>
    /// Open the shot's folder (its files and support files) as the window's workspace, so the sidebar tree shows it
    /// (folio-y2u.1). The files are still opened as tabs.
    /// </summary>
    public bool? Workspace { get; init; }

    /// <summary>
    /// Capture the window owned by the shot's window with this AutomationId (<c>"QuickOpen"</c>) instead of the main window
    /// (folio-wju). Needs <c>afterLoad</c> steps that open it.
    /// </summary>
    public string? CaptureWindow { get; init; }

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

    /// <summary>
    /// A simulated install for this run (ADR 0731): Folio is started with <c>FOLIO_TEST_INSTALL_ROOT</c> set to this absolute
    /// path, the folder the first-run notice describes (with <see cref="SimulatedFirstRun"/>). Nothing is installed and the
    /// registry is never touched (the run uses a temporary data folder).
    /// </summary>
    public string? SimulatedInstallRoot { get; init; }

    /// <summary>
    /// With <see cref="SimulatedInstallRoot"/>: start every shot of this run as the first run after Setup
    /// (<c>FOLIO_TEST_FIRST_RUN=1</c>, ADR 0731 amendment): the first-run notice under the menu and Getting Started in a tab.
    /// </summary>
    public bool? SimulatedFirstRun { get; init; }

    /// <summary>
    /// Simulated default apps for this run (ADR 0735): <c>other</c> or <c>folio</c>. Folio is started with
    /// <c>FOLIO_TEST_DEFAULT_APPS</c> set to it, so "Make Folio the default" exists with an in-process fake: Windows' defaults
    /// are not read and Windows Settings is never opened.
    /// </summary>
    public string? SimulatedDefaultApps { get; init; }

    /// <summary>
    /// A simulated updater for this run (ADR 0826): <c>version</c> or <c>version@percent</c>, for example <c>9.9.9@37</c>.
    /// Folio is started with <c>FOLIO_TEST_UPDATE_OFFER</c> (and <c>FOLIO_TEST_UPDATE_HOLD_AT</c>), so Check for Updates offers
    /// that version and its "download" holds at the percent until cancelled. No network, nothing is installed.
    /// </summary>
    public string? SimulatedUpdate { get; init; }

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

/// <summary>A validated <c>afterLoad</c> step (<see cref="SnapStepSpec"/>); <see cref="Number"/> is its 1-based position.</summary>
internal abstract record SnapStep(int Number)
{
    public abstract string Describe();
}

/// <summary>Replace a file in the shot's input folder the way an agent saves: a temporary file, then a rename over the target.</summary>
internal sealed record WriteFileStep(int Number, string File, string? Text, byte[]? Bytes, string? SourcePath) : SnapStep(Number)
{
    public override string Describe() => $"writeFile {File}";
}

internal sealed record EditFileStep(int Number, string File, string Find, string ReplaceWith) : SnapStep(Number)
{
    public override string Describe() => $"editFile {File}";
}

internal sealed record DeleteFileStep(int Number, string File) : SnapStep(Number)
{
    public override string Describe() => $"deleteFile {File}";
}

/// <summary>
/// Which UI Automation element a step means: by AutomationId and/or accessible name (exact, or containing text), in the WPF shell
/// or, with <see cref="InPage"/>, inside the web page (Chromium exposes an HTML element's id as its AutomationId and its
/// aria-label as its name).
/// </summary>
internal sealed record SnapElement(string? Id, string? Name, string? NameContains, bool InPage)
{
    public override string ToString() =>
        string.Join(' ', new[] { Id is null ? null : $"id={Id}", Name is null ? null : $"name='{Name}'", NameContains is null ? null : $"nameContains='{NameContains}'", InPage ? "inPage" : null }.OfType<string>());
}

/// <summary>Wait until a shown UI Automation element with the AutomationId (and name conditions) exists.</summary>
internal sealed record WaitElementStep(int Number, SnapElement Element, TimeSpan? Timeout) : SnapStep(Number)
{
    public override string Describe() => $"waitElement {Element}";
}

/// <summary>Wait for the element as <see cref="WaitElementStep"/>, then invoke it (UIA Invoke pattern).</summary>
internal sealed record InvokeStep(int Number, SnapElement Element, TimeSpan? Timeout) : SnapStep(Number)
{
    public override string Describe() => $"invoke {Element}";
}

/// <summary>Wait for the element as <see cref="WaitElementStep"/>, then set its value (UIA Value pattern; a text box).</summary>
internal sealed record SetValueStep(int Number, SnapElement Element, string Value, TimeSpan? Timeout) : SnapStep(Number)
{
    public override string Describe() => $"setValue {Element}";
}

/// <summary>Wait for the element as <see cref="WaitElementStep"/>, then scroll its nearest scrollable ancestor until the
/// element is inside it (UIA Scroll pattern; for controls below the first screen of a window such as Settings).</summary>
internal sealed record ScrollIntoViewStep(int Number, SnapElement Element, TimeSpan? Timeout) : SnapStep(Number)
{
    public override string Describe() => $"scrollIntoView {Element}";
}

/// <summary>Wait for the element as <see cref="WaitElementStep"/>, then select it (UIA SelectionItem pattern: a list item such
/// as a settings page, or a radio button).</summary>
internal sealed record SelectStep(int Number, SnapElement Element, TimeSpan? Timeout) : SnapStep(Number)
{
    public override string Describe() => $"select {Element}";
}

/// <summary>Wait for the element as <see cref="WaitElementStep"/>, then toggle it once (UIA Toggle pattern: a check box, switch
/// or toggle button such as the settings window's "Changed only").</summary>
internal sealed record ToggleStep(int Number, SnapElement Element, TimeSpan? Timeout) : SnapStep(Number)
{
    public override string Describe() => $"toggle {Element}";
}

/// <summary>Runs a command from Folio's command registry by id over the automation pipe (folio-wju): what a menu item or the
/// command palette would run, for UI Snap cannot reach (a submenu item, a button inside the page).</summary>
internal sealed record CommandStep(int Number, string CommandId) : SnapStep(Number)
{
    public override string Describe() => $"command {CommandId}";
}

/// <summary>Resizes an owned window (id: its AutomationId, <c>SettingsWindow</c>) to a size in DIPs through UI Automation, for
/// layouts that depend on the window's width (folio-77u). Per-monitor DPI aware (<see cref="WindowSizing"/>), so a scaled monitor
/// does not double-apply the window's minimum size.</summary>
internal sealed record ResizeWindowStep(int Number, string WindowId, int Width, int Height, TimeSpan? Timeout) : SnapStep(Number)
{
    public override string Describe() => $"resizeWindow {WindowId} {Width}x{Height}";
}

/// <summary>Opens the tooltip of an element of the shot's window and leaves it open (folio-r16): the capture shows it composed over
/// the window. The element is found by AutomationId and name, like <see cref="WaitElementStep"/>, but by the shell (no mouse).</summary>
internal sealed record ShowToolTipStep(int Number, string ElementId, string? ElementName) : SnapStep(Number)
{
    public override string Describe() => $"showToolTip {ElementId}{(ElementName is null ? string.Empty : $" '{ElementName}'")}";
}

internal sealed record SelectTabStep(int Number, string TabName, TimeSpan? Timeout) : SnapStep(Number)
{
    public override string Describe() => $"selectTab {TabName}";
}

internal sealed record WaitRenderedStep(int Number, TimeSpan? Timeout) : SnapStep(Number)
{
    public override string Describe() => "waitRendered";
}

/// <summary>A validated shot. A shot with a <see cref="RestoreNotice"/> captures the restore dialog of its own Folio
/// process (its data directory is seeded with a session) instead of a window.</summary>
internal sealed record SnapShot(
    string Name, IReadOnlyList<SnapInput> Inputs, AutomationViewMode? ViewMode, int Width, int Height, IReadOnlyList<AutomationTheme> Themes)
{
    public SnapRestoreNotice? RestoreNotice { get; init; }

    /// <summary>Files the previous (crashed) run left unsaved, or null for a normal start (ADR 0800).</summary>
    public IReadOnlyList<SnapInput>? CrashedRunUnsaved { get; init; }

    /// <summary>Full path of the file to use as the build's bundled release notes (the "first start after an update" shot), or null.</summary>
    public string? WhatsNewNotesPath { get; init; }

    /// <summary>Open the shot's folder as the window's workspace (the sidebar tree), before its files.</summary>
    public bool Workspace { get; init; }

    /// <summary>Copied into the shot's folder (<see cref="SnapInput.FileName"/> is a relative path there), never opened.</summary>
    public IReadOnlyList<SnapInput> SupportFiles { get; init; } = [];

    /// <summary>Settings for the shot's own Folio process (key path to value); empty: the defaults.</summary>
    public IReadOnlyList<KeyValuePair<string, JsonElement>> Settings { get; init; } = [];

    /// <summary>AutomationId of an owned window to capture instead of the main window (Quick Open: <c>QuickOpen</c>), or null.</summary>
    public string? CaptureWindow { get; init; }

    /// <summary>Steps after the first render.</summary>
    public IReadOnlyList<SnapStep> AfterLoad { get; init; } = [];

    /// <summary>True for a shot that needs a Folio process of its own per theme: settings to apply, or state its steps change.</summary>
    public bool NeedsOwnProcess => Settings.Count > 0 || AfterLoad.Count > 0 || CrashedRunUnsaved is not null || WhatsNewNotesPath is not null || LatexEngine || InboxItems.Count > 0 || Comments.Count > 0;

    /// <summary>Install the LaTeX engine for the run (see <see cref="SnapShotSpec.LatexEngine"/>).</summary>
    public bool LatexEngine { get; init; }

    /// <summary>The items a fake Claude session adds to the Inbox after the first render (empty: no session).</summary>
    public IReadOnlyList<SnapInboxItem> InboxItems { get; init; } = [];

    /// <summary>Review comments stored before Folio starts (empty: none).</summary>
    public IReadOnlyList<SnapComment> Comments { get; init; } = [];
}

/// <summary>A validated review comment of a shot; <see cref="File"/> null is the shot's first file.</summary>
internal sealed record SnapComment(string? File, string Quote, string Text, IReadOnlyList<SnapCommentReply> Replies, bool Resolved);

/// <summary>A validated reply; <see cref="Agent"/> null is the person.</summary>
internal sealed record SnapCommentReply(string? Agent, string Text);

/// <summary>A validated Inbox item of a shot.</summary>
internal sealed record SnapInboxItem(
    string Id, Folio.Core.SessionBridge.InboxItemKind Kind, string Title, string? Body, IReadOnlyList<string> Options, string? Recommend, string? Because,
    Folio.Core.SessionBridge.InboxPriority Priority);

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

    private SnapManifest(IReadOnlyList<SnapShot> shots, string? simulatedInstallRoot, bool simulatedFirstRun, string? simulatedDefaultApps, (string Version, int? HoldAt)? simulatedUpdate)
    {
        Shots = shots;
        SimulatedInstallRoot = simulatedInstallRoot;
        SimulatedFirstRun = simulatedFirstRun;
        SimulatedDefaultApps = simulatedDefaultApps;
        SimulatedUpdate = simulatedUpdate;
    }

    public IReadOnlyList<SnapShot> Shots { get; }

    /// <summary>See <see cref="SnapManifestSpec.SimulatedInstallRoot"/>; null for none.</summary>
    public string? SimulatedInstallRoot { get; }

    /// <summary>See <see cref="SnapManifestSpec.SimulatedFirstRun"/>.</summary>
    public bool SimulatedFirstRun { get; }

    /// <summary>See <see cref="SnapManifestSpec.SimulatedDefaultApps"/>; null for none.</summary>
    public string? SimulatedDefaultApps { get; }

    /// <summary>See <see cref="SnapManifestSpec.SimulatedUpdate"/>: the offered version and the hold percent; null for none.</summary>
    public (string Version, int? HoldAt)? SimulatedUpdate { get; }

    /// <summary>"9.9.9" or "9.9.9@37": a dotted version of digits, and an optional hold percent 0 to 100.</summary>
    private static (string Version, int? HoldAt) ParseSimulatedUpdate(string value)
    {
        string[] parts = value.Split('@');
        string version = parts[0];
        bool versionOk = version.Length > 0 && version.Split('.').All(p => p.Length > 0 && p.All(char.IsAsciiDigit));
        int hold = 0;
        bool holdOk = parts.Length == 1
            || (parts.Length == 2 && int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out hold) && hold <= 100);
        if (!versionOk || !holdOk)
        {
            throw new SnapException($"simulatedUpdate '{value}' must be a version such as \"9.9.9\", optionally with a hold percent: \"9.9.9@37\".");
        }

        return (version, parts.Length == 2 ? hold : null);
    }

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

        if (spec.SimulatedInstallRoot is { } simulated && !System.IO.Path.IsPathFullyQualified(simulated))
        {
            throw new SnapException($"simulatedInstallRoot '{simulated}' must be an absolute path.");
        }

        if (spec.SimulatedFirstRun == true && spec.SimulatedInstallRoot is null)
        {
            throw new SnapException("simulatedFirstRun needs simulatedInstallRoot: the first run describes that install.");
        }

        if (spec.SimulatedDefaultApps is { } defaults && defaults is not ("other" or "folio"))
        {
            throw new SnapException($"simulatedDefaultApps '{defaults}' must be \"other\" or \"folio\".");
        }

        (string Version, int? HoldAt)? simulatedUpdate = spec.SimulatedUpdate is { } update ? ParseSimulatedUpdate(update) : null;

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
            bool workspace = shot.Workspace == true;
            if (files.Length + (workspace ? 1 : 0) > AutomationProtocol.MaxPaths)
            {
                throw new SnapException($"{where}: at most {AutomationProtocol.MaxPaths} files{(workspace ? " (the workspace folder counts as one)" : string.Empty)}.");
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
                if (files.Length > 0 || supportFiles.Count > 0 || shot.ViewMode is not null || workspace)
                {
                    throw new SnapException($"{where}: a restoreNotice shot captures a dialog; it takes no files, workspace or viewMode.");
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

            KeyValuePair<string, JsonElement>[] settings = ResolveSettings(shot.Settings, where);
            SnapStep[] afterLoad = ResolveSteps(shot.AfterLoad, inputs, baseDirectory, where);
            if (shot.RestoreNotice is not null && (settings.Length > 0 || afterLoad.Length > 0))
            {
                throw new SnapException($"{where}: a restoreNotice shot takes no settings or afterLoad.");
            }

            if (shot.CaptureWindow is { } captureWindow)
            {
                if (!AutomationProtocol.IsValidIdentifier(captureWindow))
                {
                    throw new SnapException($"{where}: captureWindow '{captureWindow}' is not an AutomationId (a letter, then letters, digits, '.', '_' or '-').");
                }

                if (afterLoad.Length == 0 || shot.RestoreNotice is not null)
                {
                    throw new SnapException($"{where}: captureWindow needs afterLoad steps that open the window (for example a 'command' step).");
                }
            }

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

            IReadOnlyList<SnapInput>? crashedRun = null;
            if (shot.CrashedRun is { } crashed)
            {
                if (shot.RestoreNotice is not null)
                {
                    throw new SnapException($"{where}: crashedRun and restoreNotice cannot be combined.");
                }

                var unsaved = new List<SnapInput>();
                var unsavedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (SnapFileSpec file in crashed.UnsavedFiles ?? [])
                {
                    SnapInput input = ResolveInput(file, baseDirectory, where);
                    if (!unsavedNames.Add(input.FileName))
                    {
                        throw new SnapException($"{where}: two crashedRun files are named '{input.FileName}'.");
                    }

                    unsaved.Add(input);
                }

                if (unsaved.Count is 0 or > AutomationProtocol.MaxPaths)
                {
                    throw new SnapException($"{where}: crashedRun needs 1 to {AutomationProtocol.MaxPaths} unsavedFiles.");
                }

                crashedRun = unsaved;
            }

            string? whatsNewNotes = null;
            if (shot.WhatsNewNotes is { } notesRelative)
            {
                whatsNewNotes = System.IO.Path.GetFullPath(System.IO.Path.Combine(baseDirectory, notesRelative));
                if (!System.IO.File.Exists(whatsNewNotes))
                {
                    throw new SnapException($"{where}: whatsNewNotes '{notesRelative}' does not exist.");
                }
            }

            IReadOnlyList<SnapInboxItem> inboxItems = ResolveInboxItems(shot, settings, where);
            shots.Add(new SnapShot(shot.Name, inputs, viewMode, width, height, themes) { RestoreNotice = restoreNotice, CrashedRunUnsaved = crashedRun, WhatsNewNotesPath = whatsNewNotes, LatexEngine = shot.LatexEngine == true, InboxItems = inboxItems, Comments = ResolveComments(shot, inputs, where), Workspace = workspace, SupportFiles = supportFiles, Settings = settings, AfterLoad = afterLoad, CaptureWindow = shot.CaptureWindow });
        }

        return new SnapManifest(shots, spec.SimulatedInstallRoot, spec.SimulatedFirstRun == true, spec.SimulatedDefaultApps, simulatedUpdate);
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

    /// <summary>
    /// The settings a shot may override (flat dotted keys, as in settings.json) and the kind of value each takes. A short list
    /// on purpose: a key Folio ignores would silently produce the wrong screenshot, so unknown keys are errors here, and a test
    /// checks that Core's <c>SettingsStore</c> accepts every key listed (and a run re-checks the written file the same way).
    /// </summary>
    public static IReadOnlyDictionary<string, string> SettingKinds { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["watchMode.default"] = "watchMode", // live, monitored or static (ADR 0838)
        ["hotExit"] = "bool",
        ["autosave.enabled"] = "bool",
        ["editor.wordWrap"] = "bool",
        ["editor.minimap"] = "bool",
        ["editor.lineNumbers"] = "bool",
        ["editor.fontSize"] = "int",
        ["editor.zoom"] = "number",
        ["display.interfaceScale"] = "number",
        ["display.followWindowsTextSize"] = "bool",
        ["display.colorTabsByRepository"] = "bool", // automatic repository tab colors (folio-7s4)
        // "Make Folio the default" shots (ADR 0735). Only stored: a Snap run never touches the registry (ADR 0724).
        ["fileAssociations.markdown"] = "bool",
        ["fileAssociations.html"] = "bool",
        ["fileAssociations.askToMakeDefault"] = "bool",
        ["keyboard.shortcuts"] = "object", // changed shortcuts (folio-cb6)
        ["connections.claudeSessions"] = "bool", // Claude sessions may connect (ADR 0844); needed by a shot with inboxItems
    };

    private static IReadOnlyList<SnapInboxItem> ResolveInboxItems(SnapShotSpec shot, IReadOnlyList<KeyValuePair<string, JsonElement>> settings, string where)
    {
        if (shot.InboxItems is null)
        {
            return [];
        }

        if (shot.InboxItems.Length is 0 or > 10)
        {
            throw new SnapException($"{where}: inboxItems needs 1 to 10 items (leave it out for no session).");
        }

        if (!settings.Any(p => p.Key == "connections.claudeSessions" && p.Value.ValueKind == JsonValueKind.True))
        {
            throw new SnapException($"{where}: inboxItems needs the setting \"connections.claudeSessions\": true, or Folio refuses the session.");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var items = new List<SnapInboxItem>();
        foreach (SnapInboxItemSpec item in shot.InboxItems)
        {
            if (string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Title) || !ids.Add(item.Id))
            {
                throw new SnapException($"{where}: every inbox item needs a title and its own id ('{item.Id}').");
            }

            Folio.Core.SessionBridge.InboxItemKind kind = (item.Kind ?? "question") switch
            {
                "question" => Folio.Core.SessionBridge.InboxItemKind.Question,
                "task" => Folio.Core.SessionBridge.InboxItemKind.Task,
                "note" => Folio.Core.SessionBridge.InboxItemKind.Note,
                _ => throw new SnapException($"{where}: inbox item '{item.Id}': kind '{item.Kind}' is not question, task or note."),
            };
            Folio.Core.SessionBridge.InboxPriority priority = (item.Priority ?? "medium") switch
            {
                "low" => Folio.Core.SessionBridge.InboxPriority.Low,
                "medium" => Folio.Core.SessionBridge.InboxPriority.Medium,
                "high" => Folio.Core.SessionBridge.InboxPriority.High,
                _ => throw new SnapException($"{where}: inbox item '{item.Id}': priority '{item.Priority}' is not low, medium or high."),
            };
            items.Add(new SnapInboxItem(item.Id, kind, item.Title, item.Body, item.Options ?? [], item.Recommend, item.Because, priority));
        }

        return items;
    }

    private static IReadOnlyList<SnapComment> ResolveComments(SnapShotSpec shot, IReadOnlyList<SnapInput> inputs, string where)
    {
        if (shot.Comments is null)
        {
            return [];
        }

        if (shot.Comments.Length is 0 or > 20 || inputs.Count == 0)
        {
            throw new SnapException($"{where}: comments needs files and 1 to 20 comments (leave it out for none).");
        }

        var comments = new List<SnapComment>();
        foreach (SnapCommentSpec comment in shot.Comments)
        {
            if (string.IsNullOrWhiteSpace(comment.Quote) || comment.Quote.Contains('\n', StringComparison.Ordinal))
            {
                throw new SnapException($"{where}: a comment's quote is text on one line of the file.");
            }

            if (comment.File is { } file && !inputs.Any(i => string.Equals(i.FileName, file, StringComparison.OrdinalIgnoreCase)))
            {
                throw new SnapException($"{where}: comment file '{file}' is not one of the shot's files.");
            }

            SnapCommentReply[] replies = [.. (comment.Replies ?? []).Select(r => new SnapCommentReply(r.Agent, r.Text))];
            if (string.IsNullOrWhiteSpace(comment.Text) || replies.Any(r => string.IsNullOrWhiteSpace(r.Text)))
            {
                throw new SnapException($"{where}: every comment and reply needs a text.");
            }

            comments.Add(new SnapComment(comment.File, comment.Quote, comment.Text, replies, comment.Resolved == true));
        }

        return comments;
    }

    private static readonly string[] WatchModeNames = ["live", "monitored", "static"];

    private static KeyValuePair<string, JsonElement>[] ResolveSettings(Dictionary<string, JsonElement>? settings, string where)
    {
        if (settings is null)
        {
            return [];
        }

        if (settings.Count == 0)
        {
            throw new SnapException($"{where}: settings is empty (leave it out for the defaults).");
        }

        var result = new List<KeyValuePair<string, JsonElement>>(settings.Count);
        foreach ((string key, JsonElement value) in settings.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!SettingKinds.TryGetValue(key, out string? kind))
            {
                throw new SnapException(
                    $"{where}: setting '{key}' is not one of: {string.Join(", ", SettingKinds.Keys.Order(StringComparer.Ordinal))}.");
            }

            bool valid = kind switch
            {
                "bool" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                "object" => value.ValueKind == JsonValueKind.Object,
                "int" => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out _),
                "watchMode" => value.ValueKind == JsonValueKind.String && WatchModeNames.Contains(value.GetString()!, StringComparer.Ordinal),
                _ => value.ValueKind == JsonValueKind.Number,
            };
            if (!valid)
            {
                throw new SnapException($"{where}: setting '{key}' needs {(kind == "bool" ? "true or false" : kind == "object" ? "an object" : kind == "int" ? "a whole number" : kind == "watchMode" ? "\"live\", \"monitored\" or \"static\"" : "a number")}.");
            }

            result.Add(new KeyValuePair<string, JsonElement>(key, value.Clone()));
        }

        return [.. result];
    }

    private const int MaxSteps = 64;
    private const int MaxStepSeconds = 600;

    private static SnapStep[] ResolveSteps(SnapStepSpec[]? specs, IReadOnlyList<SnapInput> inputs, string baseDirectory, string where)
    {
        if (specs is null)
        {
            return [];
        }

        if (specs.Length == 0)
        {
            throw new SnapException($"{where}: afterLoad is empty (leave it out for none).");
        }

        if (specs.Length > MaxSteps)
        {
            throw new SnapException($"{where}: at most {MaxSteps} afterLoad steps.");
        }

        if (inputs.Count == 0)
        {
            throw new SnapException($"{where}: afterLoad needs the shot to open files (the steps act on a window and on its files).");
        }

        var fileNames = new HashSet<string>(inputs.Select(i => i.FileName), StringComparer.OrdinalIgnoreCase);
        var steps = new List<SnapStep>(specs.Length);
        for (int i = 0; i < specs.Length; i++)
        {
            SnapStepSpec spec = specs[i] ?? throw new SnapException($"{where}: afterLoad must not contain null.");
            int number = i + 1;
            string at = $"{where}, afterLoad step {number} ('{spec.Step}')";

            // The properties this step may carry; anything else is a mistake worth naming.
            (string Name, bool Present)[] given =
            [
                ("file", spec.File is not null), ("text", spec.Text is not null), ("base64", spec.Base64 is not null),
                ("path", spec.Path is not null), ("find", spec.Find is not null), ("replaceWith", spec.ReplaceWith is not null),
                ("id", spec.Id is not null), ("name", spec.Name is not null), ("nameContains", spec.NameContains is not null),
                ("inPage", spec.InPage is not null), ("timeoutSeconds", spec.TimeoutSeconds is not null),
                ("width", spec.Width is not null), ("height", spec.Height is not null),
            ];

            void Allow(params string[] allowed)
            {
                foreach ((string name, bool present) in given)
                {
                    if (present && !allowed.Contains(name, StringComparer.Ordinal))
                    {
                        throw new SnapException($"{at}: '{name}' is not used by this step.");
                    }
                }
            }

            string RequireFile(bool mustBeInput)
            {
                string? file = spec.File ?? throw new SnapException($"{at}: needs 'file'.");
                if (file.Length == 0 || file.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 || file is "." or "..")
                {
                    throw new SnapException($"{at}: '{file}' is not a plain file name (the file is inside the shot's input folder).");
                }

                if (mustBeInput && !fileNames.Contains(file))
                {
                    throw new SnapException($"{at}: '{file}' is not one of the shot's files ({string.Join(", ", fileNames.Order(StringComparer.OrdinalIgnoreCase))}).");
                }

                return file;
            }

            TimeSpan? Timeout()
            {
                if (spec.TimeoutSeconds is not { } seconds)
                {
                    return null;
                }

                return seconds is < 1 or > MaxStepSeconds
                    ? throw new SnapException($"{at}: timeoutSeconds must be 1 to {MaxStepSeconds}.")
                    : TimeSpan.FromSeconds(seconds);
            }

            SnapElement RequireElement()
            {
                if (string.IsNullOrWhiteSpace(spec.Id) && string.IsNullOrEmpty(spec.Name) && string.IsNullOrEmpty(spec.NameContains))
                {
                    throw new SnapException($"{at}: needs 'id' (an AutomationId), 'name' or 'nameContains'.");
                }

                return new SnapElement(spec.Id, spec.Name, spec.NameContains, spec.InPage ?? false);
            }

            switch (spec.Step)
            {
                case "writeFile":
                {
                    Allow("file", "text", "base64", "path");
                    string file = RequireFile(mustBeInput: false);
                    if ((spec.Text is null ? 0 : 1) + (spec.Base64 is null ? 0 : 1) + (spec.Path is null ? 0 : 1) != 1)
                    {
                        throw new SnapException($"{at}: needs exactly one of 'text', 'base64' and 'path'.");
                    }

                    byte[]? bytes = null;
                    string? source = null;
                    if (spec.Base64 is not null)
                    {
                        try
                        {
                            bytes = Convert.FromBase64String(spec.Base64);
                        }
                        catch (FormatException)
                        {
                            throw new SnapException($"{at}: the base64 is not valid.");
                        }
                    }
                    else if (spec.Path is not null)
                    {
                        source = System.IO.Path.GetFullPath(spec.Path, baseDirectory);
                        if (!File.Exists(source))
                        {
                            throw new SnapException($"{at}: the file '{source}' does not exist.");
                        }
                    }

                    steps.Add(new WriteFileStep(number, file, spec.Text, bytes, source));
                    break;
                }

                case "editFile":
                    Allow("file", "find", "replaceWith");
                    string edited = RequireFile(mustBeInput: true);
                    if (string.IsNullOrEmpty(spec.Find) || spec.ReplaceWith is null)
                    {
                        throw new SnapException($"{at}: needs a non-empty 'find' and a 'replaceWith'.");
                    }

                    steps.Add(new EditFileStep(number, edited, spec.Find, spec.ReplaceWith));
                    break;

                case "deleteFile":
                    Allow("file");
                    steps.Add(new DeleteFileStep(number, RequireFile(mustBeInput: true)));
                    break;

                case "waitElement":
                case "invoke":
                {
                    Allow("id", "name", "nameContains", "inPage", "timeoutSeconds");
                    SnapElement element = RequireElement();
                    steps.Add(spec.Step == "invoke"
                        ? new InvokeStep(number, element, Timeout())
                        : new WaitElementStep(number, element, Timeout()));
                    break;
                }

                case "setValue":
                    // inPage: a text box in the web page (the rendered view's find bar, Monaco's find widget; folio-6ov).
                    Allow("id", "name", "nameContains", "inPage", "timeoutSeconds", "text");
                    steps.Add(new SetValueStep(number, RequireElement(), spec.Text ?? throw new SnapException($"{at}: needs 'text' (the value to set)."), Timeout()));
                    break;

                case "scrollIntoView":
                    Allow("id", "name", "nameContains", "timeoutSeconds");
                    steps.Add(new ScrollIntoViewStep(number, RequireElement(), Timeout()));
                    break;

                case "select":
                    Allow("id", "name", "nameContains", "timeoutSeconds");
                    steps.Add(new SelectStep(number, RequireElement(), Timeout()));
                    break;

                case "toggle":
                    Allow("id", "name", "nameContains", "timeoutSeconds");
                    steps.Add(new ToggleStep(number, RequireElement(), Timeout()));
                    break;

                case "command":
                    Allow("id");
                    if (!AutomationProtocol.IsValidIdentifier(spec.Id))
                    {
                        throw new SnapException($"{at}: needs 'id', a command id such as view.toggleOutline (a letter, then letters, digits, '.', '_' or '-').");
                    }

                    steps.Add(new CommandStep(number, spec.Id));
                    break;

                case "resizeWindow":
                {
                    Allow("id", "width", "height", "timeoutSeconds");
                    if (!AutomationProtocol.IsValidIdentifier(spec.Id))
                    {
                        throw new SnapException($"{at}: needs 'id', the AutomationId of the owned window (SettingsWindow).");
                    }

                    int width = spec.Width ?? 0;
                    int height = spec.Height ?? 0;
                    if (width is < 200 or > 7680 || height is < 200 or > 4320)
                    {
                        throw new SnapException($"{at}: needs 'width' (200 to 7680) and 'height' (200 to 4320), in DIPs.");
                    }

                    steps.Add(new ResizeWindowStep(number, spec.Id, width, height, Timeout()));
                    break;
                }

                case "showToolTip":
                    Allow("id", "name");
                    if (!AutomationProtocol.IsValidIdentifier(spec.Id) || spec.Name is { Length: 0 or > AutomationProtocol.MaxNameLength })
                    {
                        throw new SnapException($"{at}: needs 'id' (the element's AutomationId, such as DocumentTab) and optionally 'name' (its accessible name; a tab's title).");
                    }

                    steps.Add(new ShowToolTipStep(number, spec.Id, spec.Name));
                    break;

                case "selectTab":
                    Allow("name", "timeoutSeconds");
                    steps.Add(new SelectTabStep(number, string.IsNullOrEmpty(spec.Name) ? throw new SnapException($"{at}: needs 'name' (the tab title).") : spec.Name, Timeout()));
                    break;

                case "waitRendered":
                    Allow("timeoutSeconds");
                    steps.Add(new WaitRenderedStep(number, Timeout()));
                    break;

                default:
                    throw new SnapException(
                        $"{at}: unknown step. Use writeFile, editFile, deleteFile, waitElement, invoke, setValue, scrollIntoView, select, toggle, command, selectTab, resizeWindow, showToolTip or waitRendered.");
            }
        }

        return [.. steps];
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
