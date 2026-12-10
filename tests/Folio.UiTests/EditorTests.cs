using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The tab editor in the real Folio.exe (folio-72m.22, ADR 0130): WebView2 + Monaco hosted in the tab, the bridge
/// connected to the document, view state reaching the status bar. No keystrokes are sent (ADR 0072) and the app runs
/// in no-activate mode (ADR 0114). Editing, the pre-save flush check and renderer-crash recovery are covered against
/// real WebView2 in Folio.App.Wpf.Tests (TabEditorTests), where page input can be synthesized without OS input.
/// </summary>
public class EditorTests
{
    [Fact]
    public void A_file_opened_at_a_line_renders_in_the_editor_and_the_caret_reaches_the_status_bar()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("encoding", "utf8-bom-crlf.md");
        byte[] before = File.ReadAllBytes(file);
        using FolioApp app = FolioApp.Launch(workspace.Args("--line", "3", file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "utf8-bom-crlf.md");

        // doc.open, then view.reveal to line 3 moves Monaco's caret; the page reports it with view.state, the host
        // stores it in the tab's view state, and the status bar shows it. That path needs the page to be loaded,
        // connected over the bridge and showing this document.
        AutomationElement position = FolioApp.WaitForStatus(window, "StatusPosition", e => e.Name == "Ln 3, Col 1");
        Assert.Equal("Ln 3, Col 1", position.Name);

        // The placeholder is gone and the WebView2 control sits in the editor area.
        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        Assert.Null(FolioApp.Tabs(window)[0].FindFirstChild(cf => cf.ByAutomationId("EditorHostPlaceholder")));
        Assert.Null(host.FindFirstChild(cf => cf.ByAutomationId("EditorHostPlaceholder")));
        Assert.True(
            Retry.WhileFalse(() => FolioApp.HasChromeHost(host), FolioApp.Timeout).Result,
            "No WebView2 (Chrome_*) window under the editor host.");

        // Opening and showing a file never writes it.
        Assert.Equal(before, File.ReadAllBytes(file));
    }
}
