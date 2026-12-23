using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Folio.Core.Comments;
using Folio.Core.Paths;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The Comments panel in the real Folio.exe (folio-d64.6.3, ADR 0869): the person selects text, Edit, Add Comment opens the panel with
/// the passage, the comment is saved and listed with its line; a reply that another process stores (this test, through Core's store as
/// <c>folio mcp</c> does) appears; Resolve moves the comment to the resolved part and the store says so. The file itself is never written.
/// Driven through UI Automation patterns only (ADR 0072) in no-activate mode (ADR 0114); waits poll a condition, no fixed sleeps.
/// <para>Written for CI; not run on the development machine when it was written (machine-load rule).</para>
/// </summary>
public class CommentsPanelUiTests
{
    private const string Text = "The first line of the notes.\n";
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_comment_is_added_answered_from_outside_and_resolved_without_writing_the_file()
    {
        using var workspace = new TestWorkspace();
        string file = Path.Combine(workspace.Root, "notes.md");
        await File.WriteAllTextAsync(file, Text, Ct);
        CommentStore store = CommentStore.For(AppPaths.FromEnvironment(workspace.DataDir));

        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "notes.md");
        FolioApp.InvokeMenu(window, "Menu_View", "view.raw"); // Monaco is the pane the Edit menu acts on
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Raw");
        FolioApp.WaitForStatus(window, "StatusPosition", e => e.Name == "Ln 1, Col 1");
        InvokeWhenEnabled(window, "edit.selectAll");
        FolioApp.WaitForStatus(window, "StatusPosition", e => e.Name != "Ln 1, Col 1"); // the page has the selection

        InvokeWhenEnabled(window, "edit.addComment");
        AutomationElement panel = FolioApp.WaitForRegion(window, "CommentsPanel");
        Assert.Equal("Comments", panel.Name);
        AutomationElement draft = FolioApp.WaitForElement(panel, "CommentDraft");
        Assert.StartsWith("The first line of the notes.", FolioApp.Find(draft, "CommentDraftQuote").Name, StringComparison.Ordinal);
        FolioApp.Find(draft, "CommentDraftBox").Patterns.Value.Pattern.SetValue("Say more here");
        Invoke(draft, "CommentDraftSave");

        AutomationElement row = WaitForRow(panel, name => name.StartsWith("Comment, Line 1, ", StringComparison.Ordinal) && name.EndsWith(": Say more here", StringComparison.Ordinal));
        Assert.Equal("Say more here", FolioApp.Find(row, "CommentText").Patterns.Value.Pattern.Value.Value);
        ReviewComment stored = Assert.Single((await store.ListAsync(file, Ct)).Comments);

        // Another process answers; the panel follows the store.
        CommentChangeResult reply = await store.ReplyAsync(file, stored.Id, "Added two sentences", CommentAuthor.Agent("ui-test"), cancellationToken: Ct);
        Assert.True(reply.Succeeded, reply.Reason);
        row = WaitForRow(panel, name => name.Contains(", 1 reply: ", StringComparison.Ordinal));
        Assert.StartsWith("Reply from Agent (ui-test), ", FolioApp.WaitForElement(row, "CommentReply").Name, StringComparison.Ordinal);

        Invoke(row, "CommentResolve");
        AutomationElement resolved = FolioApp.WaitForElement(panel, "CommentsResolved");
        resolved.Patterns.ExpandCollapse.Pattern.Expand();
        Assert.True(
            Retry.WhileFalse(() => resolved.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value == ExpandCollapseState.Expanded, FolioApp.Timeout, Poll).Success,
            "the resolved part must open");
        WaitForRow(panel, name => name.StartsWith("Resolved comment, ", StringComparison.Ordinal));
        Assert.False(Assert.Single((await store.ListAsync(file, Ct)).Comments).IsOpen);

        Assert.False(ForegroundWatcher.FolioIsForeground(), "a Folio window is the foreground window");
        Assert.Equal(Text, await File.ReadAllTextAsync(file, Ct));
    }

    private static void Invoke(AutomationElement parent, string id)
    {
        AutomationElement button = FolioApp.Find(parent, id);
        Assert.True(Retry.WhileFalse(() => button.IsEnabled, FolioApp.Timeout, Poll).Success, $"{id} must be enabled");
        button.AsButton().Invoke();
    }

    private static AutomationElement WaitForRow(AutomationElement panel, Func<string, bool> name)
    {
        string[] seen = [];
        AutomationElement? found = Retry.WhileNull(
            () =>
            {
                AutomationElement[] rows = panel.FindAllDescendants(cf => cf.ByAutomationId("CommentRow"));
                seen = [.. rows.Select(r => r.Name)];
                return rows.FirstOrDefault(r => name(r.Name));
            },
            FolioApp.Timeout,
            Poll,
            ignoreException: true).Result;
        return found ?? throw new TimeoutException($"The expected comment is not listed, only [{string.Join("; ", seen)}].");
    }

    /// <summary>Opens Edit and invokes <paramref name="id"/> once it is enabled (the page reports what it can do).</summary>
    private static void InvokeWhenEnabled(Window window, string id)
    {
        MenuItem edit = FolioApp.TopMenu(window, "Menu_Edit");
        edit.Expand();
        AutomationElement item = Retry.WhileNull(() => edit.FindFirstDescendant(cf => cf.ByAutomationId(id)), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException($"Edit > {id} did not appear.");
        if (!Retry.WhileFalse(() => item.IsEnabled, FolioApp.Timeout, Poll).Success)
        {
            throw new TimeoutException($"Edit > {id} did not become enabled.");
        }

        item.AsMenuItem().Invoke();
    }
}
