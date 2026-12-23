using ChangeMarksMode = Folio.Core.Bridge.Protocol.ChangeMarksMode;
using WatchMode = Folio.Core.Changes.WatchMode;

namespace Folio.Core.Settings;

/// <summary>Colour theme choice (SPEC 4.1, 5.9). <see cref="System"/> follows Windows.</summary>
public enum ThemeMode
{
    System,
    Light,
    Dark,
}

/// <summary>Autosave (SPEC 5.3): off by default. <see cref="DelayMs"/> is the idle time before a save.</summary>
public sealed record AutosaveSettings
{
    public const int MinDelayMs = 250;
    public const int MaxDelayMs = 600_000;

    /// <summary>Default false: Folio never writes a user file except on explicit save unless this is on.</summary>
    public bool Enabled { get; init; }

    /// <summary>Default 1000. Range 250 to 600000.</summary>
    public int DelayMs { get; init; } = 1000;
}

/// <summary>Markdown rendering options (SPEC 4.1).</summary>
public sealed record MarkdownSettings
{
    /// <summary>
    /// Default false: remote images and other remote content are blocked, with a per-document
    /// "load remote content" bar. True loads remote content for every document.
    /// </summary>
    public bool AllowRemoteContent { get; init; }

    /// <summary>
    /// Default true: the user's <c>styles\preview.css</c> is applied to rendered Markdown and CSV previews (ADR 0271).
    /// False ignores the file without deleting it.
    /// </summary>
    public bool CustomCss { get; init; } = true;
}

/// <summary>HTML document options (SPEC 5.6).</summary>
public sealed record HtmlSettings
{
    /// <summary>Default true: scripts run in HTML documents; the per-document "Disable scripts" toggle overrides.</summary>
    public bool ScriptsEnabledByDefault { get; init; } = true;

    /// <summary>
    /// Default false: remote (http, https) content in HTML documents is blocked, with a per-document "load remote content"
    /// bar (ADR 0404). True loads it for every HTML document. Separate from <see cref="MarkdownSettings.AllowRemoteContent"/>:
    /// an HTML page can run script, so letting it reach the network is a bigger step than showing a remote image.
    /// </summary>
    public bool AllowRemoteContent { get; init; }

    /// <summary>
    /// The sites whose links HTML documents and LaTeX PDFs open in the browser without asking (<c>html.openLinksWithoutAsking</c>, ADR 0857).
    /// Default empty: Folio asks for every link. Each entry is one exact site: scheme, host and port. See
    /// <c>ExternalLink.ValidateSite</c> for the rules.
    /// </summary>
    public StringListSetting OpenLinksWithoutAsking { get; init; } = StringListSetting.Empty;
}

/// <summary>Editor basics (Monaco).</summary>
public sealed record EditorSettings
{
    public const int MinFontSize = 6;
    public const int MaxFontSize = 72;
    public const double MinZoom = 0.25;
    public const double MaxZoom = 5.0;

    /// <summary>Default true: Folio mostly edits prose.</summary>
    public bool WordWrap { get; init; } = true;

    /// <summary>Default false.</summary>
    public bool Minimap { get; init; }

    /// <summary>Default true.</summary>
    public bool LineNumbers { get; init; } = true;

    /// <summary>Editor font size in points. Default 14. Range 6 to 72.</summary>
    public int FontSize { get; init; } = 14;

    /// <summary>
    /// Content zoom factor, 1.0 is 100 percent. Default 1.0. Range 0.25 to 5.0. Despite the key name (<c>editor.zoom</c>, kept
    /// so existing files need no migration) this is the start zoom of every view of a document: the editor, the rendered
    /// Markdown and CSV view, the diff view and the isolated HTML view (folio-4x5.16, ADR 0734). A tab can be zoomed on its own
    /// (Ctrl+wheel, Ctrl+=, Ctrl+-); Ctrl+0 goes back to this value, and tabs not zoomed on their own follow it live.
    /// </summary>
    public double Zoom { get; init; } = 1.0;

    /// <summary>
    /// <c>editor.changeMarks</c> (M9, folio-d64.2.2, ADR 0834): how the marks of a change another program made stay on the page.
    /// Default <see cref="ChangeMarksMode.UntilNextWrite"/>. Stored as its wire name in lower case.
    /// </summary>
    public ChangeMarksMode ChangeMarks { get; init; } = ChangeMarksMode.UntilNextWrite;
}

/// <summary>Large-file handling (SPEC 5.10).</summary>
public sealed record LargeFileSettings
{
    public const long MinPreviewThresholdBytes = 64L * 1024;
    public const long MaxPreviewThresholdBytes = 1L << 40;

    /// <summary>
    /// Files larger than this open without live preview and show a notice.
    /// Default 5 MiB (5242880). Range 65536 to 2^40.
    /// </summary>
    public long PreviewThresholdBytes { get; init; } = 5L * 1024 * 1024;
}

/// <summary>
/// File-association toggles (SPEC 5.9). An installed Folio registers the enabled types per user (ProgID, "Open with",
/// "Open with Folio"; ADR 0720, 0724) and never makes itself the default app. All default false so Folio never touches
/// associations without a user action.
/// </summary>
public sealed record FileAssociationSettings
{
    public bool Markdown { get; init; }
    public bool Html { get; init; }

    /// <summary>
    /// Default false (<c>fileAssociations.latex</c>, ADR 0828): offer Folio for <c>.tex</c> files like the other types. The key
    /// existed before ADR 0200 removed the toggle (the key was kept on write, so an old value applies again); ADR 0201
    /// restored LaTeX.
    /// </summary>
    public bool Latex { get; init; }

    /// <summary>
    /// Default false (<c>fileAssociations.text</c>, ADR 0839): offer Folio for text and config files (<c>.txt .log .json .yaml .yml
    /// .toml .ini .xml</c>) like the other types. Never the default app; the "make default" offer stays Markdown-only.
    /// </summary>
    public bool Text { get; init; }

    /// <summary>
    /// Default false (<c>fileAssociations.folders</c>, ADR 0737): an installed Folio adds "Open with Folio" to File Explorer's
    /// menu for folders (right-click a folder, or the empty area inside one); the folder opens as a window's workspace. Off
    /// by default like the file types, so Folio never changes Explorer without a user action. Not a file association: it
    /// writes no ProgID and no Default apps capability.
    /// </summary>
    public bool Folders { get; init; }

    /// <summary>
    /// Default true (<c>fileAssociations.askToMakeDefault</c>, ADR 0735): while Markdown files are associated but Windows
    /// does not open them with Folio, an installed Folio offers once per run to open Windows' Default apps page for Folio.
    /// "Don't ask again" turns it off. Never written to the registry; the user makes the choice in Windows.
    /// </summary>
    public bool AskToMakeDefault { get; init; } = true;
}

/// <summary>The <c>folio</c> command and the Explorer preview pane handler of an installed Folio (ADR 0722, 0724, 0731, 0736).</summary>
public sealed record ShellSettings
{
    /// <summary>
    /// Default false (owner decision q15): an installed Folio puts <c>&lt;install root&gt;\current\bin</c> (the <c>folio</c>
    /// command) on the user's PATH only when this is on. The Settings window offers it (Windows integration). An install
    /// that had the entry before this setting existed keeps it: the key is then written as true (ADR 0731). Uninstall
    /// removes the entry whatever this says.
    /// </summary>
    public bool FolioOnPath { get; init; }

    /// <summary>
    /// Default false (<c>shell.explorerPreview</c>, ADR 0736): an installed Folio registers its Explorer preview pane handler
    /// for <c>.md</c> and <c>.markdown</c> (per user) only when this is on, and only for an extension where no other per-user
    /// preview handler is registered. Uninstall removes the registration whatever this says.
    /// </summary>
    public bool ExplorerPreview { get; init; }
}

/// <summary>
/// The view a file opened from disk starts in (folio-4x5.15, ADR 0733). File key values <c>raw</c>, <c>rendered</c>,
/// <c>split</c>. Mirrors the tab view modes of SPEC 5.2; Core has no dependency on the view models' enum.
/// </summary>
public enum DefaultViewMode
{
    /// <summary>The editor only.</summary>
    Raw,

    /// <summary>The rendered view only (preview, HTML page or table).</summary>
    Rendered,

    /// <summary>The editor and the rendered view side by side.</summary>
    Split,
}

/// <summary>How documents are shown (folio-4x5.15, ADR 0733).</summary>
public sealed record ViewSettings
{
    /// <summary>
    /// Default <see cref="DefaultViewMode.Rendered"/> (owner request 2026-12-11): a file opened from disk starts in this view
    /// when its format offers it. Formats without a rendered view (plain text, code, LaTeX) and files above
    /// <see cref="LargeFileSettings.PreviewThresholdBytes"/> start raw. Restored tabs keep their saved view, a new untitled
    /// document starts raw, and a caller that asks for a view (automation, <c>folio mcp open</c>) gets that view.
    /// </summary>
    public DefaultViewMode DefaultMode { get; init; } = DefaultViewMode.Rendered;
}

/// <summary>
/// The size of Folio's own interface (folio-4x5.16, ADR 0734): menus, tabs, the sidebar, the status bar, banners, the bars of
/// the editor page and Folio's windows and dialogs. Documents have their own zoom (<see cref="EditorSettings.Zoom"/>).
/// </summary>
public sealed record DisplaySettings
{
    public const double MinInterfaceScale = 1.0;
    public const double MaxInterfaceScale = 2.0;

    /// <summary>Interface size, 1.0 is 100 percent. Default 1.0. Range 1.0 to 2.0.</summary>
    public double InterfaceScale { get; init; } = 1.0;

    /// <summary>
    /// Default true: the Windows text size (Settings &gt; Accessibility &gt; Text size) multiplies <see cref="InterfaceScale"/>, and
    /// a change of it applies while Folio runs. False ignores it. It never changes the zoom of documents.
    /// </summary>
    public bool FollowWindowsTextSize { get; init; } = true;

    /// <summary>
    /// Default false. True gives every git repository with open tabs a color of its own for this run of Folio only (folio-7s4,
    /// ADR 0823): never saved, so each start assigns afresh. Any tab color rule beats it.
    /// </summary>
    public bool ColorTabsByRepository { get; init; }
}

/// <summary>Git repositories (ADR 0873).</summary>
public sealed record GitSettings
{
    /// <summary>
    /// Default true: the status bar and the folder tree say how files stand against Git, and changes since the last commit can be
    /// shown. False reads nothing of a repository for these.
    /// </summary>
    public bool Status { get; init; } = true;
}

/// <summary>Where the issues come from whose ids are marked in documents (ADR 0880). File key values <c>off</c>, <c>repositoryfile</c>, <c>eponine</c>.</summary>
public enum IssueIdSource
{
    /// <summary>Ids stay plain text and no list is read.</summary>
    Off,

    /// <summary>The list the beads tracker exports into the repository, <c>.beads/issues.jsonl</c>.</summary>
    RepositoryFile,

    /// <summary>The list of the project on the Eponine server the person connected (ADR 0882).</summary>
    Eponine,
}

/// <summary>Issue ids in documents (ADR 0880).</summary>
public sealed record IssueSettings
{
    /// <summary>Default <see cref="IssueIdSource.Off"/>.</summary>
    public IssueIdSource Source { get; init; } = IssueIdSource.Off;

    /// <summary>The longest <see cref="OtherDocuments"/>.</summary>
    public const int MaxProjectLength = 100;

    /// <summary>
    /// The project whose Eponine list explains documents that are in no project of their own (ADR 0882). Empty, the default: none.
    /// </summary>
    public string OtherDocuments { get; init; } = string.Empty;
}

/// <summary>Updates of an installed Folio (ADR 0702).</summary>
public sealed record UpdateSettings
{
    /// <summary>
    /// Default true (owner decision q14): an installed Folio checks the update feed (GitHub Releases) once after each start and
    /// asks before downloading anything. False checks only when the user runs "Check for Updates". Never applies in test or
    /// automation runs, or when Folio is not installed (ADR 0702).
    /// </summary>
    public bool CheckOnStartup { get; init; } = true;
}

/// <summary>Paper size of an exported PDF. <see cref="Auto"/> picks Letter or A4 from the Windows region (ADR 0610).</summary>
public enum PrintPageSize
{
    Auto,
    Letter,
    A4,
    Legal,
    A3,
    A5,
}

/// <summary>Page orientation of an exported PDF.</summary>
public enum PrintOrientation
{
    Portrait,
    Landscape,
}

/// <summary>The colours Export to PDF and Print use (folio-pq3, ADR 0614).</summary>
public enum PrintTheme
{
    /// <summary>
    /// Always light: a Markdown document is drawn in the light theme (diagrams and charts included) whatever the app shows, and an
    /// HTML page is laid out with <c>prefers-color-scheme: light</c>.
    /// </summary>
    Light,

    /// <summary>As shown: a Markdown document in the app's theme now (a dark document prints dark), an HTML page as the system prefers.</summary>
    Document,
}

/// <summary>
/// Page layout of Export to PDF and Print (SPEC 5.8, ADR 0610). The paper size and orientation apply to the PDF; Print takes
/// them from the system print dialog. Margins, backgrounds and the header and footer apply to both.
/// </summary>
public sealed record PrintSettings
{
    public const int MinMarginMm = 0;
    public const int MaxMarginMm = 50;

    /// <summary>Default <see cref="PrintPageSize.Auto"/>: Letter in the Americas, A4 elsewhere.</summary>
    public PrintPageSize PageSize { get; init; } = PrintPageSize.Auto;

    /// <summary>Default <see cref="PrintOrientation.Portrait"/>.</summary>
    public PrintOrientation Orientation { get; init; } = PrintOrientation.Portrait;

    /// <summary>The margin on every side in millimetres. Default 20. Range 0 to 50.</summary>
    public int MarginMm { get; init; } = 20;

    /// <summary>
    /// Default true: background colours (code blocks, table stripes, alerts, a dark theme's page) are printed as shown. A
    /// document exported in a dark theme is always printed with backgrounds, or its light text would vanish on white.
    /// </summary>
    public bool Backgrounds { get; init; } = true;

    /// <summary>Default false: no browser header (title, date) and footer (page number).</summary>
    public bool HeaderAndFooter { get; init; }

    /// <summary>
    /// Default <see cref="PrintTheme.Light"/> (ADR 0614): paper is light, so a document shown in the dark or high-contrast theme
    /// prints light unless this is <see cref="PrintTheme.Document"/>.
    /// </summary>
    public PrintTheme Theme { get; init; } = PrintTheme.Light;
}

/// <summary>
/// Local history (ADR 0833, owner decision q40): a version of each open document when it is opened, at every external (agent)
/// write and at every Folio save, kept in Folio's data folder. On by default. The oldest versions go first when a limit is passed.
/// </summary>
public sealed record HistorySettings
{
    public const int MinMaxAgeDays = 1;
    public const int MaxMaxAgeDays = 3650;
    public const int MinMaxVersionsPerFile = 1;
    public const int MaxMaxVersionsPerFile = 10_000;
    public const long MinMaxTotalBytes = 16L * 1024 * 1024;
    public const long MaxMaxTotalBytes = 1L << 40;

    /// <summary>Default true (<c>history.enabled</c>). False stops recording at once; existing history stays and is still trimmed.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Versions older than this many days are removed (<c>history.maxAgeDays</c>). Default 30. Range 1 to 3650.</summary>
    public int MaxAgeDays { get; init; } = 30;

    /// <summary>At most this many versions per file are kept (<c>history.maxVersionsPerFile</c>). Default 200. Range 1 to 10000.</summary>
    public int MaxVersionsPerFile { get; init; } = 200;

    /// <summary>
    /// At most this many bytes of version content in all (<c>history.maxTotalBytes</c>; distinct contents counted once).
    /// Default 1 GiB (1073741824). Range 16 MiB to 2^40.
    /// </summary>
    public long MaxTotalBytes { get; init; } = 1L << 30;

    /// <summary>Most user exclusion patterns (<c>history.exclude</c>).</summary>
    public const int MaxExcludePatterns = 100;

    /// <summary>Longest user exclusion pattern, in characters (the Windows file name limit is 255; 260 matches MAX_PATH).</summary>
    public const int MaxExcludePatternLength = 260;

    /// <summary>
    /// File-name globs of files local history never records, in addition to the built-in list of files that usually hold secrets
    /// (<c>history.exclude</c>, ADR 0833 user patterns addendum). Default empty. See <c>HistoryExclusions.ValidatePattern</c> for the rules.
    /// </summary>
    public StringListSetting Exclude { get; init; } = StringListSetting.Empty;
}

/// <summary>
/// Which folders Find in Files and Quick Open leave out (ADR 0508 addendum, folio-y2u.12).
/// </summary>
public sealed record SearchSettings
{
    /// <summary>
    /// Folder names skipped at any depth by Find in Files and Quick Open (<c>search.excludedFolders</c>), compared without case.
    /// Default <c>node_modules</c>, <c>.git</c>, <c>bin</c>, <c>obj</c> (<see cref="Workspace.WorkspaceDefaults.ExcludedDirectoryNames"/>).
    /// May be emptied to search everywhere. See <c>WorkspaceDefaults.ValidateFolderName</c> for the rules.
    /// </summary>
    public StringListSetting ExcludedFolders { get; init; } = StringListSetting.From(Workspace.WorkspaceDefaults.ExcludedDirectoryNames);
}

/// <summary>
/// The complete, validated settings snapshot. Immutable: reads are plain property reads on a
/// snapshot, so they are cheap and thread-safe. Every property has a documented default; a settings
/// file only needs to contain the keys the user changed. To add a setting later: add a property
/// with a default here and one line in <c>SettingsSchema</c>; no file migration is needed.
/// </summary>
public sealed record FolioSettings
{
    /// <summary>The schema version this build reads and writes (file key <c>schemaVersion</c>).</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>All defaults.</summary>
    public static FolioSettings Defaults { get; } = new();

    /// <summary>Default <see cref="ThemeMode.System"/>.</summary>
    public ThemeMode Theme { get; init; } = ThemeMode.System;

    /// <summary>
    /// The watch mode new tabs start in (<c>watchMode.default</c>, ADR 0838; default <see cref="WatchMode.Live"/>, owner decision
    /// q47). Replaces the boolean <c>autoReloadWhenClean</c>, which is no longer read (0.9.13); the start-up migration
    /// <c>SettingsStore.MigrateLegacyWatchMode</c> converts it once (true: <see cref="WatchMode.Live"/>, false <see cref="WatchMode.Monitored"/>).
    /// </summary>
    public WatchMode WatchModeDefault { get; init; } = WatchMode.Live;

    /// <summary>Default true (SPEC 5.1): unsaved buffers survive quitting and are restored.</summary>
    public bool HotExit { get; init; } = true;

    /// <summary>The view files open in (ADR 0733).</summary>
    public ViewSettings View { get; init; } = new();

    /// <summary>Interface size and the Windows text size (ADR 0734).</summary>
    public DisplaySettings Display { get; init; } = new();
    public GitSettings Git { get; init; } = new();

    public IssueSettings Issues { get; init; } = new();

    public AutosaveSettings Autosave { get; init; } = new();
    public MarkdownSettings Markdown { get; init; } = new();
    public HtmlSettings Html { get; init; } = new();
    public EditorSettings Editor { get; init; } = new();
    public LargeFileSettings LargeFile { get; init; } = new();
    public FileAssociationSettings FileAssociations { get; init; } = new();

    /// <summary>Export to PDF and Print (SPEC 5.8, ADR 0610).</summary>
    public PrintSettings Print { get; init; } = new();

    /// <summary>Folders Find in Files and Quick Open skip (ADR 0508 addendum).</summary>
    public SearchSettings Search { get; init; } = new();

    /// <summary>Update checks of an installed Folio (ADR 0702).</summary>
    public UpdateSettings Updates { get; init; } = new();

    /// <summary>The <c>folio</c> command on PATH (ADR 0731).</summary>
    public ShellSettings Shell { get; init; } = new();

    /// <summary>Local history of open documents (ADR 0833).</summary>
    public HistorySettings History { get; init; } = new();

    /// <summary>Out-of-process connectors (ADR 0841, 0844).</summary>
    public ConnectionSettings Connections { get; init; } = new();

    /// <summary>The user's own keyboard shortcuts (ADR 0866).</summary>
    public KeyboardSettings Keyboard { get; init; } = new();
}

/// <summary>Keyboard shortcuts (ADR 0866).</summary>
public sealed record KeyboardSettings
{
    /// <summary>What the user changed, by command id (<c>keyboard.shortcuts</c>). Default empty: every command has its default shortcut.</summary>
    public ShortcutOverrides Shortcuts { get; init; } = ShortcutOverrides.Empty;
}

/// <summary>
/// Connectors: programs outside Folio that talk to it through a versioned protocol (ADR 0841). Each can be switched off;
/// Settings, Connections shows them (ADR 0844).
/// </summary>
public sealed record ConnectionSettings
{
    /// <summary>
    /// Default false (<c>connections.claudeSessions</c>, ADR 0844, Accepted (revisit)): Claude sessions (the <c>folio-link</c> mod
    /// through <c>folio bridge</c>, ADR 0840) may show items in the Inbox and receive the person's answers. Off: Folio refuses
    /// their hello with <c>error connectorOff</c>, and switching it off ends the sessions that are connected.
    /// </summary>
    public bool ClaudeSessions { get; init; }

    /// <summary>
    /// Default false (<c>connections.inboxToasts</c>, owner answer q54, ADR 0844 as built folio-ltg.10): a Windows notification for a
    /// high-priority Inbox item (installed copies only). Off until the owner has verified toasts on an installed copy; while off,
    /// Folio makes no toast call at all.
    /// </summary>
    public bool InboxToasts { get; init; }

    /// <summary>
    /// Default false (<c>connections.openRequests</c>, ADR 0881): programs may ask, through <c>folio --ask-open</c>, to open a file of a
    /// project. Folio asks the person for each project folder that is not in <see cref="OpenRequestFolders"/>. Off: every request is refused.
    /// </summary>
    public bool OpenRequests { get; init; }

    /// <summary>
    /// The project folders whose files such programs open without a question (<c>connections.openRequestFolders</c>, ADR 0881). Filled by
    /// the question's "Allow for this folder" or in Settings; without effect while <see cref="OpenRequests"/> is off.
    /// </summary>
    public StringListSetting OpenRequestFolders { get; init; } = StringListSetting.Empty;
}
