using Folio.ViewModels.Commands;

namespace Folio.ViewModels.Settings;

/// <summary>The pages, groups and rows one system's settings window has.</summary>
public sealed record SettingsContents(IReadOnlyList<SettingsPageInfo> Pages, IReadOnlyList<SettingsGroupInfo> Groups, IReadOnlyList<SettingInfo> Rows);

/// <summary>
/// The settings that do something in Folio for Mac, with their words where the ones for Windows do not fit (ADR 0891). A row that is not
/// listed is not in the Mac's window: add it here, and its control in the Mac shell, when what it sets works there.
/// </summary>
public static partial class SettingsCatalog
{
    /// <summary>The rows of the Mac, by id. The text replaces the description; null keeps it.</summary>
    private static readonly Dictionary<string, string?> OnMac = new(StringComparer.Ordinal)
    {
        ["theme"] = "System follows the appearance of the Mac.",
        ["editor.zoom"] = null,
        ["display.colorTabsByRepository"] = null,
        ["watchMode.default"] = null,
        ["editor.changeMarks"] = "How long Folio marks what another program changed. Next Change and Previous Change in the Changes menu step through the marks.",
        ["autosave.enabled"] = null,
        ["autosave.delayMs"] = null,
        ["hotExit"] = null,
        ["view.defaultMode"] = null,
        ["history.enabled"] = null,
        ["history.maxAgeDays"] = null,
        ["history.maxVersionsPerFile"] = null,
        ["history.maxTotalBytes"] = null,
        ["#historyStorage"] = "Kept only on this computer, in Folio's data folder. Moving Folio to the Trash does not remove it; Clear history does.",
        ["#historyExcluded"] = null,
        ["history.exclude"] = null,
        ["#commentsStorage"] = "Your comments on documents, each with a copy of its passage, are kept only on this computer, in Folio's data folder. Moving Folio to the Trash does not remove them; Delete all comments does.",
        ["git.status"] = "The bottom line of the window and the folder's list show which files are modified, staged, untracked or in conflict, and Show Changes Since Last Commit in the Changes menu compares with the last commit. Folio only reads the repository.",
        ["search.excludedFolders"] = "Find in Files and Go to File leave out folders with these names at any depth, whatever they hold. Takes effect with the next search, and when the file list of Go to File refreshes (a moment after this changes).",
        ["largeFile.previewThresholdBytes"] = null,
        ["editor.wordWrap"] = null,
        ["editor.lineNumbers"] = null,
        ["editor.fontSize"] = null,
        ["editor.minimap"] = null,
        ["markdown.customCss"] = "styles/preview.css in the settings folder restyles rendered Markdown and CSV.",
        ["html.scriptsEnabledByDefault"] = null,
        ["print.pageSize"] = "Export to PDF only. Print uses the print panel. Automatic picks Letter or A4 from the region set on this Mac.",
        ["print.orientation"] = null,
        ["print.marginMm"] = "On every side, in millimetres. With a header and footer at least 11 mm.",
        ["print.theme"] = null,
        ["print.backgrounds"] = null,
        ["print.headerAndFooter"] = null,
        ["connections.claudeSessions"] = "Claude Code sessions with the folio-link mod. They may show items in the Inbox and receive your answers; they never see your documents. Off: a session that connects waits while Folio asks you (Allow this session, Always allow, Deny), and switching off ends the connected ones.",
        ["connections.inboxToasts"] = "Show a notification of macOS for urgent Inbox items while you are in another app, without a sound. Before the first one macOS asks you whether Folio may.",
        ["keyboard.shortcuts"] = null,
        ["#version"] = "The version of Folio that is running.",
        ["#settingsFile"] = null,
    };

    // Made on first use: the order in which the two files of this class fill their fields is not defined.
    private static readonly Lazy<SettingsContents> Windows = new(() => new SettingsContents(Pages, Groups, Rows));

    private static readonly Lazy<SettingsContents> Mac = new(BuildMac);

    /// <summary>What the settings window has on <paramref name="platform"/>.</summary>
    public static SettingsContents For(ShortcutPlatform platform) => platform == ShortcutPlatform.Mac ? Mac.Value : Windows.Value;

    /// <summary>The ids of the Mac's list, for tests.</summary>
    internal static IReadOnlyCollection<string> MacIds => OnMac.Keys;

    private static SettingsContents BuildMac()
    {
        SettingInfo[] rows = [.. Rows.Where(r => OnMac.ContainsKey(r.Id)).Select(r => r with { Description = OnMac[r.Id] ?? r.Description, InstalledOnly = false })];
        return new SettingsContents(
            [.. Pages.Where(p => rows.Any(r => r.PageId == p.Id)).Select(p => p.Id == "about" ? p with { Title = "About" } : p)],
            [.. Groups.Where(g => rows.Any(r => r.GroupId == g.Id)).Select(g => g.Id == "about.updates" ? g with { Heading = "Folio" } : g)],
            rows);
    }
}
