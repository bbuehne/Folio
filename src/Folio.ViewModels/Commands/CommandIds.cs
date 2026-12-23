namespace Folio.ViewModels.Commands;

/// <summary>Ids of the commands the view models register (ADR 0025). Ids are API: the bridge, keybinding settings and the palette use them.</summary>
public static class CommandIds
{
    /// <summary>New untitled tab in the most recent window.</summary>
    public const string FileNew = "file.new";

    /// <summary>Open files via the Open dialog; or, with a string argument, open that path.</summary>
    public const string FileOpen = "file.open";

    /// <summary>Open a path from the recent list; the argument is the path.</summary>
    public const string FileOpenRecent = "file.openRecent";

    /// <summary>Save the active tab.</summary>
    public const string FileSave = "file.save";

    /// <summary>Save the active tab under a new path.</summary>
    public const string FileSaveAs = "file.saveAs";

    /// <summary>Save every dirty tab in the window.</summary>
    public const string FileSaveAll = "file.saveAll";

    /// <summary>Reload the active tab from disk, discarding edits.</summary>
    public const string FileRevert = "file.revert";

    /// <summary>Export the active Markdown tab as one self-contained HTML file (SPEC 5.8, ADR 0600).</summary>
    public const string FileExportHtml = "file.exportHtml";

    /// <summary>Export the active Markdown tab as a PDF file (SPEC 5.8, ADR 0610).</summary>
    public const string FileExportPdf = "file.exportPdf";

    /// <summary>Print the active Markdown tab through the system print dialog (SPEC 5.8, ADR 0610).</summary>
    public const string FilePrint = "file.print";

    /// <summary>Copy the active tab's full path to the clipboard.</summary>
    public const string FileCopyPath = "file.copyPath";

    /// <summary>Close the active tab.</summary>
    public const string FileClose = "file.close";

    /// <summary>Close the window.</summary>
    public const string FileCloseWindow = "file.closeWindow";

    /// <summary>Open an empty window.</summary>
    public const string FileNewWindow = "file.newWindow";

    /// <summary>Exit the application.</summary>
    public const string FileExit = "file.exit";

    /// <summary>Open the settings window (Tools menu, Ctrl+,).</summary>
    public const string AppSettings = "app.settings";

    /// <summary>Check the update feed for a newer Folio (ADR 0702); the user decides what happens next.</summary>
    public const string AppCheckForUpdates = "app.checkForUpdates";

    /// <summary>"User Guide" (F1, Help menu): the guide that ships with Folio, in a read-only tab (folio-tdo).</summary>
    public const string HelpUserGuide = "help.userGuide";

    /// <summary>"Getting Started" (Help menu): the short start that also opens on the first run after Setup (ADR 0731 amendment).</summary>
    public const string HelpGettingStarted = "help.gettingStarted";

    /// <summary>"Keyboard Shortcuts" (Help menu): the command palette listing only the commands that have a shortcut (folio-tdo).</summary>
    public const string HelpKeyboardShortcuts = "help.keyboardShortcuts";

    /// <summary>"About Folio" (Help menu): name, version, license and the project page in the shell's dialog (folio-tdo).</summary>
    public const string HelpAbout = "help.about";

    /// <summary>Open the command palette (Ctrl+Shift+P, SPEC 5.10).</summary>
    public const string AppCommandPalette = "app.commandPalette";

    /// <summary>"Find in Files": show the window's Find in Files panel and focus its query, seeded with the editor's selection (folio-y2u.6).</summary>
    public const string SearchFindInFiles = "search.findInFiles";

    /// <summary>"Replace in Files" (Ctrl+Shift+H): the Find in Files panel with its Replace box, preview first (folio-5al, ADR 0825).</summary>
    public const string SearchReplaceInFiles = "search.replaceInFiles";

    /// <summary>"Find" (Ctrl+F): open the find bar of the active document's view (folio-6ov, ADR 0824). A string argument is the text to find.</summary>
    public const string SearchFind = "search.find";

    /// <summary>"Find Next" (F3): the next match in the active document's view.</summary>
    public const string SearchFindNext = "search.findNext";

    /// <summary>"Find Previous" (Shift+F3): the previous match in the active document's view.</summary>
    public const string SearchFindPrevious = "search.findPrevious";

    /// <summary>"Replace" (Ctrl+H): find and replace in the source (Monaco); disabled for read-only documents.</summary>
    public const string SearchReplace = "search.replace";

    /// <summary>Open Quick Open, the fuzzy file finder over the window's workspace (Ctrl+P, SPEC 5.7).</summary>
    public const string AppQuickOpen = "app.quickOpen";

    /// <summary>Switch the active tab to Raw view.</summary>
    public const string ViewRaw = "view.raw";

    /// <summary>Switch the active tab to Rendered view.</summary>
    public const string ViewRendered = "view.rendered";

    /// <summary>Switch the active tab to Split view.</summary>
    public const string ViewSplit = "view.split";

    /// <summary>Cycle the active tab's view mode.</summary>
    public const string ViewCycle = "view.cycle";

    /// <summary>Show or hide the active document's outline panel (Markdown and HTML; folio-y2u.7, ADR 0534).</summary>
    public const string ViewToggleOutline = "view.toggleOutline";

    /// <summary>Show or hide the active tab's History panel (local history, ADR 0833).</summary>
    public const string ViewHistory = "view.history";

    /// <summary>Show the editor's caret line in the compiled PDF of a LaTeX tab (SyncTeX forward search, folio-7kw.5, ADR 0848).</summary>
    public const string ViewShowInPdf = "view.showInPdf";

    /// <summary>Show or hide the window's Activity panel: the files under the open folder that changed, newest first (folio-d64.3.2, ADR 0835).</summary>
    public const string ViewActivity = "view.activity";

    /// <summary>Show or hide the window's Comments panel: the review comments on the document in front (ADR 0869).</summary>
    public const string ViewComments = "view.comments";

    /// <summary>Turn follow mode on or off for the window: show the file an outside write changed (folio-d64.3.2, ADR 0835).</summary>
    public const string ViewFollowChanges = "view.followChanges";

    /// <summary>Show or hide the window's Problems panel: broken relative links and anchors across the open folder (folio-d64.10, ADR 0845).</summary>
    public const string ViewProblems = "view.problems";

    /// <summary>Show the Problems panel's Backlinks section: which files in the open folder link to the current one (folio-d64.10, ADR 0845).</summary>
    public const string ViewBacklinks = "view.backlinks";

    /// <summary>Show or hide the window's Inbox panel: what Claude sessions ask of the person (folio-ltg.9, ADR 0844).</summary>
    public const string ViewInbox = "view.inbox";

    /// <summary>Set the active tab's watch mode to Live: changes on disk show automatically (ADR 0838).</summary>
    public const string ViewWatchLive = "view.watchLive";

    /// <summary>Set the active tab's watch mode to Monitored: a newer version on disk is shown, loaded on the user's command (ADR 0838).</summary>
    public const string ViewWatchMonitored = "view.watchMonitored";

    /// <summary>Set the active tab's watch mode to Static: the file is not watched (ADR 0838).</summary>
    public const string ViewWatchStatic = "view.watchStatic";

    /// <summary>Turn Hold updates on or off for the active tab: keep the shown text while the file changes (ADR 0872).</summary>
    public const string ViewHoldUpdates = "view.holdUpdates";

    /// <summary>Turn Follow end on or off for the active tab: keep the end of a growing file in view (ADR 0846).</summary>
    public const string ViewFollowEnd = "view.followEnd";

    /// <summary>Go to the next change another program made (F8 in the document, folio-d64.2.2, ADR 0834).</summary>
    public const string ViewNextChange = "view.nextChange";

    /// <summary>Go to the previous change another program made (Shift+F8 in the document, ADR 0834).</summary>
    public const string ViewPreviousChange = "view.previousChange";

    /// <summary>Remove the active document's change marks (Esc in the document, ADR 0834).</summary>
    public const string ViewClearChangeMarks = "view.clearChangeMarks";

    /// <summary>Compare the active tab's text with the version before the last outside write, changes revertible (ADR 0868).</summary>
    public const string ViewShowWhatChanged = "view.showWhatChanged";

    /// <summary>Compare the active tab's text with the file in the last Git commit, changes revertible (ADR 0873).</summary>
    public const string ViewShowChangesSinceCommit = "view.showChangesSinceCommit";

    /// <summary>Zoom every view of the active tab in by one step (Ctrl+=, folio-4x5.16, ADR 0734).</summary>
    public const string ViewZoomIn = "view.zoomIn";

    /// <summary>Zoom every view of the active tab out by one step (Ctrl+-).</summary>
    public const string ViewZoomOut = "view.zoomOut";

    /// <summary>Back to the content zoom setting (<c>editor.zoom</c>) for the active tab (Ctrl+0).</summary>
    public const string ViewZoomReset = "view.zoomReset";

    /// <summary>Activate the next tab.</summary>
    public const string TabNext = "tab.next";

    /// <summary>Activate the previous tab.</summary>
    public const string TabPrevious = "tab.previous";

    /// <summary>Move the active tab one place to the left (keyboard tab reorder).</summary>
    public const string TabMoveLeft = "tab.moveLeft";

    /// <summary>Move the active tab one place to the right (keyboard tab reorder).</summary>
    public const string TabMoveRight = "tab.moveRight";

    /// <summary>Move the active tab to a new window.</summary>
    public const string TabMoveToNewWindow = "tab.moveToNewWindow";

    /// <summary>Move every tab of every window into the most recent window.</summary>
    public const string WindowMergeAll = "window.mergeAll";

    /// <summary>"Focus Next Region" (F6): move the keyboard to the window's next visible region (folio-1nw, ADR 0821).
    /// The editor page sends it with <c>args.from</c>, the page region that had the keyboard.</summary>
    public const string WindowFocusNextRegion = "window.focusNextRegion";

    /// <summary>"Focus Previous Region" (Shift+F6): move the keyboard to the window's previous visible region (folio-1nw, ADR 0821).</summary>
    public const string WindowFocusPreviousRegion = "window.focusPreviousRegion";

    /// <summary>Ask whether to reopen the active file with another encoding or save it with another encoding (status bar encoding item, ADR 0220).</summary>
    public const string EncodingChange = "encoding.change";

    /// <summary>"Save with Encoding": the next save writes the active tab in another encoding. Optional string argument: an encoding id (<c>utf-8</c>, <c>utf-8-bom</c>, <c>utf-16le</c>, <c>windows-1252</c>, ...).</summary>
    public const string EncodingSaveWith = "encoding.saveWith";

    /// <summary>"Reopen with Encoding": read the active file again as another encoding. Optional string argument: an encoding id; a BOM suffix is ignored.</summary>
    public const string EncodingReopenWith = "encoding.reopenWith";

    /// <summary>"Change Line Endings": convert the active tab to LF or CRLF. Optional string argument: <c>lf</c> or <c>crlf</c> (status bar line-ending item, ADR 0221).</summary>
    public const string LineEndingChange = "lineEnding.change";

    /// <summary>Convert the active tab's line endings to LF.</summary>
    public const string LineEndingLf = "lineEnding.lf";

    /// <summary>Convert the active tab's line endings to CRLF.</summary>
    public const string LineEndingCrLf = "lineEnding.crlf";

    /// <summary>Edit > Undo (folio-tdo, ADR 0851): the focused text box, else the active tab's editor. Ctrl+Z itself stays the editor's and the text box's.</summary>
    public const string EditUndo = "edit.undo";

    /// <summary>Edit > Redo (ADR 0851); Ctrl+Y stays the editor's and the text box's.</summary>
    public const string EditRedo = "edit.redo";

    /// <summary>Edit > Cut (ADR 0851); Ctrl+X stays the editor's and the text box's.</summary>
    public const string EditCut = "edit.cut";

    /// <summary>Edit > Copy (ADR 0851): the editor's text, or the rendered view's selection (rich text for Markdown and HTML).</summary>
    public const string EditCopy = "edit.copy";

    /// <summary>Edit > Paste (ADR 0851): the clipboard's text into the focused text box or the editor.</summary>
    public const string EditPaste = "edit.paste";

    /// <summary>Edit > Select All (ADR 0851): the focused text box, the editor or the rendered view.</summary>
    public const string EditSelectAll = "edit.selectAll";

    /// <summary>Write a review comment on the selected passage (ADR 0869). The page invokes it from its context menus.</summary>
    public const string EditAddComment = "edit.addComment";

    /// <summary>Put the document's open review comments on the clipboard as plain text (ADR 0869).</summary>
    public const string EditCopyOpenComments = "edit.copyOpenComments";

    /// <summary>"Format Markdown Table": align the pipes of the GFM table at the caret in the active Markdown tab (ADR 0243).</summary>
    public const string MarkdownFormatTable = "markdown.formatTable";

    /// <summary>"Copy as Rich Text": put the selection of the rendered Markdown view on the clipboard as HTML, RTF and text (SPEC 5.8, ADR 0620).
    /// The page invokes it for Ctrl+C and its context menu in the preview.</summary>
    public const string MarkdownCopyRichText = "markdown.copyRichText";

    /// <summary>"Open Folder...": pick a folder and show it in the window's sidebar (SPEC 5.7). With a path argument, opens it.</summary>
    public const string WorkspaceOpenFolder = "workspace.openFolder";

    /// <summary>Open a folder from the recent folders; the argument is the path. A folder that is gone is reported and offered for removal.</summary>
    public const string WorkspaceOpenRecentFolder = "workspace.openRecentFolder";

    /// <summary>"Close Folder": close the window's folder; tabs stay open.</summary>
    public const string WorkspaceCloseFolder = "workspace.closeFolder";

    /// <summary>"Toggle Sidebar": show or hide the workspace sidebar of the window.</summary>
    public const string WorkspaceToggleSidebar = "workspace.toggleSidebar";

    /// <summary>"New File...": create an empty file in the selected folder (or the selected file's folder, or the root) and open it.</summary>
    public const string WorkspaceNewFile = "workspace.newFile";

    /// <summary>"New Folder...": create a folder beside or in the selection.</summary>
    public const string WorkspaceNewFolder = "workspace.newFolder";

    /// <summary>"Rename...": rename the selected file or folder; never overwrites (ADR 0521); open tabs follow (ADR 0524).</summary>
    public const string WorkspaceRename = "workspace.rename";

    /// <summary>"Delete": move the selected file or folder to the Recycle Bin after confirmation (ADR 0522).</summary>
    public const string WorkspaceDelete = "workspace.delete";

    /// <summary>"Reveal in File Explorer": show the selection (or the folder) in Explorer.</summary>
    public const string WorkspaceRevealInExplorer = "workspace.revealInExplorer";

    /// <summary>"Copy Path" of the selected tree row (or the folder).</summary>
    public const string WorkspaceCopyPath = "workspace.copyPath";

    /// <summary>"Refresh Folder": re-list the tree.</summary>
    public const string WorkspaceRefresh = "workspace.refresh";

    /// <summary>"Collapse Folders" in the tree.</summary>
    public const string WorkspaceCollapseAll = "workspace.collapseAll";

    /// <summary>"Show Hidden Files" on or off (ADR 0520).</summary>
    public const string WorkspaceToggleHidden = "workspace.toggleHidden";

    /// <summary>"Show Only Supported Files" on or off (ADR 0520).</summary>
    public const string WorkspaceToggleSupportedOnly = "workspace.toggleSupportedOnly";

    /// <summary>"Show Ignored Files" on or off (ADR 0520).</summary>
    public const string WorkspaceToggleIgnored = "workspace.toggleIgnored";

    // ---- tab colors (folio-7s4, ADR 0823) ----

    /// <summary>"Tab Color...": opens the Tab Color dialog for the active tab (the tab's context menu has it for any tab).</summary>
    public const string TabColor = "tab.color";
}