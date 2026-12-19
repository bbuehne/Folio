using Folio.Core.Ipc;
using Folio.Core.SessionBridge;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Connections;
using Folio.ViewModels.Focus;
using Folio.ViewModels.Inbox;
using Folio.ViewModels.Notifications;
using Folio.ViewModels.Settings;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// The Inbox panel's models (folio-ltg.9, folio-ltg.3, ADR 0844): answer history (kept 30 days, cleared on request), the badge count
/// and the toast rule (high priority only, once), the connector switch that gates the pipe, the window's panel and command, and
/// the Settings, Connections page.
/// </summary>
public sealed class InboxPanelTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TempDir _temp = new();
    private readonly FakeDispatcher _dispatcher = new();
    private readonly FakeTimeProvider _time = new();

    public void Dispose() => _temp.Dispose();

    private string HistoryFile => _temp.File("state\\inbox-history.json");

    private InboxHistoryStore Store() => new(HistoryFile, _time);

    private static SessionHello Hello(string session = "s-1", string name = "Work") => new(session, name, @"C:\src\" + session, "test/1");

    private static SessionItemAdd Add(string id, InboxPriority priority = InboxPriority.Medium, string[]? options = null, string session = "s-1") =>
        new(session, id, InboxItemKind.Question, "Title " + id, "Body", options ?? [], null, null, priority, false);

    private static async Task<(Peer Peer, IInboxSessionSink Sink)> ConnectAsync(InboxViewModel inbox, string session = "s-1")
    {
        var peer = new Peer();
        InboxAttachResult result = await ((IInboxHost)inbox).AttachAsync(Hello(session), peer, Ct);
        return (peer, result.Sink!);
    }

    private static InboxItemViewModel Item(InboxViewModel inbox, string id) => inbox.Sessions.SelectMany(s => s.Items).Single(i => i.Id == id);

    // ---- answer history (owner answer q7) ----

    [Fact]
    public async Task A_sent_answer_is_kept_in_the_history_and_in_the_data_folder()
    {
        var inbox = new InboxViewModel(_dispatcher, Store(), _time);
        (_, IInboxSessionSink sink) = await ConnectAsync(inbox);
        sink.Receive(Add("q1", options: ["80", "8080"]));
        InboxItemViewModel item = Item(inbox, "q1");
        item.Options[1].IsChosen = true;
        item.DraftText = "and restart it";

        await item.SendAnswerCommand.ExecuteAsync(null);
        await inbox.History.Idle;

        InboxHistoryEntryViewModel shown = Assert.Single(inbox.History.Entries);
        Assert.Equal("Title q1", shown.Title);
        Assert.Equal("8080" + Environment.NewLine + "and restart it", shown.AnswerText);
        Assert.Equal(@"Work (C:\src\s-1)", shown.SessionText);
        InboxHistoryEntry kept = Assert.Single(await Store().LoadAsync(Ct));
        Assert.Equal(("s-1", "q1", "and restart it", "8080"), (kept.Session, kept.ItemId, kept.Text, Assert.Single(kept.Choices)));
        Assert.Equal(_time.GetUtcNow(), kept.AnsweredAt);
    }

    [Fact]
    public async Task An_answer_that_was_not_sent_is_not_kept()
    {
        var inbox = new InboxViewModel(_dispatcher, Store(), _time);
        (Peer peer, IInboxSessionSink sink) = await ConnectAsync(inbox);
        sink.Receive(Add("q1"));
        peer.Failure = new IpcConnectionLostException("gone");
        InboxItemViewModel item = Item(inbox, "q1");
        item.DraftText = "yes";

        await item.SendAnswerCommand.ExecuteAsync(null);
        await inbox.History.Idle;

        Assert.Equal(InboxAnswerState.Failed, item.State);
        Assert.Empty(inbox.History.Entries);
        Assert.False(File.Exists(HistoryFile));
    }

    [Fact]
    public async Task Loading_shows_kept_answers_newest_first_and_drops_those_older_than_30_days()
    {
        DateTimeOffset now = _time.GetUtcNow();
        File.WriteAllBytes(EnsureFolder(HistoryFile), InboxHistoryStore.Serialize(
        [
            Entry("old", now.AddDays(-31)),
            Entry("a", now.AddDays(-2)),
            Entry("b", now.AddHours(-1)),
        ]));
        var inbox = new InboxViewModel(_dispatcher, Store(), _time);

        await inbox.History.LoadAsync();

        Assert.Equal(["Title b", "Title a"], inbox.History.Entries.Select(e => e.Title));
        Assert.Equal(["a", "b"], (await Store().LoadAsync(Ct)).Select(e => e.ItemId)); // the expired one left the file too
    }

    [Fact]
    public async Task Clear_asks_first_and_then_removes_every_kept_answer()
    {
        File.WriteAllBytes(EnsureFolder(HistoryFile), InboxHistoryStore.Serialize([Entry("a", _time.GetUtcNow())]));
        var inbox = new InboxViewModel(_dispatcher, Store(), _time);
        await inbox.History.LoadAsync();
        InboxHistoryViewModel history = inbox.History;
        Assert.False(history.ConfirmClearCommand.CanExecute(null));

        history.ClearCommand.Execute(null);
        Assert.True(history.IsClearPending);
        history.CancelClearCommand.Execute(null);
        Assert.False(history.IsClearPending);
        Assert.Single(history.Entries);

        history.ClearCommand.Execute(null);
        await history.ConfirmClearCommand.ExecuteAsync(null);

        Assert.Empty(history.Entries);
        Assert.True(history.IsEmpty);
        Assert.False(File.Exists(HistoryFile));
        Assert.Equal("Answer history cleared.", history.StatusText);
        Assert.False(history.ClearCommand.CanExecute(null)); // nothing left to clear
    }

    [Fact]
    public void Without_a_store_the_history_says_answers_are_not_kept()
    {
        var inbox = new InboxViewModel(_dispatcher);
        Assert.False(inbox.History.IsStored);
        Assert.Equal("Your answers are not kept after Folio closes.", inbox.History.RetentionText);
    }

    // ---- badge and toasts (owner answer q4) ----

    [Fact]
    public async Task The_badge_counts_items_that_wait_and_never_spells_more_than_99()
    {
        var inbox = new InboxViewModel(_dispatcher);
        using var notifications = new InboxNotifications(inbox);
        Assert.False(notifications.HasBadge);
        Assert.Equal(string.Empty, notifications.BadgeText);
        Assert.Equal("Inbo_x", notifications.MenuText);

        (_, IInboxSessionSink sink) = await ConnectAsync(inbox);
        var changed = new List<string?>();
        notifications.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        sink.Receive(Add("q1"));
        sink.Receive(Add("q2"));

        Assert.Equal(2, notifications.Count);
        Assert.Equal("2", notifications.BadgeText);
        Assert.Equal("Inbo_x (2)", notifications.MenuText);
        Assert.Equal("2 items wait for you in the Inbox", notifications.AccessibleText);
        Assert.Contains(nameof(InboxNotifications.BadgeText), changed);

        sink.End(InboxSessionEnd.Bye); // ended sessions' items cannot be answered: they do not count
        Assert.Equal(0, notifications.Count);
        Assert.Equal(string.Empty, InboxNotifications.FormatBadge(0));
        Assert.Equal("99", InboxNotifications.FormatBadge(99));
        Assert.Equal("99+", InboxNotifications.FormatBadge(100));
    }

    [Fact]
    public async Task Only_a_high_priority_item_shows_a_toast_and_only_once()
    {
        var inbox = new InboxViewModel(_dispatcher);
        var toasts = new Toasts();
        using var notifications = new InboxNotifications(inbox, toasts);
        (_, IInboxSessionSink sink) = await ConnectAsync(inbox);

        sink.Receive(Add("low", InboxPriority.Low));
        sink.Receive(Add("medium"));
        Assert.Empty(toasts.Shown);

        sink.Receive(Add("urgent", InboxPriority.High));
        Assert.Equal([new InboxToast("s-1", "urgent", "Work", "Title urgent")], toasts.Shown);

        // The update moves the item (a remove and an insert): no second toast for the same item.
        sink.Receive(new SessionItemUpdate("s-1", "urgent", Title: "Title urgent"));
        sink.Receive(new SessionItemUpdate("s-1", "urgent", Priority: InboxPriority.Medium));
        sink.Receive(new SessionItemUpdate("s-1", "urgent", Priority: InboxPriority.High));
        Assert.Single(toasts.Shown);

        // A medium item raised to high is toasted when it is raised.
        sink.Receive(new SessionItemUpdate("s-1", "medium", Priority: InboxPriority.High));
        Assert.Equal(2, toasts.Shown.Count);
        Assert.Equal("Title medium", toasts.Shown[1].Title);
    }

    [Fact]
    public async Task No_toast_for_an_item_already_answered_or_from_an_ended_session()
    {
        var inbox = new InboxViewModel(_dispatcher);
        var toasts = new Toasts();
        using var notifications = new InboxNotifications(inbox, toasts);
        (_, IInboxSessionSink sink) = await ConnectAsync(inbox);
        sink.Receive(Add("q1"));
        InboxItemViewModel item = Item(inbox, "q1");
        item.DraftText = "done";
        await item.SendAnswerCommand.ExecuteAsync(null);

        sink.Receive(new SessionItemUpdate("s-1", "q1", Priority: InboxPriority.High));
        Assert.Empty(toasts.Shown);
        Assert.False(InboxNotifications.ShouldToast(item, alreadyToasted: false));

        sink.Receive(Add("q2", InboxPriority.High));
        sink.End(InboxSessionEnd.Bye);
        Assert.False(InboxNotifications.ShouldToast(Item(inbox, "q2"), alreadyToasted: false));
    }

    [Fact]
    public async Task A_toast_is_taken_back_when_its_item_is_answered_or_its_session_ends_but_not_when_the_item_moves()
    {
        var inbox = new InboxViewModel(_dispatcher);
        var toasts = new Toasts();
        using var notifications = new InboxNotifications(inbox, toasts);
        (_, IInboxSessionSink sink) = await ConnectAsync(inbox);
        sink.Receive(Add("a", InboxPriority.High));
        sink.Receive(Add("b", InboxPriority.High));
        Assert.Equal(["a", "b"], toasts.Shown.Select(t => t.ItemId));

        // A priority change moves the item (a remove and an insert): its toast stays.
        sink.Receive(new SessionItemUpdate("s-1", "a", Priority: InboxPriority.Medium));
        Assert.Empty(toasts.Withdrawn);

        InboxItemViewModel a = Item(inbox, "a");
        a.DraftText = "done";
        await a.SendAnswerCommand.ExecuteAsync(null);
        Assert.Equal([new InboxToast("s-1", "a", "Work", "Title a")], toasts.Withdrawn);

        sink.End(InboxSessionEnd.Bye);
        Assert.Equal(["a", "b"], toasts.Withdrawn.Select(t => t.ItemId));
        Assert.Equal(2, toasts.Shown.Count); // nothing shown again
    }

    [Fact]
    public async Task With_the_toast_switch_off_the_presenter_is_never_called_and_turning_it_on_needs_no_restart()
    {
        // Owner answer q54: connections.inboxToasts ships off; while off the presenter (and the WinRT platform behind it) is untouched.
        Assert.False(FolioSettings.Defaults.Connections.InboxToasts);
        using var t = new TestApp();
        using var settings = new SettingsHarness();
        t.App.AttachSettings(settings.Store, new FakeSettingsPresenter(), _time);
        var inbox = new InboxViewModel(t.Dispatcher);
        var toasts = new Toasts();
        t.App.AttachInbox(inbox, new InboxGate(), toasts);
        Assert.False(t.App.InboxNotifications!.ToastsEnabled);
        (_, IInboxSessionSink sink) = await ConnectAsync(inbox);

        sink.Receive(Add("off", InboxPriority.High));
        sink.End(InboxSessionEnd.Bye);
        Assert.Empty(toasts.Shown);
        Assert.Empty(toasts.Withdrawn);
        Assert.Equal(0, toasts.Subscribers);

        settings.Store.Update(s => s with { Connections = s.Connections with { InboxToasts = true } });
        t.Dispatcher.Pump();
        Assert.True(t.App.InboxNotifications.ToastsEnabled);
        (_, IInboxSessionSink sink2) = await ConnectAsync(inbox, "s-2");
        sink2.Receive(Add("on", InboxPriority.High, session: "s-2"));
        Assert.Equal(["on"], toasts.Shown.Select(x => x.ItemId));

        // Off again: the toast shown while it was on is taken back; nothing new is shown.
        settings.Store.Update(s => s with { Connections = s.Connections with { InboxToasts = false } });
        t.Dispatcher.Pump();
        Assert.Equal(["on"], toasts.Withdrawn.Select(x => x.ItemId));
        sink2.Receive(Add("later", InboxPriority.High, session: "s-2"));
        Assert.Single(toasts.Shown);
    }

    [Fact]
    public void Turning_toasts_off_with_none_shown_calls_nothing()
    {
        var inbox = new InboxViewModel(_dispatcher);
        var toasts = new Toasts();
        using var notifications = new InboxNotifications(inbox, toasts);
        notifications.ToastsEnabled = false;
        notifications.ToastsEnabled = true;
        notifications.ToastsEnabled = false;
        Assert.Empty(toasts.Withdrawn);
        Assert.Empty(toasts.Shown);
    }

    [Fact]
    public void The_toast_switch_round_trips_through_settings_json_and_is_on_the_Connections_page()
    {
        using var settings = new SettingsHarness("""{ "connections": { "inboxToasts": true } }""");
        Assert.True(settings.Store.Current.Connections.InboxToasts);
        using var vm = new SettingsViewModel(settings.Store, _dispatcher, new FakeDialogs());
        Assert.True(vm.InboxToasts);
        SettingInfo row = SettingsCatalog.Row("connections.inboxToasts");
        Assert.Equal("Show a Windows notification for urgent Inbox items (installed copies only).", row.Description);
        Assert.Equal(("connections", "connections.connectors", "connections.inboxToasts"), (row.PageId, row.GroupId, row.Key));

        vm.InboxToasts = false;
        Assert.False(settings.Store.Current.Connections.InboxToasts);
        string written = settings.ReadFile()!;
        Assert.Contains("inboxToasts", written, StringComparison.Ordinal);
        using var reread = new SettingsHarness(written);
        Assert.False(reread.Store.Current.Connections.InboxToasts);
    }

    [Fact]
    public async Task No_toast_while_Folio_is_the_foreground_window_and_none_later_for_that_item()
    {
        var inbox = new InboxViewModel(_dispatcher);
        var toasts = new Toasts();
        bool foreground = true;
        using var notifications = new InboxNotifications(inbox, toasts, isFolioForeground: () => foreground);
        (_, IInboxSessionSink sink) = await ConnectAsync(inbox);

        sink.Receive(Add("seen", InboxPriority.High));
        Assert.Empty(toasts.Shown);
        Assert.Equal(1, notifications.Count); // the badge still counts it

        // The person switches to another app: the item counted as notified, so no late toast pops up for it.
        foreground = false;
        sink.Receive(new SessionItemUpdate("s-1", "seen", Priority: InboxPriority.Medium));
        sink.Receive(new SessionItemUpdate("s-1", "seen", Priority: InboxPriority.High));
        Assert.Empty(toasts.Shown);

        sink.Receive(Add("next", InboxPriority.High));
        Assert.Equal(["next"], toasts.Shown.Select(t => t.ItemId));
    }

    [Fact]
    public async Task A_toast_click_opens_the_Inbox_at_its_item_in_the_most_recent_window()
    {
        using var t = new TestApp();
        Assert.Null(t.App.ShowInboxItem("s-1", "q1")); // no Inbox: nothing to show

        using var settings = new SettingsHarness();
        t.App.AttachSettings(settings.Store, new FakeSettingsPresenter(), _time);
        var inbox = new InboxViewModel(t.Dispatcher);
        t.App.AttachInbox(inbox, new InboxGate());
        (_, IInboxSessionSink sink) = await ConnectAsync(inbox);
        sink.Receive(Add("q1", InboxPriority.High));
        WindowViewModel first = t.App.NewWindow();
        WindowViewModel recent = t.App.NewWindow();
        var items = new List<InboxItemViewModel>();
        int panelRequests = 0;
        recent.InboxItemFocusRequested += (_, e) => items.Add(e.Item);
        recent.InboxPanelFocusRequested += (_, _) => panelRequests++;

        Assert.Same(recent, t.App.ShowInboxItem("s-1", "q1"));
        Assert.True(recent.IsInboxPanelOpen);
        Assert.False(first.IsInboxPanelOpen);
        Assert.Equal([Item(inbox, "q1")], items);

        // An item that is gone (answered elsewhere, taken back by its session): the panel opens with its first answer box.
        Assert.Same(recent, t.App.ShowInboxItem("s-1", "gone"));
        Assert.Equal(1, panelRequests);
        Assert.Single(items);
    }

    // ---- the connector switch (ADR 0841 decision 3) ----

    [Fact]
    public async Task The_switch_is_off_by_default_and_the_gate_follows_the_setting()
    {
        using var settings = new SettingsHarness();
        Assert.False(FolioSettings.Defaults.Connections.ClaudeSessions);
        var inbox = new InboxViewModel(_dispatcher);
        var gate = new InboxGate();
        using var connections = new ConnectionsViewModel(settings.Store, gate, inbox, _dispatcher);

        Assert.True(gate.IsDecided);
        Assert.False(gate.IsOpen);
        Assert.False(await gate.IsOpenAsync(Ct));
        Assert.Equal("Off: Folio asks you before a Claude session connects", connections.ClaudeSessionsStateText);

        int closed = 0;
        gate.Closed += (_, _) => closed++;
        settings.Store.Update(s => s with { Connections = s.Connections with { ClaudeSessions = true } });
        Assert.True(gate.IsOpen);
        Assert.True(connections.IsClaudeSessionsOn);
        Assert.Equal("On, no session connected", connections.ClaudeSessionsStateText);

        await ConnectAsync(inbox);
        Assert.Equal("On, 1 session connected", connections.ClaudeSessionsStateText);
        await ConnectAsync(inbox, "s-2");
        Assert.Equal("On, 2 sessions connected", connections.ClaudeSessionsStateText);

        settings.Store.Update(s => s with { Connections = s.Connections with { ClaudeSessions = false } });
        Assert.False(gate.IsOpen);
        Assert.Equal(1, closed); // the endpoint ends the live sessions on this event (Core tests)
        Assert.Equal("Off: Folio asks you before a Claude session connects", connections.ClaudeSessionsStateText);
    }

    [Fact]
    public async Task A_session_ended_by_the_switch_says_so()
    {
        var inbox = new InboxViewModel(_dispatcher);
        (_, IInboxSessionSink sink) = await ConnectAsync(inbox);
        sink.End(InboxSessionEnd.SwitchedOff);

        InboxSessionViewModel session = Assert.Single(inbox.Sessions);
        Assert.True(session.IsEnded);
        Assert.Equal("Claude sessions were switched off in Settings, Connections", session.EndedText);
        Assert.Equal(0, inbox.LiveSessionCount);
    }

    [Fact]
    public void The_settings_page_writes_the_switch_and_shows_what_the_connector_may_do()
    {
        using var settings = new SettingsHarness();
        using var vm = new SettingsViewModel(settings.Store, _dispatcher, new FakeDialogs());

        Assert.False(vm.ClaudeSessionsConnection);
        Assert.Equal("Show items in the Inbox and receive your answers", vm.ClaudeSessionsCapabilities);
        Assert.Equal("Off: Folio asks you before a Claude session connects", vm.ClaudeSessionsStateText);
        Assert.Equal("connections", SettingsCatalog.Row("connections.claudeSessions").PageId);
        Assert.Equal("Off", SettingsCatalog.Row("connections.claudeSessions").Format!(FolioSettings.Defaults));

        vm.ClaudeSessionsConnection = true;

        Assert.True(settings.Store.Current.Connections.ClaudeSessions);
    }

    [Fact]
    public async Task The_settings_page_shows_the_running_connectors_state()
    {
        using var settings = new SettingsHarness("""{ "connections": { "claudeSessions": true } }""");
        var inbox = new InboxViewModel(_dispatcher);
        using var connections = new ConnectionsViewModel(settings.Store, new InboxGate(), inbox, _dispatcher);
        using var vm = new SettingsViewModel(settings.Store, _dispatcher, new FakeDialogs(), services: new SettingsWindowServices { Connections = connections });
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.Equal("On, no session connected", vm.ClaudeSessionsStateText);
        await ConnectAsync(inbox);

        Assert.Equal("On, 1 session connected", vm.ClaudeSessionsStateText);
        Assert.Contains(nameof(SettingsViewModel.ClaudeSessionsStateText), changed);
    }

    // ---- the window's panel and command ----

    [Fact]
    public async Task View_Inbox_toggles_the_panel_with_a_unique_shortcut_and_is_off_without_an_Inbox()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        Assert.True(t.App.Commands.TryGet(CommandIds.ViewInbox, out FolioCommand? command));
        Assert.Equal("Ctrl+Shift+I", command!.DefaultGesture);
        Assert.Equal(1, t.App.Commands.Commands.Count(c => c.DefaultGesture == "Ctrl+Shift+I" || c.ScopedGesture == "Ctrl+Shift+I"));
        Assert.False(((System.Windows.Input.ICommand)command).CanExecute(null)); // no Inbox attached
        window.ToggleInboxPanel();
        Assert.False(window.IsInboxPanelOpen);

        using var settings = new SettingsHarness();
        t.App.AttachSettings(settings.Store, new FakeSettingsPresenter(), _time);
        var gate = new InboxGate();
        t.App.AttachInbox(new InboxViewModel(t.Dispatcher), gate);
        Assert.True(gate.IsDecided);
        Assert.NotNull(t.App.InboxNotifications);
        Assert.NotNull(t.App.Connections);

        int focusRequests = 0;
        window.InboxPanelFocusRequested += (_, _) => focusRequests++;
        await t.App.Commands.ExecuteAsync(CommandIds.ViewInbox, cancellationToken: Ct);
        Assert.True(window.IsInboxPanelOpen);
        Assert.Equal(1, focusRequests);
        await t.App.Commands.ExecuteAsync(CommandIds.ViewInbox, cancellationToken: Ct);
        Assert.False(window.IsInboxPanelOpen);
        Assert.Equal(1, focusRequests);
    }

    [Fact]
    public void The_open_panel_is_the_last_focus_region()
    {
        var layout = new FocusLayout { FolderTree = true, TabStrip = true, History = true, Activity = true, Inbox = true };
        Assert.Equal([FocusRegion.FolderTree, FocusRegion.TabStrip, FocusRegion.History, FocusRegion.Activity, FocusRegion.Inbox], FocusRegions.Visible(layout));
        Assert.Equal(FocusRegion.Inbox, FocusRegions.Next([.. FocusRegions.Visible(layout)], FocusRegion.Activity, forward: true));
        Assert.Equal(FocusRegion.FolderTree, FocusRegions.Next([.. FocusRegions.Visible(layout)], FocusRegion.Inbox, forward: true));

        // Closed while the keyboard was in it: the next region counts from its place, last.
        var closed = layout with { Inbox = false };
        Assert.Equal(FocusRegion.FolderTree, FocusRegions.Next([.. FocusRegions.Visible(closed)], FocusRegion.Inbox, forward: true));
        Assert.Equal(FocusRegion.Activity, FocusRegions.Next([.. FocusRegions.Visible(closed)], FocusRegion.Inbox, forward: false));
    }

    private static InboxHistoryEntry Entry(string id, DateTimeOffset at) =>
        new(at, "s-1", "Work", @"C:\src", id, InboxItemKind.Question, "Title " + id, "answer " + id, []);

    private static string EnsureFolder(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return file;
    }

    private sealed class Peer : IInboxSessionPeer
    {
        public Exception? Failure { get; set; }

        public Task SendAnswerAsync(SessionAnswer answer, CancellationToken cancellationToken) =>
            Failure is { } failure ? Task.FromException(failure) : Task.CompletedTask;

        public Task ReportAsync(SessionError error, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Toasts : IInboxToastPresenter
    {
        public List<InboxToast> Shown { get; } = [];

        public List<InboxToast> Withdrawn { get; } = [];

        private EventHandler<InboxToastActivatedEventArgs>? _activated;

        public int Subscribers { get; private set; }

        public event EventHandler<InboxToastActivatedEventArgs>? Activated
        {
            add { _activated += value; Subscribers++; }
            remove { _activated -= value; Subscribers--; }
        }

        public void Show(InboxToast toast) => Shown.Add(toast);

        public void Withdraw(InboxToast toast) => Withdrawn.Add(toast);

        public void Click(string session, string item) => _activated?.Invoke(this, new InboxToastActivatedEventArgs(session, item));
    }
}
