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
/// With the switch off (the default) the hello waits while a bar asks the person (ADR 0844 amendment); Allow this session lets it
/// in. Driven through UI Automation patterns only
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
        FolioApp.WaitForStatus(window, "StatusInbox", e => e.Name == "1 item waits for you in the Inbox");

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
    public async Task With_Claude_sessions_off_a_session_asks_and_Allow_this_session_lets_it_in_without_taking_the_foreground()
    {
        // ADR 0844 amendment (owner answer q52, folio-ltg.13): off by default, a hello waits while Folio asks in a bar of the active
        // window, the badge counts it and the taskbar button flashes; nothing activates a window.
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();

        var heard = new System.Collections.Concurrent.ConcurrentQueue<SessionWaiting>();
        var hello = new SessionHello("ui-2", "Asking session", @"C:\src\asking", "folio-ui-tests/1", SessionBridgeProtocol.Version);
        Task<InboxClient> connecting = InboxClient.ConnectAsync(
            PipeName(workspace),
            hello,
            FolioApp.Timeout,
            FolioApp.Timeout,
            (waiting, _) =>
            {
                heard.Enqueue(waiting);
                return Task.CompletedTask;
            },
            Ct);

        // The bar is always in the window (collapsed when nothing waits) and WPF keeps a collapsed element in the UI Automation
        // tree as off-screen, so "shown" and "gone" mean on-screen and off-screen, as for the other banners (HasVisibleChild).
        WaitUntil(() => FolioApp.HasVisibleChild(window, "SessionPermissionBar"), () => "the prompt bar must appear");
        AutomationElement bar = window.FindAllChildren(cf => cf.ByAutomationId("SessionPermissionBar")).First(e => !e.IsOffscreen);
        // The bar can enter the UI Automation tree a moment before its bound name and detail text update (CI runs 50411572115,
        // 50411582120 read an empty name once): wait for them like every other UI read, same expectations.
        WaitUntil(() => bar.Name.Contains("Asking session", StringComparison.Ordinal), () => $"the bar must name the session, not '{bar.Name}'");
        WaitUntil(
            () => FolioApp.Find(bar, "SessionPermission_Detail").Name.Contains(@"C:\src\asking", StringComparison.Ordinal),
            () => "the bar must show the session's folder");
        FolioApp.WaitForStatus(window, "StatusInbox", e => e.Name == "1 Claude session asks to connect");
        Assert.False(ForegroundWatcher.FolioIsForeground(), "the prompt must not take the foreground");
        Assert.False(connecting.IsCompleted);
        WaitUntil(() => !heard.IsEmpty, () => "the session must be told that its hello waits");
        Assert.Equal(SessionBridgeProtocol.WaitReasons.Permission, heard.Single().Reason);

        FolioApp.Find(bar, "SessionPermission_Allow").AsButton().Invoke();

        await using InboxClient session = await connecting.WaitAsync(FolioApp.Timeout, Ct);
        Assert.Equal(new SessionWelcome(SessionBridgeProtocol.Version), session.Welcome);
        WaitUntil(() => !FolioApp.HasVisibleChild(window, "SessionPermissionBar"), () => "the prompt must go once answered");

        await session.SendAsync(
            new SessionItemAdd("ui-2", "q1", InboxItemKind.Note, "Allowed once", null, [], null, null, InboxPriority.Medium, false), Ct);
        FolioApp.InvokeMenu(window, "Menu_View", "view.inbox");
        AutomationElement panel = FolioApp.WaitForRegion(window, "InboxPanel");
        FolioApp.WaitForElement(panel, "InboxItem", e => e.Name == "Allowed once");

        // Allow this session leaves the switch off.
        FolioApp.WaitForElement(panel, "InboxConnectorOff");
        Assert.False(ForegroundWatcher.FolioIsForeground(), "a Folio window is the foreground window");
    }

    [Fact]
    public async Task An_answer_to_an_item_Claude_went_ahead_on_is_sent_only_as_a_confirmed_correction()
    {
        // folio-ltg.14: the item says what Claude assumed; Send asks first ("Send as a correction" / "Not yet"); Not yet keeps the
        // draft and sends nothing; only Send as a correction sends it, flagged.
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "connections": { "claudeSessions": true } }""");
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();

        var hello = new SessionHello("ui-3", "Guessing session", @"C:\src\guessing", "folio-ui-tests/1", SessionBridgeProtocol.Version);
        await using InboxClient session = await InboxClient.ConnectAsync(PipeName(workspace), hello, FolioApp.Timeout, FolioApp.Timeout, Ct);
        await session.SendAsync(
            new SessionItemAdd("ui-3", "q1", InboxItemKind.Question, "Which port?", null, [], null, null, InboxPriority.High, false,
                InboxItemStatus.Assumed, "Port 8080"),
            Ct);

        FolioApp.InvokeMenu(window, "Menu_View", "view.inbox");
        AutomationElement panel = FolioApp.WaitForRegion(window, "InboxPanel");
        AutomationElement item = FolioApp.WaitForElement(panel, "InboxItem", e => e.Name == "Which port?");
        WaitUntil(
            () => FolioApp.Find(item, "InboxItemAssumption").Patterns.Value.Pattern.Value.Value == "Claude went ahead assuming: Port 8080",
            () => "the item must say what Claude assumed");

        // The confirm step is always in the item (collapsed until asked), and WPF keeps a collapsed element in the UI Automation
        // tree as off-screen: shown and gone mean on-screen and off-screen (HasVisibleChild).
        Assert.False(FolioApp.HasVisibleChild(item, "InboxCorrectionConfirm"));
        FolioApp.Find(item, "InboxAnswer").Patterns.Value.Pattern.SetValue("Use 9090");
        FolioApp.Find(item, "InboxSend").AsButton().Invoke();
        WaitUntil(() => FolioApp.HasVisibleChild(item, "InboxCorrectionConfirm"), () => "Send must ask before sending a correction");
        AutomationElement confirm = item.FindAllChildren(cf => cf.ByAutomationId("InboxCorrectionConfirm")).First(e => !e.IsOffscreen);
        Assert.Contains("correction", confirm.Name, StringComparison.Ordinal);
        Assert.Equal("Send as a correction to Which port?", FolioApp.Find(confirm, "InboxSendCorrection").Name);

        // Not yet: nothing is sent, the draft stays.
        FolioApp.Find(confirm, "InboxNotYet").AsButton().Invoke();
        WaitUntil(() => !FolioApp.HasVisibleChild(item, "InboxCorrectionConfirm"), () => "Not yet must close the confirm step");
        Assert.Equal("Use 9090", FolioApp.Find(item, "InboxAnswer").Patterns.Value.Pattern.Value.Value);
        Task<SessionMessage?> next = session.ReceiveAsync(Ct);
        Assert.False(await Task.WhenAny(next, Task.Delay(TimeSpan.FromSeconds(1), Ct)) == next, "nothing may be sent before the person confirms");

        // Send, then Send as a correction: the answer goes, flagged.
        FolioApp.Find(item, "InboxSend").AsButton().Invoke();
        WaitUntil(() => FolioApp.HasVisibleChild(item, "InboxCorrectionConfirm"), () => "Send must ask again");
        confirm = item.FindAllChildren(cf => cf.ByAutomationId("InboxCorrectionConfirm")).First(e => !e.IsOffscreen);
        FolioApp.Find(confirm, "InboxSendCorrection").AsButton().Invoke();

        SessionAnswer answer = Assert.IsType<SessionAnswer>(await next.WaitAsync(FolioApp.Timeout, Ct));
        Assert.Equal(("ui-3", "q1", "Use 9090", true), (answer.Session, answer.Id, answer.Text, answer.AsCorrection));
        FolioApp.WaitForElement(item, "InboxItemStatus", e => e.Name == "Sent as a correction, waiting for the session");
        Assert.False(ForegroundWatcher.FolioIsForeground(), "a Folio window is the foreground window");
    }

    [Fact]
    public async Task An_item_lists_its_web_addresses_and_snippets_and_Copy_confirms_without_opening_anything()
    {
        // folio-zsd (ADR 0844 decision 2, amended): the item's texts stay plain; below them each web address is a link named with the
        // whole address, and each address and snippet has a Copy button. The address is only looked at, never invoked: no real browser
        // may open. Copy writes the Windows clipboard (as it does for a person), so run this on CI, not on a machine whose clipboard
        // matters; it confirms "Copied" in the row.
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "connections": { "claudeSessions": true } }""");
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();

        var hello = new SessionHello("ui-4", "Linking session", @"C:\src\linking", "folio-ui-tests/1", SessionBridgeProtocol.Version);
        await using InboxClient session = await InboxClient.ConnectAsync(PipeName(workspace), hello, FolioApp.Timeout, FolioApp.Timeout, Ct);
        await session.SendAsync(
            new SessionItemAdd("ui-4", "q1", InboxItemKind.Task, "Review https://example.com/review/42", "Then run `dotnet test --filter A&B` please.", [], null, null,
                InboxPriority.High, false),
            Ct);

        FolioApp.InvokeMenu(window, "Menu_View", "view.inbox");
        AutomationElement panel = FolioApp.WaitForRegion(window, "InboxPanel");
        AutomationElement item = FolioApp.WaitForElement(panel, "InboxItem", e => e.Name == "Review https://example.com/review/42");

        // The texts are still plain, read-only text.
        Assert.Equal("Then run `dotnet test --filter A&B` please.", FolioApp.Find(item, "InboxItemBody").Patterns.Value.Pattern.Value.Value);

        AutomationElement address = FolioApp.WaitForElement(item, "InboxAddress");
        Assert.Equal("Open https://example.com/review/42", address.Name);
        AutomationElement snippet = FolioApp.WaitForElement(item, "InboxSnippet");
        Assert.Equal("dotnet test --filter A&B", snippet.Patterns.Value.Pattern.Value.Value);
        Assert.True(snippet.Patterns.Value.Pattern.IsReadOnly.Value);

        AutomationElement[] copies = item.FindAllDescendants(cf => cf.ByAutomationId("InboxPartCopy"));
        Assert.Equal(["Copy https://example.com/review/42", "Copy text: dotnet test --filter A&B"], copies.Select(c => c.Name).Order(StringComparer.Ordinal));
        copies.Single(c => c.Name.StartsWith("Copy text", StringComparison.Ordinal)).AsButton().Invoke();
        FolioApp.WaitForElement(item, "InboxPartStatus", e => e.Name == "Copied");

        // Copy answers nothing: no draft, no send.
        Assert.Equal(string.Empty, FolioApp.Find(item, "InboxAnswer").Patterns.Value.Pattern.Value.Value);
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
