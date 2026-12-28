using System.Diagnostics;
using System.Reflection;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using Folio.Core.Ipc;
using Folio.Core.Paths;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// A throwaway folder for one test: a private data directory (passed as <c>--data-dir</c>, so the app never touches
/// real user data and gets its own single-instance identity) and copies of fixtures. Fixture originals are never
/// opened by the app.
/// </summary>
internal sealed class TestWorkspace : IDisposable
{
    public TestWorkspace()
    {
        Root = Path.Combine(Path.GetTempPath(), "folio-ui-tests", Guid.NewGuid().ToString("N"));
        DataDir = Path.Combine(Root, "data");
        Directory.CreateDirectory(DataDir);
    }

    public string Root { get; }

    public string DataDir { get; }

    /// <summary>The settings file the app reads for this data directory (AppPaths: &lt;data&gt;\roaming\settings.json).</summary>
    public string SettingsFile => Path.Combine(DataDir, "roaming", "settings.json");

    /// <summary>Copies <c>fixtures/&lt;folder&gt;/&lt;name&gt;</c> into the workspace and returns the copy's path.</summary>
    public string CopyFixture(string folder, string name, string? asName = null)
    {
        string target = Path.Combine(Root, asName ?? name);
        File.Copy(Path.Combine(FolioApp.RepoRoot, "fixtures", folder, name), target);
        return target;
    }

    public void WriteSettings(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        File.WriteAllText(SettingsFile, json);
    }

    /// <summary>The user's preview stylesheet for this data directory (AppPaths: &lt;data&gt;/roaming/styles\preview.css, ADR 0271).</summary>
    public string PreviewCssFile => Path.Combine(DataDir, "roaming", "styles", "preview.css");

    public void WritePreviewCss(string css)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PreviewCssFile)!);
        File.WriteAllText(PreviewCssFile, css);
    }

    /// <summary>Command-line arguments: the data directory first, then <paramref name="args"/>.</summary>
    public string[] Args(params string[] args) => ["--data-dir", DataDir, .. args];

    public void Dispose()
    {
        // Diagnosis (folio-6e8): FOLIO_UITEST_KEEP_WORKSPACE=1 keeps the folder, logs included, and prints where it is.
        if (Environment.GetEnvironmentVariable("FOLIO_UITEST_KEEP_WORKSPACE") == "1")
        {
            Console.WriteLine($"Kept UI test workspace: {Root}");
            return;
        }

        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: a log file may still be closing; a leftover temp folder must not fail a test.
        }
    }
}

/// <summary>Result of running Folio.exe to completion with redirected output.</summary>
internal sealed record ProcessResult(int ExitCode, string StdOut, string StdErr);

/// <summary>Launches the built Folio.exe under UI Automation and tears it down reliably.</summary>
internal sealed class FolioApp : IDisposable
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private FolioApp(Application application)
    {
        Application = application;
    }

    /// <summary>
    /// UIA3 with explicit timeouts (folio-72m.35). The scoping rules below are what keep calls fast; these only bound
    /// how long one call may block before COM gives up: connection 5 s (UIA default 2 s) and transaction 30 s (UIA
    /// default 20 s, FolioApp.Timeout is also 30 s) so a briefly starved CI runner fails the polling assertion, not
    /// a single call.
    /// </summary>
    public UIA3Automation Automation { get; } = new()
    {
        ConnectionTimeout = TimeSpan.FromSeconds(5),
        TransactionTimeout = TimeSpan.FromSeconds(30),
    };

    public Application Application { get; }

    /// <summary>The repository root (global.json + src/).</summary>
    public static string RepoRoot { get; } = FindRepoRoot();

    /// <summary>
    /// FOLIO_NO_ACTIVATE=1 (ADR 0114): every Folio started by the UI tests shows its windows without activating them,
    /// so a test run never takes the keyboard from the person at the machine. Honoured only with --data-dir.
    /// </summary>
    private const string NoActivateVariable = "FOLIO_NO_ACTIVATE";

    /// <summary>
    /// FOLIO_TEST_MONITOR (ADR 0377): the monitor test windows open on, so they stay off the screens the person at the
    /// machine is using. The caller's own value wins; unset, the right-most monitor (on a single monitor, the only one).
    /// </summary>
    public static string TestMonitorValue { get; } =
        Environment.GetEnvironmentVariable(Folio.Core.CommandLine.TestMonitor.EnvironmentVariable) ?? Folio.Core.CommandLine.TestMonitor.HarnessDefault;

    /// <summary>
    /// Launches Folio with <paramref name="args"/>; callers pass <c>--data-dir</c> (see <see cref="TestWorkspace.Args"/>).
    /// <paramref name="environment"/> adds test-only variables (honoured by the app only with an overridden data folder).
    /// </summary>
    public static FolioApp Launch(IReadOnlyList<string> args, IReadOnlyDictionary<string, string>? environment = null)
    {
        if (!args.Contains("--data-dir"))
        {
            throw new ArgumentException("UI tests must pass --data-dir so the app never touches real user data.", nameof(args));
        }

        Folio.GpuPin.GpuPinGuard.ThrowIfRefused(); // a lapsed integrated-GPU pin stops the run (folio-wax, ADR 0852)
        string exe = LocateExe();
        var info = new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false };
        info.Environment[NoActivateVariable] = "1";
        info.Environment[Folio.Core.CommandLine.TestMonitor.EnvironmentVariable] = TestMonitorValue;
        foreach ((string name, string value) in environment ?? new Dictionary<string, string>())
        {
            info.Environment[name] = value;
        }

        foreach (string arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        return new FolioApp(Application.Launch(info));
    }

    /// <summary>
    /// Attaches UI Automation to a Folio started by something other than this helper (the background primary a
    /// <c>--wait</c> launch starts, ADR 0150). Disposing it closes that Folio like <see cref="Launch"/>'s.
    /// </summary>
    public static FolioApp Attach(int processId) => new(Application.Attach(processId));

    /// <summary>
    /// Waits until a primary serves <paramref name="dataDir"/>'s identity and returns its process id, learned from the
    /// pipe handshake (hello/welcome only; no request is sent, so nothing opens).
    /// </summary>
    public static int WaitForPrimaryProcessId(string dataDir)
    {
        InstanceIdentity identity = InstanceIdentity.ForCurrentProcess(AppPaths.FromEnvironment(dataDir));
        DateTime deadline = DateTime.UtcNow + Timeout;
        while (true)
        {
            try
            {
                InstanceClient client = InstanceClient.ConnectAsync(identity.PipeName, TimeSpan.FromSeconds(1), Timeout, CancellationToken.None)
                    .GetAwaiter().GetResult();
                int pid = client.ServerProcessId;
                client.DisposeAsync().AsTask().GetAwaiter().GetResult();
                return pid;
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or IpcException && DateTime.UtcNow < deadline)
            {
                // Not started yet: the waiting launch starts it, and its pipe server comes up before its window.
            }
        }
    }

    /// <summary>Starts Folio.exe as a plain process with redirected output (CLI behaviour, second launches).</summary>
    public static Process StartProcess(IReadOnlyList<string> args)
    {
        string exe = LocateExe();
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.Environment[NoActivateVariable] = "1";
        info.Environment[Folio.Core.CommandLine.TestMonitor.EnvironmentVariable] = TestMonitorValue;
        foreach (string arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        return Process.Start(info) ?? throw new InvalidOperationException("Folio.exe did not start.");
    }

    /// <summary>Runs Folio.exe to completion and returns its exit code and output; kills it after <paramref name="timeout"/>.</summary>
    public static ProcessResult Run(IReadOnlyList<string> args, TimeSpan timeout)
    {
        using Process process = StartProcess(args);
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(timeout))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"Folio {string.Join(' ', args)} did not exit within {timeout.TotalSeconds:0}s.");
        }

        return new ProcessResult(process.ExitCode, stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
    }

    private const int UiaTimeout = unchecked((int)0x80131505); // UIA_E_TIMEOUT

    /// <summary>
    /// The first top-level window of the app that matches, or null: one look, for use inside a polling wait. The query goes over
    /// the whole desktop and fails with UIA_E_TIMEOUT when a busy process does not answer it in time (seen on a CI runner); that
    /// one look then found nothing, and the caller's own deadline still decides (folio-5xd.6). Any other error is thrown.
    /// </summary>
    public Window? FindTopLevelWindow(Func<Window, bool> match)
    {
        try
        {
            return Application.GetAllTopLevelWindows(Automation).FirstOrDefault(match);
        }
        catch (System.Runtime.InteropServices.COMException ex) when (ex.HResult == UiaTimeout)
        {
            return null;
        }
    }

    /// <summary>Waits (polling, no fixed sleep) for the top-level window with the given AutomationId.</summary>
    public Window WaitForWindow(string automationId = "MainWindow")
    {
        Window? window = Retry.WhileNull(
            () => FindTopLevelWindow(w => w.AutomationId == automationId),
            timeout: Timeout,
            interval: TimeSpan.FromMilliseconds(100)).Result;

        return window ?? throw new TimeoutException(
            $"No top-level window with AutomationId '{automationId}' appeared within {Timeout.TotalSeconds:0.#}s " +
            $"(process id {Application.ProcessId}, exited: {Application.HasExited}).");
    }

    /// <summary>
    /// Waits until the process shows exactly <paramref name="count"/> main windows and returns them. The top-level
    /// window query is a UIA FindAll over the desktop: it is answered by each window's UI Automation provider, and
    /// while a window's UI thread is busy (WebView2 hosting, tab restore) the window can be missing from one
    /// answer and present in the next. A single immediate query is therefore not an assertion; polling for the
    /// expected count is (folio-72m.25, ADR 0190).
    /// </summary>
    public Window[] WaitForMainWindows(int count)
    {
        Window[] windows = [];
        bool ok = Retry.WhileFalse(
            () => (windows = [.. Application.GetAllTopLevelWindows(Automation).Where(w => w.AutomationId == "MainWindow")]).Length == count,
            timeout: Timeout,
            interval: TimeSpan.FromMilliseconds(100)).Result;

        return ok ? windows : throw new TimeoutException(
            $"Expected {count} main window(s) but saw {windows.Length} within {Timeout.TotalSeconds:0.#}s " +
            $"(process id {Application.ProcessId}, exited: {Application.HasExited}).");
    }

    // UIA search scoping (folio-72m.35, README "UIA search rule"). A main window hosts WebView2s whose Chromium
    // accessibility tree is slow to walk and can make a UIA FindAll time out (COMException 0x80131505) when the
    // browser processes are starved. So nothing searches the whole window or a tab: regions of the main window are
    // found among the window's direct children, then looked into with children-only searches. The main window's
    // UIA children are TitleBar, MainMenu, StatusBar, TabHost and EmptyState; TabHost's children are the
    // DocumentTab items; a tab's children are its header parts (close button, markers) and its content, which holds
    // EditorHost (the WebView2). Descendant searches are only allowed under roots that never contain a WebView2.

    /// <summary>AutomationIds of elements that contain (or are) a WebView2 and must not be searched by descendants.</summary>
    private static readonly string[] WebViewReachableIds = ["MainWindow", "TabHost", "DocumentTab", "EditorHost"];

    private static void ThrowIfWebViewReachable(AutomationElement root)
    {
        string id = root.Properties.AutomationId.ValueOrDefault ?? string.Empty;
        if (WebViewReachableIds.Contains(id, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"'{id}' can reach a WebView2 accessibility tree; search its children (FindChild/WaitForChild, " +
                "WaitForRegion, WaitForStatus) instead of its descendants (folio-72m.35).");
        }
    }

    /// <summary>How many levels of owned windows <see cref="TryDialog"/> follows (main window, settings, a dialog it raises).</summary>
    private const int OwnedWindowMaxDepth = 3;

    /// <summary>
    /// The modal window (shell dialog, settings, palette, Quick Open) with <paramref name="automationId"/> that
    /// <paramref name="owner"/> shows, or null. Never use FlaUI's <c>Window.ModalWindows</c>: in FlaUI 5.0.0 it is a
    /// <c>FindAllDescendants</c> of the window, which walks every WebView2's Chromium tree and timed out on CI
    /// (folio-eqx, COMException 0x80131505 after 38 s). UI Automation lists an owned window as a child of its owner, so
    /// this looks only at modal children of type Window (and their Window children, for a dialog a dialog raises), then,
    /// as a fallback, at the desktop's top-level windows of the owner's process with that AutomationId (what the tests
    /// already looked at besides ModalWindows). Both are children-only searches.
    /// </summary>
    public static Window? TryDialog(Window owner, string automationId)
    {
        FlaUI.Core.AutomationBase automation = owner.Automation;
        var window = new PropertyCondition(automation.PropertyLibrary.Element.ControlType, FlaUI.Core.Definitions.ControlType.Window);
        var id = new PropertyCondition(automation.PropertyLibrary.Element.AutomationId, automationId);
        var modal = new AndCondition(window, new PropertyCondition(automation.PropertyLibrary.Window.IsModal, true), id);
        if (FindOwnedWindow(owner, modal, OwnedWindowMaxDepth) is { } owned)
        {
            return owned;
        }

        var topLevel = new AndCondition(window, id, new PropertyCondition(automation.PropertyLibrary.Element.ProcessId, owner.Properties.ProcessId.Value));
        return automation.GetDesktop().FindFirstChild(topLevel)?.AsWindow();
    }

    private static Window? FindOwnedWindow(AutomationElement parent, ConditionBase modal, int depth)
    {
        if (parent.FindFirstChild(modal) is { } hit)
        {
            return hit.AsWindow();
        }

        if (depth <= 1)
        {
            return null;
        }

        foreach (AutomationElement child in parent.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Window)))
        {
            if (FindOwnedWindow(child, modal, depth - 1) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }

    /// <summary>Waits (polling) for <see cref="TryDialog"/> to find the modal window.</summary>
    public static Window WaitForDialog(Window owner, string automationId, TimeSpan? poll = null) =>
        Retry.WhileNull(() => TryDialog(owner, automationId), Timeout, poll ?? TimeSpan.FromMilliseconds(100)).Result
        ?? throw new TimeoutException($"No modal window '{automationId}' appeared over '{owner.Title}'.");

    /// <summary>A direct child of <paramref name="window"/> (MainMenu, StatusBar, TabHost, EmptyState; ViewToolbar, a child of TabHost), or null if it is not shown.</summary>
    public static AutomationElement? TryRegion(Window window, string regionAutomationId) =>
        window.FindFirstChild(cf => cf.ByAutomationId(regionAutomationId))
        // The view-mode toolbar is the tab control's HeaderEnd (folio-fnl): its UI Automation parent is TabHost, after the tab items.
        ?? (regionAutomationId == "ViewToolbar"
            ? window.FindFirstChild(cf => cf.ByAutomationId("TabHost"))?.FindFirstChild(cf => cf.ByAutomationId("ViewToolbar"))
            : null);

    /// <summary>Waits (polling) for the direct child of <paramref name="window"/> with the given AutomationId.</summary>
    public static AutomationElement WaitForRegion(Window window, string regionAutomationId)
    {
        AutomationElement? region = Retry.WhileNull(
            () => TryRegion(window, regionAutomationId),
            Timeout,
            TimeSpan.FromMilliseconds(100)).Result;
        return region ?? throw new TimeoutException($"No window region '{regionAutomationId}' appeared.");
    }

    /// <summary>The status bar item <paramref name="automationId"/> (a child of StatusBar) once its Name satisfies <paramref name="predicate"/>.</summary>
    public static AutomationElement WaitForStatus(Window window, string automationId, Func<AutomationElement, bool>? predicate = null)
    {
        AutomationElement? found = Retry.WhileNull(
            () => TryRegion(window, "StatusBar")?.FindAllChildren(cf => cf.ByAutomationId(automationId))
                .FirstOrDefault(e => predicate is null || predicate(e)),
            Timeout,
            TimeSpan.FromMilliseconds(100)).Result;
        return found ?? throw new TimeoutException($"No status bar item '{automationId}' matching the condition appeared.");
    }

    /// <summary>The document tabs of <paramref name="window"/>, in strip order (children of TabHost only; none when the strip is hidden).</summary>
    public static AutomationElement[] Tabs(Window window) =>
        TryRegion(window, "TabHost")?.FindAllChildren(cf => cf.ByAutomationId("DocumentTab")) ?? [];

    /// <summary>Waits until the tab titles of <paramref name="window"/> equal <paramref name="expected"/> (in order) and returns the tabs.</summary>
    public static AutomationElement[] WaitForTabs(Window window, params string[] expected)
    {
        AutomationElement[] tabs = [];
        bool ok = Retry.WhileFalse(
            () =>
            {
                tabs = Tabs(window);
                return tabs.Select(t => t.Name).SequenceEqual(expected);
            },
            Timeout,
            TimeSpan.FromMilliseconds(100)).Result;

        if (!ok)
        {
            throw new TimeoutException(
                $"Expected tabs [{string.Join(", ", expected)}] but saw [{string.Join(", ", tabs.Select(t => t.Name))}].");
        }

        return tabs;
    }

    /// <summary>
    /// Waits for a descendant with <paramref name="automationId"/> whose Name satisfies <paramref name="predicate"/>.
    /// Only for roots that never contain a WebView2 (dialogs, the settings window, the palette, menus, the status bar).
    /// </summary>
    public static AutomationElement WaitForElement(AutomationElement root, string automationId, Func<AutomationElement, bool>? predicate = null)
    {
        ThrowIfWebViewReachable(root);
        AutomationElement? found = Retry.WhileNull(
            () => root.FindAllDescendants(cf => cf.ByAutomationId(automationId)).FirstOrDefault(e => predicate is null || predicate(e)),
            Timeout,
            TimeSpan.FromMilliseconds(100)).Result;
        return found ?? throw new TimeoutException($"No element '{automationId}' matching the condition appeared.");
    }

    /// <summary>The first descendant with <paramref name="automationId"/>; fails the test if there is none. Same root restriction as <see cref="WaitForElement"/>.</summary>
    public static AutomationElement Find(AutomationElement root, string automationId)
    {
        ThrowIfWebViewReachable(root);
        return root.FindFirstDescendant(cf => cf.ByAutomationId(automationId))
            ?? throw new InvalidOperationException($"No element with AutomationId '{automationId}' under '{root.Name}'.");
    }

    /// <summary>The direct child of <paramref name="parent"/> with <paramref name="automationId"/> (a tab's CloseTabButton, a window region); fails the test if there is none.</summary>
    public static AutomationElement FindChild(AutomationElement parent, string automationId) =>
        parent.FindFirstChild(cf => cf.ByAutomationId(automationId))
        ?? throw new InvalidOperationException($"No child with AutomationId '{automationId}' under '{parent.Name}'.");

    /// <summary>
    /// True when a direct child of <paramref name="parent"/> with <paramref name="automationId"/> is on screen. For a
    /// tab's markers: a collapsed marker is not exposed, so a shown one is a child of the tab item.
    /// </summary>
    /// <summary>
    /// Fails unless <paramref name="window"/> carries WS_EX_NOACTIVATE, which no-activate mode puts on every Folio window
    /// (ADR 0114) so that neither showing it nor a WebView2 editor focusing itself can activate it (folio-8gx.7).
    /// </summary>
    public static void AssertNoActivateStyle(Window window)
    {
        long style = FolioActivationWatcher.ExStyle(window.Properties.NativeWindowHandle.Value);
        Xunit.Assert.True((style & 0x08000000) != 0, $"'{window.Title}' lacks WS_EX_NOACTIVATE (extended style 0x{style:X})");
    }

    public static bool HasVisibleChild(AutomationElement parent, string automationId) =>
        parent.FindAllChildren(cf => cf.ByAutomationId(automationId)).Any(m => !m.IsOffscreen);

    /// <summary>A top-level menu (File, View, Window) among the children of MainMenu.</summary>
    public static MenuItem TopMenu(Window window, string menuAutomationId) =>
        FindChild(WaitForRegion(window, "MainMenu"), menuAutomationId).AsMenuItem();

    /// <summary>The EditorHost of the selected tab (only the selected tab's content is exposed), or null if no tab shows one yet. Children only.</summary>
    public static AutomationElement? TryEditorHost(Window window) =>
        Tabs(window).Select(t => t.FindFirstChild(cf => cf.ByAutomationId("EditorHost"))).FirstOrDefault(h => h is not null);

    /// <summary>
    /// True when the WebView2's Chromium host window (class Chrome_*) is below <paramref name="editorHost"/>. The
    /// search is bounded to three levels (HwndHost, Static, Chrome_WidgetWin_1) so it never walks into the page's
    /// own accessibility tree.
    /// </summary>
    public static bool HasChromeHost(AutomationElement editorHost, int maxDepth = 3)
    {
        if (maxDepth == 0)
        {
            return false;
        }

        foreach (AutomationElement child in editorHost.FindAllChildren())
        {
            string className = child.Properties.ClassName.ValueOrDefault ?? string.Empty;
            if (className.StartsWith("Chrome_", StringComparison.Ordinal) || HasChromeHost(child, maxDepth - 1))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Waits for an element named <paramref name="name"/> inside the page's element with HTML id <paramref name="pageElementId"/>
    /// (Chromium exposes an element's id as its AutomationId), under <paramref name="editorHost"/>. A bounded search in
    /// the spirit of the UIA search rule (folio-72m.35): the walk down to the page element is children-only and at most
    /// <see cref="PageElementMaxDepth"/> levels, never enters the Monaco editor pane (<c>folio-editor</c>), and only the
    /// found element's own subtree (the preview's rendered document, small for a test fixture) is searched by descendants.
    /// </summary>
    public static AutomationElement WaitForPageElementText(AutomationElement editorHost, string pageElementId, string name)
    {
        AutomationElement? found = Retry.WhileNull(
            () => LookInPage(() => FindInPage(editorHost, pageElementId)?.FindFirstDescendant(cf => cf.ByName(name))),
            Timeout,
            TimeSpan.FromMilliseconds(250)).Result;
        if (found is not null)
        {
            return found;
        }

        // Diagnostics for a failure seen only on CI (2026-12-10): say whether the page element was found and what the
        // bounded walk saw, so the next run tells "not rendered" from "laid out differently".
        AutomationElement? element = FindInPage(editorHost, pageElementId);
        var dump = new System.Text.StringBuilder();
        int budget = 150;
        DumpTree(editorHost, BrowserChromeMaxDepth + PageElementMaxDepth, 0, dump, ref budget);
        string inside = element is null
            ? "the page element was not found"
            : $"the page element was found with {element.FindAllChildren().Length} children";
        throw new TimeoutException(
            $"No element named '{name}' appeared in the page element '#{pageElementId}' ({inside}). Bounded tree:{Environment.NewLine}{dump}");
    }

    /// <summary>
    /// Waits for a control of <paramref name="type"/> inside the page's element with HTML id <paramref name="pageElementId"/>,
    /// with the same bounded walk as <see cref="WaitForPageElementText"/> (folio-7aq.12: the preview's task checkboxes).
    /// </summary>
    public static AutomationElement WaitForPageControl(AutomationElement editorHost, string pageElementId, FlaUI.Core.Definitions.ControlType type)
    {
        AutomationElement? found = Retry.WhileNull(
            () => LookInPage(() => FindInPage(editorHost, pageElementId)?.FindFirstDescendant(cf => cf.ByControlType(type))),
            Timeout,
            TimeSpan.FromMilliseconds(250)).Result;
        return found ?? throw new TimeoutException($"No {type} appeared in the page element '#{pageElementId}'.");
    }

    /// <summary>
    /// Waits for a control of <paramref name="type"/> named <paramref name="name"/> inside the page element. Use it where a name
    /// alone is ambiguous: Chromium names a list item after its text, so a link that is a list item's whole text shares its name
    /// with the list item, which comes first in the tree (folio-dz3).
    /// </summary>
    public static AutomationElement WaitForPageControl(AutomationElement editorHost, string pageElementId, FlaUI.Core.Definitions.ControlType type, string name)
    {
        AutomationElement? found = Retry.WhileNull(
            () => LookInPage(() => FindInPage(editorHost, pageElementId)?.FindFirstDescendant(cf => cf.ByControlType(type).And(cf.ByName(name)))),
            Timeout,
            TimeSpan.FromMilliseconds(250)).Result;
        return found ?? throw new TimeoutException($"No {type} named '{name}' appeared in the page element '#{pageElementId}'.");
    }

    /// <summary>True while a control of <paramref name="type"/> named <paramref name="name"/> is in the page element.</summary>
    public static bool HasPageControl(AutomationElement editorHost, string pageElementId, FlaUI.Core.Definitions.ControlType type, string name) =>
        FindInPage(editorHost, pageElementId)?.FindFirstDescendant(cf => cf.ByControlType(type).And(cf.ByName(name))) is not null;

    /// <summary>Children-only dump of control type, class, AutomationId and name, skipping Monaco, at most <paramref name="budget"/> nodes.</summary>
    private static void DumpTree(AutomationElement root, int depth, int indent, System.Text.StringBuilder output, ref int budget)
    {
        if (depth == 0 || budget <= 0)
        {
            return;
        }

        foreach (AutomationElement child in root.FindAllChildren())
        {
            if (budget-- <= 0)
            {
                output.AppendLine(new string(' ', indent * 2) + "...");
                return;
            }

            string id = child.Properties.AutomationId.ValueOrDefault ?? string.Empty;
            string name = child.Properties.Name.ValueOrDefault ?? string.Empty;
            string type = child.Properties.ControlType.ValueOrDefault.ToString();
            string cls = child.Properties.ClassName.ValueOrDefault ?? string.Empty;
            output.AppendLine($"{new string(' ', indent * 2)}{type} class='{cls}' id='{id}' name='{(name.Length > 60 ? name[..60] + "…" : name)}' offscreen={child.Properties.IsOffscreen.ValueOrDefault}");
            if (id != "folio-editor")
            {
                DumpTree(child, depth - 1, indent + 1, output, ref budget);
            }
        }
    }

    /// <summary>Levels inside the page, counted from the document (RootWebArea): body wrapper, app root, pane, and the element itself.</summary>
    private const int PageElementMaxDepth = 8;

    /// <summary>
    /// Levels between EditorHost and the page's document (<c>RootWebArea</c>): HwndHost, Static, Chrome_WidgetWin_1,
    /// RootView, then the WebView2 runtime's own views. Their number differs between WebView2 runtimes (the CI runner's
    /// adds NonClientView, NativeFrameView and ClientView; folio-w7b), so the page is found first and the
    /// <see cref="PageElementMaxDepth"/> budget is counted from the document, not from EditorHost.
    /// </summary>
    private const int BrowserChromeMaxDepth = 10;

    /// <summary>UIA_E_ELEMENTNOTAVAILABLE. .NET words it as "An event was unable to invoke any of the subscribers", the COM error of the same number.</summary>
    private const int UiaElementNotAvailable = unchecked((int)0x80040201);

    /// <summary>
    /// One look of a waiting helper. The page redraws while the walk goes on (a render, a picture that arrives), and then an
    /// element that was just listed is gone when its id is read (folio-reyg). That look found nothing; the caller looks again until
    /// its own deadline. Any other error is thrown.
    /// </summary>
    private static AutomationElement? LookInPage(Func<AutomationElement?> look)
    {
        try
        {
            return look();
        }
        catch (System.Runtime.InteropServices.COMException ex) when (ex.HResult == UiaElementNotAvailable)
        {
            return null;
        }
    }

    /// <summary>The page element with HTML id <paramref name="pageElementId"/>: the document first, then a bounded walk inside it.</summary>
    internal static AutomationElement? FindInPage(AutomationElement editorHost, string pageElementId) =>
        FindPageElement(editorHost, "RootWebArea", BrowserChromeMaxDepth) is { } document
            ? FindPageElement(document, pageElementId, PageElementMaxDepth)
            : null;

    private static AutomationElement? FindPageElement(AutomationElement root, string pageElementId, int depth)
    {
        if (depth == 0)
        {
            return null;
        }

        foreach (AutomationElement child in root.FindAllChildren())
        {
            string id = child.Properties.AutomationId.ValueOrDefault ?? string.Empty;
            if (id == pageElementId)
            {
                return child;
            }

            if (id == "folio-editor")
            {
                continue; // Monaco's tree is large; the preview is never inside it.
            }

            if (FindPageElement(child, pageElementId, depth - 1) is { } hit)
            {
                return hit;
            }
        }

        return null;
    }

    /// <summary>Opens a top-level menu and invokes the item with the given AutomationId (a command id).</summary>
    public static void InvokeMenu(Window window, string menuAutomationId, string itemAutomationId)
    {
        MenuItem menu = TopMenu(window, menuAutomationId);
        menu.Expand();
        AutomationElement item = Retry.WhileNull(
            () => menu.FindFirstDescendant(new PropertyCondition(menu.Automation.PropertyLibrary.Element.AutomationId, itemAutomationId)),
            Timeout,
            TimeSpan.FromMilliseconds(100)).Result
            ?? throw new TimeoutException($"Menu item '{itemAutomationId}' did not appear under '{menuAutomationId}'.");
        item.AsMenuItem().Invoke();
    }

    /// <summary>
    /// Closes every window of the app and waits for it to exit. One that does not exit is killed and fails the run at its end
    /// (<see cref="CleanExitFixture"/>): FlaUI's Close asks only the main window, then kills silently (folio-b7t).
    /// </summary>
    public void Dispose()
    {
        try
        {
            if (!Application.HasExited)
            {
                using Process process = Process.GetProcessById(Application.ProcessId);
                if (!AppExit.TryClose(process, TimeSpan.FromSeconds(15), out string openWindows))
                {
                    CleanExitFixture.Report($"{TestContext.Current.Test?.TestDisplayName ?? "(no test)"}: open windows: {(openWindows.Length > 0 ? openWindows : "none")}");
                    Application.Kill();
                }
            }
        }
        finally
        {
            Application.Dispose();
            Automation.Dispose();
        }
    }

    /// <summary>
    /// Finds Folio.exe in the WPF project's build output for the configuration this test assembly was
    /// built with. The UI test project has a build-order reference to the app, so a normal solution or
    /// project build always produces it first.
    /// </summary>
    internal static string LocateExe()
    {
        string configuration = typeof(FolioApp).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "BuildConfiguration").Value!;

        string binDir = Path.Combine(RepoRoot, "src", "Folio.App.Wpf", "bin", configuration);
        string[] candidates = Directory.Exists(binDir)
            ? Directory.GetFiles(binDir, "Folio.exe", SearchOption.AllDirectories)
            : [];

        if (candidates.Length == 0)
        {
            throw new FileNotFoundException(
                $"Folio.exe was not found under '{binDir}'. Build the app first: " +
                $"dotnet build Folio.slnx -c {configuration}");
        }

        return candidates.OrderByDescending(File.GetLastWriteTimeUtc).First();
    }

    private static string FindRepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "global.json")) &&
                Directory.Exists(Path.Combine(dir.FullName, "src")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException(
            $"Could not locate the repository root (global.json + src/) above '{AppContext.BaseDirectory}'.");
    }
}
