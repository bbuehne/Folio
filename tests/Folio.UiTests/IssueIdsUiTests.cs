using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Issue ids in the real Folio.exe (folio-7f1.1, ADR 0880): nothing until the person chooses the issue file in Settings, then the page
/// knows the ids of the repository's list, follows the list when another program writes it, and forgets them when switched off.
/// Neither the document nor the list is written. Driven through UI Automation patterns only (ADR 0072) in no-activate mode (ADR 0114).
/// <para>Written for CI; not run on the development machine when it was written (machine-load rule).</para>
/// </summary>
public class IssueIdsUiTests
{
    private const string Text = "The work is in demo-a1.\n";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_page_explains_ids_from_the_repositorys_list_while_the_setting_is_on()
    {
        using var workspace = new TestWorkspace();
        string repository = Path.Combine(workspace.Root, "repository");
        Directory.CreateDirectory(Path.Combine(repository, ".git"));
        string beads = Directory.CreateDirectory(Path.Combine(repository, ".beads")).FullName;
        string list = Path.Combine(beads, "issues.jsonl");
        await File.WriteAllTextAsync(list, """{"id":"demo-a1","title":"Build it","status":"open"}""" + "\n", Ct);
        string file = Path.Combine(repository, "notes.md");
        await File.WriteAllTextAsync(file, Text, Ct);

        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "notes.md");
        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");
        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        FolioApp.WaitForPageElementText(host, "folio-preview", "The work is in demo-a1.");

        Window settings = SettingsWindowTests.OpenSettings(app, window);
        SettingsWindowTests.ShowPage(settings, "files", "Files");
        AutomationElement off = FolioApp.WaitForElement(settings, "Setting_IssueIdSource_Off");
        Assert.True(off.Patterns.SelectionItem.Pattern.IsSelected.Value);
        FolioApp.Find(settings, "Setting_IssueIdSource_RepositoryFile").Patterns.SelectionItem.Pattern.Select();
        FolioApp.WaitForPageControl(host, "folio-preview", ControlType.List, "Issues in this document");

        // An agent closes the issue and mentions it again: the page follows both files.
        const string rewritten = Text + "\nIt is done, see demo-b2.\n";
        await File.WriteAllTextAsync(list, """{"id":"demo-b2","title":"Check it","status":"closed"}""" + "\n", Ct);
        await File.WriteAllTextAsync(file, rewritten, Ct);
        FolioApp.WaitForPageElementText(host, "folio-preview", "It is done, see demo-b2.");
        FolioApp.WaitForPageControl(host, "folio-preview", ControlType.List, "Issues in this document");

        string listed = await File.ReadAllTextAsync(list, Ct);
        off.Patterns.SelectionItem.Pattern.Select();
        Assert.True(
            Retry.WhileTrue(() => FolioApp.HasPageControl(host, "folio-preview", ControlType.List, "Issues in this document"), FolioApp.Timeout, TimeSpan.FromMilliseconds(250)).Success,
            "the marks must go when the setting is switched off");
        Assert.Equal(rewritten, await File.ReadAllTextAsync(file, Ct));
        Assert.Equal(listed, await File.ReadAllTextAsync(list, Ct));
        Assert.False(ForegroundWatcher.FolioIsForeground(), "a Folio window is the foreground window");
    }
}
