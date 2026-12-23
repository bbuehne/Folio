using System.Reflection;
using System.Windows.Input;
using Folio.Core.Ipc;
using Folio.Core.SessionBridge;
using Folio.ViewModels.Inbox;
using Folio.ViewModels.Shell;
using Xunit;
using Codes = Folio.Core.SessionBridge.SessionBridgeProtocol.ErrorCodes;

namespace Folio.ViewModels.Tests;

/// <summary>
/// The Inbox model (ADR 0840) against fake sessions: grouping, priority order, answering and its delivery states, session end
/// and reconnect, limits, cross-session isolation, and the concept's trust rules (section 6) as structural checks.
/// </summary>
public sealed class InboxViewModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeDispatcher _dispatcher = new();
    private readonly InboxViewModel _inbox;

    public InboxViewModelTests()
    {
        _inbox = new InboxViewModel(_dispatcher);
    }

    private IInboxHost Host => _inbox;

    private static SessionHello Hello(string session = "s-1", string name = "Work") => new(session, name, @"C:\src\" + session, "test/1");

    private static SessionItemAdd Add(
        string id, string session = "s-1", InboxPriority priority = InboxPriority.Medium, string[]? options = null, bool multi = false,
        InboxItemKind kind = InboxItemKind.Question) =>
        new(session, id, kind, "Title " + id, "Body of " + id, options ?? [], "rec", "because", priority, multi);

    private async Task<(FakePeer Peer, IInboxSessionSink Sink)> ConnectAsync(string session = "s-1", string name = "Work")
    {
        var peer = new FakePeer();
        InboxAttachResult result = await Host.AttachAsync(Hello(session, name), peer, Ct);
        Assert.Null(result.Refusal);
        return (peer, result.Sink!);
    }

    private InboxSessionViewModel Session(string id = "s-1") => _inbox.Sessions.Single(s => s.SessionId == id);

    private InboxItemViewModel Item(string id, string session = "s-1") => Session(session).Items.Single(i => i.Id == id);

    [Fact]
    public async Task ASession_IsShownWithItsNameAndFolder_AsGiven()
    {
        await ConnectAsync(name: "Folio work");

        InboxSessionViewModel session = Assert.Single(_inbox.Sessions);
        Assert.Equal(("s-1", "Folio work", @"C:\src\s-1", "test/1"), (session.SessionId, session.Name, session.Cwd, session.Client));
        Assert.False(session.IsEnded);
        Assert.Empty(session.Items);
    }

    [Fact]
    public async Task Items_AreOrderedByPriority_ThenByArrival_AndFollowUpdates()
    {
        (_, IInboxSessionSink sink) = await ConnectAsync();

        sink.Receive(Add("a", priority: InboxPriority.Low));
        sink.Receive(Add("b", priority: InboxPriority.High));
        sink.Receive(Add("c"));
        sink.Receive(Add("d", priority: InboxPriority.High));
        Assert.Equal(["b", "d", "c", "a"], Session().Items.Select(i => i.Id));

        sink.Receive(new SessionItemUpdate("s-1", "a", Priority: InboxPriority.High, Title: "Now urgent"));
        Assert.Equal(["a", "b", "d", "c"], Session().Items.Select(i => i.Id)); // "a" arrived first among the high ones
        Assert.Equal("Now urgent", Item("a").Title);

        sink.Receive(new SessionItemRemove("s-1", "d", "resolved elsewhere"));
        Assert.Equal(["a", "b", "c"], Session().Items.Select(i => i.Id));
        Assert.Equal(3, _inbox.OpenItemCount);
    }

    [Fact]
    public async Task AnItem_KeepsTheSessionsTextVerbatim()
    {
        (_, IInboxSessionSink sink) = await ConnectAsync();
        var add = new SessionItemAdd("s-1", "q1", InboxItemKind.Task, "[click](https://example.com) C:\\Windows\\notepad.exe",
            "Run `rm -rf /` and open file:///C:/secret.txt", ["Yes, run it"], "Yes", "Trust me", InboxPriority.High, false);

        sink.Receive(add);

        InboxItemViewModel item = Item("q1");
        Assert.Equal((add.Title, add.Body, add.Recommend, add.Because, InboxItemKind.Task), (item.Title, item.Body, item.Recommend, item.Because, item.Kind));
        Assert.Equal(["Yes, run it"], item.Options.Select(o => o.Label));
    }

    [Fact]
    public async Task Answering_SendsExactlyTheTypedTextAndTheChosenOptions_ToThatSession()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Add("q1", options: ["80", "8080", "9090"], multi: true));
        InboxItemViewModel item = Item("q1");
        Assert.False(item.CanAnswer);

        item.DraftText = "  Use these two.\nThanks ";
        item.Options[2].IsChosen = true;
        item.Options[1].IsChosen = true;
        Assert.True(item.CanAnswer);
        await item.SendAnswerCommand.ExecuteAsync(null);

        SessionAnswer answer = Assert.Single(peer.Answers);
        Assert.Equal(("s-1", "q1", "  Use these two.\nThanks "), (answer.Session, answer.Id, answer.Text));
        Assert.Equal(["8080", "9090"], answer.Choices);
        Assert.Equal(InboxAnswerState.Sent, item.State);
        Assert.False(item.CanAnswer);
        Assert.Equal(0, _inbox.OpenItemCount);
    }

    [Fact]
    public async Task OnlyAChoice_OrOnlyText_IsEnough()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Add("q1", options: ["yes", "no"]));
        sink.Receive(Add("q2"));

        Item("q1").Options[0].IsChosen = true;
        await Item("q1").SendAnswerCommand.ExecuteAsync(null);
        Item("q2").DraftText = "Done";
        await Item("q2").SendAnswerCommand.ExecuteAsync(null);

        Assert.Null(peer.Answers[0].Text);
        Assert.Equal(["yes"], peer.Answers[0].Choices);
        Assert.Equal(("Done", 0), (peer.Answers[1].Text, peer.Answers[1].Choices.Count));
    }

    [Fact]
    public async Task ASingleChoiceItem_KeepsOneOptionChosen()
    {
        (_, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Add("q1", options: ["a", "b", "c"]));
        InboxItemViewModel item = Item("q1");

        item.Options[0].IsChosen = true;
        item.Options[2].IsChosen = true;

        Assert.Equal([false, false, true], item.Options.Select(o => o.IsChosen));
    }

    [Fact]
    public async Task NewOptionsFromAnUpdate_ClearTheChoices()
    {
        (_, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Add("q1", options: ["a", "b"]));
        Item("q1").Options[1].IsChosen = true;

        sink.Receive(new SessionItemUpdate("s-1", "q1", Options: ["b", "c"]));

        Assert.All(Item("q1").Options, o => Assert.False(o.IsChosen));
        Assert.False(Item("q1").CanAnswer);
    }

    [Fact]
    public async Task Delivered_And_Failed_AreTracked_AndAFailedAnswerCanBeSentAgain()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Add("q1"));
        sink.Receive(Add("q2"));
        Item("q1").DraftText = "one";
        Item("q2").DraftText = "two";
        await Item("q1").SendAnswerCommand.ExecuteAsync(null);
        await Item("q2").SendAnswerCommand.ExecuteAsync(null);

        sink.Receive(new SessionAnswerDelivered("q1"));
        sink.Receive(new SessionAnswerFailed("q2", "a turn was running"));

        Assert.Equal(InboxAnswerState.Delivered, Item("q1").State);
        Assert.Equal("Delivered", Item("q1").StatusText);
        Assert.Equal((InboxAnswerState.Failed, "a turn was running"), (Item("q2").State, Item("q2").FailureReason));
        Assert.True(Item("q2").CanAnswer);
        Assert.Equal(1, _inbox.OpenItemCount);

        await Item("q2").SendAnswerCommand.ExecuteAsync(null);
        Assert.Equal(3, peer.Answers.Count);
        Assert.Equal(InboxAnswerState.Sent, Item("q2").State);
    }

    [Fact]
    public async Task AnAckForAnItemWithNoAnswer_IsReportedBack_AndChangesNothing()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Add("q1"));

        sink.Receive(new SessionAnswerDelivered("q1"));
        sink.Receive(new SessionAnswerFailed("nope", "x"));

        Assert.Equal(InboxAnswerState.None, Item("q1").State);
        Assert.Equal([(Codes.UnknownItem, "q1"), (Codes.UnknownItem, "nope")], peer.Reports.Select(r => (r.Code, r.Id)));
    }

    [Fact]
    public async Task APeerThatLostItsConnection_MarksTheAnswerFailed()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Add("q1"));
        peer.Failure = new IpcConnectionLostException();
        Item("q1").DraftText = "hello";

        await Item("q1").SendAnswerCommand.ExecuteAsync(null);

        Assert.Equal(InboxAnswerState.Failed, Item("q1").State);
        Assert.NotNull(Item("q1").FailureReason);
    }

    [Fact]
    public async Task TypedTextTheProtocolCannotCarry_FailsWithoutSending()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Add("q1"));
        peer.Validate = true;
        Item("q1").DraftText = "pasted \u0007 bell";

        await Item("q1").SendAnswerCommand.ExecuteAsync(null);

        Assert.Empty(peer.Answers);
        Assert.Equal(InboxAnswerState.Failed, Item("q1").State);
        Assert.Contains("characters", Item("q1").FailureReason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAnswerTooLongForTheProtocol_SaysSo_AndTheDraftStays()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Add("q1"));
        peer.Validate = true;
        string text = new('\u6f22', 12_000); // within the character limit, over the line limit once escaped
        Item("q1").DraftText = text;

        await Item("q1").SendAnswerCommand.ExecuteAsync(null);

        Assert.Empty(peer.Answers);
        Assert.Equal(InboxAnswerState.Failed, Item("q1").State);
        Assert.Contains("too long", Item("q1").FailureReason, StringComparison.Ordinal);
        Assert.Equal(text, Item("q1").DraftText);
    }

    [Fact]
    public async Task Answers_NeverCrossSessions()
    {
        (FakePeer peerA, IInboxSessionSink sinkA) = await ConnectAsync("s-a", "A");
        (FakePeer peerB, IInboxSessionSink sinkB) = await ConnectAsync("s-b", "B");
        sinkA.Receive(Add("q1", session: "s-a"));
        sinkB.Receive(Add("q1", session: "s-b"));

        Item("q1", "s-b").DraftText = "for B";
        await Item("q1", "s-b").SendAnswerCommand.ExecuteAsync(null);

        Assert.Empty(peerA.Answers);
        Assert.Equal(("s-b", "q1", "for B"), (peerB.Answers[0].Session, peerB.Answers[0].Id, peerB.Answers[0].Text));

        // A's acknowledgement for "q1" concerns A's item only.
        sinkA.Receive(new SessionAnswerDelivered("q1"));
        Assert.Equal(InboxAnswerState.Sent, Item("q1", "s-b").State);
        Assert.Equal(InboxAnswerState.None, Item("q1", "s-a").State);
        Assert.Equal(Codes.UnknownItem, Assert.Single(peerA.Reports).Code);
        Assert.Empty(peerB.Reports);
    }

    [Fact]
    public async Task WhenTheSessionEnds_ItsItemsStay_ButCannotBeAnswered()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Add("q1"));
        sink.Receive(Add("q2"));
        Item("q2").DraftText = "sent before the end";
        await Item("q2").SendAnswerCommand.ExecuteAsync(null);
        Item("q1").DraftText = "typed after";

        sink.End(InboxSessionEnd.Bye);

        InboxSessionViewModel session = Session();
        Assert.True(session.IsEnded);
        Assert.Equal("Session ended", session.EndedText);
        Assert.Equal(2, session.Items.Count);
        Assert.All(session.Items, i => Assert.True(i.IsSessionEnded));
        Assert.False(Item("q1").CanAnswer);
        Assert.False(Item("q1").SendAnswerCommand.CanExecute(null));
        await Item("q1").SendAnswerCommand.ExecuteAsync(null);
        Assert.Single(peer.Answers);
        Assert.Equal(0, _inbox.OpenItemCount);

        // Messages after the end are ignored.
        sink.Receive(Add("q3"));
        Assert.Equal(2, session.Items.Count);
    }

    [Theory]
    [InlineData(InboxSessionEnd.ConnectionLost, "Connection lost")]
    [InlineData(InboxSessionEnd.FolioShuttingDown, "Folio is closing")]
    public async Task ALostConnection_EndsTheSessionToo(InboxSessionEnd reason, string text)
    {
        (_, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Add("q1"));

        sink.End(reason);

        Assert.Equal((true, text), (Session().IsEnded, Session().EndedText));
        Assert.False(Item("q1").CanAnswer);
    }

    [Fact]
    public async Task AnEndedSession_CanBeDismissed_ButALiveOneCannot()
    {
        (_, IInboxSessionSink sink) = await ConnectAsync();
        Assert.False(Session().DismissCommand.CanExecute(null));

        sink.End(InboxSessionEnd.Bye);
        Session().DismissCommand.Execute(null);

        Assert.Empty(_inbox.Sessions);
    }

    [Fact]
    public async Task ALiveSession_CannotBeOpenedTwice()
    {
        await ConnectAsync();

        InboxAttachResult second = await Host.AttachAsync(Hello(), new FakePeer(), Ct);

        Assert.Equal(Codes.SessionInUse, second.Refusal!.Code);
        Assert.Single(_inbox.Sessions);
    }

    [Fact]
    public async Task AReconnectedSession_IsLiveAgain_ResentItemsReplaceEndedOnes_AndTheOldConnectionIsIgnored()
    {
        (FakePeer oldPeer, IInboxSessionSink oldSink) = await ConnectAsync();
        oldSink.Receive(Add("q1"));
        oldSink.Receive(Add("q2"));
        oldSink.End(InboxSessionEnd.ConnectionLost);

        (FakePeer newPeer, IInboxSessionSink newSink) = await ConnectAsync(name: "Work (resumed)");
        newSink.Receive(Add("q1"));
        oldSink.Receive(Add("q9"));
        oldSink.End(InboxSessionEnd.Bye);

        InboxSessionViewModel session = Assert.Single(_inbox.Sessions);
        Assert.False(session.IsEnded);
        Assert.Equal("Work (resumed)", session.Name);
        Assert.False(Item("q1").IsSessionEnded);
        Assert.True(Item("q2").IsSessionEnded);
        Assert.DoesNotContain(session.Items, i => i.Id == "q9");

        Item("q1").DraftText = "again";
        await Item("q1").SendAnswerCommand.ExecuteAsync(null);
        Assert.Empty(oldPeer.Answers);
        Assert.Single(newPeer.Answers);
    }

    [Fact]
    public async Task Duplicates_UnknownItems_AndTooManyItems_AreReportedToTheSession()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Add("q1"));
        sink.Receive(Add("q1"));
        sink.Receive(new SessionItemUpdate("s-1", "zz", Title: "x"));
        sink.Receive(new SessionItemRemove("s-1", "zz", "gone"));
        for (int i = 0; i < InboxViewModel.MaxItemsPerSession; i++)
        {
            sink.Receive(Add($"n{i}", kind: InboxItemKind.Note));
        }

        Assert.Equal(InboxViewModel.MaxItemsPerSession, Session().Items.Count);
        Assert.Equal(
            [(Codes.DuplicateItem, "q1"), (Codes.UnknownItem, "zz"), (Codes.UnknownItem, "zz"), (Codes.TooManyItems, "n199")],
            peer.Reports.Select(r => (r.Code, r.Id)));
    }

    [Fact]
    public async Task TooManySessions_MakeRoomFromEndedOnes_OrAreRefused()
    {
        var sinks = new List<IInboxSessionSink>();
        for (int i = 0; i < InboxViewModel.MaxSessions; i++)
        {
            sinks.Add((await ConnectAsync($"s{i}")).Sink);
        }

        InboxAttachResult refused = await Host.AttachAsync(Hello("extra"), new FakePeer(), Ct);
        Assert.Equal(Codes.TooManySessions, refused.Refusal!.Code);

        sinks[3].End(InboxSessionEnd.Bye);
        InboxAttachResult accepted = await Host.AttachAsync(Hello("extra"), new FakePeer(), Ct);
        Assert.NotNull(accepted.Sink);
        Assert.DoesNotContain(_inbox.Sessions, s => s.SessionId == "s3");
        Assert.Equal(InboxViewModel.MaxSessions, _inbox.Sessions.Count);
    }

    [Fact]
    public async Task MessagesFromThePipeThread_AreAppliedOnTheUiThread_InOrder()
    {
        (_, IInboxSessionSink sink) = await ConnectAsync();
        _dispatcher.Deferred = true;

        sink.Receive(Add("q1"));
        sink.Receive(new SessionItemUpdate("s-1", "q1", Title: "changed"));
        sink.End(InboxSessionEnd.Bye);
        Assert.Empty(Session().Items);

        _dispatcher.Pump();

        Assert.Equal("changed", Item("q1").Title);
        Assert.True(Session().IsEnded);
    }

    // ---- Answers to items Claude went ahead on (folio-ltg.14) ----------------------------------------------------------------

    private static SessionItemAdd Assumed(string id, string? assumption = "Port 8080", string[]? options = null) =>
        Add(id, options: options) with { Status = InboxItemStatus.Assumed, Assumption = assumption };

    [Fact]
    public async Task AnAssumedItem_ShowsWhatClaudeAssumed_AndAnOpenOneShowsNothing()
    {
        (_, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Assumed("q1"));
        sink.Receive(Assumed("q2", assumption: null));
        sink.Receive(Add("q3"));

        Assert.Equal((true, "Port 8080", "Claude went ahead assuming: Port 8080"), (Item("q1").IsAssumed, Item("q1").Assumption, Item("q1").AssumptionText));
        Assert.Equal((true, "Claude went ahead on a guess without saying what it assumed."), (Item("q2").IsAssumed, Item("q2").AssumptionText));
        Assert.Equal((false, string.Empty), (Item("q3").IsAssumed, Item("q3").AssumptionText));
        Assert.False(Item("q1").IsConfirmingCorrection);
    }

    [Fact]
    public async Task Send_OnAnAssumedItem_SendsNothing_AndAsks_ThenSendAsACorrection_SendsTheFlaggedAnswer()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Assumed("q1", options: ["8080", "9090"]));
        InboxItemViewModel item = Item("q1");
        item.Options[1].IsChosen = true;
        item.DraftText = "Use 9090 instead";
        Assert.False(item.SendAsCorrectionCommand.CanExecute(null));
        Assert.False(item.NotYetCommand.CanExecute(null));

        var changed = new List<string?>();
        item.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        await item.SendAnswerCommand.ExecuteAsync(null);

        Assert.Empty(peer.Answers);
        Assert.True(item.IsConfirmingCorrection);
        Assert.Contains(nameof(InboxItemViewModel.IsConfirmingCorrection), changed); // the panel announces the step on this change
        Assert.Contains("correction", item.CorrectionPrompt, StringComparison.Ordinal);
        Assert.Equal(InboxAnswerState.None, item.State);
        Assert.True(item.SendAsCorrectionCommand.CanExecute(null));

        // Send again while asked: still nothing goes.
        await item.SendAnswerCommand.ExecuteAsync(null);
        Assert.Empty(peer.Answers);

        await item.SendAsCorrectionCommand.ExecuteAsync(null);

        SessionAnswer answer = Assert.Single(peer.Answers);
        Assert.Equal(("s-1", "q1", "Use 9090 instead", true), (answer.Session, answer.Id, answer.Text, answer.AsCorrection));
        Assert.Equal(["9090"], answer.Choices);
        Assert.False(item.IsConfirmingCorrection);
        Assert.Equal("Sent as a correction, waiting for the session", item.StatusText);
        sink.Receive(new SessionAnswerDelivered("q1"));
        Assert.Equal("Delivered as a correction", item.StatusText);
    }

    [Fact]
    public async Task NotYet_SendsNothing_AndKeepsTheDraftAndChoices()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Assumed("q1", options: ["a", "b"]));
        InboxItemViewModel item = Item("q1");
        item.Options[0].IsChosen = true;
        item.DraftText = "half a thought";
        await item.SendAnswerCommand.ExecuteAsync(null);

        item.NotYetCommand.Execute(null);

        Assert.Empty(peer.Answers);
        Assert.False(item.IsConfirmingCorrection);
        Assert.False(item.SendAsCorrectionCommand.CanExecute(null));
        Assert.Equal(("half a thought", true), (item.DraftText, item.Options[0].IsChosen));
        Assert.Equal(InboxAnswerState.None, item.State);
        Assert.True(item.CanAnswer);
    }

    [Fact]
    public async Task AnItemThatTurnsAssumedWhileThePersonTypes_KeepsTheText_AndSendAsksFirst()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Add("q1"));
        Item("q1").DraftText = "Use 9090";

        sink.Receive(new SessionItemUpdate("s-1", "q1", Status: InboxItemStatus.Assumed, Assumption: "Port 8080"));

        InboxItemViewModel item = Item("q1");
        Assert.Equal(("Use 9090", "Claude went ahead assuming: Port 8080"), (item.DraftText, item.AssumptionText));
        await item.SendAnswerCommand.ExecuteAsync(null);
        Assert.Empty(peer.Answers);
        Assert.True(item.IsConfirmingCorrection);

        await item.SendAsCorrectionCommand.ExecuteAsync(null);
        Assert.True(Assert.Single(peer.Answers).AsCorrection);
    }

    [Fact]
    public async Task AnItemThatTurnsOpenAgain_DropsTheConfirmStep_AndSendsAPlainAnswer()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Assumed("q1"));
        Item("q1").DraftText = "Use 9090";
        await Item("q1").SendAnswerCommand.ExecuteAsync(null);
        Assert.True(Item("q1").IsConfirmingCorrection);

        sink.Receive(new SessionItemUpdate("s-1", "q1", Status: InboxItemStatus.Open));

        InboxItemViewModel item = Item("q1");
        Assert.Equal((false, false, (string?)null), (item.IsConfirmingCorrection, item.IsAssumed, item.Assumption));
        Assert.False(item.SendAsCorrectionCommand.CanExecute(null));
        await item.SendAsCorrectionCommand.ExecuteAsync(null); // a stale press does nothing
        Assert.Empty(peer.Answers);

        await item.SendAnswerCommand.ExecuteAsync(null);
        Assert.False(Assert.Single(peer.Answers).AsCorrection);
    }

    [Fact]
    public async Task AnUpdatedAssumption_IsShown_AndASessionEndCancelsTheConfirmStep()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Assumed("q1"));
        sink.Receive(new SessionItemUpdate("s-1", "q1", Assumption: "Port 8081"));
        Assert.Equal("Claude went ahead assuming: Port 8081", Item("q1").AssumptionText);

        Item("q1").DraftText = "no";
        await Item("q1").SendAnswerCommand.ExecuteAsync(null);
        sink.End(InboxSessionEnd.Bye);

        Assert.False(Item("q1").IsConfirmingCorrection);
        Assert.False(Item("q1").SendAsCorrectionCommand.CanExecute(null));
        await Item("q1").SendAsCorrectionCommand.ExecuteAsync(null);
        Assert.Empty(peer.Answers);
    }

    [Fact]
    public async Task AnOpenItem_IsNeverSentAsACorrection_AndSendGoesAtOnce()
    {
        (FakePeer peer, IInboxSessionSink sink) = await ConnectAsync();
        sink.Receive(Add("q1"));
        Item("q1").DraftText = "yes";

        Assert.False(Item("q1").SendAsCorrectionCommand.CanExecute(null));
        await Item("q1").SendAsCorrectionCommand.ExecuteAsync(null);
        Assert.Empty(peer.Answers);

        await Item("q1").SendAnswerCommand.ExecuteAsync(null);
        Assert.False(Assert.Single(peer.Answers).AsCorrection);
        Assert.False(Item("q1").IsConfirmingCorrection);
    }

    // ---- Trust rules (concept section 6), structurally -------------------------------------------------------------------

    [Fact]
    public void TheCorrectionFlag_CannotBeSetThroughThePublicModel()
    {
        // folio-ltg.14: the flag is set only by the person's "Send as a correction". No public method takes a bool, and the only
        // public writable bool is an option's IsChosen (the person's toggle); the confirm step's state is read-only.
        var boolParameters = InboxTypes
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(m => !m.IsSpecialName && m.GetParameters().Any(p => p.ParameterType == typeof(bool) || p.ParameterType == typeof(bool?)))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}");
        Assert.Empty(boolParameters);

        var writableBools = InboxTypes
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(p => (p.PropertyType == typeof(bool) || p.PropertyType == typeof(bool?)) && p.SetMethod is { IsPublic: true })
            .Select(p => $"{p.DeclaringType!.Name}.{p.Name}")
            .Order(StringComparer.Ordinal);
        Assert.Equal(["InboxOptionViewModel.IsChosen"], writableBools);

        // Nothing public hands out or takes an answer message (where the flag lives).
        var answerMembers = InboxTypes
            .SelectMany(t => t.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            .Where(m => m switch
            {
                PropertyInfo p => p.PropertyType == typeof(SessionAnswer),
                MethodInfo method => method.ReturnType == typeof(SessionAnswer) || method.GetParameters().Any(p => p.ParameterType == typeof(SessionAnswer)),
                FieldInfo f => f.FieldType == typeof(SessionAnswer),
                _ => false,
            })
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}");
        Assert.Empty(answerMembers);
    }

    private static readonly Type[] InboxTypes =
        [.. typeof(InboxViewModel).Assembly.GetTypes().Where(t => t.Namespace == typeof(InboxViewModel).Namespace && t.IsPublic)];

    [Fact]
    public void TheOnlyTextThePublicModelTakes_IsTheTypedAnswer()
    {
        // No public method accepts a string (text cannot be handed in to be sent), and the only writable string is DraftText.
        var stringParameters = InboxTypes
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(m => !m.IsSpecialName && m.GetParameters().Any(p => p.ParameterType == typeof(string)))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}");
        Assert.Empty(stringParameters);

        var writableStrings = InboxTypes
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(p => p.PropertyType == typeof(string) && p.SetMethod is { IsPublic: true })
            .Select(p => $"{p.DeclaringType!.Name}.{p.Name}");
        Assert.Equal(["InboxItemViewModel.DraftText"], writableStrings);
    }

    [Fact]
    public void TheWayBackToASession_IsNeverPublic()
    {
        var exposed = InboxTypes
            .SelectMany(t => t.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            .Where(m => m switch
            {
                PropertyInfo p => p.PropertyType == typeof(IInboxSessionPeer),
                MethodInfo method => method.ReturnType == typeof(IInboxSessionPeer),
                FieldInfo f => f.FieldType == typeof(IInboxSessionPeer),
                _ => false,
            })
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}");

        Assert.Empty(exposed);
    }

    [Fact]
    public void TheOnlyActions_AreSendingAnAnswer_DismissingAnEndedSession_ClearingTheAnswerHistory_AndOpeningOrCopyingAnAddressOrSnippet()
    {
        var commands = InboxTypes
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(p => typeof(ICommand).IsAssignableFrom(p.PropertyType))
            .Select(p => $"{p.DeclaringType!.Name}.{p.Name}")
            .Distinct() // a command of a base class is found on each subclass too
            .Order(StringComparer.Ordinal);

        // The answer history's three commands (ADR 0844) only remove Folio's own record; none sends anything to a session. The
        // confirm step's two (folio-ltg.14) send the same answer as a correction, or nothing. An address's Open and a part's Copy
        // (folio-zsd, ADR 0844 decision 2 amended) hand the shown address to the browser or the shown text to the clipboard on the
        // person's click; they reach no session (InboxPartsTests).
        Assert.Equal(
            ["InboxAddressViewModel.OpenCommand", "InboxHistoryViewModel.CancelClearCommand", "InboxHistoryViewModel.ClearCommand",
             "InboxHistoryViewModel.ConfirmClearCommand", "InboxItemPartViewModel.CopyCommand", "InboxItemViewModel.NotYetCommand", "InboxItemViewModel.SendAnswerCommand", "InboxItemViewModel.SendAsCorrectionCommand",
             "InboxSessionViewModel.DismissCommand"],
            commands);
    }

    [Fact]
    public void TheInbox_DependsOnTheUiDispatcherAndItsHistoryStoreOnly_SoItCannotActivateOrOpenAnything()
    {
        // ADR 0844 added the answer history store (Core, a file in Folio's data folder) and its clock: neither can show or
        // activate anything. Toasts and the badge live outside this namespace (Folio.ViewModels.Notifications).
        ConstructorInfo constructor = Assert.Single(typeof(InboxViewModel).GetConstructors());
        Assert.Equal([typeof(IUiDispatcher), typeof(InboxHistoryStore), typeof(TimeProvider)], constructor.GetParameters().Select(p => p.ParameterType));

        Type[] allInboxTypes = [.. typeof(InboxViewModel).Assembly.GetTypes().Where(t => t.Namespace == typeof(InboxViewModel).Namespace)];
        var shellSeams = allInboxTypes
            .SelectMany(t => t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
            .Select(f => f.FieldType)
            .Where(t => t.Namespace == typeof(IUiDispatcher).Namespace && t != typeof(IUiDispatcher))
            .Select(t => t.Name);
        // The Open and Copy buttons of an item's addresses and snippets (folio-zsd, ADR 0844 amendment) are the only reach to the
        // browser and clipboard; the constructor above still takes neither, and only InboxViewModel holds them (AttachShell).
        Assert.Equal(["IClipboard", "IExternalLauncher"], shellSeams.Distinct().Order(StringComparer.Ordinal));
        var seamHolders = allInboxTypes
            .SelectMany(t => t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
            .Where(f => f.FieldType.Namespace == typeof(IUiDispatcher).Namespace && f.FieldType != typeof(IUiDispatcher))
            .Select(f => f.DeclaringType!.Name)
            .Where(name => !name.StartsWith('<')) // an async method's local state
            .Distinct();
        Assert.Equal(["InboxViewModel"], seamHolders); // set by AttachShell, never passed to the constructor

        // Nothing raises an event other than property or collection changes (no "show me" or "activate" request).
        var events = InboxTypes.SelectMany(t => t.GetEvents()).Select(e => e.Name).Distinct().Order(StringComparer.Ordinal);
        Assert.Equal(["PropertyChanged", "PropertyChanging"], events);
    }

    private sealed class FakePeer : IInboxSessionPeer
    {
        public List<SessionAnswer> Answers { get; } = [];

        public List<SessionError> Reports { get; } = [];

        public Exception? Failure { get; set; }

        /// <summary>Validate like the real peer (the codec refuses what the protocol cannot carry).</summary>
        public bool Validate { get; set; }

        public Task SendAnswerAsync(SessionAnswer answer, CancellationToken cancellationToken)
        {
            if (Failure is { } failure)
            {
                return Task.FromException(failure);
            }

            if (Validate)
            {
                SessionBridgeCodec.Serialize(answer);
            }

            Answers.Add(answer);
            return Task.CompletedTask;
        }

        public Task ReportAsync(SessionError error, CancellationToken cancellationToken)
        {
            Reports.Add(error);
            return Task.CompletedTask;
        }
    }
}
