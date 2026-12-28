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
        File.WriteAllText(Path.Combine(folder, "before.md"), "Untouched text.\n");
        File.WriteAllText(Path.Combine(folder, "later.md"), "Existing text.\n");

        using FolioApp app = FolioApp.Launch(workspace.Args(folder), new Dictionary<string, string> { ["FOLIO_NO_ACTIVATE"] = "0" });
        Window window = app.WaitForWindow();
        AutomationElement tree = FolioApp.WaitForElement(FolioApp.WaitForRegion(window, "WorkspaceSidebar"), "WorkspaceTree");
        AutomationElement row = Retry.WhileNull(
            () => tree.FindAllChildren(cf => cf.ByControlType(ControlType.TreeItem)).FirstOrDefault(e => e.Name == "before.md"),
            FolioApp.Timeout,
            Poll).Result ?? throw new TimeoutException("before.md did not appear in the tree.");
        window.SetForeground();
        Assert.True(
            Retry.WhileFalse(() => RegionFocusTests.GetForegroundWindow() == window.Properties.NativeWindowHandle.Value, FolioApp.Timeout, Poll).Result,
            "The test could not give the Folio window the foreground.");

        // Every case is tried before the test fails, so one CI run shows which ones lose text.
        var problems = new List<string>();

        // The first tab of the window: no editor has been shown yet.
        NewFile();
        TypeSlowly("first tab words typed at a normal pace");
        Expect("New File, first tab", "first tab words typed at a normal pace");

        row.Patterns.Invoke.Pattern.Invoke();
        WaitForTab("before.md");
        FolioApp.WaitForPageElementText(Host(), "folio-preview", "Untouched text.");

        GoToEditorOfBefore();
        NewFile();
        Keyboard.Type("all of these words at once");
        Expect("New File, later tab, typed at once", "all of these words at once");
        ExpectBeforeUntouched("New File, later tab, typed at once");

        GoToEditorOfBefore();
        NewFile();
        TypeSlowly("later tab words typed at a normal pace");
        Expect("New File, later tab, normal pace", "later tab words typed at a normal pace");
        ExpectBeforeUntouched("New File, later tab, normal pace");

        GoToEditorOfBefore();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_P);
        AutomationElement box = Retry.WhileNull(() => FolioApp.TryDialog(window, "QuickOpen"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("Quick Open did not appear.");
        AutomationElement query = FolioApp.WaitForElement(box, "QuickOpenQuery");
        Assert.True(
            Retry.WhileFalse(() => query.Properties.HasKeyboardFocus.ValueOrDefault, FolioApp.Timeout, Poll).Result,
            "The Quick Open box did not get the keyboard.");
        Keyboard.Type("later");
        FolioApp.WaitForElement(box, "QuickOpen_later.md");
        Assert.True(
            Retry.WhileFalse(() => box.FindFirstDescendant(cf => cf.ByAutomationId("QuickOpen_before.md")) is null, FolioApp.Timeout, Poll).Result,
            "Quick Open still offers before.md.");
        Keyboard.Type(VirtualKeyShort.ENTER);
        TypeSlowly("opened file words typed at a normal pace ");
        Expect("File opened from Quick Open", "opened file words typed at a normal pace Existing text.");
        ExpectBeforeUntouched("File opened from Quick Open");

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine + Environment.NewLine, problems));

        AutomationElement Host() => FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");

        AutomationElement WaitForTab(string name) =>
            Retry.WhileNull(() => FolioApp.Tabs(window).FirstOrDefault(t => t.Name == name), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException($"No tab {name}; tabs: {string.Join(", ", FolioApp.Tabs(window).Select(t => t.Name))}.");

        // The starting point of a case: before.md is active and its editor has the keyboard (a real click into the text).
        void GoToEditorOfBefore()
        {
            WaitForTab("before.md").Patterns.SelectionItem.Pattern.Select();
            FolioApp.WaitForPageElementText(Host(), "folio-preview", "Untouched text.");
            System.Drawing.Rectangle area = Host().BoundingRectangle;
            Mouse.Click(new System.Drawing.Point(area.Left + (area.Width / 4), area.Top + (area.Height / 2)));
            RegionFocusTests.WaitForRegion(app, "Editor");
        }

        void Expect(string what, string text)
        {
            try
            {
                FolioApp.WaitForPageElementText(Host(), "folio-preview", text);
            }
            catch (Exception e) when (e is TimeoutException or InvalidOperationException)
            {
                problems.Add($"{what}: the text did not arrive whole. Keyboard now in {RegionFocusTests.RegionOf(app) ?? "no region"}. {e.Message}");
            }
        }

        void ExpectBeforeUntouched(string what)
        {
            if (FolioApp.HasVisibleChild(WaitForTab("before.md"), "DirtyMarker"))
            {
                problems.Add($"{what}: typed text landed in before.md, the tab that was active before.");
            }
        }
    }

    private static void NewFile() => Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_N);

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
