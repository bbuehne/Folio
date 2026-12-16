using System.ComponentModel;
using Folio.Core.Documents;
using Folio.ViewModels.Session;
using Folio.ViewModels.Shell;
using Folio.ViewModels.Updates;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>
/// The update download bar (folio-4x5.7, ADR 0826): progress from any thread, coalesced onto the UI thread; Cancel stops the
/// download and schedules nothing; a failure says so; closing Folio stops a download; the restart path is unchanged.
/// </summary>
public sealed class UpdateDownloadTests
{
    private static readonly UpdateOffer Offer = new("1.1.0", 74 * 1024 * 1024, new object());

    private sealed class Fixture : IDisposable
    {
        public Fixture(bool hotExit = true)
        {
            Store = new FakePersistence { HotExitEnabled = hotExit };
            Session = new SessionCoordinator(T.App, Store, T.Dispatcher);
            Window = T.App.NewWindow();
            Session.Start();
            Service = new FakeUpdateService(() => (T.App.Windows.Count, Store.Exits.Count));
            Service.Check = () => Task.FromResult<UpdateOffer?>(Offer);
            Updates = T.App.AttachUpdates(Service);
            T.App.ShutdownRequested += (_, _) =>
            {
                ShutdownRaised++;
                RestartAtShutdown = Service.FinalRestart;
            };
        }

        public TestApp T { get; } = new();

        public FakePersistence Store { get; }

        public SessionCoordinator Session { get; }

        public WindowViewModel Window { get; }

        public FakeUpdateService Service { get; }

        public UpdateCoordinator Updates { get; }

        public UpdateDownloadViewModel Bar => T.App.UpdateDownload;

        public int ShutdownRaised { get; private set; }

        public bool? RestartAtShutdown { get; private set; }

        /// <summary>A download that reports what the test sends and ends when the test says, or when its token is cancelled.</summary>
        public GatedDownload Gate()
        {
            var gate = new GatedDownload();
            Service.DownloadWithProgress = gate.RunAsync;
            return gate;
        }

        public void Dispose()
        {
            Session.Dispose();
            T.Dispose();
        }
    }

    private sealed class GatedDownload
    {
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Action<int>? Progress { get; private set; }

        public CancellationToken Token { get; private set; }

        /// <summary>When true the download ignores its token (an updater that finishes after Cancel was pressed).</summary>
        public bool IgnoreCancel { get; set; }

        public async Task RunAsync(Action<int>? progress, CancellationToken token)
        {
            Progress = progress;
            Token = token;
            if (IgnoreCancel)
            {
                await _done.Task.ConfigureAwait(true);
                return;
            }

            await _done.Task.WaitAsync(token).ConfigureAwait(true);
        }

        public void Complete() => _done.TrySetResult();

        public void Fail(Exception ex) => _done.TrySetException(ex);

        /// <summary>Reports from a thread-pool thread, as Velopack does.</summary>
        public Task ReportFromWorkerAsync(int percent) => Task.Run(() => Progress!(percent));
    }

    // ---- progress ----

    [Fact]
    public async Task Progress_reported_from_a_worker_thread_shows_on_the_bar_and_the_bar_ends_at_installs_on_close()
    {
        using var f = new Fixture();
        GatedDownload gate = f.Gate();
        f.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceOnClose);
        Assert.Equal(UpdateDownloadState.Idle, f.Bar.State);
        Assert.False(f.Bar.IsVisible);

        Task check = f.Updates.CheckAsync(userInitiated: true, Ct);

        Assert.Equal(UpdateDownloadState.Downloading, f.Bar.State);
        Assert.True(f.Bar.IsVisible);
        Assert.True(f.Bar.ShowsProgress);
        Assert.Equal("Downloading Folio 1.1.0 (74 MB)", f.Bar.Message);
        Assert.Equal(0, f.Bar.Percent);
        Assert.True(f.Bar.CancelCommand.CanExecute(null));
        Assert.False(f.T.App.CanCheckForUpdates); // busy while downloading

        await gate.ReportFromWorkerAsync(42);
        Assert.Equal(42, f.Bar.Percent);
        Assert.Equal("42%", f.Bar.PercentText);
        Assert.Equal("Downloading Folio 1.1.0 (74 MB)", f.Bar.Message); // the announced text does not change with each percent

        gate.Complete();
        await check;

        Assert.Equal(UpdateDownloadState.InstallsOnClose, f.Bar.State);
        Assert.Equal("Folio 1.1.0 is downloaded and will be installed when Folio closes.", f.Bar.Message);
        Assert.False(f.Bar.CancelCommand.CanExecute(null));
        Assert.Same(Offer, f.Updates.Pending);
        Assert.False(Assert.Single(f.Service.Applies).Restart);
        Assert.True(f.T.App.CanCheckForUpdates);

        f.Bar.DismissCommand.Execute(null);
        Assert.False(f.Bar.IsVisible);
    }

    [Fact]
    public void Progress_is_coalesced_to_one_queued_ui_update_and_repeated_values_change_nothing()
    {
        var dispatcher = new FakeDispatcher { Deferred = true };
        var bar = new UpdateDownloadViewModel(dispatcher);
        var percentChanges = 0;
        bar.PropertyChanged += (_, e) => percentChanges += e.PropertyName == nameof(UpdateDownloadViewModel.Percent) ? 1 : 0;
        bar.Begin("2.0.0", 0, Ct);
        percentChanges = 0;

        for (int percent = 1; percent <= 60; percent++)
        {
            bar.Report(percent);
        }

        Assert.Equal(1, dispatcher.Pending); // sixty callbacks, one UI update queued
        Assert.Equal(0, bar.Percent);        // nothing touched off the UI thread
        dispatcher.Pump();
        Assert.Equal(60, bar.Percent);       // the queued update shows the newest value
        Assert.Equal(1, percentChanges);

        bar.Report(60);
        dispatcher.Pump();
        Assert.Equal(1, percentChanges);     // the same value again: no change notification

        bar.Report(250);
        dispatcher.Pump();
        Assert.Equal(100, bar.Percent);      // clamped
        bar.Report(-3);
        dispatcher.Pump();
        Assert.Equal(0, bar.Percent);
    }

    [Fact]
    public async Task Progress_from_many_threads_at_once_queues_at_most_one_ui_update()
    {
        var dispatcher = new FakeDispatcher { Deferred = true };
        var bar = new UpdateDownloadViewModel(dispatcher);
        bar.Begin("2.0.0", 0, Ct);

        await Task.WhenAll(Enumerable.Range(1, 8).Select(t => Task.Run(() =>
        {
            for (int i = 0; i < 500; i++)
            {
                bar.Report((t * 7 + i) % 101);
            }
        }, Ct)));

        Assert.Equal(1, dispatcher.Pending);
        dispatcher.Pump();
        Assert.InRange(bar.Percent, 0, 100);
        Assert.Equal(0, dispatcher.Pending);
    }

    [Fact]
    public void A_late_callback_after_the_download_ended_changes_nothing()
    {
        var dispatcher = new FakeDispatcher { Deferred = true };
        var bar = new UpdateDownloadViewModel(dispatcher);
        bar.Begin("2.0.0", 0, Ct);
        bar.Report(30);
        bar.ShowFailed("network down"); // ends before the queued update ran
        dispatcher.Pump();
        bar.Report(80);                 // a callback after the end
        dispatcher.Pump();

        Assert.Equal(UpdateDownloadState.Failed, bar.State);
        Assert.Equal(0, bar.Percent);
        Assert.Equal("The update to Folio 2.0.0 could not be downloaded: network down", bar.Message);
    }

    // ---- cancel ----

    [Fact]
    public async Task Cancel_stops_the_download_schedules_nothing_keeps_Folio_running_and_allows_a_new_check()
    {
        using var f = new Fixture();
        f.Window.NewDocument().ApplyEdits([new TextEdit(1, 1, 1, 1, "unsaved")]);
        GatedDownload gate = f.Gate();
        f.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceRestart);

        Task check = f.Updates.CheckAsync(userInitiated: true, Ct);
        await gate.ReportFromWorkerAsync(37);
        f.Bar.CancelCommand.Execute(null);
        Assert.True(gate.Token.IsCancellationRequested);
        await check;

        Assert.Equal(UpdateDownloadState.Cancelled, f.Bar.State);
        Assert.StartsWith("Update download cancelled. Nothing was installed", f.Bar.Message, StringComparison.Ordinal);
        Assert.True(f.Bar.IsFinished);
        Assert.Empty(f.Service.Applies);       // nothing applied, not even "when Folio closes"
        Assert.Null(f.Updates.Pending);
        Assert.Empty(f.T.Dialogs.Errors);      // a cancel is not an error
        Assert.Empty(f.Store.Exits);           // the restart's exit flow never started
        Assert.Equal(0, f.ShutdownRaised);
        Assert.Single(f.T.App.Windows);
        Assert.False(f.Updates.IsBusy);
        Assert.True(f.T.App.CanCheckForUpdates);

        // Check again: offered again and downloaded this time.
        f.Service.DownloadWithProgress = null;
        f.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceOnClose);
        await f.T.App.CheckForUpdatesAsync(Ct);
        Assert.Equal(2, f.Service.CheckCalls);
        Assert.Same(Offer, f.Updates.Pending);
        Assert.Equal(UpdateDownloadState.InstallsOnClose, f.Bar.State);
    }

    [Fact]
    public async Task Cancel_wins_when_the_updater_finishes_anyway()
    {
        using var f = new Fixture();
        GatedDownload gate = f.Gate();
        gate.IgnoreCancel = true;
        f.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceOnClose);

        Task check = f.Updates.CheckAsync(userInitiated: true, Ct);
        f.Bar.CancelCommand.Execute(null);
        Assert.Equal(UpdateDownloadState.Cancelling, f.Bar.State); // waits for the updater to let go (its update lock)
        Assert.True(f.Updates.IsBusy);
        Assert.False(f.Bar.CancelCommand.CanExecute(null));
        gate.Complete();
        await check;

        Assert.Equal(UpdateDownloadState.Cancelled, f.Bar.State);
        Assert.Empty(f.Service.Applies);
        Assert.Null(f.Updates.Pending);
    }

    // ---- failure ----

    [Fact]
    public async Task A_failed_download_says_so_on_the_bar_and_in_a_dialog_and_leaves_Folio_usable()
    {
        using var f = new Fixture();
        GatedDownload gate = f.Gate();
        f.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceRestart);

        Task check = f.Updates.CheckAsync(userInitiated: true, Ct);
        await gate.ReportFromWorkerAsync(64);
        gate.Fail(new IOException("The network connection was lost."));
        await check;

        Assert.Equal(UpdateDownloadState.Failed, f.Bar.State);
        Assert.Equal("The update to Folio 1.1.0 could not be downloaded: The network connection was lost.", f.Bar.Message);
        Assert.Equal(("The update could not be downloaded", "The network connection was lost."), Assert.Single(f.T.Dialogs.Errors));
        Assert.Empty(f.Service.Applies);
        Assert.Empty(f.Store.Exits);
        Assert.Single(f.T.App.Windows);
        Assert.True(f.T.App.CanCheckForUpdates);
    }

    [Fact]
    public async Task A_cancellation_nobody_asked_for_is_a_failed_download_not_a_success()
    {
        using var f = new Fixture();
        f.Service.DownloadWithProgress = (_, _) => Task.FromException(new TaskCanceledException("The request timed out."));
        f.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceOnClose);

        await f.Updates.CheckAsync(userInitiated: true, Ct);

        Assert.Equal(UpdateDownloadState.Failed, f.Bar.State);
        Assert.Single(f.T.Dialogs.Errors);
        Assert.Empty(f.Service.Applies);
        Assert.Null(f.Updates.Pending);
    }

    // ---- closing Folio, the caller's token ----

    [Fact]
    public async Task Closing_Folio_during_a_download_stops_it_quietly_and_schedules_nothing()
    {
        using var f = new Fixture();
        GatedDownload gate = f.Gate();
        f.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceOnClose);
        Task check = f.Updates.CheckAsync(userInitiated: true, Ct);

        Assert.True(await f.T.App.ExitAsync(Ct));
        Assert.True(gate.Token.IsCancellationRequested);
        await check;

        Assert.Empty(f.Service.Applies);
        Assert.Null(f.Updates.Pending);
        Assert.Empty(f.T.Dialogs.Errors);
        Assert.Equal(UpdateDownloadState.Idle, f.Bar.State);
        Assert.Equal(1, f.ShutdownRaised);
        Assert.Null(f.RestartAtShutdown);
    }

    [Fact]
    public async Task Cancelling_the_callers_token_still_propagates_and_hides_the_bar()
    {
        using var f = new Fixture();
        f.Gate();
        f.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceOnClose);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Task check = f.Updates.CheckAsync(userInitiated: true, cts.Token);

        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check);
        Assert.Equal(UpdateDownloadState.Idle, f.Bar.State);
        Assert.Empty(f.Service.Applies);
        Assert.False(f.Updates.IsBusy);
    }

    // ---- restart (folio-uls must not regress) ----

    [Fact]
    public async Task Restart_after_a_download_with_progress_still_sets_restart_before_shutdown()
    {
        using var f = new Fixture(hotExit: true);
        GatedDownload gate = f.Gate();
        f.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceRestart);
        Task check = f.Updates.CheckAsync(userInitiated: true, Ct);
        await gate.ReportFromWorkerAsync(99);
        gate.Complete();
        await check;

        Assert.Equal(UpdateDownloadState.Restarting, f.Bar.State);
        Assert.Equal(2, f.Service.Applies.Count);
        Assert.Equal((false, 1, 0), (f.Service.Applies[0].Restart, f.Service.Applies[0].WindowsOpen, f.Service.Applies[0].ExitWrites));
        Assert.Equal((true, 1, 1), (f.Service.Applies[1].Restart, f.Service.Applies[1].WindowsOpen, f.Service.Applies[1].ExitWrites));
        Assert.True(f.RestartAtShutdown);
        Assert.Equal(1, f.ShutdownRaised);
        Assert.Empty(f.T.App.Windows);
    }

    [Fact]
    public async Task Restart_cancelled_at_the_unsaved_prompt_shows_that_the_update_installs_on_close()
    {
        using var f = new Fixture(hotExit: false);
        f.Window.NewDocument().ApplyEdits([new TextEdit(1, 1, 1, 1, "unsaved")]);
        f.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceRestart);
        f.T.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);

        await f.Updates.CheckAsync(userInitiated: true, Ct);

        Assert.False(f.Service.FinalRestart);
        Assert.Equal(UpdateDownloadState.InstallsOnClose, f.Bar.State);
        Assert.Single(f.T.App.Windows);
    }

    [Fact]
    public void The_bar_announces_only_state_changes_not_each_percent()
    {
        var dispatcher = new FakeDispatcher();
        var bar = new UpdateDownloadViewModel(dispatcher);
        var messages = new List<string>();
        bar.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(UpdateDownloadViewModel.State))
            {
                messages.Add(bar.Message);
            }
        };

        bar.Begin("3.0.0", 0, Ct);
        for (int i = 0; i <= 100; i += 5)
        {
            bar.Report(i);
        }

        bar.CancelCommand.Execute(null);
        bar.ShowCancelled();

        Assert.Equal(
            ["Downloading Folio 3.0.0", "Cancelling the download of Folio 3.0.0", "Update download cancelled. Nothing was installed; Folio 3.0.0 can be downloaded again with Check for Updates."],
            messages);
    }
}
