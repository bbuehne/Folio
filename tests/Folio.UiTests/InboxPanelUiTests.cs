using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Folio.Core.Ipc;
using Folio.Core.Paths;
using Folio.Core.SessionBridge;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The Inbox panel in the real Folio.exe (folio-ltg.9, folio-ltg.3, ADR 0844). This test plays a Claude session over the real
/// instance pipe with Core's <see cref="InboxClient"/> (what <c>folio bridge</c> uses): with Claude sessions switched on, a
/// high-priority question shows the status-bar badge; View, Inbox shows it with its options; the person chooses one, types, Send;
/// the session receives exactly that answer; its delivery is shown; the answer is kept in the history; bye marks the session ended.
/// With the switch off (the default) the hello is refused with <c>connectorOff</c>. Driven through UI Automation patterns only
/// (ADR 0072) in no-activate mode (ADR 0114); no Folio window may take the foreground.
/// <para>Written for CI; not run on the development machine when it was written (machine-load rule).</para>
/// </summary>
public class InboxPanelUiTests
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string PipeName(TestWorkspace workspace) => InstanceIdentity.ForCurrentProcess(AppPaths.FromEnvironment(workspace.DataDir)).PipeName;

    [Fact]
    public async Task A_session_question_is_shown_answered_and_kept_without_taking_the_foreground()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "connections": { "claudeSessions": true } }""");
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();

        var hello = new SessionHello("ui-1", "UI test session", @"C:\src\ui-test", "folio-ui-tests/1");
        await using InboxClient session = await InboxClient.ConnectAsync(PipeName(workspace), hello, FolioApp.Timeout, FolioApp.Timeout, Ct);
        await session.SendAsync(
            new SessionItemAdd("ui-1", "q1", InboxItemKind.Question, "Which port?", "The dev server needs a port.", ["80", "8080"], "8080", "80 is taken",
                InboxPriority.High, false),
            Ct);

        // The quiet badge in the status bar (owner answer q4), before the panel is open.
        FolioApp.WaitForElement(window, "StatusInbox", e => e.Name == "1 item waits for you in the Inbox");

        FolioApp.InvokeMenu(window, "Menu_View", "view.inbox");
        AutomationElement panel = FolioApp.WaitForRegion(window, "InboxPanel");
        Assert.Equal("Inbox", panel.Name);
        AutomationElement item = FolioApp.WaitForElement(panel, "InboxItem", e => e.Name == "Which port?");
        Assert.Equal("The dev server needs a port.", FolioApp.Find(item, "InboxItemBody").Patterns.Value.Pattern.Value.Value);
        Assert.Equal("The session recommends: 8080", FolioApp.Find(item, "InboxItemRecommend").Patterns.Value.Pattern.Value.Value);

        AutomationElement option = item.FindAllDescendants(cf => cf.ByAutomationId("InboxOption")).Single(o => o.Name == "8080");
        option.Patterns.Toggle.Pattern.Toggle();
        FolioApp.Find(item, "InboxAnswer").Patterns.Value.Pattern.SetValue("and restart it");
        FolioApp.Find(item, "InboxSend").AsButton().Invoke();

        SessionAnswer answer = Assert.IsType<SessionAnswer>(await session.ReceiveAsync(Ct).WaitAsync(FolioApp.Timeout, Ct));
        Assert.Equal(("ui-1", "q1", "and restart it"), (answer.Session, answer.Id, answer.Text));
        Assert.Equal(["8080"], answer.Choices);
        FolioApp.WaitForElement(item, "InboxItemStatus", e => e.Name == "Sent, waiting for the session");

        await session.SendAsync(new SessionAnswerDelivered("q1", "ui-1"), Ct);
        FolioApp.WaitForElement(item, "InboxItemStatus", e => e.Name == "Delivered");
        WaitUntil(() => !FolioApp.HasVisibleChild(window, "StatusInbox"), () => "the badge must go once nothing waits");

        // The answer is kept (owner answer q7).
        AutomationElement history = FolioApp.Find(panel, "InboxHistory");
        history.Patterns.ExpandCollapse.Pattern.Expand();
        FolioApp.WaitForElement(history, "InboxHistoryList", e => e.FindAllChildren().Any(c => c.Name.StartsWith("Which port?. Answered", StringComparison.Ordinal)));

        // bye: the session stays listed, marked ended.
        await session.SendAsync(new SessionBye("ui-1"), Ct);
        FolioApp.WaitForElement(panel, "InboxSessionEnded", e => e.Name == "Session ended");

        Assert.False(ForegroundWatcher.FolioIsForeground(), "a Folio window is the foreground window");
    }

    [Fact]
    public async Task With_Claude_sessions_off_by_default_the_hello_is_refused_with_connectorOff()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();

        SessionRefusedException refused = await Assert.ThrowsAsync<SessionRefusedException>(() => InboxClient.ConnectAsync(
            PipeName(workspace), new SessionHello("ui-2", "Refused", @"C:\src", "folio-ui-tests/1"), FolioApp.Timeout, FolioApp.Timeout, Ct));
        Assert.Equal(SessionBridgeProtocol.ErrorCodes.ConnectorOff, refused.Error.Code);

        FolioApp.InvokeMenu(window, "Menu_View", "view.inbox");
        AutomationElement panel = FolioApp.WaitForRegion(window, "InboxPanel");
        FolioApp.WaitForElement(panel, "InboxConnectorOff");
        Assert.False(ForegroundWatcher.FolioIsForeground(), "a Folio window is the foreground window");
    }

    private static void WaitUntil(Func<bool> condition, Func<string> failure)
    {
        if (!Retry.WhileFalse(condition, FolioApp.Timeout, Poll).Success)
        {
            throw new TimeoutException(failure());
        }
    }
}
