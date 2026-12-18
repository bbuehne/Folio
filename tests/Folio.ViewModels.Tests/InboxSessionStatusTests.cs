using System.Globalization;
using Folio.Core.SessionBridge;
using Folio.ViewModels.Inbox;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// A session's status and last report in the Inbox (owner answer q5, folio-ltg.11): shown as given, "as of" never later than
/// when Folio received it, nothing invented before the session reports, the latest status wins while the UI thread is busy, and
/// an ended session's status reads as the last one reported.
/// </summary>
public sealed class InboxSessionStatusTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeDispatcher _dispatcher = new();
    private readonly FixedClock _clock = new(Now);
    private readonly InboxViewModel _inbox;

    public InboxSessionStatusTests()
    {
        _inbox = new InboxViewModel(_dispatcher, history: null, time: _clock);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private InboxSessionViewModel Session => Assert.Single(_inbox.Sessions);

    private static string AsOf(DateTimeOffset at) => "as of " + at.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    private async Task<IInboxSessionSink> ConnectAsync()
    {
        InboxAttachResult result = await ((IInboxHost)_inbox).AttachAsync(new SessionHello("s-1", "Work", @"C:\src", "test/1", 2), new NullPeer(), Ct);
        return result.Sink!;
    }

    [Fact]
    public async Task BeforeAStatus_NothingIsInvented()
    {
        await ConnectAsync();

        Assert.Null(Session.State);
        Assert.False(Session.HasStatus);
        Assert.Equal("Not reported yet", Session.StateText);
        Assert.Equal("Status: not reported yet", Session.StatusAccessibleText);
        Assert.Equal(string.Empty, Session.StatusAsOfText);
        Assert.False(Session.HasReport);
        Assert.Equal(string.Empty, Session.ReportHeader);
    }

    [Fact]
    public async Task AStatus_IsShownAsGiven_WithItsTime_AndTheNextOneReplacesIt()
    {
        IInboxSessionSink sink = await ConnectAsync();
        DateTimeOffset at = Now.AddMinutes(-3);
        var changed = new List<string?>();
        Session.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        const string report = "Built the panel.\nNext: <a href=\"file:///C:/x\">docs</a> & `rm -rf`";
        sink.Receive(new SessionStatus("s-1", SessionState.WaitingOnYou, report, at));

        Assert.Equal(SessionState.WaitingOnYou, Session.State);
        Assert.Equal("Waiting on you", Session.StateText);
        Assert.Equal(report, Session.Report); // verbatim: never interpreted
        Assert.Equal(at, Session.StatusAsOf);
        Assert.Equal($"Status: Waiting on you, {AsOf(at)}", Session.StatusAccessibleText);
        Assert.Equal($"Last report, {AsOf(at)}", Session.ReportHeader);
        Assert.Contains(nameof(InboxSessionViewModel.StatusAccessibleText), changed);
        Assert.Contains(nameof(InboxSessionViewModel.HasReport), changed);

        // No report: the old one goes; no time: when Folio received it.
        sink.Receive(new SessionStatus("s-1", SessionState.Working));
        Assert.Equal(("Working", (string?)null, false), (Session.StateText, Session.Report, Session.HasReport));
        Assert.Equal(Now, Session.StatusAsOf);

        sink.Receive(new SessionStatus("s-1", SessionState.Idle));
        Assert.Equal("Idle", Session.StateText);
    }

    [Fact]
    public async Task ASessionClockAhead_CannotPutAStatusInTheFuture()
    {
        IInboxSessionSink sink = await ConnectAsync();

        sink.Receive(new SessionStatus("s-1", SessionState.Working, At: Now.AddDays(2)));

        Assert.Equal(Now, Session.StatusAsOf);
    }

    [Fact]
    public async Task WhileTheUiThreadIsBusy_StatusesCoalesce_ToOneUpdate_TheLatest_AndKeepTheirOrderWithItems()
    {
        IInboxSessionSink sink = await ConnectAsync();
        _dispatcher.Deferred = true;

        for (int i = 0; i < 500; i++)
        {
            sink.Receive(new SessionStatus("s-1", SessionState.Working, "step " + i));
        }

        Assert.Equal(1, _dispatcher.Pending); // one post, not 500
        sink.Receive(new SessionItemAdd("s-1", "q1", InboxItemKind.Question, "Port?", null, [], null, null, InboxPriority.High, false));
        sink.Receive(new SessionStatus("s-1", SessionState.WaitingOnYou, "asked q1"));
        Assert.Equal(2, _dispatcher.Pending); // the item; the newer status replaced the waiting one

        _dispatcher.Pump();

        Assert.Equal(("Waiting on you", "asked q1"), (Session.StateText, Session.Report));
        Assert.Single(Session.Items);

        // Once pumped, the next status posts again.
        sink.Receive(new SessionStatus("s-1", SessionState.Idle));
        Assert.Equal(1, _dispatcher.Pending);
        _dispatcher.Pump();
        Assert.Equal("Idle", Session.StateText);
    }

    [Fact]
    public async Task AnEndedSession_KeepsItsLastStatus_AsTheLastReported_AndIgnoresLateOnes()
    {
        IInboxSessionSink sink = await ConnectAsync();
        sink.Receive(new SessionStatus("s-1", SessionState.Working, "half way"));

        sink.End(InboxSessionEnd.ConnectionLost);
        sink.Receive(new SessionStatus("s-1", SessionState.Idle, "late"));

        Assert.True(Session.IsEnded);
        Assert.Equal(("Working", "half way"), (Session.StateText, Session.Report));
        Assert.Equal($"Last reported status: Working, {AsOf(Now)}", Session.StatusAccessibleText);
    }

    [Fact]
    public async Task AStatus_DoesNotCountAsAnItemThatWaits()
    {
        IInboxSessionSink sink = await ConnectAsync();

        sink.Receive(new SessionStatus("s-1", SessionState.WaitingOnYou, "please look"));

        Assert.Equal(0, _inbox.OpenItemCount);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class NullPeer : IInboxSessionPeer
    {
        public Task SendAnswerAsync(SessionAnswer answer, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ReportAsync(SessionError error, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
