using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// "Format Markdown Table" from the command palette in the real Folio.exe (folio-7aq.15, ADR 0243): the host sends
/// <c>editor.action</c>, the Monaco page reformats the table at the caret as an ordinary user edit, the tab becomes
/// unsaved, and Save writes the formatted table with the document's line endings. Everything goes through UI
/// Automation patterns, no real keys or mouse, and the app runs in no-activate mode (ADR 0072, 0114). Ctrl+B/I/K
/// and the paste helpers are covered in real Monaco by Playwright (markdownHelpers.spec.ts) because the page's
/// keyboard input cannot be sent without taking the keyboard from the person at the machine.
/// </summary>
public class MarkdownHelpersTests
{
    private const string Before = "# Prices\r\n\r\n| Name | Qty |\r\n|-|-:|\r\n| apple | 3 |\r\n| fig | 12 |\r\n\r\nAfter the table.\r\n";
    private const string After = "# Prices\r\n\r\n| Name  | Qty |\r\n| ----- | --: |\r\n| apple |   3 |\r\n| fig   |  12 |\r\n\r\nAfter the table.\r\n";

    [Fact]
    public async Task Format_Markdown_Table_in_the_palette_formats_the_table_at_the_caret_marks_the_tab_unsaved_and_Save_writes_it()
    {
        var ct = TestContext.Current.CancellationToken;
        using var workspace = new TestWorkspace();
        string file = Path.Combine(workspace.Root, "prices.md");
        await File.WriteAllBytesAsync(file, Encoding.UTF8.GetBytes(Before), ct);

        using FolioApp app = FolioApp.Launch(workspace.Args("--line", "5", file));
        Window main = app.WaitForWindow();
        FolioApp.WaitForTabs(main, "prices.md");
        // The page has shown the document and put the caret on line 5 (inside the table).
        FolioApp.WaitForStatus(main, "StatusPosition", e => e.Name == "Ln 5, Col 1");

        FolioApp.InvokeMenu(main, "Menu_View", "app.commandPalette");
        AutomationElement palette = Retry.WhileNull(
            () => main.ModalWindows.FirstOrDefault(w => w.AutomationId == "CommandPalette")
                ?? main.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Window)).FirstOrDefault(w => w.AutomationId == "CommandPalette"),
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(100)).Result ?? throw new TimeoutException("The command palette did not appear.");
        FolioApp.Find(palette, "PaletteQuery").Patterns.Value.Pattern.SetValue("Format Markdown Table");
        AutomationElement row = FolioApp.WaitForElement(palette, "Palette_markdown.formatTable");
        Assert.True(row.IsEnabled, "the command must be available for a writable Markdown tab");
        FolioApp.Find(palette, "PaletteRun").AsButton().Invoke();

        Assert.True(
            Retry.WhileFalse(() => FolioApp.HasVisibleChild(FolioApp.WaitForTabs(main, "prices.md")[0], "DirtyMarker"), FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
            "the page's formatting edit must reach the tab and mark it unsaved");
        Assert.Equal(Before, Encoding.UTF8.GetString(await File.ReadAllBytesAsync(file, ct))); // nothing is written until Save

        FolioApp.InvokeMenu(main, "Menu_File", "file.save");

        Assert.True(
            Retry.WhileFalse(() => Encoding.UTF8.GetString(File.ReadAllBytes(file)) == After, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
            "Save must write the formatted table, CRLF kept, the rest of the file untouched");
    }
}
