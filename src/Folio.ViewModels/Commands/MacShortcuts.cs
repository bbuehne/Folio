namespace Folio.ViewModels.Commands;

/// <summary>
/// The shortcuts that are not simply Command for Ctrl on a Mac (ADR 0871, owner decision 2026-12-23). A command that is not listed keeps
/// its gesture, and <c>Ctrl</c> in it is the Command key. <c>Win</c> is the Control key (<see cref="ShortcutPlatform"/>).
/// </summary>
internal static class MacShortcuts
{
    private static readonly Dictionary<string, string> Table = new(StringComparer.Ordinal)
    {
        // What every Mac app has.
        [CommandIds.EditRedo] = "Ctrl+Shift+Z",
        [CommandIds.SearchFindNext] = "Ctrl+G",
        [CommandIds.SearchFindPrevious] = "Ctrl+Shift+G",
        [CommandIds.SearchReplace] = "Ctrl+Alt+F", // Command+H hides the app
        [CommandIds.HelpUserGuide] = "Ctrl+Shift+Slash",
        [CommandIds.WorkspaceDelete] = "Ctrl+Backspace", // the key a Mac calls Delete, as in Finder

        // Command+Tab switches apps, so these two use the Control key.
        [CommandIds.TabNext] = "Win+Tab",
        [CommandIds.TabPrevious] = "Shift+Win+Tab",

        // Few Mac keyboards have Page Up and Page Down.
        [CommandIds.TabMoveLeft] = "Ctrl+Win+Left",
        [CommandIds.TabMoveRight] = "Ctrl+Win+Right",

        // Option+Command+P is an option of the editor's replace box.
        [CommandIds.FilePrint] = "Ctrl+Win+P",

        // The panels: the letter Windows has, with Control+Command. macOS has Option+Command+H, and offers Shift+Command+A, M and Y to
        // its services (manual pages in Terminal, Stickies).
        [CommandIds.ViewHistory] = "Ctrl+Win+H",
        [CommandIds.ViewToggleOutline] = "Ctrl+Win+O", // Windows has none: Alt+Shift+O is the page's own key there (ADR 0534, 0897)
        [CommandIds.ViewActivity] = "Ctrl+Win+A",
        [CommandIds.ViewProblems] = "Ctrl+Win+M",
        [CommandIds.ViewInbox] = "Ctrl+Win+I",
        [CommandIds.EditAddComment] = "Ctrl+Win+Y",
    };

    /// <summary>The commands that differ, for tests.</summary>
    internal static IReadOnlyDictionary<string, string> All => Table;

    /// <summary>The gesture <paramref name="commandId"/> has on a Mac instead of the one it was made with, or null when that one is right.</summary>
    public static string? Find(string commandId) => Table.GetValueOrDefault(commandId);
}
