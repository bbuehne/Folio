using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Text typed straight after New File, or after choosing a file in Quick Open, while its editor is still opening (folio-uli7):
/// all of it must arrive in the new tab, in order, and none of it in the tab that was active before.
/// <para>Real key presses, so opt-in like <see cref="RegionFocusTests"/>: runs only on the CI runner, never locally.</para>
/// </summary>
public class EarlyTypingTests
{
    private const string NeedsOptIn = "Takes the foreground and types: runs only with FOLIO_REAL_FOCUS_TESTS=1 (set by CI, never locally).";

    /// <summary>Cases that start in the editor of another file.</summary>
    private const int Cases = 4;

    private const ushort ScanCodeControl = 0x1D;
    private const ushort ScanCodeN = 0x31;
    private const ushort ScanCodeP = 0x19;

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    /// <summary>xUnit SkipUnless condition.</summary>
    public static bool OptedIn => RegionFocusTests.OptedIn;

    [Fact(SkipUnless = nameof(OptedIn), Skip = NeedsOptIn)]
    public void Text_typed_while_a_new_tab_opens_arrives_whole_and_only_there()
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

        // The first tab of the window: no editor has been shown yet.
        NewFile();
        TypeSlowly("first tab words typed at a normal pace");
        Expect("New File, first tab", "first tab words typed at a normal pace");

        string before = StartInTheEditorOf(1);
        NewFile();
        Keyboard.Type("all of these words at once");
        Expect("New File, later tab, typed at once", "all of these words at once", before);

        before = StartInTheEditorOf(2);
        NewFile();
        TypeSlowly("later tab words typed at a normal pace");
        Expect("New File, later tab, normal pace", "later tab words typed at a normal pace", before);

        before = StartInTheEditorOf(3);
        NewFile();
        Thread.Sleep(3000); // a person who waits until the tab is open, without a click into it
        Keyboard.Type("words after a pause");
        Expect("New File, later tab, after a pause", "words after a pause", before);

        before = StartInTheEditorOf(4);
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
            Retry.WhileFalse(() => box.FindFirstDescendant(cf => cf.ByAutomationId("QuickOpen_before4.md")) is null, FolioApp.Timeout, Poll).Result,
            "Quick Open still offers before4.md.");
        Keyboard.Type(VirtualKeyShort.ENTER);
        TypeSlowly("opened file words typed at a normal pace ");
        Expect("File opened from Quick Open", "opened file words typed at a normal pace Existing text.", before);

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
            if (!whole) problems.Add($"{what}: the new tab {active} shows '{shown}' instead of '{expected}'. The keyboard is in {keyboard}.");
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

    /// <summary>About 25 keys a second, so the keys are spread over the whole time a tab needs to open.</summary>
    private static void TypeSlowly(string text)
    {
        foreach (char c in text)
        {
            Keyboard.Type(c);
            Thread.Sleep(40);
        }
    }
}
