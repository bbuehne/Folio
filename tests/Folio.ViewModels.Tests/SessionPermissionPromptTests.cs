using Folio.Core.SessionBridge;
using Folio.ViewModels.Connections;
using Folio.ViewModels.Focus;
using Folio.ViewModels.Inbox;
using Folio.ViewModels.Notifications;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// "A Claude session asks to connect" (ADR 0844 amendment, owner answer q52, folio-ltg.13): the prompt's queue (one request at a
/// time, in arrival order), its text, its three answers, the Inbox badge counting the requests, the taskbar flash through the
/// no-activation seam, and that nothing here activates a window.
/// </summary>
public sealed class SessionPermissionPromptTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeDispatcher _dispatcher = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeAttention _attention = new();

    private static SessionHello Hello(string session, string name = "Work") => new(session, name, @"C:\src\" + session, "folio-link/0.1");

    private Task<InboxAdmission> Ask(InboxGate gate, string session, string name = "Work") => gate.AdmitAsync(Hello(session, name), null, Ct);

    [Fact]
    public async Task A_waiting_session_shows_its_name_and_folder_and_the_queue_one_at_a_time()
    {
        using var settings = new SettingsHarness();
        var gate = new InboxGate(isOpen: false, _time);
        using var prompt = new SessionPermissionPromptViewModel(gate, settings.Store, _dispatcher, _attention);
        Assert.False(prompt.HasRequest);
        Assert.Equal(string.Empty, prompt.Heading);
        Assert.False(prompt.AllowSessionCommand.CanExecute(null));

        Task<InboxAdmission> first = Ask(gate, "s-1", "Folio work");

        Assert.True(prompt.HasRequest);
        Assert.Equal(1, prompt.PendingCount);
        Assert.Equal("A Claude session asks to connect to Folio", prompt.Heading);
        Assert.Equal("Folio work", prompt.SessionName);
        Assert.Equal(@"C:\src\s-1", prompt.Folder);
        Assert.Equal(@"Session: Folio work    Folder: C:\src\s-1    (folio-link/0.1)", prompt.DetailText);
        Assert.Equal(string.Empty, prompt.QueueText);
        Assert.Equal(
            @"Claude session Folio work in C:\src\s-1 asks to connect to Folio. Allow this session, Always allow Claude sessions, or Deny.",
            prompt.AnnouncementText);
        Assert.Contains("2 minutes", prompt.TimeoutText, StringComparison.Ordinal);
        Assert.True(prompt.AllowSessionCommand.CanExecute(null));

        Task<InboxAdmission> second = Ask(gate, "s-2", "Other");
        Assert.Equal(2, prompt.PendingCount);
        Assert.Equal("Folio work", prompt.SessionName); // the oldest stays shown
        Assert.Equal("Request 1 of 2", prompt.QueueText);
        Assert.EndsWith(" 1 more waiting.", prompt.AnnouncementText, StringComparison.Ordinal);

        prompt.DenyCommand.Execute(null);
        Assert.Equal(InboxAdmission.Denied, await first);
        Assert.Equal("Other", prompt.SessionName); // the next one, alone
        Assert.Equal(string.Empty, prompt.QueueText);

        prompt.AllowSessionCommand.Execute(null);
        Assert.Equal(InboxAdmission.Admitted, await second);
        Assert.False(prompt.HasRequest);
        Assert.False(gate.IsOpen); // Allow this session leaves the setting off
        Assert.False(settings.Store.Current.Connections.ClaudeSessions);
    }

    [Fact]
    public async Task Always_allow_turns_the_setting_on_and_admits_every_waiting_session()
    {
        using var settings = new SettingsHarness();
        var gate = new InboxGate(isOpen: false, _time);
        using var prompt = new SessionPermissionPromptViewModel(gate, settings.Store, _dispatcher, _attention);
        Task<InboxAdmission> first = Ask(gate, "s-1");
        Task<InboxAdmission> second = Ask(gate, "s-2");

        prompt.AlwaysAllowCommand.Execute(null);

        Assert.True(settings.Store.Current.Connections.ClaudeSessions);
        Assert.True(gate.IsOpen);
        Assert.Equal(InboxAdmission.Admitted, await first);
        Assert.Equal(InboxAdmission.Admitted, await second);
        Assert.False(prompt.HasRequest);
        Assert.Null(prompt.ErrorText);
    }

    [Fact]
    public async Task An_unanswered_request_leaves_the_prompt_after_two_minutes()
    {
        using var settings = new SettingsHarness();
        var gate = new InboxGate(isOpen: false, _time);
        using var prompt = new SessionPermissionPromptViewModel(gate, settings.Store, _dispatcher, _attention);
        Task<InboxAdmission> asked = Ask(gate, "s-1");

        _time.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal(InboxAdmission.NotAnswered, await asked);
        Assert.False(prompt.HasRequest);
        Assert.Equal(1, _attention.Stops);
    }

    [Fact]
    public void The_taskbar_flashes_once_per_new_request_and_stops_when_none_waits()
    {
        using var settings = new SettingsHarness();
        var gate = new InboxGate(isOpen: false, _time);
        using var prompt = new SessionPermissionPromptViewModel(gate, settings.Store, _dispatcher, _attention);

        _ = Ask(gate, "s-1");
        _ = Ask(gate, "s-2");
        Assert.Equal(2, _attention.Flashes);

        prompt.DenyCommand.Execute(null); // one leaves: no new flash, no stop
        Assert.Equal(2, _attention.Flashes);
        Assert.Equal(0, _attention.Stops);

        prompt.DenyCommand.Execute(null);
        Assert.Equal(1, _attention.Stops);
        Assert.Equal(2, _attention.Flashes);
    }

    [Fact]
    public async Task The_Inbox_badge_counts_the_sessions_that_ask()
    {
        using var settings = new SettingsHarness();
        var gate = new InboxGate(isOpen: false, _time);
        var inbox = new InboxViewModel(_dispatcher);
        using var prompt = new SessionPermissionPromptViewModel(gate, settings.Store, _dispatcher, _attention);
        using var notifications = new InboxNotifications(inbox, toasts: null, prompt);
        var changed = new List<string?>();
        notifications.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Equal(0, notifications.Count);

        Task<InboxAdmission> asked = Ask(gate, "s-1");

        Assert.Equal(1, notifications.Count);
        Assert.Equal(1, notifications.ConnectRequestCount);
        Assert.True(notifications.HasBadge);
        Assert.Equal("1", notifications.BadgeText);
        Assert.Equal("1 Claude session asks to connect", notifications.AccessibleText);
        Assert.Contains(nameof(InboxNotifications.Count), changed);

        _ = Ask(gate, "s-2");
        Assert.Equal("2 Claude sessions ask to connect", notifications.AccessibleText);

        prompt.AllowSessionCommand.Execute(null);
        Assert.Equal(InboxAdmission.Admitted, await asked);
        Assert.Equal(1, notifications.Count);
    }

    [Fact]
    public async Task The_app_wires_the_prompt_into_the_badge_and_the_window_banner_region_without_activating_any_window()
    {
        using var t = new TestApp();
        WindowViewModel first = t.App.NewWindow();
        WindowViewModel second = t.App.NewWindow();
        using var settings = new SettingsHarness();
        t.App.AttachSettings(settings.Store, new FakeSettingsPresenter(), _time);
        var gate = new InboxGate(_time);
        t.App.AttachInbox(new InboxViewModel(t.Dispatcher), gate, toasts: null, _attention);
        t.App.NotifyWindowActivated(first);
        int activatedBefore = t.WindowManager.Activated.Count;

        Task<InboxAdmission> asked = gate.AdmitAsync(Hello("s-1"), null, Ct);

        SessionPermissionPromptViewModel prompt = t.App.SessionPermission!;
        Assert.True(prompt.HasRequest);
        Assert.Equal(1, t.App.InboxNotifications!.Count);
        Assert.Equal(1, _attention.Flashes);
        Assert.Equal(activatedBefore, t.WindowManager.Activated.Count); // nothing was activated
        Assert.Same(first, t.App.MostRecentWindow);

        // The bar is a window banner (F6) only in the window that asks: the most recently active one.
        Assert.True(FocusRegions.LayoutOf(first, pageLive: false, page: null).WindowBanner);
        Assert.False(FocusRegions.LayoutOf(second, pageLive: false, page: null).WindowBanner);

        prompt.AllowSessionCommand.Execute(null);
        Assert.Equal(InboxAdmission.Admitted, await asked);
        Assert.False(FocusRegions.LayoutOf(first, pageLive: false, page: null).WindowBanner);
        Assert.Equal(activatedBefore, t.WindowManager.Activated.Count);
        Assert.Equal(1, _attention.Stops);
    }

    private sealed class FakeAttention : ITaskbarAttention
    {
        public int Flashes { get; private set; }

        public int Stops { get; private set; }

        public void Flash() => Flashes++;

        public void Stop() => Stops++;
    }
}
