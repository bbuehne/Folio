using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Folio.Core.Integration;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The shell's accessibility audit (folio-8gx.2, ADR 0815) against the real Folio.exe: every window the tests can open
/// without real input is walked with <see cref="UiaAudit"/> (no unnamed interactive element, no duplicate AutomationId in
/// a scope), every menu is opened and walked, and the command palette is checked against the menus. UI Automation
/// patterns only, no-activate mode (ADR 0072, 0114): nothing here takes the keyboard from the person at the machine.
/// Not covered here: a real screen reader, real key presses (Tab order, F6, Escape; see PROGRESS), the WebView2 pages
/// (audited by axe-core in src/Folio.Web/tests/e2e/a11y.spec.ts).
/// </summary>
public class AccessibilityAuditTests
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);
    private const string SimulatedRoot = @"C:\Users\Ada\AppData\Local\FolioApp";
    private const string AutoReloadOff = """{ "watchMode": { "default": "monitored" } }""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void AssertClean(string what, UiaAudit.Report report)
    {
        string line = $"{what}: walked {report.Walked} elements, {report.Unnamed.Count} unnamed, {report.DuplicateIds.Count} duplicate ids, {report.NotFocusable.Count} not reachable by keyboard";
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        // FOLIO_A11Y_REPORT=<file> appends one line per walk, for the coverage numbers in PROGRESS.
        if (Environment.GetEnvironmentVariable("FOLIO_A11Y_REPORT") is { Length: > 0 } reportFile)
        {
            File.AppendAllText(reportFile, line + Environment.NewLine);
        }
        Assert.True(report.Walked > 3, $"{what}: the walk saw almost nothing ({report.Walked} elements); the audit would be vacuous.");
        Assert.True(!report.All.Any(), $"{what}:\n  " + string.Join("\n  ", report.All));
    }

    private static Window? OwnedWindow(FolioApp app, Window main, string automationId, TimeSpan timeout) =>
        Retry.WhileNull(
            () => FolioApp.TryDialog(main, automationId)
                ?? main.FindAllChildren(cf => cf.ByControlType(ControlType.Window)).FirstOrDefault(w => w.AutomationId == automationId)?.AsWindow()
                ?? app.Application.GetAllTopLevelWindows(app.Automation).FirstOrDefault(w => w.AutomationId == automationId),
            timeout,
            Poll).Result;

    private static Window Open(FolioApp app, Window main, string menu, string command, string windowId)
    {
        FolioApp.InvokeMenu(main, menu, command);
        return OwnedWindow(app, main, windowId, FolioApp.Timeout) ?? throw new TimeoutException($"'{command}' did not open '{windowId}'.");
    }

    private static void Close(Window window)
    {
        window.Close();
        Retry.WhileFalse(() => window.IsOffscreen || !IsAlive(window), TimeSpan.FromSeconds(5), Poll);
    }

    private static bool IsAlive(AutomationElement element)
    {
        try
        {
            _ = element.Properties.ProcessId.Value;
            return true;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or FlaUI.Core.Exceptions.PropertyNotSupportedException)
        {
            return false;
        }
    }

    /// <summary>The menu items under <paramref name="menu"/> (expanded, recursively), as (AutomationId, item).</summary>
    private static List<(string Id, AutomationElement Item)> MenuItems(MenuItem menu)
    {
        var found = new List<(string, AutomationElement)>();
        menu.Expand();
        Retry.WhileFalse(() => menu.FindAllChildren(cf => cf.ByControlType(ControlType.MenuItem)).Length > 0, FolioApp.Timeout, Poll);
        foreach (AutomationElement child in menu.FindAllChildren(cf => cf.ByControlType(ControlType.MenuItem)))
        {
            string id = child.Properties.AutomationId.ValueOrDefault ?? string.Empty;
            found.Add((id, child));
            if (child.Patterns.ExpandCollapse.IsSupported && Submenus.Contains(id, StringComparer.Ordinal))
            {
                found.AddRange(MenuItems(child.AsMenuItem()));
            }
        }

        return found;
    }

    /// <summary>The palette prints the last key as it is on the keyboard (PaletteItem.FormatGesture): "Ctrl+Comma" is "Ctrl+,".</summary>
    private static string Printed(string gesture)
    {
        int plus = gesture.LastIndexOf('+');
        string key = gesture[(plus + 1)..] switch
        {
            "Comma" => ",", "Period" => ".", "Plus" => "+", "Minus" => "-", "Equals" => "=", "Slash" => "/", "Backslash" => "\\",
            "Semicolon" => ";", "Quote" => "'", "Backquote" => "`", "OpenBracket" => "[", "CloseBracket" => "]", var other => other,
        };
        return gesture[..(plus + 1)] + key;
    }

    /// <summary>The menu bar since folio-tdo (docs/design/menu-reorganisation.md).</summary>
    private static readonly string[] TopMenus = ["Menu_File", "Menu_Edit", "Menu_View", "Menu_Changes", "Menu_Tools", "Menu_Window", "Menu_Help"];

    /// <summary>The submenus whose items are commands (Open Recent lists files and is not walked).</summary>
    private static readonly string[] Submenus = ["Menu_File_Export", "Menu_View_FolderTree", "Menu_Changes_WatchMode", "Menu_Tools_Encoding"];

    /// <summary>
    /// Every item of an open menu (and of its open submenus) has an access key, unique among its siblings, so the whole
    /// menu can be worked from the keyboard (Alt, the letter, the letter). The top-level menus are checked as siblings too.
    /// </summary>
    private static List<string> AccessKeyProblems(AutomationElement menu)
    {
        var problems = new List<string>();
        AutomationElement[] items = menu.FindAllChildren(cf => cf.ByControlType(ControlType.MenuItem));
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (AutomationElement item in items)
        {
            string name = item.Name;
            string key = item.Properties.AccessKey.ValueOrDefault ?? string.Empty;
            if (key.Length == 0)
            {
                problems.Add($"'{name}' under '{menu.Name}' has no access key");
            }
            else if (!seen.TryAdd(key, name))
            {
                problems.Add($"'{name}' and '{seen[key]}' under '{menu.Name}' share the access key {key}");
            }

            if (item.Patterns.ExpandCollapse.PatternOrDefault?.ExpandCollapseState.ValueOrDefault == ExpandCollapseState.Expanded)
            {
                problems.AddRange(AccessKeyProblems(item));
            }
        }

        return problems;
    }

    [Fact]
    public async Task The_main_window_its_menus_and_the_Find_in_Files_panel_have_named_controls_and_unique_ids()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings(AutoReloadOff);
        string folder = Path.Combine(workspace.Root, "project");
        Directory.CreateDirectory(Path.Combine(folder, "docs"));
        string html = Path.Combine(folder, "page.html");
        string markdown = Path.Combine(folder, "notes.md");
        await File.WriteAllTextAsync(html, "<!doctype html><html lang=\"en\"><title>Page</title><h1>Page</h1><p>Text.</p></html>\n", Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "docs", "b.md"), "# B\n", Ct);
        await File.WriteAllTextAsync(markdown, "# Notes\n\nOne two three.\n", Ct);

        using FolioApp app = FolioApp.Launch(workspace.Args(folder, html, markdown));
        Window main = app.WaitForWindow();
        FolioApp.WaitForTabs(main, "page.html", "notes.md");
        FolioApp.WaitForRegion(main, "WorkspaceSidebar");
        FolioApp.InvokeMenu(main, "Menu_View", "view.split");
        FolioApp.WaitForStatus(main, "StatusViewMode", e => e.Name == "View mode: Split");

        // A change on disk with auto-reload off: the external change banner shows in the Markdown tab.
        await File.WriteAllTextAsync(markdown, "# Notes\n\nOne two three four.\n", Ct);
        ExternalChangeBannerTests.WaitForBanner(main, "notes.md");

        AssertClean("main window (folder tree, Split, banner)", UiaAudit.Walk(main));

        Assert.Empty(AccessKeyProblems(FolioApp.TopMenu(main, TopMenus[0]).Parent));
        foreach (string menuId in TopMenus)
        {
            MenuItem menu = FolioApp.TopMenu(main, menuId);
            List<(string Id, AutomationElement Item)> items = MenuItems(menu);
            Assert.NotEmpty(items);
            AssertClean($"menu {menuId}", UiaAudit.Walk(menu));
            Assert.Empty(AccessKeyProblems(menu));
            menu.Collapse();
        }

        // The HTML document's tab: its rendered view's bar (Reload, scripts) is WPF; the page itself is not walked.
        FolioApp.WaitForTabs(main, "page.html", "notes.md")[0].Patterns.SelectionItem.Pattern.Select();
        FolioApp.InvokeMenu(main, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(main, "StatusViewMode", e => e.Name == "View mode: Rendered");
        AssertClean("main window (HTML document, rendered)", UiaAudit.Walk(main));

        FolioApp.InvokeMenu(main, "Menu_Edit", "search.findInFiles"); // in the Edit menu since folio-6ov (ADR 0824)
        FolioApp.WaitForRegion(main, "FindInFilesPanel");
        AssertClean("main window with Find in Files", UiaAudit.Walk(main));
    }


    [Fact]
    public void Every_page_of_the_Settings_window_has_named_controls_and_unique_ids()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window main = app.WaitForWindow();
        Window settings = SettingsWindowTests.OpenSettings(app, main);

        AutomationElement pages = FolioApp.WaitForElement(settings, "Settings_Pages");
        AutomationElement[] entries = pages.FindAllChildren(cf => cf.ByControlType(ControlType.ListItem));
        Assert.True(entries.Length >= 5, $"Expected the settings page list, saw {entries.Length} entries.");
        foreach (AutomationElement entry in entries)
        {
            string name = entry.Name;
            entry.Patterns.SelectionItem.Pattern.Select();
            Assert.True(
                Retry.WhileFalse(() => FolioApp.Find(settings, "Settings_PageTitle").Name.Length > 0 && entry.Patterns.SelectionItem.Pattern.IsSelected.Value, FolioApp.Timeout, Poll).Result,
                $"The settings page '{name}' did not show.");
            AssertClean($"Settings page '{name}'", UiaAudit.Walk(settings));
        }

        // Search results replace the page: the result view is its own layout.
        FolioApp.Find(settings, "Settings_Search").Patterns.Value.Pattern.SetValue("theme");
        Retry.WhileFalse(() => FolioApp.Find(settings, "Settings_ResultSummary").Name.Length > 0, FolioApp.Timeout, Poll);
        AssertClean("Settings search results", UiaAudit.Walk(settings));
    }

    [Fact]
    public async Task The_first_run_notice_the_command_palette_Keyboard_Shortcuts_About_Go_to_File_and_a_prompt_have_named_controls_and_unique_ids()
    {
        using var workspace = new TestWorkspace();
        string folder = Path.Combine(workspace.Root, "project");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "a.md"), "# A\n", Ct);
        // A simulated first run (ADR 0731 amendment): the notice under the menu and Getting Started in a tab replace the Welcome window.
        using FolioApp app = FolioApp.Launch(workspace.Args(folder), new Dictionary<string, string>
        {
            [FirstRunWelcome.TestInstallRootVariable] = SimulatedRoot,
            [FirstRunWelcome.TestFirstRunVariable] = "1",
        });
        Window main = app.WaitForWindow();
        FolioApp.WaitForRegion(main, "WorkspaceSidebar");
        Assert.True(
            Retry.WhileFalse(() => FolioApp.TryRegion(main, "RecoveryBanner") is { IsOffscreen: false }, FolioApp.Timeout, Poll).Result,
            "The first-run notice did not appear.");
        FolioApp.WaitForTabs(main, "GETTING_STARTED.md");
        AssertClean("main window with the first-run notice and Getting Started", UiaAudit.Walk(main));

        Window palette = Open(app, main, "Menu_Tools", "app.commandPalette", "CommandPalette");
        FolioApp.WaitForElement(palette, "Palette_file.save");
        AssertClean("command palette", UiaAudit.Walk(palette));
        Close(palette);

        Window shortcuts = Open(app, main, "Menu_Help", "help.keyboardShortcuts", "CommandPalette");
        FolioApp.WaitForElement(shortcuts, "Palette_file.save");
        AssertClean("Keyboard Shortcuts", UiaAudit.Walk(shortcuts));
        Close(shortcuts);

        FolioApp.InvokeMenu(main, "Menu_Help", "help.about");
        Window about = Retry.WhileNull(() => FolioApp.TryDialog(main, "ShellDialog"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("About Folio did not appear.");
        AssertClean("About Folio", UiaAudit.Walk(about));
        FolioApp.Find(about, "CancelButton").AsButton().Invoke();
        Retry.WhileFalse(() => FolioApp.TryDialog(main, "ShellDialog") is null, FolioApp.Timeout, Poll);

        Window quickOpen = Open(app, main, "Menu_View", "app.quickOpen", "QuickOpen");
        AssertClean("Go to File", UiaAudit.Walk(quickOpen));
        Close(quickOpen);

        // A text prompt (New File in Folder), cancelled.
        FolioApp.InvokeMenu(main, "Menu_File", "file.new"); // a tab, so the window has a document as well
        AutomationElement sidebar = FolioApp.WaitForRegion(main, "WorkspaceSidebar");
        FolioApp.Find(sidebar, "Toolbar_workspace.newFile").AsButton().Invoke();
        Window dialog = Retry.WhileNull(() => FolioApp.TryDialog(main, "ShellDialog"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("The New File prompt did not appear.");
        AssertClean("New File prompt", UiaAudit.Walk(dialog));
        FolioApp.Find(dialog, "CancelButton").AsButton().Invoke();
    }

    /// <summary>
    /// Command palette completeness: every menu command is in the palette, and the palette shows each command's shortcut
    /// exactly as the menu announces it (UIA AcceleratorKey). Menu items that are not commands are listed with the reason.
    /// </summary>
    [Fact]
    public void Every_menu_command_is_in_the_command_palette_with_the_same_shortcut()
    {
        using var workspace = new TestWorkspace();
        string folder = Path.Combine(workspace.Root, "project");
        Directory.CreateDirectory(folder);
        using FolioApp app = FolioApp.Launch(workspace.Args(folder));
        Window main = app.WaitForWindow();
        FolioApp.WaitForRegion(main, "WorkspaceSidebar");

        // Menu items that open a submenu or list files, not commands.
        string[] notCommands = ["Menu_File_OpenRecent", .. Submenus];
        var menuCommands = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string menuId in TopMenus)
        {
            MenuItem menu = FolioApp.TopMenu(main, menuId);
            foreach ((string id, AutomationElement item) in MenuItems(menu))
            {
                Assert.False(string.IsNullOrEmpty(id), $"A menu item under {menuId} ('{item.Name}') has no AutomationId (menu items are bound to commands by id).");
                if (!notCommands.Contains(id, StringComparer.Ordinal))
                {
                    menuCommands[id] = item.Properties.AcceleratorKey.ValueOrDefault ?? string.Empty;
                }
            }

            menu.Collapse();
        }

        Assert.True(menuCommands.Count > 30, $"Expected the menus' commands, found {menuCommands.Count}.");

        Window palette = Open(app, main, "Menu_Tools", "app.commandPalette", "CommandPalette");
        AutomationElement list = FolioApp.WaitForElement(palette, "PaletteList");
        FolioApp.WaitForElement(palette, "Palette_file.save");
        var rows = new Dictionary<string, string>(StringComparer.Ordinal);
        Assert.True(
            Retry.WhileFalse(
                () =>
                {
                    rows = list.FindAllChildren().Select(r => (Id: r.Properties.AutomationId.ValueOrDefault ?? string.Empty, r.Name))
                        .Where(r => r.Id.StartsWith("Palette_", StringComparison.Ordinal))
                        .ToDictionary(r => r.Id["Palette_".Length..], r => r.Name, StringComparer.Ordinal);
                    return rows.Count >= menuCommands.Count;
                },
                FolioApp.Timeout,
                Poll).Result,
            $"The palette listed {rows.Count} rows, fewer than the {menuCommands.Count} menu commands.");

        var problems = new List<string>();
        foreach ((string id, string accelerator) in menuCommands)
        {
            if (!rows.TryGetValue(id, out string? name))
            {
                problems.Add($"{id}: in a menu but not in the palette");
                continue;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                problems.Add($"{id}: palette row has no name");
            }

            // The palette shows keys as printed ("Ctrl+,"), the menu the canonical form ("Ctrl+Comma").
            string printed = Printed(accelerator);
            if (accelerator.Length > 0 && !name.Contains(", " + printed, StringComparison.Ordinal))
            {
                problems.Add($"{id}: menu announces {accelerator} but the palette row is '{name}'");
            }
        }

        // The tree-only shortcuts are listed with where they work (ADR 0815).
        Assert.Contains("F2 (in the folder tree)", rows.GetValueOrDefault("workspace.rename") ?? string.Empty, StringComparison.Ordinal);
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        Close(palette);
    }
}
