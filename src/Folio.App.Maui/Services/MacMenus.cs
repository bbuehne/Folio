using Folio.Core.Recent;
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Shell;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Services;

/// <summary>
/// The menu bar: the commands this version can carry out, with their shortcuts from the registry. Cut, Copy, Paste and Select All
/// stay the Mac's own, so they also work in the Save panel's name box.
/// </summary>
internal static class MacMenus
{
    private static readonly string[][] File =
    [
        [CommandIds.FileNew, CommandIds.FileNewWindow, CommandIds.FileOpen, CommandIds.WorkspaceOpenFolder, CommandIds.AppQuickOpen],
        [CommandIds.FileSave, CommandIds.FileSaveAs, CommandIds.FileSaveAll, CommandIds.FileRevert],
        [CommandIds.EncodingReopenWith, CommandIds.EncodingSaveWith],
        [CommandIds.FileCopyPath],
        [CommandIds.FileExportHtml, CommandIds.FileExportPdf, CommandIds.FilePrint],
        [CommandIds.FileClose, CommandIds.FileCloseWindow, CommandIds.WorkspaceCloseFolder],
    ];

    private static readonly string[][] Undo = [[CommandIds.EditUndo, CommandIds.EditRedo]];

    private static readonly string[][] Convert =
    [
        [CommandIds.MarkdownCopyRichText, CommandIds.MarkdownFormatTable],
        [CommandIds.LineEndingLf, CommandIds.LineEndingCrLf],
    ];

    private static readonly string[][] Comments = [[CommandIds.EditAddComment, CommandIds.EditCopyOpenComments]];

    private static readonly string[][] Find =
    [
        [CommandIds.SearchFind, CommandIds.SearchFindNext, CommandIds.SearchFindPrevious, CommandIds.SearchReplace],
        [CommandIds.SearchFindInFiles, CommandIds.SearchReplaceInFiles],
    ];

    private static readonly string[][] View =
    [
        [CommandIds.AppCommandPalette],
        [CommandIds.ViewRaw, CommandIds.ViewSplit, CommandIds.ViewRendered, CommandIds.ViewCycle],
        [CommandIds.ViewShowInPdf],
        [CommandIds.ViewZoomIn, CommandIds.ViewZoomOut, CommandIds.ViewZoomReset],
        [CommandIds.WorkspaceToggleSidebar, CommandIds.ViewToggleOutline, CommandIds.ViewHistory, CommandIds.ViewComments, CommandIds.ViewActivity, CommandIds.ViewProblems, CommandIds.ViewBacklinks, CommandIds.ViewInbox],
    ];

    private static readonly string[][] Changes =
    [
        [CommandIds.ViewWatchLive, CommandIds.ViewWatchMonitored, CommandIds.ViewWatchStatic],
        [CommandIds.ViewHoldUpdates, CommandIds.ViewFollowEnd, CommandIds.ViewFollowChanges],
        [CommandIds.ViewNextChange, CommandIds.ViewPreviousChange, CommandIds.ViewClearChangeMarks],
        [CommandIds.ViewShowWhatChanged, CommandIds.ViewShowChangesSinceCommit],
    ];

    /// <summary>Also the menu of a row in the sidebar.</summary>
    public static readonly string[][] FolderRow =
    [
        [CommandIds.WorkspaceNewFile, CommandIds.WorkspaceNewFolder],
        [CommandIds.WorkspaceRename, CommandIds.WorkspaceDelete],
        [CommandIds.WorkspaceRevealInExplorer, CommandIds.WorkspaceCopyPath],
        [CommandIds.WorkspaceRefresh, CommandIds.WorkspaceCollapseAll],
    ];

    private static readonly string[][] Folder =
    [
        .. FolderRow,
        [CommandIds.WorkspaceToggleHidden, CommandIds.WorkspaceToggleSupportedOnly, CommandIds.WorkspaceToggleIgnored],
    ];

    private static readonly string[][] Tab =
    [
        [CommandIds.TabNext, CommandIds.TabPrevious],
        [CommandIds.TabMoveLeft, CommandIds.TabMoveRight, CommandIds.TabMoveToNewWindow],
        [CommandIds.TabColor],
        [CommandIds.WindowMergeAll],
    ];

    private static readonly string[] Window = [CommandIds.WindowFocusNextRegion, CommandIds.WindowFocusPreviousRegion];

    private static readonly string[][] Help = [[CommandIds.HelpUserGuide, CommandIds.HelpGettingStarted, CommandIds.HelpKeyboardShortcuts]];

    /// <summary>
    /// The commands of the menu bar, for the command palette and the Keyboard settings page: a line or a key for a command this version cannot carry out would be a promise
    /// it does not keep.
    /// </summary>
    public static IReadOnlySet<string> Offered { get; } =
        new[] { File, Undo, Convert, Comments, Find, View, Changes, Folder, Tab, [Window], Help }.SelectMany(menu => menu).SelectMany(group => group).Append(CommandIds.AppSettings).ToHashSet(StringComparer.Ordinal);

    public static void Build(IUIMenuBuilder builder, AppViewModel app, Selector run, Selector clearRecent, Selector quit)
    {
        ICommandRegistry commands = app.Commands;
        // The system's own items would take the same keys, or offer what Folio does not have (fonts).
        foreach (UIMenuIdentifier unused in new[] { UIMenuIdentifier.File, UIMenuIdentifier.Format, UIMenuIdentifier.UndoRedo, UIMenuIdentifier.Find, UIMenuIdentifier.View })
        {
            builder.RemoveMenu(unused.GetConstant()!);
        }

        builder.InsertSiblingMenuAfter(UIMenu.Create("File", [Inline(File[0]), Recent(), .. File[1..].Select(Inline)]), UIMenuIdentifier.Application.GetConstant()!);
        builder.InsertChildMenuAtStart(Inline(Undo[0]), UIMenuIdentifier.Edit.GetConstant()!);
        foreach (string[] group in Find.Concat(Convert).Concat(Comments)) builder.InsertChildMenuAtEnd(Inline(group), UIMenuIdentifier.Edit.GetConstant()!);
        builder.InsertSiblingMenuAfter(Menu("View", View), UIMenuIdentifier.Edit.GetConstant()!);
        builder.InsertSiblingMenuBefore(Menu("Changes", Changes), UIMenuIdentifier.Window.GetConstant()!);
        builder.InsertSiblingMenuBefore(Menu("Folder", Folder), UIMenuIdentifier.Window.GetConstant()!);
        builder.InsertSiblingMenuBefore(Menu("Tab", Tab), UIMenuIdentifier.Window.GetConstant()!);

        builder.InsertChildMenuAtEnd(Inline(Window), UIMenuIdentifier.Window.GetConstant()!);

        builder.InsertSiblingMenuAfter(Inline([CommandIds.AppSettings]), UIMenuIdentifier.About.GetConstant()!);

        // With its own identifier it stays the last menu, and macOS puts its search box in it.
        builder.ReplaceMenu(UIMenuIdentifier.Help.GetConstant()!, UIMenu.Create("Help", null, UIMenuIdentifier.Help, 0, [.. Help.Select(Inline)]));

        // Quit asks about unsaved text first; the system's would not.
        UIKeyCommand quitItem = UIKeyCommand.Create("Quit Folio", null, quit, "q", UIKeyModifierFlags.Command, null);
        builder.ReplaceMenu(UIMenuIdentifier.Quit.GetConstant()!, UIMenu.Create(string.Empty, null, UIMenuIdentifier.Quit, UIMenuOptions.DisplayInline, [quitItem]));

        UIMenu Menu(string title, string[][] groups) => UIMenu.Create(title, [.. groups.Select(Inline)]);
        UIMenu Inline(string[] ids) => UIMenu.Create(string.Empty, null, UIMenuIdentifier.None, UIMenuOptions.DisplayInline, [.. ids.Select(Item).OfType<UIMenuElement>()]);

        UIMenu Recent()
        {
            UIMenu files = RecentOf(CommandIds.FileOpenRecent, app.RecentFiles);
            UIMenu folders = RecentOf(CommandIds.WorkspaceOpenRecentFolder, app.RecentFolders);
            UICommand clear = UICommand.Create("Clear Menu", null, clearRecent, null);
            return UIMenu.Create("Open Recent", [files, folders, UIMenu.Create(string.Empty, null, UIMenuIdentifier.None, UIMenuOptions.DisplayInline, [clear])]);
        }

        UIMenu RecentOf(string id, IReadOnlyList<RecentEntry> entries)
        {
            string[] paths = [.. entries.Select(e => e.Path)];
            IReadOnlyList<string> titles = RecentMenuTitles.For(paths, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            return UIMenu.Create(string.Empty, null, UIMenuIdentifier.None, UIMenuOptions.DisplayInline,
                [.. paths.Zip(titles, (path, title) => UICommand.Create(title, null, run, NSArray.FromStrings(id, path)))]);
        }

        UICommand? Item(string id)
        {
            if (!commands.TryGet(id, out FolioCommand? command)) return null;
            var tag = new NSString(id);
            // The keys of the folder tree work in the tree only: from the menu bar, Command+Delete would also delete a file while the user types.
            bool treeOnly = command!.GestureScope == FolioCommand.FolderTreeScope;
            if (treeOnly || MacMenuKey.FromGesture(command.ShownShortcut) is not { } key) return UICommand.Create(command.DisplayName, null, run, tag);
            UIKeyCommand item = UIKeyCommand.Create(command.DisplayName, null, run, InputOf(key), ModifiersOf(key), tag);
            item.WantsPriorityOverSystemBehavior = InputOf(key) == "\t"; // macOS would keep Control+Tab for moving between controls
            return item;
        }
    }

    private static string InputOf(MacMenuKey key) => key.Special switch
    {
        MacSpecialKey.None => key.Character,
        MacSpecialKey.Left => UIKeyCommand.LeftArrow.ToString(),
        MacSpecialKey.Right => UIKeyCommand.RightArrow.ToString(),
        MacSpecialKey.Up => UIKeyCommand.UpArrow.ToString(),
        MacSpecialKey.Down => UIKeyCommand.DownArrow.ToString(),
        MacSpecialKey.F1 => UIKeyCommand.F1.ToString(),
        MacSpecialKey.F2 => UIKeyCommand.F2.ToString(),
        MacSpecialKey.F3 => UIKeyCommand.F3.ToString(),
        MacSpecialKey.F4 => UIKeyCommand.F4.ToString(),
        MacSpecialKey.F5 => UIKeyCommand.F5.ToString(),
        MacSpecialKey.F6 => UIKeyCommand.F6.ToString(),
        MacSpecialKey.F7 => UIKeyCommand.F7.ToString(),
        MacSpecialKey.F8 => UIKeyCommand.F8.ToString(),
        MacSpecialKey.F9 => UIKeyCommand.F9.ToString(),
        MacSpecialKey.F10 => UIKeyCommand.F10.ToString(),
        MacSpecialKey.F11 => UIKeyCommand.F11.ToString(),
        MacSpecialKey.F12 => UIKeyCommand.F12.ToString(),
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    private static UIKeyModifierFlags ModifiersOf(MacMenuKey key) =>
        (key.Command ? UIKeyModifierFlags.Command : 0)
        | (key.Shift ? UIKeyModifierFlags.Shift : 0)
        | (key.Option ? UIKeyModifierFlags.Alternate : 0)
        | (key.Control ? UIKeyModifierFlags.Control : 0);
}
