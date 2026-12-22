using Folio.Core.Ipc;
using Folio.ViewModels.Connections;
using Folio.ViewModels.Focus;
using Folio.ViewModels.Inbox;
using Folio.ViewModels.Notifications;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// "A Claude session asks to see screenshots" (ADR 0715 amendment, owner answer q55, folio-2wu): the prompt's queue (one session at a
/// time), its text, Allow and Deny for that session only, the time limit, the Inbox badge, the taskbar flash through the
/// no-activation seam, and that nothing here activates a window.
/// </summary>
public sealed class ScreenshotPermissionPromptTests
{
    private const string SessionA = "0123456789abcdef0123456789abcdef";
    private const string SessionB = "fedcba9876543210fedcba9876543210";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeDispatcher _dispatcher = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeAttention _attention = new();

    [Fact]
    public async Task A_waiting_session_is_shown_by_its_client_name_one_at_a_time_and_each_answer_holds_for_its_session()
    {
        var consent = new ScreenshotConsent(_time);
        using var prompt = new ScreenshotPermissionPromptViewModel(consent, _dispatcher, _attention);
        Assert.False(prompt.HasRequest);
        Assert.Equal(string.Empty, prompt.Heading);
        Assert.False(prompt.AllowCommand.CanExecute(null));
        Assert.False(prompt.DenyCommand.CanExecute(null));

        Task<ScreenshotConsentAnswer> first = consent.RequestAsync(SessionA, "claude-code 2.1", Ct);
        Task<ScreenshotConsentAnswer> firstAgain = consent.RequestAsync(SessionA, "claude-code 2.1", Ct); // same session: same question

        Assert.True(prompt.HasRequest);
        Assert.Equal(1, prompt.PendingCount);
        Assert.Equal("Claude session claude-code 2.1 asks to see screenshots of Folio's pages", prompt.Heading);
        Assert.Contains("only the page of a Folio tab", prompt.DetailText, StringComparison.Ordinal);
        Assert.Contains("every file shown in Folio", prompt.DetailText, StringComparison.Ordinal); // the answer is not about one file (folio-yzu.5)
        Assert.Contains("files the session opens itself later", prompt.DetailText, StringComparison.Ordinal);
        Assert.Contains("60 seconds", prompt.TimeoutText, StringComparison.Ordinal);
        Assert.Equal(
            "Claude session claude-code 2.1 asks to see screenshots of Folio's pages. The answer covers every file shown in Folio, including files the session opens later. Allow screenshots for this session, or Deny.",
            prompt.AnnouncementText);
        Assert.Equal(string.Empty, prompt.QueueText);
        Assert.True(prompt.AllowCommand.CanExecute(null));
        Assert.False(first.IsCompleted); // nothing is answered (or captured) while the question is open

        Task<ScreenshotConsentAnswer> second = consent.RequestAsync(SessionB, "other", Ct);
        Assert.Equal(2, prompt.PendingCount);
        Assert.Equal("Request 1 of 2", prompt.QueueText);
        Assert.StartsWith("Claude session claude-code 2.1 ", prompt.Heading, StringComparison.Ordinal); // the oldest stays shown
        Assert.EndsWith(" 1 more waiting.", prompt.AnnouncementText, StringComparison.Ordinal);

        prompt.AllowCommand.Execute(null);
        Assert.Equal(ScreenshotConsentAnswer.Allowed, await first);
        Assert.Equal(ScreenshotConsentAnswer.Allowed, await firstAgain);
        Assert.Equal("Claude session other asks to see screenshots of Folio's pages", prompt.Heading);

        prompt.DenyCommand.Execute(null);
        Assert.Equal(ScreenshotConsentAnswer.Denied, await second);
        Assert.False(prompt.HasRequest);

        // The answers hold for their own sessions, without asking again.
        Assert.Equal(ScreenshotConsentAnswer.Allowed, await consent.RequestAsync(SessionA, "claude-code 2.1", Ct));
        Assert.Equal(ScreenshotConsentAnswer.Denied, await consent.RequestAsync(SessionB, "other", Ct));
        Assert.False(prompt.HasRequest);
    }

    [Fact]
    public async Task An_unanswered_request_leaves_the_prompt_after_the_limit_and_asks_again_next_time()
    {
        var consent = new ScreenshotConsent(_time);
        using var prompt = new ScreenshotPermissionPromptViewModel(consent, _dispatcher, _attention);
        Task<ScreenshotConsentAnswer> asked = consent.RequestAsync(SessionA, "c", Ct);
        Assert.True(prompt.HasRequest);

        _time.Advance(ScreenshotConsent.AnswerTimeout);

        Assert.Equal(ScreenshotConsentAnswer.NotAnswered, await asked);
        Assert.False(prompt.HasRequest);
        Assert.Equal(1, _attention.Stops);

        _ = consent.RequestAsync(SessionA, "c", Ct);
        Assert.True(prompt.HasRequest); // nothing was recorded: asked again
        Assert.Equal(2, _attention.Flashes);
    }

    [Fact]
    public async Task The_Inbox_badge_counts_the_sessions_that_ask_for_screenshots()
    {
        var consent = new ScreenshotConsent(_time);
        var inbox = new InboxViewModel(_dispatcher);
        using var prompt = new ScreenshotPermissionPromptViewModel(consent, _dispatcher, _attention);
        using var notifications = new InboxNotifications(inbox, toasts: null, prompt: null, isFolioForeground: null, screenshotPrompt: prompt);
        var changed = new List<string?>();
        notifications.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Equal(0, notifications.Count);

        Task<ScreenshotConsentAnswer> asked = consent.RequestAsync(SessionA, "c", Ct);

        Assert.Equal(1, notifications.Count);
        Assert.Equal(1, notifications.ScreenshotRequestCount);
        Assert.Equal("1 Claude session asks to see screenshots", notifications.AccessibleText);
        Assert.Contains(nameof(InboxNotifications.Count), changed);

        _ = consent.RequestAsync(SessionB, "c", Ct);
        Assert.Equal("2 Claude sessions ask to see screenshots", notifications.AccessibleText);

        prompt.AllowCommand.Execute(null);
        Assert.Equal(ScreenshotConsentAnswer.Allowed, await asked);
        Assert.Equal(1, notifications.Count);
    }

    [Fact]
    public async Task The_app_wires_the_prompt_into_the_window_banner_region_and_flashes_without_activating_any_window()
    {
        using var t = new TestApp();
        WindowViewModel first = t.App.NewWindow();
        WindowViewModel second = t.App.NewWindow();
        var consent = new ScreenshotConsent(_time);
        t.App.AttachScreenshotConsent(consent, _attention);
        t.App.NotifyWindowActivated(first);
        int activatedBefore = t.WindowManager.Activated.Count;

        Task<ScreenshotConsentAnswer> asked = consent.RequestAsync(SessionA, "c", Ct);

        ScreenshotPermissionPromptViewModel prompt = t.App.ScreenshotPermission!;
        Assert.True(prompt.HasRequest);
        Assert.Equal(1, _attention.Flashes);
        Assert.Equal(activatedBefore, t.WindowManager.Activated.Count);
        Assert.Same(first, t.App.MostRecentWindow);
        Assert.True(FocusRegions.LayoutOf(first, pageLive: false, page: null).WindowBanner);
        Assert.False(FocusRegions.LayoutOf(second, pageLive: false, page: null).WindowBanner);

        prompt.DenyCommand.Execute(null);
        Assert.Equal(ScreenshotConsentAnswer.Denied, await asked);
        Assert.False(FocusRegions.LayoutOf(first, pageLive: false, page: null).WindowBanner);
        Assert.Equal(activatedBefore, t.WindowManager.Activated.Count);
        Assert.Equal(1, _attention.Stops);
        Assert.Throws<InvalidOperationException>(() => t.App.AttachScreenshotConsent(consent));
    }

    private sealed class FakeAttention : ITaskbarAttention
    {
        public int Flashes { get; private set; }

        public int Stops { get; private set; }

        public void Flash() => Flashes++;

        public void Stop() => Stops++;
    }
}
