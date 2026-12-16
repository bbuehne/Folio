using Folio.Core.Documents;
using Folio.Core.Session;
using Folio.Core.Updates;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Session;
using Folio.ViewModels.Shell;
using Folio.ViewModels.Updates;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>Scripted updater that records every call together with the app state at that moment.</summary>
internal sealed class FakeUpdateService : IUpdateService
{
    private readonly Func<(int Windows, int Exits)> _state;

    public FakeUpdateService(Func<(int Windows, int Exits)> state) => _state = state;

    public UpdateAvailability Availability { get; set; } = UpdateAvailability.Allowed;

    public string CurrentVersion { get; set; } = "1.0.0";

    /// <summary>What <see cref="CheckAsync"/> returns; null means "up to date".</summary>
    public Func<Task<UpdateOffer?>> Check { get; set; } = () => Task.FromResult<UpdateOffer?>(null);

    public Func<Task> Download { get; set; } = () => Task.CompletedTask;

    public int CheckCalls { get; private set; }

    public List<UpdateOffer> Downloads { get; } = [];

    /// <summary>Every ApplyAfterExit call: the restart flag, and how many windows and session exit writes existed then.</summary>
    public List<(UpdateOffer Offer, bool Restart, int WindowsOpen, int ExitWrites)> Applies { get; } = [];

    /// <summary>The flag the shell would act on at the end of Main: the last call wins.</summary>
    public bool? FinalRestart => Applies.Count == 0 ? null : Applies[^1].Restart;

    public Task<UpdateOffer?> CheckAsync(CancellationToken cancellationToken)
    {
        CheckCalls++;
        return Check();
    }

    /// <summary>When set, replaces <see cref="Download"/> and receives the progress callback and the token (folio-4x5.7).</summary>
    public Func<Action<int>?, CancellationToken, Task>? DownloadWithProgress { get; set; }

    public Task DownloadAsync(UpdateOffer offer, Action<int>? progress, CancellationToken cancellationToken)
    {
        Downloads.Add(offer);
        return DownloadWithProgress is { } download ? download(progress, cancellationToken) : Download();
    }

    public void ApplyAfterExit(UpdateOffer offer, bool restart)
    {
        (int windows, int exits) = _state();
        Applies.Add((offer, restart, windows, exits));
    }
}

/// <summary>ADR 0702, 0703: checks never run in test modes, the user decides, and a restart only ever follows a completed exit flow.</summary>
public sealed class UpdateCoordinatorTests
{
    private static readonly UpdateOffer Offer = new("1.1.0", 50 * 1024 * 1024, new object());

    private sealed class Fixture : IDisposable
    {
        public Fixture(bool hotExit = true)
        {
            Store = new FakePersistence { HotExitEnabled = hotExit };
            Session = new SessionCoordinator(T.App, Store, T.Dispatcher);
            Window = T.App.NewWindow();
            Session.Start();
            Service = new FakeUpdateService(() => (T.App.Windows.Count, Store.Exits.Count));
            Updates = T.App.AttachUpdates(Service);
            // The shell applies the update as the process ends, which can happen as soon as shutdown is requested: what counts
            // is the restart flag at that moment, not after ExitAsync returned (folio-uls).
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

        public int ShutdownRaised { get; private set; }

        /// <summary>The restart flag when shutdown was requested; null when it never was or nothing was scheduled then.</summary>
        public bool? RestartAtShutdown { get; private set; }

        public FakeDialogs Dialogs => T.Dialogs;

        public DocumentTabViewModel DirtyUntitled(string text = "unsaved work")
        {
            DocumentTabViewModel tab = Window.NewDocument();
            tab.ApplyEdits([new TextEdit(1, 1, 1, 1, text)]);
            return tab;
        }

        public void OfferUpdate() => Service.Check = () => Task.FromResult<UpdateOffer?>(Offer);

        public void Dispose()
        {
            Session.Dispose();
            T.Dispose();
        }
    }

    // ---- never in test, automation or dev runs ----

    [Theory]
    [InlineData(UpdateAvailability.NotInstalled)]
    [InlineData(UpdateAvailability.DataDirectoryOverridden)]
    [InlineData(UpdateAvailability.AutomationMode)]
    [InlineData(UpdateAvailability.DisabledByEnvironment)]
    public async Task When_updates_are_unavailable_the_feed_is_never_contacted_and_the_user_is_told_why(UpdateAvailability availability)
    {
        using var f = new Fixture();
        f.Service.Availability = availability;
        f.OfferUpdate();

        await f.Updates.CheckAsync(userInitiated: false, Ct);
        Assert.Empty(f.Dialogs.Errors);

        await f.T.App.CheckForUpdatesAsync(Ct);

        Assert.Equal(0, f.Service.CheckCalls);
        Assert.Empty(f.Service.Downloads);
        Assert.Empty(f.Service.Applies);
        (string title, string message) = Assert.Single(f.Dialogs.Errors);
        Assert.Equal("Updates are not available", title);
        Assert.Equal(UpdatePolicy.Explain(availability), message);
    }

    // ---- outcomes of a check ----

    [Fact]
    public async Task Up_to_date_is_reported_only_when_the_user_asked()
    {
        using var f = new Fixture();

        await f.Updates.CheckAsync(userInitiated: false, Ct);
        Assert.Empty(f.Dialogs.Choices);

        f.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceOk);
        await f.Updates.CheckAsync(userInitiated: true, Ct);

        Assert.Equal(2, f.Service.CheckCalls);
        ChoiceRequest shown = Assert.Single(f.Dialogs.Choices);
        Assert.Contains("1.0.0 is up to date", shown.Message, StringComparison.Ordinal);
        Assert.Empty(f.Service.Applies);
    }

    [Fact]
    public async Task A_failed_check_is_reported_to_the_user_and_silent_at_startup()
    {
        using var f = new Fixture();
        f.Service.Check = () => Task.FromException<UpdateOffer?>(new HttpRequestException("no network"));

        await f.Updates.CheckAsync(userInitiated: false, Ct);
        Assert.Empty(f.Dialogs.Errors);

        await f.Updates.CheckAsync(userInitiated: true, Ct);
        Assert.Equal(("Could not check for updates", "no network"), Assert.Single(f.Dialogs.Errors));
        Assert.False(f.Updates.IsBusy);
    }

    [Theory]
    [InlineData(UpdateCoordinator.ChoiceLater)]
    [InlineData(null)] // dialog closed
    public async Task Not_now_downloads_and_schedules_nothing(string? answer)
    {
        using var f = new Fixture();
        f.OfferUpdate();
        f.Dialogs.ChoiceAnswers.Enqueue(answer);

        await f.Updates.CheckAsync(userInitiated: false, Ct); // an update found at startup is shown

        ChoiceRequest offer = Assert.Single(f.Dialogs.Choices);
        Assert.Equal("Update available", offer.Title);
        Assert.Contains("1.1.0", offer.Message, StringComparison.Ordinal);
        Assert.Empty(f.Service.Downloads);
        Assert.Empty(f.Service.Applies);
        Assert.Null(f.Updates.Pending);
    }

    [Fact]
    public async Task Install_when_Folio_closes_downloads_and_schedules_without_restart_and_without_exiting()
    {
        using var f = new Fixture();
        f.DirtyUntitled();
        f.OfferUpdate();
        f.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceOnClose);

        await f.Updates.CheckAsync(userInitiated: true, Ct);

        Assert.Same(Offer, Assert.Single(f.Service.Downloads));
        var apply = Assert.Single(f.Service.Applies);
        Assert.False(apply.Restart);
        Assert.Same(Offer, f.Updates.Pending);
        Assert.Single(f.T.App.Windows); // still running
        Assert.Empty(f.Store.Exits);
        Assert.Equal(0, f.ShutdownRaised);
    }

    [Fact]
    public async Task A_failed_download_is_reported_and_nothing_is_scheduled()
    {
        using var f = new Fixture();
        f.OfferUpdate();
        f.Service.Download = () => Task.FromException(new IOException("disk full"));
        f.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceRestart);

        await f.Updates.CheckAsync(userInitiated: false, Ct);

        Assert.Equal(("The update could not be downloaded", "disk full"), Assert.Single(f.Dialogs.Errors));
        Assert.Empty(f.Service.Applies);
        Assert.Empty(f.Store.Exits);
        Assert.Single(f.T.App.Windows);
    }

    // ---- restart: only after the exit flow ----

    [Fact]
    public async Task Restart_with_hot_exit_writes_the_session_with_the_dirty_buffer_first_and_only_then_asks_for_a_restart()
    {
        using var f = new Fixture(hotExit: true);
        DocumentTabViewModel dirty = f.DirtyUntitled("keep me");
        f.OfferUpdate();
        f.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceRestart);

        await f.Updates.CheckAsync(userInitiated: true, Ct);

        // The session (with the dirty tab's text) was written by the exit flow...
        SessionSnapshot final = Assert.Single(f.Store.Exits);
        TabSnapshot tab = Assert.Single(final.Windows.SelectMany(w => w.Tabs));
        Assert.Equal(dirty.Id.ToString("N"), tab.TabId);
        Assert.True(tab.IsDirty);
        Assert.Empty(f.Dialogs.UnsavedPrompts); // hot exit protected it, nothing to ask
        // ...every window closed and shutdown requested...
        Assert.Empty(f.T.App.Windows);
        Assert.Equal(1, f.ShutdownRaised);
        // ...and the restart flag was set only after the session was written: before the exit only "install, no restart" was
        // scheduled. It is set before the windows close, because closing the last one ends the process (folio-uls): the flag
        // must already be true when shutdown is requested.
        Assert.Equal(2, f.Service.Applies.Count);
        Assert.Equal((false, 1, 0), (f.Service.Applies[0].Restart, f.Service.Applies[0].WindowsOpen, f.Service.Applies[0].ExitWrites));
        Assert.Equal((true, 1, 1), (f.Service.Applies[1].Restart, f.Service.Applies[1].WindowsOpen, f.Service.Applies[1].ExitWrites));
        Assert.True(f.Service.FinalRestart);
        Assert.True(f.RestartAtShutdown);
    }

    [Fact]
    public async Task Restart_cancelled_at_the_unsaved_prompt_never_restarts_and_keeps_Folio_running()
    {
        using var f = new Fixture(hotExit: false);
        DocumentTabViewModel dirty = f.DirtyUntitled();
        f.OfferUpdate();
        f.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceRestart);
        f.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);

        await f.Updates.CheckAsync(userInitiated: true, Ct);

        Assert.Single(f.Dialogs.UnsavedPrompts);
        Assert.DoesNotContain(f.Service.Applies, a => a.Restart);
        Assert.False(f.Service.FinalRestart); // installed when Folio next closes, never restarted
        Assert.Single(f.T.App.Windows);
        Assert.True(dirty.IsDirty);
        Assert.Equal(0, f.ShutdownRaised);
        Assert.Same(Offer, f.Updates.Pending);
    }

    [Fact]
    public async Task Restart_when_hot_exit_cannot_write_the_session_asks_and_a_cancel_never_restarts()
    {
        using var f = new Fixture(hotExit: true);
        f.Store.ExitResult = _ => new SessionFlushResult(false, false, [], 0, 0, 0,
            [new SessionDiagnostic(SessionDiagnosticCode.SessionWriteFailed, "disk full")]);
        f.DirtyUntitled();
        f.OfferUpdate();
        f.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceRestart);
        f.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);

        await f.Updates.CheckAsync(userInitiated: true, Ct);

        Assert.Equal("Unsaved changes could not be kept", Assert.Single(f.Dialogs.Errors).Title);
        Assert.DoesNotContain(f.Service.Applies, a => a.Restart);
        Assert.Single(f.T.App.Windows);
    }

    [Fact]
    public async Task Restart_after_the_user_chose_Dont_save_proceeds_because_the_user_resolved_every_dirty_tab()
    {
        using var f = new Fixture(hotExit: false);
        f.DirtyUntitled();
        f.OfferUpdate();
        f.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceRestart);
        f.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.DontSave);

        await f.Updates.CheckAsync(userInitiated: true, Ct);

        Assert.Single(f.Dialogs.UnsavedPrompts);
        Assert.True(f.Service.FinalRestart);
        Assert.True(f.RestartAtShutdown);
        // Set once the exit was confirmed (the prompt answered, the session written) and before the windows close (folio-uls).
        Assert.Equal((1, 1), (f.Service.Applies[^1].WindowsOpen, f.Service.Applies[^1].ExitWrites));
    }

    [Fact]
    public async Task A_pending_update_can_be_restarted_into_later()
    {
        using var f = new Fixture();
        f.OfferUpdate();
        f.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceOnClose);
        await f.Updates.CheckAsync(userInitiated: true, Ct);

        f.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceRestart);
        await f.Updates.CheckAsync(userInitiated: true, Ct);

        Assert.Equal(1, f.Service.CheckCalls); // the second check did not go back to the feed
        Assert.Equal("Update ready", f.Dialogs.Choices[1].Title);
        Assert.Single(f.Service.Downloads);
        Assert.True(f.Service.FinalRestart);
        Assert.True(f.RestartAtShutdown);
        Assert.Empty(f.T.App.Windows);
    }

    // ---- command wiring ----

    [Fact]
    public async Task The_command_is_disabled_without_an_updater_and_while_a_check_runs()
    {
        using var t = new TestApp();
        Assert.True(t.App.Commands.TryGet(CommandIds.AppCheckForUpdates, out FolioCommand? command));
        Assert.False(command!.IsEnabled);

        var service = new FakeUpdateService(() => (t.App.Windows.Count, 0));
        var gate = new TaskCompletionSource<UpdateOffer?>();
        service.Check = () => gate.Task;
        UpdateCoordinator updates = t.App.AttachUpdates(service);
        Assert.True(command.IsEnabled);

        Task running = command.ExecuteAsync(null, Ct);
        Assert.True(updates.IsBusy);
        Assert.False(command.IsEnabled);
        await updates.CheckAsync(userInitiated: true, Ct); // ignored while busy
        Assert.Equal(1, service.CheckCalls);

        t.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceOk);
        gate.SetResult(null);
        await running;
        Assert.False(updates.IsBusy);
        Assert.True(command.IsEnabled);
    }
}
