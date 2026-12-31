# Folio.UiTests

FlaUI smoke tests that launch the real `Folio.exe` (SPEC 8.1: at least one per user-facing shell feature).

Rules every test here follows:

- UI Automation patterns only (`Invoke`, `ExpandCollapse`, window `Close`); no real mouse or keyboard input (ADR 0072).
- Every launch passes `--data-dir <temp>` and runs in no-activate mode (`FOLIO_NO_ACTIVATE=1`, ADR 0114); real app
  data is never touched. Fixtures are copied to a temp folder first.
- `ForegroundGuard.cs` is an assembly-level before/after-test attribute: a test fails if a window of a `Folio.exe`
  started during the run becomes the foreground window (folio-72m.32, ADR 0114).
- The project runs serially.
- Display check (folio-8gx.14, ADR 0827): `DisplayAwakeFixture.cs` is an assembly fixture that runs
  `Folio.Snap --check-display` once before any test. While the displays sleep, Windows does not draw fresh WPF windows:
  menu popups never appear (FlaUI `InvokeMenu` timeouts) and captures come back blank. When the check says so, every
  test in the run fails at once with the same message, starting "The display is off/asleep: window tests cannot run;
  wake the screen and rerun." Nothing is skipped and nothing passes; wake the screen and run again. The check reads the
  console display state and shows a 40 x 40 test window (no activation, on the `FOLIO_TEST_MONITOR` monitor) for a
  moment; the test window decides, so a CI runner without a monitor, where windows draw, passes (with a note in the log
  if the display state says off). The check never wakes the display, moves the mouse, sends input or takes focus.
  Details: `tools/Folio.Snap/README.md`, "Display check".
- UIA search rule (folio-72m.35): never search the whole window, a tab, or the desktop by descendants. A main
  window hosts WebView2s, and walking into Chromium's accessibility tree is slow and can time out
  (`COMException 0x80131505`) when the browser processes are starved, as on the 2-core CI runner. Search the
  smallest stable container, by AutomationId, children first:
  - Main window regions are direct children of the window: `FolioApp.WaitForRegion/TryRegion(window, "MainMenu" | "StatusBar" | "TabHost" | "EmptyState")`.
  - Tabs are the children of `TabHost` (`FolioApp.Tabs`, `WaitForTabs`); a tab's close button, markers and read-only
    banner are children of the tab (`FindChild`, `HasVisibleChild`); `EditorHost` is a child of the selected tab
    (`TryEditorHost`).
  - Status bar items: `FolioApp.WaitForStatus`. Top-level menus: `FolioApp.TopMenu`.
  - Dialogs, settings, palette and Quick Open: `FolioApp.TryDialog/WaitForDialog(owner, id)`. Never
    FlaUI's `Window.ModalWindows`: in FlaUI 5.0.0 it is a `FindAllDescendants` of the window, so it walks the
    WebView2s (folio-eqx, a 38 s timeout on CI). Owned windows are children of their owner; the helper searches
    children of type Window and the process's top-level windows only.
  - `FolioApp.Find` and `WaitForElement` search descendants and refuse a root of `MainWindow`, `TabHost`,
    `DocumentTab` or `EditorHost`. Use them only under WPF-only roots: the settings window, the command palette,
    shell dialogs and menus.
  - A test about page content (the WebView2 host is present) uses a bounded search, e.g. `FolioApp.HasChromeHost`
    (three levels below `EditorHost`, never into the page). To check page content, `FolioApp.WaitForPageElementText`
    walks children-only (at most ten levels, skipping the Monaco pane `folio-editor`) to one page element by its HTML
    id (for example `folio-preview`) and searches only that element's subtree (`PreviewTests`, folio-7aq.14).
  - `FolioApp` sets modest UIA timeouts (connection 5 s, transaction 30 s). That is a backstop, not a substitute
    for scoping. There is deliberately no retry wrapper around UIA calls.

- A Folio that does not close within 5 seconds at the end of a test is waiting for something (folio-pvb0). With `FOLIO_UITEST_DUMP_DIR`
  set, as on CI, a snapshot of its memory goes into that folder (`Folio_<id>_slow-exit.dmp`, in the artifact `hang-dumps`). Look at it with
  `dotnet-dump analyze <file>` and `clrstack -all`. It is off elsewhere: a snapshot holds everything Folio has in memory.

## M1 feature to test map (folio-72m.13)

| M1 feature (SPEC) | Test |
|---|---|
| Launch, main window, title (5.1) | `LaunchSmokeTests.App_launches_and_shows_main_window_titled_Folio` |
| Open from the command line, tab and title (5.1) | `ShellTests.Opening_a_file_from_the_command_line_shows_a_tab_with_its_name_and_the_window_title` |
| Open at a line, `--line`, Monaco in WebView2, bridge, caret in status bar (5.9, 5.3) | `EditorTests.A_file_opened_at_a_line_renders_in_the_editor_and_the_caret_reaches_the_status_bar` |
| Web layer present in the app output | `WebOutputTests.App_output_contains_web_editor_html_and_the_scripts_it_references` |
| New file, untitled tab (5.1) | `ShellTests.File_New_from_the_menu_adds_an_untitled_tab` |
| Close tab (button, File > Close Tab), empty window (5.1) | `ShellTests.The_close_button_and_File_Close_Tab_close_tabs_and_the_last_close_leaves_an_empty_window` |
| Save with exact bytes (BOM, CRLF kept), dirty marker clears (5.3) | `ShellFeatureTests.File_Save_writes_the_unsaved_buffer_with_the_original_bom_and_crlf_and_clears_the_marker` |
| Revert (5.3) | `ShellFeatureTests.File_Revert_discards_the_unsaved_buffer_after_confirmation_and_leaves_the_file_untouched` |
| Close prompt: Cancel, Don't save (5.1) | `SessionRestoreTests.With_hot_exit_off_closing_the_window_asks_about_unsaved_changes` |
| Close prompt: Save (5.1) | `ShellFeatureTests.With_hot_exit_off_choosing_Save_in_the_close_prompt_saves_the_file_exactly_and_exits` |
| Encoding and line ending shown (5.3) | `ShellTests.The_status_bar_shows_encoding_and_line_endings_of_a_crlf_file_with_bom` |
| Read-only file: marker, banner, status, never written (5.3) | `ShellFeatureTests.A_read_only_file_shows_the_read_only_marker_banner_and_status_and_is_never_written` |
| View modes Raw / Rendered / Split, cycle (5.2) | `ShellFeatureTests.The_View_menu_switches_the_tab_between_raw_rendered_and_split_and_cycle_advances_it` |
| Recent files menu, reopen from it (5.1) | `ShellFeatureTests.A_file_opened_from_the_command_line_is_listed_in_Open_Recent_and_choosing_it_reopens_it` |
| Recent files menu, empty state | `ShellFeatureTests.Open_Recent_says_so_when_nothing_was_opened_yet` |
| New window, close window (5.1) | `ShellFeatureTests.New_Window_and_Close_Window_from_the_File_menu_open_and_close_a_second_window` |
| Reorder tabs by command, shortcuts shown (5.1, 5.10) | `ShellTests.Move_tab_left_and_right_commands_reorder_tabs_and_show_their_shortcuts` |
| Move tab to new window, Merge all windows (5.1) | `TabMoveTests.Move_tab_to_new_window_opens_a_second_window_and_merge_all_brings_every_tab_back_with_files_untouched` |
| Tab drag and tear-off with the mouse (5.1) | Not here (needs real input, ADR 0072). In-process: `Folio.App.Wpf.Tests/TabDragTests.cs` |
| Single instance: second launch adds its file (5.9) | `ShellTests.A_second_launch_adds_its_file_to_the_running_window_and_exits_0` |
| `--new-window` (5.9) | `ShellFeatureTests.A_launch_with_new_window_opens_its_file_in_a_second_window_and_exits_0` |
| `--wait`, second launch (5.9) | `ShellTests.A_waiting_second_launch_exits_0_when_its_tab_is_closed` |
| `--wait`, first launch starts Folio, shared primary, killed primary, git editor (5.9) | `WaitLaunchTests` (all five tests) |
| `--wait` while the tab moves windows | `TabMoveTests.A_waiting_launch_keeps_waiting_while_its_tab_moves_to_a_new_window_and_exits_0_when_it_closes_there` |
| CLI `--help`, `--version`, bad option exits 2 (5.9) | `ShellTests.Help_prints_usage_and_exits_0`, `Version_prints_the_version_and_exits_0`, `Invalid_arguments_print_an_error_and_exit_2_without_starting_the_app` |
| Session restore: dirty tabs, view mode, placement, maximized, CLI file joins restored window (5.1) | `SessionRestoreTests` (`Dirty_buffers_from_the_last_session...`, `Windows_come_back_with_their_placement...`, `A_file_on_the_command_line_of_a_restoring_launch...`) |
| Hot exit: close keeps buffers byte exact, kill then relaunch, setting off (5.1) | `SessionRestoreTests` (`Closing_the_window_with_hot_exit_on...`, `Killing_Folio_after_a_session_write...`, `With_hot_exit_off...`) |
| Settings window: controls, live theme, invalid file, external edit, validation (5.10) | `SettingsWindowTests` (all five tests) |
| Theme follows the settings file, light and dark painted (5.9, 5.10) | `ShellTests.The_theme_setting_switches_between_light_and_dark_live` |
| Command palette: list, filter, run, disabled, no match (5.10) | `CommandPaletteTests` (all three tests) |
| A program asks to open a project file (ADR 0881) | `OpenRequestUiTests` (written for CI) |
| Folio.Snap screenshots against the real app | `SnapIntegrationTests` |

## Not covered here

- Real keystrokes and mouse gestures (Ctrl+wheel zoom, tab drag, middle-click close, typing in Monaco): ADR 0072.
  Editing and the pre-save flush are covered in `Folio.App.Wpf.Tests` (`TabEditorTests`); key bindings in two halves
  (registry to `KeyBinding` in-process, menu `AcceleratorKey` here).
- Save As, Open File and Save All with an untitled tab: they open the Windows common file dialogs, which activate
  and cannot be driven without real input in a way that respects ADR 0114. Save All with only file tabs shares the
  Save path tested above.
- Windows jump list, file associations, Explorer integration (installer and shell extension milestones).

## M3 external change banner (folio-e33.5, ADR 0360)

`ExternalChangeBannerTests` writes to files in its private folder like another process would and checks the banner and the tab markers: clean file reloads with auto-reload on (no banner); auto-reload off shows Reload, Show changes and Keep mine; unsaved text shows the diverged banner (Reload asks in a dialog modal over the main window, Keep mine); a deleted file shows Keep open as unsaved and Close after the grace period; a background tab only gets `ChangedOnDiskMarker` until it is selected. The banner is a child of the tab item next to `EditorHost`; find it with children-only searches (`ExternalChangeBanner`, buttons `ExternalChange_*`).

`AgentSimulatorTests` (folio-e33.8) runs the real agent simulator (`tools/agent-sim`, needs `node` on PATH, through the `AgentSim` helper) against a file the app has open: 100 mixed saves into a clean tab land on the final word count with no banner, and the bytes on disk equal the simulator's last write; the same stream into a tab with unsaved (seeded hot-exit) text never replaces the buffer and shows the diverged banner; delete+create inside the grace window shows no Deleted banner, one that outlasts it shows the Deleted banner and the file coming back reloads; a background tab ends on the final content when selected (auto-reload on), or gets the marker and Reload lands on it (auto-reload off). The number of reloads is not asserted because nothing observable exposes it. Each test prints how many EPERM retries the simulator needed (folio-53e).

`WatchModeUiTests` (folio-q81.2, ADR 0838): one launch per `watchMode.default` (live, monitored, static) writes the file like another process and checks reload / banner + `Tab_WatchModeDot` / nothing, the status bar item `StatusBar_WatchMode` (Name "Watch mode: Live") and that a tab on the default has no `Tab_WatchModeIcon`; a second test sets each mode through View > Watch for Changes (`view.watchLive|watchMonitored|watchStatic`) and checks Static to Live picks the change up. "Nothing happens" is checked by holding a condition for 3 s. A third test (folio-d64.4, ADR 0872) turns on Changes > Hold Updates (`view.holdUpdates`), writes twice, reads the count in the bar and uses `ExternalChange_Resume`.
