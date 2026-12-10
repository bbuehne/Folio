using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// A task checkbox in the rendered preview of the real Folio.exe (folio-7aq.12, ADR 0280-0283), toggled through UI
/// Automation's Toggle pattern (no real mouse or keys, ADR 0072; the app runs in no-activate mode, ADR 0114): the page
/// writes the toggle into its Monaco buffer, the host learns it through <c>doc.changed</c> so the tab turns unsaved, the
/// file is untouched until Save, and Save writes exactly the one character, CRLF kept, after CJK and emoji text.
/// </summary>
public class TaskListTests
{
    private const string Before = "# Tasks 日本語 😀\r\n\r\n- [ ] first 👍🏽 item\r\n- [x] second item\r\n\r\nAfter the list.\r\n";

    [Fact]
    public async Task Toggling_a_task_checkbox_in_the_preview_marks_the_tab_unsaved_and_Save_changes_only_that_character()
    {
        var ct = TestContext.Current.CancellationToken;
        using var workspace = new TestWorkspace();
        string file = Path.Combine(workspace.Root, "tasks.md");
        await File.WriteAllBytesAsync(file, Encoding.UTF8.GetBytes(Before), ct);

        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        AutomationElement tab = FolioApp.WaitForTabs(window, "tasks.md")[0];
        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        CheckBox first = FolioApp.WaitForPageControl(host, "folio-preview", ControlType.CheckBox).AsCheckBox();
        Assert.Equal(FlaUI.Core.Definitions.ToggleState.Off, first.ToggleState);
        Assert.True(first.IsEnabled, "a task checkbox of a writable document must be enabled");

        // The checkbox is in the page, so its render has started; wait until the status bar no longer reports rendering work
        // (folio-7aq.16) before the UIA default action. Chromium sometimes drops an accessibility default action aimed at a
        // checkbox that was only just inserted (folio-6e8: no click event reached the page in the failing runs).
        Assert.True(
            Retry.WhileFalse(
                () => FolioApp.TryRegion(window, "StatusBar")?.FindAllChildren(cf => cf.ByAutomationId("StatusRender")).All(e => e.IsOffscreen) ?? false,
                FolioApp.Timeout,
                TimeSpan.FromMilliseconds(100)).Result,
            "the preview must finish rendering");
        first.Toggle();

        bool dirty = Retry.WhileFalse(() => FolioApp.HasVisibleChild(tab, "DirtyMarker"), FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result;
        if (!dirty)
        {
            Assert.Fail("the toggle must reach the tab as an edit and mark it unsaved. " + Diagnose(window, host, tab, first, workspace)); // folio-6e8
        }
        Assert.Equal(Before, Encoding.UTF8.GetString(await File.ReadAllBytesAsync(file, ct))); // nothing is written until Save

        FolioApp.InvokeMenu(window, "Menu_File", "file.save");

        string expected = Before.Replace("- [ ] first", "- [x] first", StringComparison.Ordinal);
        Assert.True(
            Retry.WhileFalse(() => Encoding.UTF8.GetString(File.ReadAllBytes(file)) == expected, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
            "Save must write the file with only the marker character changed, every CRLF kept");
    }

    /// <summary>What the page and the tab show when the toggle did not arrive, so an intermittent failure says where it stopped (folio-6e8).</summary>
    private static string Diagnose(Window window, AutomationElement host, AutomationElement tab, CheckBox clicked, TestWorkspace workspace)
    {
        string Safe(Func<string> read)
        {
            try
            {
                return read();
            }
            catch (Exception ex)
            {
                return $"({ex.GetType().Name}: {ex.Message})";
            }
        }

        string clickedState = Safe(() => $"{clicked.ToggleState}, available={clicked.IsAvailable}");
        string refound = Safe(() => FolioApp.WaitForPageControl(host, "folio-preview", ControlType.CheckBox).AsCheckBox().ToggleState.ToString());
        string markers = Safe(() => string.Join(",", new[] { "DirtyMarker", "ChangedOnDiskMarker", "ExternallyChangedMarker" }.Where(m => FolioApp.HasVisibleChild(tab, m))));
        string mode = Safe(() => FolioApp.TryRegion(window, "StatusBar")?.FindAllChildren(cf => cf.ByAutomationId("StatusViewMode")).FirstOrDefault()?.Name ?? "(none)");
        // The page logs every task click that did not become an edit, with the reason (preview.ts reportTaskClick); no such
        // line means the click never reached the page.
        string pageLog = Safe(() =>
        {
            string logs = Path.Combine(workspace.DataDir, "local", "Logs");
            var lines = new List<string>();
            foreach (string path in Directory.Exists(logs) ? Directory.GetFiles(logs, "*.log") : [])
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                lines.AddRange(reader.ReadToEnd().Split('\n').Where(l => l.Contains("checkbox click", StringComparison.OrdinalIgnoreCase) || l.Contains("[ERR]", StringComparison.Ordinal)).Select(l => l.TrimEnd()));
            }

            return lines.Count == 0 ? "(no task click or error in the Folio log)" : string.Join(" | ", lines);
        });
        return $"Clicked checkbox now: {clickedState}; first checkbox found again: {refound}; tab markers: [{markers}]; {mode}; Folio log: {pageLog}.";
    }
}
