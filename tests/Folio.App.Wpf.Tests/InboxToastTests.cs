using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Folio.App.Wpf.Notifications;
using Folio.ViewModels.Notifications;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Windows toasts for high-priority Inbox items (folio-ltg.10, ADR 0844 q53), without a window and without ever showing a toast
/// or registering an app id: the toast document (silent, escaped, the item in its launch argument), which copies may show toasts,
/// the presenter against a fake platform (the setting is read each time, failures are logged and dropped, withdraw and exit take
/// toasts back, a click becomes <see cref="IInboxToastPresenter.Activated"/>), the click's route onto the UI thread, and the WinRT
/// calls up to the point where a toast would appear (a toast object is built, tagged, given a click handler and dropped; no
/// notifier is made, nothing is shown).
/// </summary>
public sealed class InboxToastTests
{
    private static readonly InboxToast Sample = new("s-1", "q1", "Work", "Deploy to production?");

    // ---- the toast document ----

    [Fact]
    public void The_toast_is_silent_has_no_scenario_and_names_its_item_in_the_launch_argument()
    {
        XElement toast = XElement.Parse(ToastXml.Build(Sample));

        Assert.Equal("toast", toast.Name.LocalName);
        Assert.Null(toast.Attribute("scenario")); // no "urgent"/"reminder": Do not disturb applies, the toast times out
        Assert.Equal("foreground", (string?)toast.Attribute("activationType"));
        Assert.Equal("true", (string?)toast.Element("audio")!.Attribute("silent"));
        Assert.Null(toast.Element("audio")!.Attribute("src"));
        Assert.Empty(toast.Descendants("actions")); // no buttons: the only action is the person's click on the toast
        Assert.Equal(
            ["Deploy to production?", "Work asks you, high priority (Folio Inbox)"],
            toast.Descendants("text").Select(t => t.Value));
        Assert.True(ToastXml.TryParseLaunch((string?)toast.Attribute("launch"), out string session, out string item));
        Assert.Equal(("s-1", "q1"), (session, item));
    }

    [Fact]
    public void Session_text_is_plain_text_in_the_toast_never_markup()
    {
        var hostile = new InboxToast(
            "s/1%", "q\u00e9/2", "<b>evil</b> & \"co\"", "Line one\r\n<toast><audio src=\"ms-winsoundevent:Notification.Looping.Alarm\"/></toast>\u0001\uFFFE");

        XElement toast = XElement.Parse(ToastXml.Build(hostile));

        Assert.Single(toast.Elements("audio"));
        Assert.Equal("true", (string?)toast.Element("audio")!.Attribute("silent"));
        string[] texts = [.. toast.Descendants("text").Select(t => t.Value)];
        Assert.Equal("Line one <toast><audio src=\"ms-winsoundevent:Notification.Looping.Alarm\"/></toast>", texts[0]);
        Assert.Equal("<b>evil</b> & \"co\" asks you, high priority (Folio Inbox)", texts[1]);
        Assert.True(ToastXml.TryParseLaunch((string?)toast.Attribute("launch"), out string session, out string item));
        Assert.Equal(("s/1%", "q\u00e9/2"), (session, item));
    }

    [Fact]
    public void Empty_and_long_text_is_replaced_or_cut_without_splitting_a_character()
    {
        XElement empty = XElement.Parse(ToastXml.Build(new InboxToast("s", "i", " ", "\t")));
        Assert.Equal(["A Claude session asks you", "A Claude session asks you, high priority (Folio Inbox)"], empty.Descendants("text").Select(t => t.Value));

        string emoji = "\U0001F600";
        string cut = ToastXml.Clean(new string('a', ToastXml.MaxTitleLength - 2) + emoji + "tail", ToastXml.MaxTitleLength);
        Assert.True(cut.Length <= ToastXml.MaxTitleLength);
        Assert.EndsWith("\u2026", cut, StringComparison.Ordinal);
        Assert.DoesNotContain(cut, char.IsSurrogate);
        Assert.Equal("a b", ToastXml.Clean("a \n\n\t b", 10));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("folio-inbox:")]
    [InlineData("folio-inbox:s-1")]
    [InlineData("folio-inbox:s-1/")]
    [InlineData("folio-inbox:/q1")]
    [InlineData("folio-inbox:a/b/c")]
    [InlineData("other:s-1/q1")]
    [InlineData("FOLIO-INBOX:s-1/q1")]
    public void Launch_arguments_Folio_did_not_make_are_refused(string? launch)
    {
        Assert.False(ToastXml.TryParseLaunch(launch, out string session, out string item));
        Assert.Equal((string.Empty, string.Empty), (session, item));
    }

    [Fact]
    public void The_tag_is_short_stable_and_per_item()
    {
        string tag = ToastXml.Tag("s-1", "q1");
        Assert.Matches("^[0-9a-f]{32}$", tag);
        Assert.Equal(tag, ToastXml.Tag("s-1", "q1"));
        Assert.NotEqual(tag, ToastXml.Tag("s-1", "q2"));
        Assert.NotEqual(ToastXml.Tag("s-1q", "1"), ToastXml.Tag("s-1", "q1"));
        Assert.Equal(32, ToastXml.Tag(new string('x', 5000), "q").Length);
    }

    // ---- which copies show toasts (owner decision q53) ----

    [Theory]
    [InlineData(true, false, "velopack.FolioApp", false, true)]
    [InlineData(false, false, null, false, false)] // a development build: Velopack never ran
    [InlineData(true, true, "velopack.FolioApp", false, false)] // the portable zip has no Start menu shortcut
    [InlineData(true, false, "velopack.FolioApp", true, false)] // --data-dir / FOLIO_DATA_DIR: tests and automation
    [InlineData(true, false, "", false, false)]
    [InlineData(true, false, null, false, false)]
    public void Only_an_installed_copy_with_its_normal_data_folder_shows_toasts(bool installed, bool portable, string? appId, bool dataDir, bool expected)
    {
        ToastAvailability decision = ToastAvailability.Decide(installed, portable, appId, dataDir);
        Assert.Equal(expected, decision.IsAvailable);
        Assert.False(string.IsNullOrWhiteSpace(decision.Reason));
    }

    // ---- the presenter, against a fake platform ----

    [Fact]
    public void The_presenter_shows_a_silent_tagged_toast_only_while_Windows_allows_it()
    {
        var platform = new FakePlatform();
        var log = new ListLogger();
        using var presenter = new WindowsToastPresenter(platform, log);

        presenter.Show(Sample);
        FakePlatform.ShownToast shown = Assert.Single(platform.Shown);
        Assert.Equal(ToastXml.Tag("s-1", "q1"), shown.Tag);
        Assert.Equal(ToastXml.Group, shown.Group);
        Assert.Equal("true", (string?)XElement.Parse(shown.Xml).Element("audio")!.Attribute("silent"));

        platform.Setting = ToastSetting.DisabledForApplication; // turned off in Windows Settings while Folio runs
        presenter.Show(Sample with { ItemId = "q2" });
        Assert.Single(platform.Shown);
        Assert.Contains(log.Lines, l => l.Contains("turned off for Folio in Windows Settings", StringComparison.Ordinal));

        platform.Setting = ToastSetting.Enabled;
        presenter.Show(Sample with { ItemId = "q3" });
        Assert.Equal(2, platform.Shown.Count);
    }

    [Fact]
    public void A_failing_toast_call_is_logged_and_never_reaches_the_Inbox()
    {
        var platform = new FakePlatform { Failure = new ToastPlatformException("IToastNotifier.Show", unchecked((int)0x80070490)) };
        var log = new ListLogger();
        using var presenter = new WindowsToastPresenter(platform, log);

        presenter.Show(Sample);
        presenter.Withdraw(Sample);

        Assert.Empty(platform.Shown);
        Assert.Contains(log.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal) && l.Contains("could not be shown", StringComparison.Ordinal));
    }

    [Fact]
    public void Withdraw_takes_back_the_same_toast_and_exit_takes_back_all_of_them()
    {
        var platform = new FakePlatform();
        var presenter = new WindowsToastPresenter(platform, new ListLogger());
        presenter.Show(Sample);

        presenter.Withdraw(Sample);
        Assert.Equal([(ToastXml.Tag("s-1", "q1"), ToastXml.Group)], platform.Removed);

        presenter.Dispose();
        Assert.Equal(1, platform.RemoveAllCalls);
        Assert.True(platform.Disposed);

        presenter.Show(Sample); // after exit: nothing
        presenter.Withdraw(Sample);
        Assert.Single(platform.Shown);
        Assert.Single(platform.Removed);
    }

    [Fact]
    public void A_click_on_a_Folio_toast_becomes_Activated_and_anything_else_is_ignored()
    {
        var platform = new FakePlatform();
        using var presenter = new WindowsToastPresenter(platform, new ListLogger());
        var clicks = new List<(string, string)>();
        presenter.Activated += (_, e) => clicks.Add((e.SessionId, e.ItemId));
        presenter.Show(Sample with { SessionId = "s/1", ItemId = "q 1" });

        platform.Shown[0].Activated(ToastXml.Launch("s/1", "q 1"));
        platform.Shown[0].Activated("");
        platform.Shown[0].Activated("https://example.com/");

        Assert.Equal([("s/1", "q 1")], clicks);
    }

    // ---- the switch (owner answer q54): off means no platform object at all ----

    [Fact]
    public void With_the_switch_off_no_presenter_or_platform_is_made_even_for_an_urgent_item()
    {
        int made = 0;
        var platform = new FakePlatform();
        using var lazy = new LazyToastPresenter(() =>
        {
            made++;
            return new WindowsToastPresenter(platform, new ListLogger());
        });
        var inbox = new Folio.ViewModels.Inbox.InboxViewModel(new InlineDispatcher());
        using var notifications = new InboxNotifications(inbox, lazy) { ToastsEnabled = false };
        Folio.Core.SessionBridge.IInboxSessionSink sink = ConnectSession(inbox);

        sink.Receive(new Folio.Core.SessionBridge.SessionItemAdd(
            "s-1", "q1", Folio.Core.SessionBridge.InboxItemKind.Question, "Urgent", "Body", [], null, null, Folio.Core.SessionBridge.InboxPriority.High, false));
        notifications.ToastsEnabled = true;
        notifications.ToastsEnabled = false; // nothing was shown: turning off calls nothing
        sink.End(Folio.Core.SessionBridge.InboxSessionEnd.Bye);

        Assert.Equal(0, made);
        Assert.False(lazy.IsCreated);
        Assert.Equal(0, platform.ReadSettingCalls);
        Assert.Empty(platform.Shown);
        Assert.Empty(platform.Removed);
        lazy.Dispose();
        Assert.Equal(0, platform.RemoveAllCalls); // exit takes nothing back either
        Assert.False(platform.Disposed);
    }

    [Fact]
    public void The_lazy_presenter_makes_the_real_one_at_the_first_toast_and_forwards_clicks()
    {
        int made = 0;
        var platform = new FakePlatform();
        var lazy = new LazyToastPresenter(() =>
        {
            made++;
            return new WindowsToastPresenter(platform, new ListLogger());
        });
        var clicks = new List<string>();
        lazy.Activated += (_, e) => clicks.Add(e.ItemId);

        lazy.Withdraw(Sample); // before any toast: nothing made, nothing called
        Assert.Equal(0, made);

        lazy.Show(Sample);
        lazy.Show(Sample with { ItemId = "q2" });
        Assert.Equal(1, made);
        Assert.Equal(2, platform.Shown.Count);
        platform.Shown[0].Activated(ToastXml.Launch("s-1", "q1"));
        Assert.Equal(["q1"], clicks);

        lazy.Withdraw(Sample);
        Assert.Single(platform.Removed);
        lazy.Dispose();
        Assert.Equal(1, platform.RemoveAllCalls);
        Assert.True(platform.Disposed);
    }

    private static Folio.Core.SessionBridge.IInboxSessionSink ConnectSession(Folio.ViewModels.Inbox.InboxViewModel inbox)
    {
        var hello = new Folio.Core.SessionBridge.SessionHello("s-1", "Work", @"C:\src", "test/1");
        Folio.Core.SessionBridge.InboxAttachResult result = ((Folio.Core.SessionBridge.IInboxHost)inbox)
            .AttachAsync(hello, new NullPeer(), CancellationToken.None).GetAwaiter().GetResult();
        return result.Sink!;
    }

    private sealed class NullPeer : Folio.Core.SessionBridge.IInboxSessionPeer
    {
        public Task SendAnswerAsync(Folio.Core.SessionBridge.SessionAnswer answer, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ReportAsync(Folio.Core.SessionBridge.SessionError error, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    // ---- the click's route ----

    [Fact]
    public async Task A_click_goes_through_the_UI_thread_into_the_launch_path_and_stops_after_dispose()
    {
        var presenter = new FakePresenter();
        var posted = new List<Action>();
        var dispatcher = new RecordingDispatcher(posted);
        var opened = new List<(string, string)>();
        var log = new ListLogger();
        var activation = new InboxToastActivation(presenter, dispatcher, e =>
        {
            opened.Add((e.SessionId, e.ItemId));
            return e.ItemId == "boom" ? Task.FromException(new InvalidOperationException("no window")) : Task.CompletedTask;
        }, log);

        presenter.Click("s-1", "q1");
        Assert.Empty(opened); // nothing runs on Windows' thread
        Action run = Assert.Single(posted);
        run();
        Assert.Equal([("s-1", "q1")], opened);

        presenter.Click("s-1", "boom");
        posted[1]();
        await Task.Yield();
        Assert.Contains(log.Lines, l => l.StartsWith("Error:", StringComparison.Ordinal));

        activation.Dispose();
        presenter.Click("s-1", "late");
        Assert.Equal(2, posted.Count);
        Assert.Equal(0, presenter.Subscribers);
    }

    // ---- the WinRT calls, short of showing anything ----

    [Fact]
    public void The_WinRT_toast_object_is_built_tagged_and_given_a_click_handler_without_being_shown()
    {
        Sta.Run(() =>
        {
            var clicks = new List<string>();
            WinRtToastPlatform.Shown shown = WinRtToastPlatform.Create(ToastXml.Build(Sample), "tag-1", ToastXml.Group, clicks.Add);
            try
            {
                Assert.Equal("tag-1", WinRtToastPlatform.ReadTag(shown));
                Assert.Equal(0, WinRtToastPlatform.InvokeHandler(shown, 0)); // the handler's Invoke slot, called as Windows would
                Assert.Equal([string.Empty], clicks);
            }
            finally
            {
                WinRtToastPlatform.Forget(shown);
            }
        });
    }

    [Fact]
    public void Invalid_toast_xml_fails_with_the_step_that_refused_it()
    {
        Sta.Run(() =>
        {
            ToastPlatformException ex = Assert.Throws<ToastPlatformException>(() => WinRtToastPlatform.Create("<toast>", "t", "g", _ => { }));
            Assert.Contains("LoadXml", ex.Message, StringComparison.Ordinal);
        });
    }

    // ---- what the code may not do ----

    [Fact]
    public void Nothing_in_the_shell_writes_an_AppUserModelId_registration_or_sets_the_process_id_itself()
    {
        // Owner decision q53: the id comes from Velopack's Start menu shortcut (and Velopack sets it for the process); Folio never
        // writes HKCU\Software\Classes\AppUserModelId and does not set the process id itself.
        string source = Path.Combine(FindRepoRoot(), "src");
        var offenders = Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(f => File.ReadLines(f)
                .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)) // documentation may name them
                .Any(line => Regex.IsMatch(line, @"Classes\\{1,2}AppUserModelId|SetCurrentProcessExplicitAppUserModelID|SetAppUserModelId\(", RegexOptions.CultureInvariant)))
            .Select(Path.GetFileName);
        Assert.Empty(offenders);
    }

    private static string FindRepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Folio.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (Folio.slnx) was not found above " + AppContext.BaseDirectory);
    }

    private sealed class FakePlatform : IToastPlatform
    {
        public sealed record ShownToast(string Xml, string Tag, string Group, Action<string> Activated);

        public ToastSetting Setting { get; set; } = ToastSetting.Enabled;

        public Exception? Failure { get; set; }

        public List<ShownToast> Shown { get; } = [];

        public List<(string Tag, string Group)> Removed { get; } = [];

        public int RemoveAllCalls { get; private set; }

        public bool Disposed { get; private set; }

        public int ReadSettingCalls { get; private set; }

        public ToastSetting ReadSetting()
        {
            ReadSettingCalls++;
            return Setting;
        }

        public void Show(string xml, string tag, string group, Action<string> activated)
        {
            if (Failure is { } failure)
            {
                throw failure;
            }

            Shown.Add(new ShownToast(xml, tag, group, activated));
        }

        public void Remove(string tag, string group)
        {
            if (Failure is { } failure)
            {
                throw failure;
            }

            Removed.Add((tag, group));
        }

        public void RemoveAll() => RemoveAllCalls++;

        public void Dispose() => Disposed = true;
    }

    private sealed class FakePresenter : IInboxToastPresenter
    {
        private EventHandler<InboxToastActivatedEventArgs>? _activated;

        public event EventHandler<InboxToastActivatedEventArgs>? Activated
        {
            add { _activated += value; Subscribers++; }
            remove { _activated -= value; Subscribers--; }
        }

        public int Subscribers { get; private set; }

        public void Show(InboxToast toast)
        {
        }

        public void Withdraw(InboxToast toast)
        {
        }

        public void Click(string session, string item) => _activated?.Invoke(this, new InboxToastActivatedEventArgs(session, item));
    }

    private sealed class RecordingDispatcher(List<Action> posted) : Folio.ViewModels.Shell.IUiDispatcher
    {
        public bool CheckAccess() => true;

        public void Post(Action action) => posted.Add(action);

        public Task InvokeAsync(Action action)
        {
            action();
            return Task.CompletedTask;
        }
    }

    private sealed class ListLogger : ILogger
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(logLevel + ": " + formatter(state, exception));
    }
}
