using System.Text;
using FlaUI.Core.AutomationElements;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The lasting change marks in the real Folio.exe (folio-d64.2.2, ADR 0834): another process rewrites two paragraphs of an open
/// Markdown file, the status bar says "2 changes", View, Next change moves the caret to each marked place in turn (the raw view
/// reports the caret to the status bar, which is what the test reads), and View, Clear change marks takes the item away.
/// Folio is driven through UI Automation patterns only (ADR 0072) in no-activate mode (ADR 0114); no keys are sent, so the
/// F8 key itself is covered by the page's Playwright tests, and this test covers the host's route to the same navigation.
/// </summary>
public class ChangeMarksTests
{
    private const string Original = "# Title\n\nPara one.\n\nPara two.\n\nPara three.\n\nPara four.\n";
    private const string Changed = "# Title\n\nPara one rewritten.\n\nPara two.\n\nPara three.\n\nPara four rewritten.\n";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_outside_write_shows_the_count_and_View_Next_change_and_Clear_change_marks_work()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "view": { "defaultMode": "raw" } }""");
        string file = Path.Combine(workspace.Root, "notes.md");
        await File.WriteAllTextAsync(file, Original, new UTF8Encoding(false), Ct);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "notes.md");
        FolioApp.WaitForStatus(window, "StatusPosition", e => e.Name == "Ln 1, Col 1");
        Assert.False(StatusVisible(window), "no marks before any outside write");

        await File.WriteAllTextAsync(file, Changed, new UTF8Encoding(false), Ct);

        FolioApp.WaitForStatus(window, "StatusChangeMarks", e => e.Name == "Changes from outside Folio: 2");

        FolioApp.InvokeMenu(window, "Menu_Changes", "view.nextChange");
        FolioApp.WaitForStatus(window, "StatusPosition", e => e.Name == "Ln 3, Col 1");
        FolioApp.InvokeMenu(window, "Menu_Changes", "view.nextChange");
        FolioApp.WaitForStatus(window, "StatusPosition", e => e.Name == "Ln 9, Col 1");
        FolioApp.InvokeMenu(window, "Menu_Changes", "view.previousChange");
        FolioApp.WaitForStatus(window, "StatusPosition", e => e.Name == "Ln 3, Col 1");

        FolioApp.InvokeMenu(window, "Menu_Changes", "view.clearChangeMarks");
        FlaUI.Core.Tools.Retry.WhileTrue(() => StatusVisible(window), FolioApp.Timeout, TimeSpan.FromMilliseconds(100));
        Assert.False(StatusVisible(window), "Clear change marks takes the count away");
        Assert.Equal(Changed, await File.ReadAllTextAsync(file, Ct)); // Folio never rewrote the file
    }

    private static bool StatusVisible(Window window) =>
        FolioApp.TryRegion(window, "StatusBar") is { } bar && FolioApp.HasVisibleChild(bar, "StatusChangeMarks");
}
