using Folio.Core.Documents;
using Folio.ViewModels.Documents;

namespace Folio.ViewModels.Commands;

/// <summary>
/// Registers the commands for everything the window, tab and app view models can do (ADR 0025). Commands
/// act on the most recent window and its active tab, looked up when they run, so one registry serves every
/// window. Enabled states are functions of that state; <see cref="AppViewModel"/> refreshes them whenever
/// it changes.
/// </summary>
internal static class WorkspaceCommands
{
    private const string File = "File";
    private const string View = "View";
    private const string Tab = "Tab";
    private const string WindowCategory = "Window";
    private const string EncodingCategory = "Encoding";
    private const string LineEndingCategory = "Line Endings";
    private const string MarkdownCategory = "Markdown";
    private const string HelpCategory = "Help";

    public static void Register(AppViewModel app, CommandRegistry registry)
    {
        WindowViewModel? Window() => app.MostRecentWindow;
        DocumentTabViewModel? Active() => app.MostRecentWindow?.ActiveTab;
        WindowViewModel WindowOrNew() => app.MostRecentWindow ?? app.NewWindow();

        registry.Register(new FolioCommand(CommandIds.FileNew, "New File", File, "Ctrl+N",
            (_, _) =>
            {
                WindowOrNew().NewDocument();
                return Task.CompletedTask;
            }));

        registry.Register(new FolioCommand(CommandIds.FileOpen, "Open File...", File, "Ctrl+O",
            async (arg, ct) =>
            {
                if (arg is string path)
                {
                    await app.OpenPathsAsync([path], newWindow: false, ct).ConfigureAwait(true);
                    return;
                }

                string? initial = Active()?.FilePath is { } current ? Path.GetDirectoryName(current) : null;
                IReadOnlyList<string> picked = await app.Dialogs.PickOpenFilesAsync(
                    new Shell.OpenFileRequest(FormatInfo.OpenFilters, initial)).ConfigureAwait(true);
                if (picked.Count > 0)
                {
                    await app.OpenPathsAsync(picked, newWindow: false, ct).ConfigureAwait(true);
                }
            }));

        registry.Register(new FolioCommand(CommandIds.FileOpenRecent, "Open Recent File", File, null,
            async (arg, ct) =>
            {
                if (arg is not string path)
                {
                    throw new ArgumentException($"{CommandIds.FileOpenRecent} needs the file path as its argument.", nameof(arg));
                }

                await app.OpenPathsAsync([path], newWindow: false, ct).ConfigureAwait(true);
            }));

        registry.Register(new FolioCommand(CommandIds.FileSave, "Save", File, "Ctrl+S",
            async (_, ct) => await Active()!.SaveAsync(ct).ConfigureAwait(true),
            () => Active() is { CanSave: true }));

        registry.Register(new FolioCommand(CommandIds.FileSaveAs, "Save As...", File, "Ctrl+Shift+S",
            async (_, ct) => await Active()!.SaveAsAsync(ct).ConfigureAwait(true),
            () => Active() is { CanSaveAs: true }));

        registry.Register(new FolioCommand(CommandIds.FileSaveAll, "Save All", File, "Ctrl+Alt+S",
            async (_, ct) => await Window()!.SaveAllAsync(ct).ConfigureAwait(true),
            () => Window() is { HasDirtyTabs: true }));

        registry.Register(new FolioCommand(CommandIds.FileRevert, "Revert File", File, null,
            async (_, ct) => await Active()!.RevertAsync(ct).ConfigureAwait(true),
            () => Active() is { CanRevert: true }));

        registry.Register(new FolioCommand(CommandIds.FileExportHtml, "Export to HTML...", File, null,
            async (_, ct) => await Active()!.ExportHtmlAsync(ct).ConfigureAwait(true),
            () => Active() is { CanExportHtml: true }));

        registry.Register(new FolioCommand(CommandIds.FileExportPdf, "Export to PDF...", File, null,
            async (_, ct) => await Active()!.ExportPdfAsync(ct).ConfigureAwait(true),
            () => Active() is { CanExportPdf: true }));

        registry.Register(new FolioCommand(CommandIds.FilePrint, "Print...", File, "Ctrl+Alt+P",
            async (_, ct) => await Active()!.PrintAsync(ct).ConfigureAwait(true),
            () => Active() is { CanPrint: true }));

        registry.Register(new FolioCommand(CommandIds.FileCopyPath, "Copy Path", File, "Ctrl+Shift+C",
            async (_, _) => await app.Clipboard.SetTextAsync(Active()!.FilePath!).ConfigureAwait(true),
            () => Active()?.FilePath is not null));

        registry.Register(new FolioCommand(CommandIds.FileClose, "Close Tab", File, "Ctrl+W",
            async (_, ct) => await Window()!.CloseTabAsync(Active()!, ct).ConfigureAwait(true),
            () => Active() is not null));

        registry.Register(new FolioCommand(CommandIds.FileCloseWindow, "Close Window", File, "Ctrl+Shift+W",
            async (_, ct) => await Window()!.CloseAsync(ct).ConfigureAwait(true),
            () => Window() is not null));

        registry.Register(new FolioCommand(CommandIds.FileNewWindow, "New Window", File, "Ctrl+Shift+N",
            (_, _) =>
            {
                app.NewWindow();
                return Task.CompletedTask;
            }));

        registry.Register(new FolioCommand(CommandIds.AppSettings, "Settings...", "App", "Ctrl+Comma",
            (_, _) =>
            {
                app.ShowSettings();
                return Task.CompletedTask;
            },
            () => app.CanShowSettings));

        registry.Register(new FolioCommand(CommandIds.AppCheckForUpdates, "Check for Updates...", "App", null,
            (_, ct) => app.CheckForUpdatesAsync(ct),
            () => app.CanCheckForUpdates));

        // The Help menu (folio-tdo). F1: no other command uses it; the page forwards it like every registry gesture (ADR 0123), so
        // in the editor F1 is the User Guide, not Monaco's own command list (Folio's palette is Ctrl+Shift+P).
        registry.Register(new FolioCommand(CommandIds.HelpUserGuide, "User Guide", HelpCategory, "F1",
            async (_, _) => await app.ShowHelpAsync(Folio.Core.Help.HelpDocument.UserGuide).ConfigureAwait(true),
            () => app.CanShowHelp(Folio.Core.Help.HelpDocument.UserGuide)));

        registry.Register(new FolioCommand(CommandIds.HelpGettingStarted, "Getting Started", HelpCategory, null,
            async (_, _) => await app.ShowHelpAsync(Folio.Core.Help.HelpDocument.GettingStarted).ConfigureAwait(true),
            () => app.CanShowHelp(Folio.Core.Help.HelpDocument.GettingStarted)));

        registry.Register(new FolioCommand(CommandIds.HelpKeyboardShortcuts, "Keyboard Shortcuts", HelpCategory, null,
            (_, _) =>
            {
                app.ShowCommandPalette(shortcutsOnly: true);
                return Task.CompletedTask;
            },
            () => app.CanShowCommandPalette));

        registry.Register(new FolioCommand(CommandIds.HelpAbout, "About Folio", HelpCategory, null,
            (_, _) => app.ShowAboutAsync()));

        registry.Register(new FolioCommand(CommandIds.AppCommandPalette, "Show Command Palette", "App", "Ctrl+Shift+P",
            (_, _) =>
            {
                app.ShowCommandPalette();
                return Task.CompletedTask;
            },
            () => app.CanShowCommandPalette));

        registry.Register(new FolioCommand(CommandIds.AppQuickOpen, "Go to File...", "App", "Ctrl+P",
            (_, _) =>
            {
                app.ShowQuickOpen();
                return Task.CompletedTask;
            },
            () => app.CanShowQuickOpen));

        // No default gesture: Alt+F4 closes the current window through the system menu, not the whole app (ADR 0064 amendment).
        registry.Register(new FolioCommand(CommandIds.FileExit, "Exit", File, null,
            async (_, ct) => await app.ExitAsync(ct).ConfigureAwait(true)));

        RegisterViewMode(registry, CommandIds.ViewRaw, "Raw View", "Ctrl+1", ViewMode.Raw, Active);
        RegisterViewMode(registry, CommandIds.ViewRendered, "Rendered View", "Ctrl+2", ViewMode.Rendered, Active);
        RegisterViewMode(registry, CommandIds.ViewSplit, "Split View", "Ctrl+3", ViewMode.Split, Active);

        registry.Register(new FolioCommand(CommandIds.ViewCycle, "Cycle View Mode", View, "Ctrl+Shift+V",
            (_, _) =>
            {
                DocumentTabViewModel tab = Active()!;
                IReadOnlyList<ViewMode> modes = tab.AvailableViewModes;
                int index = modes.ToList().IndexOf(tab.ViewMode);
                tab.ViewMode = modes[(index + 1) % modes.Count];
                return Task.CompletedTask;
            },
            () => Active() is { AvailableViewModes.Count: > 1 }));

        // No default gesture: Alt+Shift+O stays the editor page's own key (ADR 0530); menu and palette only (ADR 0534).
        registry.Register(new FolioCommand(CommandIds.ViewToggleOutline, "Toggle Outline", View, null,
            (_, _) =>
            {
                Active()!.ToggleOutline();
                return Task.CompletedTask;
            },
            () => Active() is { HasOutline: true }));

        // Local history (ADR 0833 panel addendum): the active tab's History panel. Ctrl+Alt+H is bound by no other command and by
        // neither Monaco nor the page; the page forwards it like every registry gesture (ADR 0123).
        registry.Register(new FolioCommand(CommandIds.ViewHistory, "Local History", View, "Ctrl+Alt+H",
            (_, _) =>
            {
                Active()!.HistoryPanel.Toggle();
                return Task.CompletedTask;
            },
            () => Active() is not null));

        // Show in PDF: SyncTeX forward search (folio-7kw.5, ADR 0848). Ctrl+Shift+J: no other command or scoped gesture uses it (the
        // test asserts exactly one), Monaco binds nothing to it, and WebView2's console key is off outside developer builds
        // (AppPageLockdown). Not Ctrl+Alt+J (other LaTeX editors' key): that is AltGr+J, a letter on Hungarian layouts (í).
        registry.Register(new FolioCommand(CommandIds.ViewShowInPdf, "Jump to PDF", View, "Ctrl+Shift+J",
            (_, _) =>
            {
                Active()?.ShowInPdf();
                return Task.CompletedTask;
            },
            () => Active() is { CanShowInPdf: true }));

        // Activity panel and follow mode (folio-d64.3.2, ADR 0835). Ctrl+Shift+A: no other command or scoped gesture uses it (the test
        // asserts exactly one), Monaco binds nothing to it (its block comment is Shift+Alt+A) and the page's own keys are Alt+Shift+O,
        // F8 and Ctrl+F; no AltGr character is involved, unlike Ctrl+Alt+A (a letter on Polish layouts). Follow has no gesture: it is a
        // switch the user turns on for a while, in the panel, the Changes menu or the palette.
        registry.Register(new FolioCommand(CommandIds.ViewActivity, "Activity", View, "Ctrl+Shift+A",
            (_, _) =>
            {
                WindowOrNew().ToggleActivityPanel();
                return Task.CompletedTask;
            },
            () => Window() is not null));

        registry.Register(new FolioCommand(CommandIds.ViewFollowChanges, "Follow Changes", View, null,
            (_, _) =>
            {
                Activity.FollowModeViewModel follow = Window()!.ActivityFeed.Follow;
                follow.IsOn = !follow.IsOn;
                return Task.CompletedTask;
            },
            () => Window() is not null));

        // Problems panel: the link checker and backlinks (folio-d64.10, ADR 0845). Ctrl+Shift+M, the key VS Code gives its Problems panel:
        // no other command or scoped gesture uses it (the registry test asserts exactly one), Monaco binds Ctrl+M (tab focus mode) but not
        // Ctrl+Shift+M, the editor page's own keys are Alt+Shift+O, F8 and Ctrl+F, and WebView2's browser keys are off outside developer
        // builds (AppPageLockdown), so Chromium's Ctrl+Shift+M (profile menu) never applies. Backlinks has no gesture: menu and palette.
        registry.Register(new FolioCommand(CommandIds.ViewProblems, "Problems", View, "Ctrl+Shift+M",
            (_, _) =>
            {
                WindowOrNew().ToggleProblemsPanel(Links.LinksSection.Problems);
                return Task.CompletedTask;
            },
            () => Window() is not null));

        registry.Register(new FolioCommand(CommandIds.ViewBacklinks, "Backlinks", View, null,
            (_, _) =>
            {
                WindowOrNew().ToggleProblemsPanel(Links.LinksSection.Backlinks);
                return Task.CompletedTask;
            },
            () => Window() is not null));

        // The Inbox of Claude sessions (folio-ltg.9, ADR 0844). Ctrl+Shift+I: no other command or scoped gesture uses it (the
        // registry test asserts exactly one); the editor page binds Ctrl+I (italic) but not Ctrl+Shift+I, Monaco binds it only on
        // Linux (format document), and WebView2's DevTools key is off outside developer builds (AppPageLockdown).
        registry.Register(new FolioCommand(CommandIds.ViewInbox, "Inbox", View, "Ctrl+Shift+I",
            (_, _) =>
            {
                WindowOrNew().ToggleInboxPanel();
                return Task.CompletedTask;
            },
            () => Window() is not null && app.Inbox is not null));

        // Per-tab watch mode (folio-q81.2, ADR 0838): the same three choices as the tab's menu and the status bar item. No gestures:
        // a mode is chosen rarely, and every default chord is taken or the page's own.
        RegisterWatchMode(registry, CommandIds.ViewWatchLive, "Watch for Changes: Live", Core.Changes.WatchMode.Live, Active);
        RegisterWatchMode(registry, CommandIds.ViewWatchMonitored, "Watch for Changes: Monitored", Core.Changes.WatchMode.Monitored, Active);
        RegisterWatchMode(registry, CommandIds.ViewWatchStatic, "Watch for Changes: Static", Core.Changes.WatchMode.Static, Active);

        // Hold updates (folio-d64.4, ADR 0872): a per-tab toggle on top of Live. Enabled in Live tabs only: Monitored and Static tabs
        // never move by themselves. No gesture, like the watch modes: it is not repeated often enough for one of the few free chords.
        registry.Register(new FolioCommand(CommandIds.ViewHoldUpdates, "Hold Updates", View, null,
            (_, _) =>
            {
                DocumentTabViewModel tab = Active()!;
                tab.SetHold(!tab.IsOnHold);
                return Task.CompletedTask;
            },
            () => Active() is { CanHoldUpdates: true }));

        // Follow end (folio-a0n.3, ADR 0846): a per-tab toggle, on by default for logs. No gesture, like the watch modes.
        registry.Register(new FolioCommand(CommandIds.ViewFollowEnd, "Follow End", View, null,
            (_, _) =>
            {
                Active()!.ToggleFollowEndCommand.Execute(null);
                return Task.CompletedTask;
            },
            () => Active() is { IsText: true }));

        // Change marks (folio-d64.2.2, ADR 0834). F8 and Shift+F8 are the page's own keys (a window capture listener that also
        // leaves them to the diff and version views), so they are ScopedGesture, not DefaultGesture: the shell binds no key for
        // them and the page forwards none, so a press is never handled twice. The menu and palette show them; Clear has none
        // (Esc is the page's, bubble phase, after Monaco's widgets). The commands are enabled with any tab: with no marks the
        // page does nothing (the count in the status bar says whether there are any).
        registry.Register(new FolioCommand(CommandIds.ViewNextChange, "Next Change", View, null,
            (_, _) =>
            {
                Active()!.RequestEditorAction(EditorActions.NextChange);
                return Task.CompletedTask;
            },
            () => Active() is { IsText: true }) { ScopedGesture = "F8", GestureScope = FolioCommand.DocumentScope });

        registry.Register(new FolioCommand(CommandIds.ViewPreviousChange, "Previous Change", View, null,
            (_, _) =>
            {
                Active()!.RequestEditorAction(EditorActions.PreviousChange);
                return Task.CompletedTask;
            },
            () => Active() is { IsText: true }) { ScopedGesture = "Shift+F8", GestureScope = FolioCommand.DocumentScope });

        registry.Register(new FolioCommand(CommandIds.ViewClearChangeMarks, "Clear Change Marks", View, null,
            (_, _) =>
            {
                Active()!.RequestEditorAction(EditorActions.ClearChangeMarks);
                return Task.CompletedTask;
            },
            () => Active() is { IsText: true }));

        // The last outside write against the buffer, at any time (folio-d64.5, ADR 0868). Enabled with any text tab: when there is nothing
        // to show, the status bar says why, which a grey menu item cannot.
        registry.Register(new FolioCommand(CommandIds.ViewShowWhatChanged, "Show What Changed", View, null,
            (_, _) => Active()!.ShowWhatChangedAsync(),
            () => Active() is { IsText: true }));

        // The last commit against the buffer (folio-d64.7, ADR 0873), with the same rule: the status bar says why there is nothing to show.
        registry.Register(new FolioCommand(CommandIds.ViewShowChangesSinceCommit, "Show Changes Since Last Commit", View, null,
            (_, _) => Active()!.ShowChangesSinceCommitAsync(),
            () => Active() is { IsText: true }));

        // Content zoom of the active tab (folio-4x5.16, ADR 0734). The editor page forwards these chords (ADR 0123 allows the host
        // to take the zoom keys); Ctrl+Shift+=, the numpad keys and Ctrl+wheel stay the page's own and end in the same zoom.
        registry.Register(new FolioCommand(CommandIds.ViewZoomIn, "Zoom In", View, "Ctrl+Plus",
            (_, _) =>
            {
                Active()!.ZoomIn();
                return Task.CompletedTask;
            },
            () => Active() is not null));

        registry.Register(new FolioCommand(CommandIds.ViewZoomOut, "Zoom Out", View, "Ctrl+Minus",
            (_, _) =>
            {
                Active()!.ZoomOut();
                return Task.CompletedTask;
            },
            () => Active() is not null));

        registry.Register(new FolioCommand(CommandIds.ViewZoomReset, "Reset Zoom", View, "Ctrl+0",
            (_, _) =>
            {
                Active()!.ResetZoom();
                return Task.CompletedTask;
            },
            () => Active() is not null));

        registry.Register(new FolioCommand(CommandIds.TabNext, "Next Tab", Tab, "Ctrl+Tab",
            (_, _) =>
            {
                Window()!.ActivateNextTab();
                return Task.CompletedTask;
            },
            () => Window() is { Tabs.Count: > 1 }));

        registry.Register(new FolioCommand(CommandIds.TabPrevious, "Previous Tab", Tab, "Ctrl+Shift+Tab",
            (_, _) =>
            {
                Window()!.ActivatePreviousTab();
                return Task.CompletedTask;
            },
            () => Window() is { Tabs.Count: > 1 }));

        // Keyboard reorder (SPEC 5.1 "reorder"; drag reorder is folio-72m.10). No wrap-around: the ends stay put.
        registry.Register(new FolioCommand(CommandIds.TabMoveLeft, "Move Tab Left", Tab, "Ctrl+Shift+PageUp",
            (_, _) =>
            {
                WindowViewModel window = Window()!;
                DocumentTabViewModel tab = window.ActiveTab!;
                window.MoveTab(tab, window.Tabs.IndexOf(tab) - 1);
                return Task.CompletedTask;
            },
            () => Window() is { ActiveTab: { } tab } w && w.Tabs.IndexOf(tab) > 0));

        registry.Register(new FolioCommand(CommandIds.TabMoveRight, "Move Tab Right", Tab, "Ctrl+Shift+PageDown",
            (_, _) =>
            {
                WindowViewModel window = Window()!;
                DocumentTabViewModel tab = window.ActiveTab!;
                window.MoveTab(tab, window.Tabs.IndexOf(tab) + 1);
                return Task.CompletedTask;
            },
            () => Window() is { ActiveTab: { } tab } w && w.Tabs.IndexOf(tab) < w.Tabs.Count - 1));

        registry.Register(new FolioCommand(CommandIds.TabMoveToNewWindow, "Move Tab to New Window", Tab, null,
            (_, _) =>
            {
                Window()!.DetachTab(Active()!);
                return Task.CompletedTask;
            },
            () => Window() is { Tabs.Count: > 1, ActiveTab: not null }));

        RegisterEncodingAndLineEndings(registry, Active);
        TabColorCommands.Register(registry, app, Active);
        WorkspaceTreeCommands.Register(app, registry);
        SearchCommands.Register(app, registry);
        EditCommands.Register(app, registry);
        CommentCommands.Register(app, registry);

        // No default gesture: palette and menus only (SPEC 5.1 "table formatting command"; ADR 0243).
        registry.Register(new FolioCommand(CommandIds.MarkdownFormatTable, "Format Markdown Table", MarkdownCategory, null,
            (_, _) =>
            {
                Active()!.RequestEditorAction(EditorActions.FormatTable);
                return Task.CompletedTask;
            },
            () => Active() is { CanFormatMarkdownTable: true }));

        // No default gesture: Ctrl+C in the rendered view reaches it through the page (command.invoke, ADR 0620).
        registry.Register(new FolioCommand(CommandIds.MarkdownCopyRichText, "Copy as Rich Text", MarkdownCategory, null,
            async (_, ct) => await Active()!.CopyRichTextAsync(ct).ConfigureAwait(true),
            () => Active() is { CanCopyRichText: true }));

        registry.Register(new FolioCommand(CommandIds.WindowMergeAll, "Merge All Windows", WindowCategory, null,
            (_, _) =>
            {
                app.MergeAllWindows();
                return Task.CompletedTask;
            },
            () => app.Windows.Count > 1));

        // F6 / Shift+F6, the Windows convention for moving between the panes of a window (folio-1nw, ADR 0821). Function keys
        // are forwarded by the editor page (ADR 0123) and taken by the HTML view (ADR 0406), so they work in every region.
        RegisterRegionFocus(registry, CommandIds.WindowFocusNextRegion, "Focus Next Region", "F6", forward: true, Window);
        RegisterRegionFocus(registry, CommandIds.WindowFocusPreviousRegion, "Focus Previous Region", "Shift+F6", forward: false, Window);
    }

    private static void RegisterRegionFocus(CommandRegistry registry, string id, string name, string gesture, bool forward, Func<WindowViewModel?> window) =>
        registry.Register(new FolioCommand(id, name, WindowCategory, gesture,
            (arg, _) =>
            {
                window()!.RequestRegionFocus(Focus.FocusRegions.RequestFrom(arg, forward));
                return Task.CompletedTask;
            },
            () => window() is not null));

    // Encoding and line-ending commands (ADR 0220, 0221). With a string argument they run without a dialog (scripts, tests);
    // without one they ask. They act on the active tab and are enabled from the tab's own Can... properties.
    private static void RegisterEncodingAndLineEndings(CommandRegistry registry, Func<DocumentTabViewModel?> active)
    {
        registry.Register(new FolioCommand(CommandIds.EncodingChange, "Change Encoding...", EncodingCategory, null,
            async (_, _) => await active()!.ChangeEncodingAsync().ConfigureAwait(true),
            () => active() is { } tab && (tab.CanChangeEncoding || tab.CanReopenWithEncoding)));

        registry.Register(new FolioCommand(CommandIds.EncodingSaveWith, "Save with Encoding...", EncodingCategory, null,
            async (arg, _) =>
            {
                DocumentEncoding? target = null;
                if (arg is string id)
                {
                    if (!DocumentEncoding.TryParseId(id, out DocumentEncoding parsed))
                    {
                        throw new ArgumentException($"'{id}' is not an encoding id (for example utf-8, utf-8-bom, utf-16le, windows-1252).", nameof(arg));
                    }

                    target = parsed;
                }

                await active()!.SaveWithEncodingAsync(target).ConfigureAwait(true);
            },
            () => active() is { CanChangeEncoding: true }));

        registry.Register(new FolioCommand(CommandIds.EncodingReopenWith, "Reopen with Encoding...", EncodingCategory, null,
            async (arg, _) =>
            {
                TextEncodingKind? kind = null;
                if (arg is string id)
                {
                    if (!DocumentEncoding.TryParseId(id, out DocumentEncoding parsed))
                    {
                        throw new ArgumentException($"'{id}' is not an encoding id (for example utf-8, utf-16le, windows-1252).", nameof(arg));
                    }

                    kind = parsed.Kind;
                }

                await active()!.ReopenWithEncodingAsync(kind).ConfigureAwait(true);
            },
            () => active() is { CanReopenWithEncoding: true }));

        registry.Register(new FolioCommand(CommandIds.LineEndingChange, "Change Line Endings...", LineEndingCategory, null,
            async (arg, _) =>
            {
                LineEnding? target = arg switch
                {
                    null => null,
                    string s when string.Equals(s, "lf", StringComparison.OrdinalIgnoreCase) => LineEnding.Lf,
                    string s when string.Equals(s, "crlf", StringComparison.OrdinalIgnoreCase) => LineEnding.CrLf,
                    _ => throw new ArgumentException($"{CommandIds.LineEndingChange} takes 'lf' or 'crlf'.", nameof(arg)),
                };
                await active()!.ChangeLineEndingsAsync(target).ConfigureAwait(true);
            },
            () => active() is { CanChangeLineEndings: true }));

        registry.Register(new FolioCommand(CommandIds.LineEndingLf, "Convert Line Endings to LF", LineEndingCategory, null,
            async (_, _) => await active()!.ChangeLineEndingsAsync(LineEnding.Lf).ConfigureAwait(true),
            () => active() is { CanChangeLineEndings: true }));

        registry.Register(new FolioCommand(CommandIds.LineEndingCrLf, "Convert Line Endings to CRLF", LineEndingCategory, null,
            async (_, _) => await active()!.ChangeLineEndingsAsync(LineEnding.CrLf).ConfigureAwait(true),
            () => active() is { CanChangeLineEndings: true }));
    }

    private static void RegisterViewMode(
        CommandRegistry registry,
        string id,
        string name,
        string gesture,
        ViewMode mode,
        Func<DocumentTabViewModel?> active) =>
        registry.Register(new FolioCommand(id, name, View, gesture,
            (_, _) =>
            {
                active()!.ViewMode = mode;
                return Task.CompletedTask;
            },
            () => active() is { } tab && tab.AvailableViewModes.Contains(mode)));

    private static void RegisterWatchMode(
        CommandRegistry registry,
        string id,
        string name,
        Core.Changes.WatchMode mode,
        Func<DocumentTabViewModel?> active) =>
        registry.Register(new FolioCommand(id, name, View, null,
            (_, _) =>
            {
                active()!.SetWatchModeCommand.Execute(mode);
                return Task.CompletedTask;
            },
            () => active() is not null));
}
