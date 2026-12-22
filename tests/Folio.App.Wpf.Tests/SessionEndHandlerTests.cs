using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.ViewModels.Session;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.App.Wpf.Tests;

/// <summary>The shell's part of a Windows sign-out or shutdown (ADR 0856), without ending a session.</summary>
public sealed class SessionEndHandlerTests(WpfUiThread ui)
{
    private readonly List<string> _calls = [];

    private SessionEndHandler Create(Func<TimeSpan, Task> drain, SessionEndDecision decision, bool exiting = false, Window? window = null) => new(
        new SessionEndActions(
            drain,
            bound =>
            {
                _calls.Add("decide");
                Assert.Equal(SessionEndHandler.WriteBound, bound);
                return decision;
            },
            () => exiting,
            () =>
            {
                _calls.Add("ask");
                return Task.CompletedTask;
            },
            () => window,
            () => _calls.Add("allowed")),
        NullLogger.Instance);

    private static async Task SettleAsync() => await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);

    [Fact]
    public Task Edits_that_arrive_through_the_ui_thread_are_taken_before_the_decision() => ui.RunAsync(async () =>
    {
        // As a page's answer does: from another thread, handled on the UI thread that is inside the SessionEnding event.
        SessionEndHandler handler = Create(
            async _ =>
            {
                await Task.Delay(30).ConfigureAwait(true);
                _calls.Add("drained");
            },
            new SessionEndDecision(true, null));

        Assert.True(handler.MayEnd());
        Assert.Equal(["drained", "decide", "allowed"], _calls);
        await SettleAsync();
        Assert.DoesNotContain("ask", _calls);
    });

    [Fact]
    public Task Pages_that_never_answer_cost_at_most_the_bound() => ui.RunAsync(() =>
    {
        SessionEndHandler handler = Create(_ => new TaskCompletionSource().Task, new SessionEndDecision(true, null));
        long start = Stopwatch.GetTimestamp();
        Assert.True(handler.MayEnd());
        TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
        Assert.InRange(elapsed, SessionEndHandler.DrainBound - TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(3));
        Assert.True(SessionEndHandler.DrainBound + SessionEndHandler.WriteBound < TimeSpan.FromSeconds(5)); // what Windows allows
        return Task.CompletedTask;
    });

    [Fact]
    public Task Unprotected_text_holds_the_session_and_opens_the_exit_prompt_afterwards() => ui.RunAsync(async () =>
    {
        var window = TestWindows.MakeNonActivating(new Window { Width = 100, Height = 100 });
        window.Show();
        try
        {
            SessionEndHandler handler = Create(_ => Task.CompletedTask, new SessionEndDecision(false, "2 documents have unsaved changes."), window: window);
            Assert.False(handler.MayEnd());
            Assert.Equal(["decide"], _calls); // no prompt inside the event: Windows is waiting for the answer
            await SettleAsync();
            Assert.Equal(["decide", "ask"], _calls);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task An_exit_prompt_that_is_already_open_is_not_opened_twice() => ui.RunAsync(async () =>
    {
        SessionEndHandler handler = Create(_ => Task.CompletedTask, new SessionEndDecision(false, "x"), exiting: true);
        Assert.False(handler.MayEnd());
        await SettleAsync();
        Assert.DoesNotContain("ask", _calls);
    });
}
