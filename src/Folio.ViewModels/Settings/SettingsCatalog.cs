using System.Globalization;
using Folio.Core.Settings;
using ChangeMarksMode = Folio.Core.Bridge.Protocol.ChangeMarksMode;
using WatchMode = Folio.Core.Changes.WatchMode;

namespace Folio.ViewModels.Settings;

/// <summary>A label that tells a user what kind of setting a row is (ADR 0808). Shown as text, never as colour alone.</summary>
public enum SettingTag
{
    /// <summary>No tag.</summary>
    None = 0,

    /// <summary>Writes to Windows for the current user (registry entries, the user PATH).</summary>
    ChangesWindows,

    /// <summary>Lets Folio, or a document, reach the network.</summary>
    UsesInternet,
}

/// <summary>One page of the settings window (ADR 0808).</summary>
/// <param name="Id">Stable id, used in AutomationIds (<c>SettingsPage_{Id}</c>).</param>
/// <param name="Title">The page name in the list and its heading.</param>
/// <param name="Glyph">Segoe Fluent Icons code point.</param>
/// <param name="Separated">Drawn after a separator at the end of the list.</param>
public sealed record SettingsPageInfo(string Id, string Title, string Glyph, bool Separated = false);

/// <summary>
/// One row of the settings window (ADR 0808): a settings key, or an action row (<see cref="Key"/> null) such as "Check for
/// updates now". The window's labels, descriptions, search keywords and tags come only from here, so screen-reader names,
/// help text and search use the same words as the screen.
/// </summary>
/// <param name="Id">The key for a setting; <c>#name</c> for an action row. Used to look rows up from XAML.</param>
/// <param name="Key">The <c>settings.json</c> key, or null for an action row.</param>
/// <param name="PageId">The page (<see cref="SettingsPageInfo.Id"/>).</param>
/// <param name="GroupId">The group on the page, <c>page.name</c>.</param>
/// <param name="Label">What the setting does, sentence case, at most six words, no units or conditions.</param>
/// <param name="Description">One plain sentence; a second only for a safety consequence.</param>
/// <param name="Keywords">Extra search words (synonyms, old names, jargon such as "hot exit").</param>
public sealed record SettingInfo(string Id, string? Key, string PageId, string GroupId, string Label, string Description, string Keywords)
{
    /// <summary>What kind of setting it is.</summary>
    public SettingTag Tag { get; init; }

    /// <summary>Does something only in an installed Folio (the Windows integration switches).</summary>
    public bool InstalledOnly { get; init; }

    /// <summary>In the page's collapsed "Advanced" part.</summary>
    public bool Advanced { get; init; }

    /// <summary>
    /// Only points to a setting on another page (it is not a setting itself): the window shows it in results but does not count it
    /// as a match.
    /// </summary>
    public bool IsPointer { get; init; }

    /// <summary>Indented under the row before it (it depends on that row).</summary>
    public bool Child { get; init; }

    /// <summary>Segoe Fluent Icons code point drawn at the left of the row; empty for child rows.</summary>
    public string Glyph { get; init; } = string.Empty;

    /// <summary>The value as the window says it ("On", "125%", "14 pt"); null for action rows.</summary>
    public Func<FolioSettings, string>? Format { get; init; }

    /// <summary>What resetting this setting does to Windows, for the per-page reset confirmation; null when nothing.</summary>
    public string? ResetNote { get; init; }
}

/// <summary>A group heading on a page.</summary>
/// <param name="Id"><c>page.name</c>.</param>
/// <param name="Heading">Shown above the group's rows.</param>
public sealed record SettingsGroupInfo(string Id, string Heading);

/// <summary>
/// The information architecture of the settings window (folio-5l5, ADR 0808; design in <c>docs/design/settings-redesign.md</c>):
/// pages in the order people visit them, groups and rows most used first, and for every settings key exactly one row
/// (a test fails when a key is added to the schema without a row here). Presentation only: Core owns the keys and values.
/// </summary>
public static partial class SettingsCatalog
{
    private static readonly CultureInfo Culture = CultureInfo.CurrentCulture;

    /// <summary>The choices for the colour theme.</summary>
    public static IReadOnlyList<SettingsChoice<ThemeMode>> ThemeChoices { get; } =
    [
        new(ThemeMode.System, "System"),
        new(ThemeMode.Light, "Light"),
        new(ThemeMode.Dark, "Dark"),
    ];

    /// <summary>The choices for the view files open in (ADR 0733).</summary>
    public static IReadOnlyList<SettingsChoice<DefaultViewMode>> DefaultViewModeChoices { get; } =
    [
        new(DefaultViewMode.Rendered, "Rendered"),
        new(DefaultViewMode.Split, "Split"),
        new(DefaultViewMode.Raw, "Raw"),
    ];

    /// <summary>The choices for where the issues of marked ids come from (ADR 0880).</summary>
    public static IReadOnlyList<SettingsChoice<IssueIdSource>> IssueIdSourceChoices { get; } =
    [
        new(IssueIdSource.Off, "Off"),
        new(IssueIdSource.RepositoryFile, "Issue file in the repository"),
        new(IssueIdSource.Eponine, "Eponine"),
    ];

    /// <summary>
    /// What the Eponine source does with the person's data, approved word for word by the owner (q81, ADR 0882). Changing it, or what Folio
    /// does so that it no longer holds, needs the owner.
    /// </summary>
    internal const string EponinePrivacyText =
        "Folio downloads the list of issue numbers, titles and states for your project from Eponine, over the internet, with a key that can only read these lists. "
        + "Folio tells Eponine which project it wants. It never sends your documents, their names, or which issues you look at. "
        + "A copy of the list stays on this computer so that ids also work offline; switching this off deletes it.";

    /// <summary>The choices for the watch mode new tabs start in (ADR 0838), in the order of the ADR's owner decision.</summary>
    public static IReadOnlyList<SettingsChoice<WatchMode>> WatchModeChoices { get; } =
    [
        new(WatchMode.Live, "Live"),
        new(WatchMode.Monitored, "Monitored"),
        new(WatchMode.Static, "Static"),
    ];

    /// <summary>The choices for how the marks of a change another program made stay on the page (ADR 0834).</summary>
    public static IReadOnlyList<SettingsChoice<ChangeMarksMode>> ChangeMarksChoices { get; } =
    [
        new(ChangeMarksMode.UntilNextWrite, "Next change"),
        new(ChangeMarksMode.UntilCleared, "Until cleared"),
        new(ChangeMarksMode.Fade, "Flash only"),
    ];

    /// <summary>What each choice of <see cref="ChangeMarksChoices"/> does, in plain words; shown under the card.</summary>
    public const string ChangeMarksExplanation =
        "Next change: the marks stay until the next change from outside replaces them.\n"
        + "Until cleared: marks add up from one change to the next until you press Esc or choose Changes, Clear Change Marks.\n"
        + "Flash only: a brief flash only. No marks stay, so there is nothing to step through and no count.";

    /// <summary>The paper sizes of an exported PDF (ADR 0610).</summary>
    public static IReadOnlyList<SettingsChoice<PrintPageSize>> PrintPageSizeChoices { get; } =
    [
        new(PrintPageSize.Auto, "Automatic"),
        new(PrintPageSize.Letter, "Letter"),
        new(PrintPageSize.A4, "A4"),
        new(PrintPageSize.Legal, "Legal"),
        new(PrintPageSize.A3, "A3"),
        new(PrintPageSize.A5, "A5"),
    ];

    /// <summary>The page orientations of an exported PDF.</summary>
    public static IReadOnlyList<SettingsChoice<PrintOrientation>> PrintOrientationChoices { get; } =
    [
        new(PrintOrientation.Portrait, "Portrait"),
        new(PrintOrientation.Landscape, "Landscape"),
    ];

    /// <summary>The colours Print and PDF use (ADR 0614).</summary>
    public static IReadOnlyList<SettingsChoice<PrintTheme>> PrintThemeChoices { get; } =
    [
        new(PrintTheme.Light, "Always light"),
        new(PrintTheme.Document, "As shown on screen"),
    ];

    /// <summary>The pages, in list order.</summary>
    public static IReadOnlyList<SettingsPageInfo> Pages { get; } =
    [
        new("appearance", "Appearance", ""),
        new("files", "Files", ""),
        new("editor", "Editor", ""),
        new("preview", "Preview", ""),
        new("privacy", "Privacy and security", ""),
        new("print", "Print and PDF", ""),
        new("integration", "Windows integration", ""),
        new("connections", "Connections", "\uE71B"),
        new("keyboard", "Keyboard", "\uE765"),
        new("about", "Updates and about", "", Separated: true),
    ];

    /// <summary>The groups, in page order. A group whose heading equals its page's title shows no heading.</summary>
    public static IReadOnlyList<SettingsGroupInfo> Groups { get; } =
    [
        new("appearance.theme", "Theme"),
        new("appearance.size", "Size"),
        new("appearance.tabs", "Tabs"),
        new("files.changes", "When a file changes on disk"),
        new("files.saving", "Saving"),
        new("files.opening", "Opening"),
        new("files.history", "Local history"),
        new("files.comments", "Comments"),
        new("files.git", "Git"),
        new("files.issues", "Issues"),
        new("files.search", "Search"),
        new("files.advanced", "Advanced"),
        new("editor.editor", "Editor"),
        new("preview.markdown", "Markdown"),
        new("privacy.markdown", "Markdown documents"),
        new("privacy.html", "HTML documents"),
        new("print.page", "Page"),
        new("print.content", "Content"),
        new("integration.open", "Open with Folio"),
        new("integration.commandLine", "Command line"),
        new("integration.explorer", "File Explorer"),
        new("connections.connectors", "Connections"),
        new("connections.openRequests", "Opening files"),
        new("keyboard.shortcuts", "Keyboard shortcuts"),
        new("about.updates", "Updates"),
        new("about.file", "Settings file"),
        new("about.keyboard", "Keyboard"),
    ];

    /// <summary>Every row, in page and group order.</summary>
    public static IReadOnlyList<SettingInfo> Rows { get; } = BuildRows();

    /// <summary>The page with <paramref name="id"/>.</summary>
    public static SettingsPageInfo Page(string id) => Pages.First(p => p.Id == id);

    /// <summary>The row with <paramref name="id"/> (a settings key or an action row's <c>#name</c>).</summary>
    public static SettingInfo Row(string id) => Rows.First(r => r.Id == id);

    /// <summary>A whole percentage, "125%".</summary>
    internal static string Percent(double factor) => ZoomLevels.Percent(factor);

    internal static string Number(double value) => value.ToString("0.######", Culture);

    /// <summary>The unit word for <paramref name="value"/>: <paramref name="singular"/> for exactly one, otherwise <paramref name="plural"/> ("1 second", "0.5 seconds", "2 seconds").</summary>
    public static string UnitFor(double value, string singular, string plural) => value == 1 ? singular : plural;

    /// <summary>The number and its unit word, "1 second" or "30 seconds".</summary>
    public static string Quantity(double value, string singular, string plural) => Number(value) + " " + UnitFor(value, singular, plural);

    private static string OnOff(bool value) => value ? "On" : "Off";

    private static string Choice<T>(IReadOnlyList<SettingsChoice<T>> choices, T value) =>
        choices.FirstOrDefault(c => EqualityComparer<T>.Default.Equals(c.Value, value))?.Label ?? value?.ToString() ?? string.Empty;

    private static SettingInfo Switch(string key, string page, string group, string label, string description, string keywords, Func<FolioSettings, bool> get) =>
        new(key, key, page, group, label, description, keywords) { Format = s => OnOff(get(s)) };

    private static SettingInfo Value(string key, string page, string group, string label, string description, string keywords, Func<FolioSettings, string> format) =>
        new(key, key, page, group, label, description, keywords) { Format = format };

    private static SettingInfo Action(string id, string page, string group, string label, string description, string keywords) =>
        new(id, null, page, group, label, description, keywords);

    private static List<SettingInfo> BuildRows() =>
    [
        // ---- Appearance ----
        Value("theme", "appearance", "appearance.theme", "Colour theme",
            "System follows Windows, including high contrast themes.",
            "dark mode light mode color colour appearance high contrast",
            s => Choice(ThemeChoices, s.Theme)) with { Glyph = "" },
        Value("editor.zoom", "appearance", "appearance.size", "Document zoom",
            "How large documents are shown in every view. View, Zoom In and Zoom Out change one tab; Reset Zoom returns it here.",
            "content zoom accessibility text size magnify bigger smaller",
            s => Percent(s.Editor.Zoom)) with { Glyph = "" },
        Value("display.interfaceScale", "appearance", "appearance.size", "Interface size",
            "Menus, tabs, the sidebar and Folio's windows. Documents use Document zoom.",
            "accessibility text size scale ui dpi bigger smaller",
            s => Percent(s.Display.InterfaceScale)) with { Glyph = "" },
        Switch("display.followWindowsTextSize", "appearance", "appearance.size", "Follow the Windows text size",
            "Multiplies the interface size by the text size in Windows Settings, Accessibility.",
            "accessibility text size scale", s => s.Display.FollowWindowsTextSize) with { Child = true },
        Switch("display.colorTabsByRepository", "appearance", "appearance.tabs", "Color tabs by repository automatically",
            "Tabs from each git repository get a color of their own while Folio runs. Not saved: each start assigns afresh. Colors you set with Tab Color win.",
            "tab color colour repository repo git project automatic stripe", s => s.Display.ColorTabsByRepository) with { Glyph = "" },

        // ---- Files ----
        Value("watchMode.default", "files", "files.changes", "New tabs watch files",
            "Live shows a new version at once and highlights what changed. Monitored tells you a newer version is on disk. Static does not watch. Each tab can be changed on its own.",
            "auto reload automatically agent watch external change live monitored static mode", s => Choice(WatchModeChoices, s.WatchModeDefault)) with { Glyph = "" },
        Value("editor.changeMarks", "files", "files.changes", "Change marks",
            "How long Folio marks what another program changed. F8 and Shift+F8 step through the marks.",
            "change marks highlight highlights changed agent external outside f8 next previous clear fade keep persist",
            s => Choice(ChangeMarksChoices, s.Editor.ChangeMarks)) with { Glyph = "\uE7E6" },
        Switch("autosave.enabled", "files", "files.saving", "Save automatically",
            "Never saves untitled documents, read-only files, or a file that changed on disk.",
            "autosave auto save", s => s.Autosave.Enabled) with { Glyph = "" },
        Value("autosave.delayMs", "files", "files.saving", "After",
            "Time without typing before a changed file is saved.",
            "autosave delay wait seconds milliseconds",
            s => Quantity(s.Autosave.DelayMs / 1000.0, "second", "seconds")) with { Child = true },
        Switch("hotExit", "files", "files.saving", "Restore unsaved changes",
            "Keep unsaved edits when Folio quits and bring them back next time.",
            "hot exit session unsaved", s => s.HotExit) with { Glyph = "" },
        Value("view.defaultMode", "files", "files.opening", "Open files in",
            "Text, code and files over the large file limit always open raw. Restored tabs keep their view.",
            "default view mode rendered split raw",
            s => Choice(DefaultViewModeChoices, s.View.DefaultMode)) with { Glyph = "" },
        Switch("history.enabled", "files", "files.history", "Keep local history",
            "Keeps a copy of each open file when it opens, when another program changes it, and when you save. View, Local History shows them.",
            "history versions backup snapshot agent restore previous undo", s => s.History.Enabled) with { Glyph = "" },
        Value("history.maxAgeDays", "files", "files.history", "Keep versions for",
            "Older versions are removed.", "history days age retention",
            s => Quantity(s.History.MaxAgeDays, "day", "days")) with { Child = true },
        Value("history.maxVersionsPerFile", "files", "files.history", "Versions per file",
            "When a file has more, its oldest versions are removed.", "history versions count retention",
            s => s.History.MaxVersionsPerFile.ToString(Culture)) with { Child = true },
        Value("history.maxTotalBytes", "files", "files.history", "Space for history",
            "For all files together. When history needs more, the oldest versions are removed.", "history disk space size limit megabytes mib",
            s => Number(s.History.MaxTotalBytes / (1024.0 * 1024.0)) + " MiB") with { Child = true },
        Action("#historyStorage", "files", "files.history", "Stored history",
            "Kept only on this computer, in Folio's data folder. Uninstalling Folio does not remove it; Clear history does.",
            "history clear delete space used disk folder privacy remove") with { Child = true },
        Action("#historyExcluded", "files", "files.history", "Files history never keeps",
            "Files with these names usually hold passwords, keys or tokens, so Folio never copies them into history. Templates such as .env.example are kept.",
            "history secrets exclude excluded env pem key credentials password token private ignore") with { Child = true },
        Value("history.exclude", "files", "files.history", "Your own excluded names",
            "File names (with * and ? wildcards, such as *.secret or notes-private.md) whose history Folio never keeps, in addition to the names above. Versions kept earlier are not removed; Clear history removes them.",
            "history exclude excluded ignore pattern glob name private never keep secret",
            s => s.History.Exclude.Count == 0 ? "None" : Quantity(s.History.Exclude.Count, "name", "names")) with { Child = true },
        Action("#commentsStorage", "files", "files.comments", "Stored comments",
            "Your comments on documents, each with a copy of its passage, are kept only on this computer, in Folio's data folder. An agent that uses folio mcp can read and answer them.",
            "comments review delete all clear remove privacy agent mcp marks") with { Glyph = "\uE90A" },
        Switch("git.status", "files", "files.git", "Show Git status",
            "The status bar and the folder tree show which files are modified, staged, untracked or in conflict, and Changes, Show Changes Since Last Commit compares with the last commit. Folio only reads the repository.",
            "git repository status modified staged untracked ignored conflict commit head diff version control", s => s.Git.Status) with { Glyph = "\uE943" },
        Value("issues.source", "files", "files.issues", "Explain issue ids",
            "Marks ids such as folio-d64.6 in rendered Markdown and notebooks, and shows the issue's title and state when you point at one. The list is the file the beads issue tracker keeps in the repository, .beads/issues.jsonl, which Folio only reads, or it comes from your Eponine server.",
            "issue ids beads bd tracker ticket title state status hover tooltip repository jsonl underline eponine",
            s => Choice(IssueIdSourceChoices, s.Issues.Source)) with { Glyph = "\uE8EC" },
        Action("#eponine", "files", "files.issues", "Issue lists from Eponine", EponinePrivacyText,
            "eponine server connect disconnect key sign in code issue list network privacy download copy offline") with { Child = true },
        Value("issues.otherDocuments", "files", "files.issues", "List for documents without a project",
            "Explains ids in documents that are in no repository with an issue tracker. The others always use the list of their own project.",
            "eponine issue list default project other documents outside repository",
            s => s.Issues.OtherDocuments.Length == 0 ? "None" : "Chosen") with { Child = true },
        Value("search.excludedFolders", "files", "files.search", "Folders searches skip",
            "Folders with these names are left out at any depth, whatever they hold. Takes effect the next time you search and the next time Quick Open's file list refreshes (a moment after this changes).",
            "search find in files quick open exclude excluded skip ignore folder directory node_modules git bin obj",
            s => Quantity(s.Search.ExcludedFolders.Count, "folder", "folders")),
        Value("largeFile.previewThresholdBytes", "files", "files.advanced", "Large file limit",
            "Files larger than this open without live preview.",
            "size threshold performance preview limit",
            s => Number(s.LargeFile.PreviewThresholdBytes / (1024.0 * 1024.0)) + " MiB") with { Advanced = true, Glyph = "" },

        // ---- Editor ----
        Switch("editor.wordWrap", "editor", "editor.editor", "Word wrap",
            "Wrap long lines at the edge of the editor.", "wrap lines", s => s.Editor.WordWrap) with { Glyph = "" },
        Switch("editor.lineNumbers", "editor", "editor.editor", "Line numbers",
            "Show line numbers beside the text.", "gutter", s => s.Editor.LineNumbers) with { Glyph = "" },
        Value("editor.fontSize", "editor", "editor.editor", "Font size",
            "Document zoom also applies.", "text size points pt font",
            s => s.Editor.FontSize.ToString(Culture) + " pt") with { Glyph = "" },
        Switch("editor.minimap", "editor", "editor.editor", "Minimap",
            "A small overview of the whole file at the right edge.", "overview", s => s.Editor.Minimap) with { Glyph = "" },

        // ---- Preview ----
        Switch("markdown.customCss", "preview", "preview.markdown", "Use my preview stylesheet",
            "styles\\preview.css in the settings folder restyles rendered Markdown and CSV.",
            "css custom style stylesheet", s => s.Markdown.CustomCss) with { Glyph = "" },
        Action("#privacyPointer", "preview", "preview.markdown", "Remote content and HTML scripts",
            "These are on the Privacy and security page.", "remote images scripts javascript") with { IsPointer = true, Glyph = "" },

        // ---- Privacy and security ----
        Switch("markdown.allowRemoteContent", "privacy", "privacy.markdown", "Load remote images and content",
            "Off: blocked, with a bar to load them for one document.",
            "images tracking network internet remote", s => s.Markdown.AllowRemoteContent) with { Glyph = "", Tag = SettingTag.UsesInternet },
        Switch("html.scriptsEnabledByDefault", "privacy", "privacy.html", "Run scripts",
            "Each document can still turn its scripts off.",
            "javascript js scripts", s => s.Html.ScriptsEnabledByDefault) with { Glyph = "" },
        Switch("html.allowRemoteContent", "privacy", "privacy.html", "Let pages load remote content",
            "Pages can then reach the network. Off: a bar lets you allow it for one document.",
            "network internet remote", s => s.Html.AllowRemoteContent) with { Glyph = "", Tag = SettingTag.UsesInternet },
        Value("html.openLinksWithoutAsking", "privacy", "privacy.html", "Links that open without asking",
            "Folio asks before a link in an HTML document or a LaTeX PDF opens your browser. Links to these exact sites open at once. Email links are always asked about.",
            "link links site sites browser open ask always prompt website mailto email",
            s => s.Html.OpenLinksWithoutAsking.Count == 0 ? "None" : Quantity(s.Html.OpenLinksWithoutAsking.Count, "site", "sites")),

        // ---- Print and PDF ----
        Value("print.pageSize", "print", "print.page", "Paper size",
            "Export to PDF only. Print uses the print dialog. Automatic picks Letter or A4 from the Windows region.", "page size a4 letter legal a3 a5 pdf",
            s => Choice(PrintPageSizeChoices, s.Print.PageSize)) with { Glyph = "" },
        Value("print.orientation", "print", "print.page", "Orientation",
            "Export to PDF only.", "portrait landscape pdf",
            s => Choice(PrintOrientationChoices, s.Print.Orientation)) with { Glyph = "" },
        Value("print.marginMm", "print", "print.page", "Margins",
            "On every side, in millimetres.", "margin millimetres millimeters mm",
            s => s.Print.MarginMm.ToString(Culture) + " mm") with { Glyph = "" },
        Value("print.theme", "print", "print.content", "Colours",
            "Always light: dark documents print light. As shown on screen: a dark document prints dark.",
            "colors colours dark light theme",
            s => Choice(PrintThemeChoices, s.Print.Theme)) with { Glyph = "" },
        Switch("print.backgrounds", "print", "print.content", "Background colours",
            "Code blocks, table stripes and alerts keep their backgrounds.", "background colors colours",
            s => s.Print.Backgrounds) with { Glyph = "" },
        Switch("print.headerAndFooter", "print", "print.content", "Header and footer",
            "Title and date at the top, page number at the bottom.", "header footer page number title date",
            s => s.Print.HeaderAndFooter) with { Glyph = "" },

        // ---- Windows integration ----
        Switch("fileAssociations.markdown", "integration", "integration.open", "Markdown files",
            ".md and .markdown: Open with menu, \"Open with Folio\" and Default apps. For your account only; uninstalling removes it.",
            "file associations registry default app open with", s => s.FileAssociations.Markdown)
            with { Glyph = "", Tag = SettingTag.ChangesWindows, InstalledOnly = true, ResetNote = "Folio will stop being offered for .md and .markdown files." },
        Switch("fileAssociations.html", "integration", "integration.open", "HTML files",
            ".html and .htm, the same way.",
            "file associations registry default app open with", s => s.FileAssociations.Html)
            with { Glyph = "", Tag = SettingTag.ChangesWindows, InstalledOnly = true, ResetNote = "Folio will stop being offered for .html and .htm files." },
        Switch("fileAssociations.latex", "integration", "integration.open", "LaTeX files",
            ".tex, the same way.",
            "file associations registry default app open with latex tex", s => s.FileAssociations.Latex)
            with { Glyph = "", Tag = SettingTag.ChangesWindows, InstalledOnly = true, ResetNote = "Folio will stop being offered for .tex files." },
        Switch("fileAssociations.text", "integration", "integration.open", "Text and config files",
            ".txt, .log, .json, .yaml, .yml, .toml, .ini and .xml, the same way.",
            "file associations registry default app open with text txt log json yaml yml toml ini xml config", s => s.FileAssociations.Text)
            with { Glyph = "", Tag = SettingTag.ChangesWindows, InstalledOnly = true, ResetNote = "Folio will stop being offered for text and config files." },
        Action("#defaultApp", "integration", "integration.open", "Default app",
            "Which app Windows opens these files with, and a way to make Folio the default.",
            "default app make default check again windows settings") with { Child = true },
        Switch("fileAssociations.askToMakeDefault", "integration", "integration.open", "Remind me when Folio is not the default",
            "Asks once per start while Markdown files open in another app.",
            "default app offer notice ask", s => s.FileAssociations.AskToMakeDefault) with { Child = true },
        Switch("fileAssociations.folders", "integration", "integration.open", "Folders",
            "Right-click a folder, or the space inside one, in File Explorer: \"Open with Folio\" opens it as the window's folder. For your account only; uninstalling removes it.",
            "folder directory workspace file explorer context menu right-click open with", s => s.FileAssociations.Folders)
            with { Glyph = "", Tag = SettingTag.ChangesWindows, InstalledOnly = true, ResetNote = "\"Open with Folio\" will be removed from File Explorer's menu for folders." },
        Switch("shell.folioOnPath", "integration", "integration.commandLine", "Add folio to my PATH",
            "Lets terminals and git run folio, for example git config core.editor \"folio --wait\". Your user PATH only; new terminals see it.",
            "command line terminal cli path editor git", s => s.Shell.FolioOnPath)
            with { Glyph = "", Tag = SettingTag.ChangesWindows, InstalledOnly = true, ResetNote = "The folio command will be removed from your PATH." },
        Switch("shell.explorerPreview", "integration", "integration.explorer", "Preview Markdown in the preview pane",
            "Rendered and read-only when you select an .md file with File Explorer's preview pane open (Alt+P).",
            "file explorer shell extension preview handler", s => s.Shell.ExplorerPreview)
            with { Glyph = "", Tag = SettingTag.ChangesWindows, InstalledOnly = true, ResetNote = "File Explorer will stop previewing Markdown with Folio." },

        // ---- Connections (ADR 0841, 0844) ----
        Switch("connections.claudeSessions", "connections", "connections.connectors", "Claude sessions",
            "Claude Code sessions with the folio-link mod, through folio bridge. They may show items in the Inbox and receive your answers; they never see your documents. Off: a session that connects waits while Folio asks you (Allow this session, Always allow, Deny), and switching off ends the connected ones.",
            "claude code session inbox connector connection bridge folio-link mod docket questions answers agent",
            s => s.Connections.ClaudeSessions) with { Glyph = "\uE8BD" },
        Switch("connections.inboxToasts", "connections", "connections.connectors", "Inbox notifications",
            "Show a Windows notification for urgent Inbox items (installed copies only).",
            "toast notification windows urgent high priority inbox alert popup action center", s => s.Connections.InboxToasts)
            with { Glyph = "\uEA8F", InstalledOnly = true },
        Switch("connections.openRequests", "connections", "connections.openRequests", "Programs may ask to open files",
            "For programs that show your projects, such as Minuit. Folio asks you the first time for each project folder, opens only files inside it, never files that usually hold secrets, and shows HTML documents with their scripts off. The program does not learn what opened.",
            "minuit connector program ask open file project folder permission allow", s => s.Connections.OpenRequests) with { Glyph = "\uE8A7" },
        Value("connections.openRequestFolders", "connections", "connections.openRequests", "Allowed folders",
            "Files of these project folders open without a question while the switch above is on.",
            "project folder allow permission program connector minuit open without asking",
            s => s.Connections.OpenRequestFolders.Count == 0 ? "None" : Quantity(s.Connections.OpenRequestFolders.Count, "folder", "folders")),

        // ---- Keyboard (ADR 0866) ----
        Value("keyboard.shortcuts", "keyboard", "keyboard.shortcuts", "Shortcut of each command",
            "Choose a command, then Change and press the new keys. Changes work at once in every window.",
            "keys keybindings key bindings hotkeys shortcuts rebind remap accelerator customize",
            s => s.Keyboard.Shortcuts.Count switch { 0 => "Defaults", 1 => "1 changed", int n => n.ToString(Culture) + " changed" }) with { Glyph = "\uE765" },

        // ---- Updates and about ----
        Action("#version", "about", "about.updates", "Version",
            "Check for updates now runs the same check as Help, Check for Updates.", "version about release update") with { Glyph = "" },
        Switch("updates.checkOnStartup", "about", "about.updates", "Check for updates when Folio starts",
            "Installed copies only. Asks before downloading anything.", "github update automatic", s => s.Updates.CheckOnStartup)
            with { Glyph = "", Tag = SettingTag.UsesInternet },
        Action("#settingsFile", "about", "about.file", "settings.json",
            "Every setting is stored here. Anything without a control can be set in the file.", "json file reset path folder") with { Glyph = "" },
        Action("#shortcuts", "about", "about.keyboard", "Keyboard shortcuts",
            "The Command Palette lists every command with its shortcut. The Keyboard page changes them.", "keys keybindings hotkeys shortcuts command palette") with { Glyph = "" },
    ];
}
