using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// A tab that is shown takes the keyboard with it (folio-uli7, ADR 0885): text typed after New File, after choosing a file in Quick Open
/// or after closing a tab goes into the tab on screen, and none of it into the one that was active before.
/// <para>Real key presses, so opt-in like <see cref="RegionFocusTests"/>: runs only on the CI runner, never locally.</para>
/// </summary>
public class KeyboardFollowsTabTests
{
    private const string NeedsOptIn = "Takes the foreground and types: runs only with FOLIO_REAL_FOCUS_TESTS=1 (set by CI, never locally).";

    /// <summary>Cases that start in the editor of another file.</summary>
    private const int Cases = 3;

    private const ushort ScanCodeControl = 0x1D;
    private const ushort ScanCodeN = 0x31;
    private const ushort ScanCodeP = 0x19;
    private const ushort ScanCodeW = 0x11;

    /// <summary>
    /// A person who waits until the tab is open and then types, without a click into it. The first page of a run can take longer to
    /// start on the runner, so typing also waits until the keyboard is in an editor.
    /// </summary>
    private static readonly TimeSpan UntilOpen = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    /// <summary>xUnit SkipUnless condition.</summary>
    public static bool OptedIn => RegionFocusTests.OptedIn;

    [Fact(SkipUnless = nameof(OptedIn), Skip = NeedsOptIn)]
    public void Text_typed_in_a_tab_that_just_opened_goes_there_and_not_into_the_tab_before()
    {
        ForegroundWatcher.AllowForegroundForThisTest();
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "view": { "defaultMode": "split" } }""");
        string folder = Path.Combine(workspace.Root, "project");
        Directory.CreateDirectory(folder);
        for (int i = 1; i <= Cases; i++) File.WriteAllText(Path.Combine(folder, $"before{i}.md"), "Untouched text.\n");
        File.WriteAllText(Path.Combine(folder, "later.md"), "Existing text.\n");

        using FolioApp app = FolioApp.Launch(workspace.Args(folder), new Dictionary<string, string> { ["FOLIO_NO_ACTIVATE"] = "0" });
        Window window = app.WaitForWindow();
        AutomationElement tree = FolioApp.WaitForElement(FolioApp.WaitForRegion(window, "WorkspaceSidebar"), "WorkspaceTree");
        window.SetForeground();
        Assert.True(
            Retry.WhileFalse(() => RegionFocusTests.GetForegroundWindow() == window.Properties.NativeWindowHandle.Value, FolioApp.Timeout, Poll).Result,
            "The test could not give the Folio window the foreground.");

        // Every case is tried before the test fails, so one CI run shows which ones lose text and where it went.
        var problems = new List<string>();
        TimeSpan typedAfter = TimeSpan.Zero;

        // The first tab of the window: no editor has been shown yet, and its page has to start. Typed at once, all of it is kept.
        NewFile();
        Assert.True(Retry.WhileFalse(() => FolioApp.TryEditorHost(window) is not null, FolioApp.Timeout, Poll).Result, "The first tab did not appear.");
        Keyboard.Type("words in the first tab");
        Expect("New File, first tab", "words in the first tab");

        string before = StartInTheEditorOf(1);
        NewFile();
        TypeOnceOpen("words in a new tab");
        Expect("New File, later tab", "words in a new tab", before);

        // Closing a tab shows another one: the keyboard goes there.
        StartInTheEditorOf(2);
        NewFile();
        Thread.Sleep(UntilOpen);
        PressWithControl(ScanCodeW);
        TypeOnceOpen(" words after closing");
        Expect("Tab closed", "Untouched text. words after closing");

        before = StartInTheEditorOf(3);
        PressWithControl(ScanCodeP);
        AutomationElement? box = QuickOpenTests.FindQuickOpen(window, FolioApp.Timeout);
        if (box is null)
        {
            problems.Add($"Quick Open did not appear after Ctrl+P. The keyboard is in {RegionFocusTests.RegionOf(app) ?? "no region"}.");
            Assert.Fail(string.Join(Environment.NewLine + Environment.NewLine, problems));
        }

        AutomationElement query = FolioApp.WaitForElement(box, "QuickOpenQuery");
        Assert.True(
            Retry.WhileFalse(() => query.Properties.HasKeyboardFocus.ValueOrDefault, FolioApp.Timeout, Poll).Result,
            "The Quick Open box did not get the keyboard.");
        Keyboard.Type("later");
        FolioApp.WaitForElement(box, "QuickOpen_later.md");
        Assert.True(
            Retry.WhileFalse(() => box.FindFirstDescendant(cf => cf.ByAutomationId("QuickOpen_before3.md")) is null, FolioApp.Timeout, Poll).Result,
            "Quick Open still offers before3.md.");
        Keyboard.Type(VirtualKeyShort.ENTER);
        TypeOnceOpen("words in an opened file ");
        Expect("File opened from Quick Open", "words in an opened file Existing text.", before);

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine + Environment.NewLine, problems));

        AutomationElement WaitForTab(string name) =>
            Retry.WhileNull(() => FolioApp.Tabs(window).FirstOrDefault(t => t.Name == name), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException($"No tab {name}; tabs: {string.Join(", ", FolioApp.Tabs(window).Select(t => t.Name))}.");

        // The starting point of a case: a file of its own is active and its editor has the keyboard (a real click into the text).
        string StartInTheEditorOf(int number)
        {
            string name = $"before{number}.md";
            AutomationElement row = Retry.WhileNull(
                () => tree.FindAllChildren(cf => cf.ByControlType(ControlType.TreeItem)).FirstOrDefault(e => e.Name == name),
                FolioApp.Timeout,
                Poll).Result ?? throw new TimeoutException($"{name} did not appear in the tree.");
            row.Patterns.Invoke.Pattern.Invoke();
            WaitForTab(name);
            AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
            FolioApp.WaitForPageElementText(host, "folio-preview", "Untouched text.");
            System.Drawing.Rectangle area = host.BoundingRectangle;
            Mouse.Click(new System.Drawing.Point(area.Left + (area.Width / 4), area.Top + (area.Height / 2)));
            RegionFocusTests.WaitForRegion(app, "Editor");
            return name;
        }

        void TypeOnceOpen(string text)
        {
            var waited = System.Diagnostics.Stopwatch.StartNew();
            Thread.Sleep(UntilOpen);
            RegionFocusTests.WaitForRegion(app, "Editor");
            typedAfter = waited.Elapsed;
            Keyboard.Type(text);
        }

        void Expect(string what, string text, string? untouched = null)
        {
            string active = string.Empty;
            if (!Retry.WhileFalse(() => (active = ActiveTab()) != (untouched ?? string.Empty), TimeSpan.FromSeconds(10), Poll).Result)
            {
                problems.Add($"{what}: no new tab opened, so this says nothing about the text.");
                return;
            }

            // A new file has no rendered view: there the caret, which stands behind the last character, says how much arrived.
            bool isNew = active.StartsWith("Untitled", StringComparison.Ordinal);
            string expected = isNew ? $"Ln 1, Col {text.Length + 1}" : text;
            string shown = string.Empty;
            bool whole = Retry.WhileFalse(() => (shown = isNew ? Caret() : Preview()) == expected, TimeSpan.FromSeconds(10), Poll).Result;
            string keyboard = RegionFocusTests.RegionOf(app) ?? "no region";
            if (!whole) problems.Add($"{what}: the new tab {active} shows '{shown}' instead of '{expected}', typed after {typedAfter.TotalSeconds:0.0} s. The keyboard is in {keyboard}.");
            if (untouched is null || !FolioApp.HasVisibleChild(WaitForTab(untouched), "DirtyMarker")) return;
            WaitForTab(untouched).Patterns.SelectionItem.Pattern.Select();
            Retry.WhileFalse(() => (shown = Preview()).StartsWith("Untouched text.", StringComparison.Ordinal), TimeSpan.FromSeconds(10), Poll);
            problems.Add($"{what}: typed text landed in {untouched}, the tab that was active before. It now shows '{shown}'.");
        }

        string ActiveTab() =>
            FolioApp.Tabs(window).FirstOrDefault(t => t.Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault)?.Name ?? string.Empty;

        string Caret() =>
            FolioApp.TryRegion(window, "StatusBar")?.FindFirstChild(cf => cf.ByAutomationId("StatusPosition"))?.Name ?? "(no caret position)";

        // The rendered text of the active tab.
        string Preview()
        {
            try
            {
                return FolioApp.TryEditorHost(window) is { } host && FolioApp.FindInPage(host, "folio-preview") is { } preview
                    ? string.Join(" ", preview.FindAllDescendants(cf => cf.ByControlType(ControlType.Text)).Select(e => e.Name).Where(n => n.Length > 0))
                    : "(no preview)";
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or TimeoutException or FlaUI.Core.Exceptions.PropertyNotSupportedException)
            {
                return "(the page is changing)"; // looked at while it is redrawn: the caller looks again
            }
        }
    }

    private static void NewFile() => PressWithControl(ScanCodeN);

    /// <summary>
    /// Ctrl and a key as the keyboard sends them, by scan code. The editor page tells shortcuts by the physical key
    /// (<c>KeyboardEvent.code</c>), which a key press without a scan code does not have.
    /// </summary>
    private static void PressWithControl(ushort scanCode)
    {
        Keyboard.PressScanCode(ScanCodeControl, false);
        Keyboard.PressScanCode(scanCode, false);
        Keyboard.ReleaseScanCode(scanCode, false);
        Keyboard.ReleaseScanCode(ScanCodeControl, false);
    }
}
