using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Session;
using Folio.ViewModels.Session;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>What Folio answers when Windows ends the session: sign-out, restart, shutdown (folio-yzu.3, ADR 0856).</summary>
public sealed class SessionEndTests
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(2);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DocumentTabViewModel Untitled(WindowViewModel window, string text)
    {
        DocumentTabViewModel tab = window.NewDocument();
        tab.ApplyEdits([TextEdit.Insert(1, 1, text)]);
        return tab;
    }

    [Fact]
    public void With_hot_exit_the_unsaved_text_of_every_window_is_written_and_the_session_may_end_without_a_question()
    {
        using var t = new TestApp();
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        Untitled(t.App.NewWindow(), "one");
        Untitled(t.App.NewWindow(), "two");
        session.Start();

        SessionEndDecision decision = session.DecideSessionEnd(Bound);

        Assert.True(decision.Allow);
        (SessionSnapshot written, TimeSpan bound) = Assert.Single(store.WritesNow);
        Assert.Equal(Bound, bound);
        Assert.Equal(["one", "two"], written.Windows.SelectMany(w => w.Tabs).Select(x => x.Document.Text));
        Assert.Empty(t.Dialogs.UnsavedPrompts);
        Assert.Equal(2, t.App.Windows.Count);
    }

    [Fact]
    public void Without_hot_exit_unsaved_documents_hold_the_session_with_a_short_reason()
    {
        using var t = new TestApp();
        var store = new FakePersistence { HotExitEnabled = false };
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        DocumentTabViewModel tab = Untitled(t.App.NewWindow(), "one");
        session.Start();

        SessionEndDecision decision = session.DecideSessionEnd(Bound);
        Assert.False(decision.Allow);
        Assert.Equal($"\"{tab.Title}\" has unsaved changes.", decision.BlockReason);

        Untitled(t.App.Windows[0], "two");
        Assert.Equal("2 documents have unsaved changes.", session.DecideSessionEnd(Bound).BlockReason);
    }

    [Fact]
    public void Without_hot_exit_and_nothing_unsaved_the_session_may_end()
    {
        using var t = new TestApp();
        using var session = new SessionCoordinator(t.App, new FakePersistence { HotExitEnabled = false }, t.Dispatcher);
        t.App.NewWindow().NewDocument();
        session.Start();
        Assert.True(session.DecideSessionEnd(Bound).Allow);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Text_that_hot_exit_could_not_write_holds_the_session(bool writeEnded)
    {
        using var t = new TestApp();
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        DocumentTabViewModel tab = Untitled(t.App.NewWindow(), "one");
        session.Start();
        store.WriteNowResult = _ => writeEnded ? new SessionFlushResult(true, true, [SessionCoordinator.TabIdOf(tab)], 0, 0, 0, []) : null;

        Assert.False(session.DecideSessionEnd(Bound).Allow);
    }

    [Fact]
    public void Before_the_last_session_is_restored_nothing_is_written_over_it()
    {
        using var t = new TestApp();
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);

        Assert.True(session.DecideSessionEnd(Bound).Allow);
        Assert.Empty(store.WritesNow);
    }

    [Fact]
    public async Task After_a_finished_exit_nothing_is_written_over_its_session()
    {
        // An update restart or Exit already wrote the session and closed the windows when Windows asks.
        using var t = new TestApp();
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        Untitled(t.App.NewWindow(), "one");
        session.Start();
        Assert.True(await t.App.ExitAsync(Ct));

        Assert.True(session.DecideSessionEnd(Bound).Allow);
        Assert.Empty(store.WritesNow);
    }

    [Fact]
    public async Task With_the_real_store_the_text_comes_back_also_when_an_exit_prompt_was_open()
    {
        using var t = new TestApp();
        AppPaths paths = AppPaths.Resolve(t.Temp.File("store"), _ => null, _ => throw new InvalidOperationException());
        using (var store = new SessionStorePersistence(
            enabled => new SessionStore(paths, new SessionStoreOptions { HotExitEnabled = enabled, Debounce = TimeSpan.FromHours(1), MaxDelay = TimeSpan.FromHours(1) }),
            hotExitEnabled: true))
        using (var session = new SessionCoordinator(t.App, store, t.Dispatcher))
        {
            DocumentTabViewModel tab = Untitled(t.App.NewWindow(), "one");
            session.Start();
            await store.ExitAsync(session.BuildSnapshot(), Ct); // the exit write, whose prompt is still open
            tab.ApplyEdits([TextEdit.Insert(1, 1, "late ")]);

            Assert.True(session.DecideSessionEnd(Bound).Allow);
        }

        using var next = new SessionStore(paths);
        SessionRestoreResult restored = await next.RestoreAsync(Ct);
        Assert.Equal("late one", Assert.IsType<TabRestoreOutcome.DirtyRestored>(restored.Windows[0].Tabs[0].Outcome).Buffer.Text);
    }
}
