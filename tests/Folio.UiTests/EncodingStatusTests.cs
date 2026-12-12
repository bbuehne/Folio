using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The encoding and line-ending status items are buttons that open Change Encoding / Change Line Endings
/// (folio-7aq.16, ADR 0220-0222). One launch, no-activate mode, a temp data dir and a copy of a fixture.
/// </summary>
public class EncodingStatusTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Clicking_the_line_ending_status_item_converts_to_LF_marks_the_tab_unsaved_and_Save_writes_the_exact_bytes()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("encoding", "utf8-bom-crlf.md");
        byte[] original = await File.ReadAllBytesAsync(file, Ct);

        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "utf8-bom-crlf.md");
        AutomationElement item = FolioApp.WaitForStatus(window, "StatusLineEnding", e => e.Name == "Line endings: CRLF");
        FolioApp.WaitForStatus(window, "StatusWordCount");

        item.AsButton().Invoke();
        Window picker = WaitForDialog(app, window);
        FolioApp.Find(picker, "Choice_lf").AsButton().Invoke();

        FolioApp.WaitForStatus(window, "StatusLineEnding", e => e.Name == "Line endings: LF");
        Assert.True(
            Retry.WhileFalse(() => FolioApp.HasVisibleChild(FolioApp.WaitForTabs(window, "utf8-bom-crlf.md")[0], "DirtyMarker"), FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
            "the tab must show the unsaved marker after a line-ending change");
        Assert.Equal(original, await File.ReadAllBytesAsync(file, Ct)); // nothing is written until Save

        FolioApp.InvokeMenu(window, "Menu_File", "file.save");

        string body = Encoding.UTF8.GetString(original, 3, original.Length - 3).Replace("\r\n", "\n", StringComparison.Ordinal);
        byte[] expected = [.. original.Take(3), .. Encoding.UTF8.GetBytes(body)];
        Assert.True(
            Retry.WhileFalse(() => PolledFile.TryReadAllBytes(file)?.SequenceEqual(expected) == true, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
            "Save must write LF endings with the BOM kept");
        FolioApp.WaitForStatus(window, "StatusEncoding", e => e.Name == "Encoding: UTF-8 with BOM");
    }

    private static Window WaitForDialog(FolioApp app, Window owner) =>
        Retry.WhileNull(
            () => owner.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog")
                  ?? app.Application.GetAllTopLevelWindows(app.Automation).FirstOrDefault(w => w.AutomationId == "ShellDialog"),
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(200)).Result
        ?? throw new TimeoutException("The picker dialog did not appear.");
}
