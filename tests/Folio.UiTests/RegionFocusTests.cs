using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Focus Next Region / Focus Previous Region (F6, Shift+F6) and the Tab order with real keyboard focus (folio-1nw, ADR 0821).
/// <para><b>Opt-in.</b> Real focus needs an active window and real key presses, which no other UI test uses (ADR 0072, 0114):
/// this test runs only where <c>FOLIO_REAL_FOCUS_TESTS=1</c> is set, which the CI workflow does for its UI test step on the
/// hosted runner. Locally it is reported as skipped. Never set the variable on a machine someone is working at: the test
/// takes the foreground and types.</para>
/// <para>The Folio under test runs with <c>FOLIO_NO_ACTIVATE=0</c> (no no-activate mode) and the assembly's foreground guard
/// is told this test takes the foreground on purpose.</para>
/// </summary>
public partial class RegionFocusTests
{
    /// <summary>The variable that opts in (CI sets it in the ".NET - FlaUI UI tests" step).</summary>
    public const string OptInVariable = "FOLIO_REAL_FOCUS_TESTS";

    private const string NeedsOptIn = "Takes the foreground and types: runs only with FOLIO_REAL_FOCUS_TESTS=1 (set by CI, never locally).";

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    /// <summary>xUnit SkipUnless condition.</summary>
    public static bool OptedIn => Environment.GetEnvironmentVariable(OptInVariable) == "1";

    [Fact(SkipUnless = nameof(OptedIn), Skip = NeedsOptIn)]
    public void F6_and_Shift_F6_cycle_through_the_shown_regions_and_Tab_follows_the_reading_order()
    {
        ForegroundWatcher.AllowForegroundForThisTest();
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "view": { "defaultMode": "split" } }""");
        string folder = Path.Combine(workspace.Root, "project");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "notes.md"), "# Region one\n\nSome text.\n\n## Region two\n\nMore text.\n");

        using FolioApp app = FolioApp.Launch(workspace.Args(folder), new Dictionary<string, string> { ["FOLIO_NO_ACTIVATE"] = "0" });
        Window window = app.WaitForWindow();
        AutomationElement sidebar = FolioApp.WaitForRegion(window, "WorkspaceSidebar");
        AutomationElement tree = FolioApp.WaitForElement(sidebar, "WorkspaceTree");
        AutomationElement row = Retry.WhileNull(
            () => tree.FindAllChildren(cf => cf.ByControlType(ControlType.TreeItem)).FirstOrDefault(e => e.Name == "notes.md"),
            FolioApp.Timeout,
            Poll).Result ?? throw new TimeoutException("notes.md did not appear in the tree.");
        row.Patterns.Invoke.Pattern.Invoke();
        FolioApp.WaitForTabs(window, "notes.md");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Split");
        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        FolioApp.WaitForPageElementText(host, "folio-preview", "Region one");
        FolioApp.InvokeMenu(window, "Menu_View", "view.toggleOutline");

        window.SetForeground();
        Assert.True(
            Retry.WhileFalse(() => GetForegroundWindow() == window.Properties.NativeWindowHandle.Value, FolioApp.Timeout, Poll).Result,
            "The test could not give the Folio window the foreground.");

        // Start in the folder tree: click its row (a real click gives the window the keyboard there).
        row.Click();
        WaitForRegion(app, "FolderTree");

        string[] forward = ["TabStrip", "Editor", "Preview", "Outline", "FolderTree"];
        foreach (string expected in forward)
        {
            Keyboard.Press(VirtualKeyShort.F6);
            Keyboard.Release(VirtualKeyShort.F6);
            WaitForRegion(app, expected);
        }

        string[] backward = ["Outline", "Preview", "Editor", "TabStrip", "FolderTree"];
        foreach (string expected in backward)
        {
            Keyboard.TypeSimultaneously(VirtualKeyShort.SHIFT, VirtualKeyShort.F6);
            WaitForRegion(app, expected);
        }

        // Tab order: tree, tab header, editor; Ctrl+M (Monaco's tab-focus mode) lets Tab leave the editor to the splitter and
        // preview, then the outline, then the view-mode buttons (folio-fnl: after the tab control in the tree, so after the tabs
        // and the document they head; TabUntil skips such stops), then the status bar (after the content: it is drawn at the bottom).
        Keyboard.Type(VirtualKeyShort.TAB);
        WaitForRegion(app, "TabStrip");
        TabUntil(app, "Editor");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_M);
        TabUntil(app, "Preview");
        TabUntil(app, "Outline");
        TabUntil(app, "StatusBar");

        // Tab into the page goes to its first element, as in a browser (folio-hi5, ADR 0821 addendum), not to the element
        // that had the keyboard last. F6 leaves the outline as the page's last-focused region, then goes on to the tab strip
        // without touching the page again. Under the old rule (MoveFocus(Programmatic) from either side) Tab would enter
        // the outline here.
        F6Until(app, "Outline");
        F6Until(app, "FolderTree");
        F6Until(app, "TabStrip");
        Assert.Equal("Editor", TabIntoPage(app, backwards: false));

        // Shift+Tab into the page from after it goes to its last element (the outline). The editor now had the keyboard last.
        // Shift+Tab leaves the page backwards (Monaco's tab-focus mode, Ctrl+M above, is still on), goes round the window
        // (the tab strip, the tree, the status bar) and comes back into the page from below.
        Assert.Equal("Outline", TabIntoPage(app, backwards: true, leaveFirst: true));
    }

    private static readonly string[] PageRegions = ["Editor", "Preview", "Outline"];

    /// <summary>Presses F6 until the keyboard is in <paramref name="region"/>.</summary>
    private static void F6Until(FolioApp app, string region, int maxPresses = 7)
    {
        for (int i = 0; i < maxPresses && RegionOf(app) != region; i++)
        {
            string? before = RegionOf(app);
            Keyboard.Press(VirtualKeyShort.F6);
            Keyboard.Release(VirtualKeyShort.F6);
            WaitForChange(app, before);
        }

        WaitForRegion(app, region);
    }

    /// <summary>
    /// Presses Tab (or Shift+Tab) until the keyboard enters a page region from outside the page, and returns that region (the
    /// page element Tab entered). With <paramref name="leaveFirst"/>, the keyboard starts in the page and the presses that
    /// take it out are not counted as entering.
    /// </summary>
    private static string TabIntoPage(FolioApp app, bool backwards, bool leaveFirst = false, int maxPresses = 30)
    {
        string? last = RegionOf(app);
        bool outside = !leaveFirst;
        var trail = new List<string>();
        for (int i = 0; i < maxPresses; i++)
        {
            if (backwards) Keyboard.TypeSimultaneously(VirtualKeyShort.SHIFT, VirtualKeyShort.TAB);
            else Keyboard.Type(VirtualKeyShort.TAB);
            string? now = WaitForChange(app, last);
            // Entering the page is asynchronous (WPF focus on the host first, then the browser's MoveFocus): let it settle.
            if (now is null) Retry.WhileFalse(() => (now = RegionOf(app)) is not null, TimeSpan.FromSeconds(2), Poll);
            bool inPage = now is not null && PageRegions.Contains(now);
            if (inPage && outside) return SettledRegion(app);
            if (!inPage) outside = true;
            trail.Add($"{now ?? "no region"} ({Describe(app)})");
            last = now;
        }

        throw new InvalidOperationException(
            $"{(backwards ? "Shift+Tab" : "Tab")} did not enter the page; the keyboard is in {RegionOf(app) ?? "no region"}. Stops: {string.Join(" -> ", trail)}");
    }

    /// <summary>
    /// The region the keyboard rests in: the same one for a second. The browser gets the focus on the element that had it last
    /// and then moves it to the first or last one, so the first region seen may be the old one (CI run 50975500142).
    /// </summary>
    private static string SettledRegion(FolioApp app)
    {
        const int Needed = 10; // looks in a row, Poll apart
        string? region = RegionOf(app);
        int same = 0;
        bool settled = Retry.WhileFalse(
            () =>
            {
                string? now = RegionOf(app);
                same = now is not null && now == region ? same + 1 : 0;
                region = now;
                return same >= Needed;
            },
            FolioApp.Timeout,
            Poll).Result;
        Assert.True(settled, $"The keyboard does not come to rest after entering the page; it is in {region ?? "no region"} ({Describe(app)}).");
        return region!;
    }

    /// <summary>Presses Tab until the keyboard is in <paramref name="region"/>; fails if it reaches a region out of order.</summary>
    private static void TabUntil(FolioApp app, string region, int maxPresses = 12)
    {
        string? last = RegionOf(app);
        var trail = new List<string>();
        for (int i = 0; i < maxPresses; i++)
        {
            Keyboard.Type(VirtualKeyShort.TAB);
            string? now = WaitForChange(app, last);
            if (now == region) return;
            trail.Add($"{now ?? "no region"} ({Describe(app)})");
            last = now;
        }

        // Each press's stop, so a CI failure shows where the Tab order went (CI run 49067452254 ended in "no region").
        throw new InvalidOperationException(
            $"Tab did not reach {region}; the keyboard is in {RegionOf(app) ?? "no region"}. Stops: {string.Join(" -> ", trail)}");
    }

    private static string? WaitForChange(FolioApp app, string? before)
    {
        string? now = before;
        Retry.WhileFalse(() => (now = RegionOf(app)) != before, TimeSpan.FromSeconds(2), Poll);
        return now;
    }

    internal static void WaitForRegion(FolioApp app, string region)
    {
        string? now = null;
        bool reached = Retry.WhileFalse(() => (now = RegionOf(app)) == region, FolioApp.Timeout, Poll).Result;
        Assert.True(reached, $"Expected the keyboard in {region}, it is in {now ?? "no region"} ({Describe(app)}).");
    }

    /// <summary>The region of the focused element, from its UIA ancestors (WPF automation ids, page element ids, control types).</summary>
    internal static string? RegionOf(FolioApp app)
    {
        AutomationElement? element = app.Automation.FocusedElement();
        // Raw view: the control view leaves out the page's plain containers (folio-editor, folio-preview, ...), so a walk from
        // Monaco's text box climbed past them to the TabItem, which in WPF holds the selected content (CI run 49061554662).
        var walker = app.Automation.TreeWalkerFactory.GetRawViewWalker();
        for (int depth = 0; element is not null && depth < 60; depth++)
        {
            string id = element.Properties.AutomationId.ValueOrDefault ?? string.Empty;
            string className = element.Properties.ClassName.ValueOrDefault ?? string.Empty;
            switch (id)
            {
                case "WorkspaceTree" or "WorkspaceSidebar": return "FolderTree"; // the sidebar header buttons too, as MainWindow.ShellRegionOf
                case "folio-editor" or "folio-splitter" or "folio-diff": return "Editor";
                case "folio-preview" or "HtmlPreview": return "Preview";
                case "folio-outline": return "Outline";
                case "StatusBar": return "StatusBar";
                case "ViewToolbar": return "ViewToolbar";
                case "MainMenu": return "Menu";
            }

            if (className == "FindInFilesPanel") return "FindInFiles";
            // Only the tab header itself: the TabItem is also an ancestor of everything inside the selected tab.
            if (depth == 0 && element.Properties.ControlType.ValueOrDefault == ControlType.TabItem) return "TabStrip";
            element = walker.GetParent(element);
        }

        return null;
    }

    private static string Describe(FolioApp app)
    {
        AutomationElement? focused = app.Automation.FocusedElement();
        return focused is null
            ? "no focused element"
            : $"focused: {focused.Properties.ControlType.ValueOrDefault} '{focused.Properties.Name.ValueOrDefault}' id '{focused.Properties.AutomationId.ValueOrDefault}'";
    }

    [LibraryImport("user32.dll")]
    internal static partial nint GetForegroundWindow();
}
