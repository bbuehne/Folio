using System.Text;
using Folio.Core.Bridge.Protocol;
using TextEdit = Folio.Core.Documents.TextEdit;
using Folio.Core.Documents;
using Folio.Core.Preview;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// <see cref="HtmlPreviewSession"/> (SPEC 5.6; folio-7kw.6, ADR 0402-0405): what the isolated HTML view shows and when it
/// reloads, the per-document scripts toggle, the remote bar, and link following, without a WebView.
/// </summary>
public sealed class HtmlPreviewSessionTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeDispatcher _dispatcher = new();
    private readonly FakeTimeProvider _time = new();
    private readonly RecordingLauncher _launcher = new();
    private readonly RecordingOpener _opener = new();
    private readonly List<string> _remembered = [];
    private FakeLinkPrompt? _prompt = new();
    private bool _rememberWorks = true;
    private readonly List<HtmlViewState> _states = [];
    private EditorHostContext? _context;
    private HtmlPreviewSession? _session;

    public void Dispose()
    {
        _session?.Dispose();
        _dir.Dispose();
    }

    private HtmlPreviewSession Session => _session!;

    private string Folder => Path.Combine(_dir.Path, "site");

    private async Task<DocumentTabViewModel> StartAsync(string text = "<p>one</p>", FolioSettings? settings = null, bool untitled = false)
    {
        Directory.CreateDirectory(Folder);
        string path = Path.Combine(Folder, "index.html");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(text), TestContext.Current.CancellationToken);
        File.WriteAllText(Path.Combine(Folder, "other.html"), "<p>other</p>");
        DocumentTabViewModel tab;
        if (untitled)
        {
            tab = new DocumentTabViewModel(TextDocument.Create(text, DocumentEncoding.Utf8, LineEnding.Lf), _dialogs, untitledNumber: 1);
        }
        else
        {
            DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
            tab = new DocumentTabViewModel(load.Document!, _dialogs);
        }

        _context = new EditorHostContext(
            new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, settings ?? FolioSettings.Defaults, new CommandRegistry(), "en-US")
        {
            ExternalLauncher = _launcher,
            LinkConsent = _prompt is null ? null : new ExternalLinkConsent(_prompt, site => { _remembered.Add(site); return _rememberWorks; }),
            LinkOpener = _opener,
        };
        _session = new HtmlPreviewSession(tab, _context, _dispatcher, NullLogger.Instance, new HtmlPreviewSessionOptions { TimeProvider = _time });
        _session.StateChanged += (_, s) => _states.Add(s);
        return tab;
    }

    [Fact]
    public async Task First_state_points_at_the_document_on_its_folder_host()
    {
        DocumentTabViewModel tab = await StartAsync();
        HtmlViewState state = Session.State;
        Assert.Equal(UserContentHost.HostFor(Folder), state.Host);
        Assert.Equal(UserContentHost.DocumentUri(tab.FilePath), state.DocumentUri);
        Assert.True(state.ScriptsEnabled); // default on (SPEC 5.6)
        Assert.False(state.RemoteAllowed); // default off
        Assert.Null(state.Notice);
        Assert.Equal(1, state.Revision);
        Assert.False(Session.ScriptsDisabled);
        Assert.Equal("<p>one</p>"u8.ToArray(), Session.GetDocumentContent());
    }

    [Fact]
    public async Task Find_in_the_rendered_view_opens_the_sessions_find_bar_and_never_while_only_the_source_is_shown()
    {
        // folio-6ov, ADR 0824: the view finds with WebView2's own Find API; the session only holds the bar's state.
        DocumentTabViewModel tab = await StartAsync("<p>alpha beta alpha</p>");
        var sent = new List<Folio.ViewModels.Search.HtmlFindCommand>();
        Session.Find.CommandRequested += (_, c) => sent.Add(c);

        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Raw;
        tab.RunFind(Folio.ViewModels.Search.FindAction.Find, Folio.ViewModels.Focus.FocusRegion.Preview);
        Assert.False(Session.Find.IsOpen);

        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered;
        tab.RunFind(Folio.ViewModels.Search.FindAction.Find, "alpha");
        Assert.True(Session.Find.IsOpen);
        Assert.Equal("alpha", Session.Find.Query);
        Assert.Equal(
            [Folio.ViewModels.Search.HtmlFindOperation.Start, Folio.ViewModels.Search.HtmlFindOperation.FocusInput],
            sent.Select(c => c.Operation));

        Session.Dispose();
        Assert.False(Session.Find.IsOpen); // closed with the session
    }

    [Fact]
    public async Task An_outline_heading_reveal_asks_the_view_to_scroll_only_while_the_rendered_view_is_shown()
    {
        // folio-y2u.7, ADR 0533: the view gets only the heading's position, never text from the page.
        DocumentTabViewModel tab = await StartAsync("<h1>A</h1><h2>B</h2><h2>C</h2>");
        var asked = new List<int>();
        Session.HeadingRevealRequested += (_, index) => asked.Add(index);

        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Raw; // only the editor is shown: the hidden view is not moved
        tab.RequestPreviewHeadingReveal(2, 1);
        Assert.Empty(asked);

        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Split;
        tab.RequestPreviewHeadingReveal(2, 1);
        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered;
        tab.RequestPreviewHeadingReveal(0, 1);
        Assert.Equal([2, 0], asked);

        Session.Dispose();
        tab.RequestPreviewHeadingReveal(1, 1);
        Assert.Equal([2, 0], asked);
    }

    [Fact]
    public async Task Untitled_document_shows_a_notice_and_no_uri()
    {
        await StartAsync(untitled: true);
        Assert.Null(Session.State.DocumentUri);
        Assert.NotNull(Session.Notice);
    }

    [Fact]
    public async Task Edits_reload_once_after_the_pause_and_serve_the_buffer()
    {
        DocumentTabViewModel tab = await StartAsync();
        tab.ApplyEdits([new TextEdit(1, 4, 1, 7, "two")]);
        tab.ApplyEdits([new TextEdit(1, 4, 1, 7, "six")]);
        Assert.Equal(1, Session.State.Revision); // not on every keystroke
        Assert.Equal(1, _time.ActiveTimers);
        _time.Advance(TimeSpan.FromMilliseconds(699));
        Assert.Equal(1, Session.State.Revision);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(2, Session.State.Revision);
        Assert.Equal("<p>six</p>"u8.ToArray(), Session.GetDocumentContent());
        Assert.Single(_states); // one reload for the two edits (the first state came before the test subscribed)
    }

    [Fact]
    public async Task External_reload_reloads_at_once()
    {
        DocumentTabViewModel tab = await StartAsync();
        string path = tab.FilePath!;
        await File.WriteAllBytesAsync(path, "<p>changed on disk</p>"u8.ToArray(), TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        tab.ApplyReload(load.Document!);
        Assert.Equal(2, Session.State.Revision);
        Assert.Equal("<p>changed on disk</p>"u8.ToArray(), Session.GetDocumentContent());
    }

    // ---- Size gate for live reloads (folio-8gx.9) -------------------------------------------------------------------------

    private const long SmallLimit = LargeFileSettings.MinPreviewThresholdBytes; // 64 KiB

    private static FolioSettings WithLimit(long bytes) =>
        FolioSettings.Defaults with { LargeFile = FolioSettings.Defaults.LargeFile with { PreviewThresholdBytes = bytes } };

    private static string Big => "<p>" + new string('x', (int)SmallLimit) + "</p>"; // above 64 KiB

    private async Task<DocumentTabViewModel> ReloadFromDiskAsync(DocumentTabViewModel tab, string text)
    {
        await File.WriteAllBytesAsync(tab.FilePath!, Encoding.UTF8.GetBytes(text), TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(tab.FilePath!, cancellationToken: TestContext.Current.CancellationToken);
        tab.ApplyReload(load.Document!);
        return tab;
    }

    [Fact]
    public async Task Typing_past_the_limit_pauses_live_reload_with_a_notice_and_shrinking_resumes_it()
    {
        DocumentTabViewModel tab = await StartAsync(settings: WithLimit(SmallLimit));
        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered;
        Assert.Null(Session.Notice);

        tab.ApplyEdits([new TextEdit(1, 4, 1, 7, new string('y', (int)SmallLimit))]);
        _time.Advance(TimeSpan.FromMilliseconds(700));
        Assert.Equal(1, Session.State.Revision); // not reloaded
        Assert.True(Session.State.LiveReloadPaused);
        Assert.Equal("<p>one</p>"u8.ToArray(), Session.GetDocumentContent()); // the page keeps the text it showed
        Assert.Equal(
            "Live reload is paused: this document is larger than 64 KB (setting largeFile.previewThresholdBytes). The view shows an earlier version; Reload shows the current text.",
            Session.Notice);
        Assert.Equal(1, _states[^1].Revision); // the paused state was announced without a new revision

        // More typing while paused: still no reload.
        tab.ApplyEdits([new TextEdit(1, 4, 1, 4, "z")]);
        _time.Advance(TimeSpan.FromMilliseconds(700));
        Assert.Equal(1, Session.State.Revision);

        // Back at or below the limit: reloads by itself, as the Markdown preview comes back.
        tab.ApplyEdits([new TextEdit(1, 4, 1, 4 + 1 + (int)SmallLimit, "two")]);
        _time.Advance(TimeSpan.FromMilliseconds(700));
        Assert.Equal(2, Session.State.Revision);
        Assert.False(Session.State.LiveReloadPaused);
        Assert.Null(Session.Notice);
        Assert.Equal("<p>two</p>"u8.ToArray(), Session.GetDocumentContent());
    }

    [Fact]
    public async Task A_change_from_disk_past_the_limit_pauses_and_reload_shows_the_current_text()
    {
        DocumentTabViewModel tab = await StartAsync(settings: WithLimit(SmallLimit));
        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Split;
        string big = Big;
        await ReloadFromDiskAsync(tab, big);
        Assert.Equal(1, Session.State.Revision);
        Assert.True(Session.State.LiveReloadPaused);
        Assert.Equal("<p>one</p>"u8.ToArray(), Session.GetDocumentContent());

        Session.ReloadCommand.Execute(null); // explicit: draws the large page
        Assert.Equal(2, Session.State.Revision);
        Assert.False(Session.State.LiveReloadPaused);
        Assert.Null(Session.Notice);
        Assert.Equal(Encoding.UTF8.GetBytes(big), Session.GetDocumentContent());

        // The page now shows the large text; the next large change pauses again.
        await ReloadFromDiskAsync(tab, big + "<p>more</p>");
        Assert.Equal(2, Session.State.Revision);
        Assert.True(Session.State.LiveReloadPaused);
    }

    [Fact]
    public async Task The_limit_is_measured_in_utf8_bytes_like_the_page()
    {
        // 30,000 U+00E9 characters are 60,000 bytes (under 64 KiB); 33,000 are 66,000 (over). Lengths in UTF-16 are both under.
        DocumentTabViewModel tab = await StartAsync(settings: WithLimit(SmallLimit));
        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered;
        await ReloadFromDiskAsync(tab, new string('é', 30_000));
        Assert.Equal(2, Session.State.Revision);
        Assert.False(Session.State.LiveReloadPaused);
        await ReloadFromDiskAsync(tab, new string('é', 33_000));
        Assert.Equal(2, Session.State.Revision);
        Assert.True(Session.State.LiveReloadPaused);
    }

    [Fact]
    public async Task The_raw_view_is_not_gated_and_showing_the_view_again_loads_the_current_text()
    {
        DocumentTabViewModel tab = await StartAsync(settings: WithLimit(SmallLimit)); // tabs start Raw
        string big = Big;
        await ReloadFromDiskAsync(tab, big);
        Assert.Equal(2, Session.State.Revision); // hidden view: no load happens until it is shown, so nothing to spare
        Assert.False(Session.State.LiveReloadPaused);

        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered;
        await ReloadFromDiskAsync(tab, big + "<p>a</p>");
        Assert.Equal(2, Session.State.Revision);
        Assert.True(Session.State.LiveReloadPaused);

        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Split; // shown both before and after: no load
        Assert.Equal(2, Session.State.Revision);
        Assert.True(Session.State.LiveReloadPaused);

        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Raw;
        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered; // choosing the view again asks for the current text
        Assert.Equal(3, Session.State.Revision);
        Assert.False(Session.State.LiveReloadPaused);
        Assert.Equal(Encoding.UTF8.GetBytes(big + "<p>a</p>"), Session.GetDocumentContent());
    }

    [Fact]
    public async Task Raising_the_limit_resumes_and_a_scripts_toggle_loads_the_current_text()
    {
        DocumentTabViewModel tab = await StartAsync(settings: WithLimit(SmallLimit));
        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered;
        string big = Big;
        await ReloadFromDiskAsync(tab, big);
        Assert.True(Session.State.LiveReloadPaused);

        _context!.UpdateSettings(WithLimit(SmallLimit * 2)); // unrelated to html.*: still re-evaluated
        Assert.Equal(2, Session.State.Revision);
        Assert.False(Session.State.LiveReloadPaused);
        Assert.Equal(Encoding.UTF8.GetBytes(big), Session.GetDocumentContent());

        _context.UpdateSettings(WithLimit(SmallLimit));
        await ReloadFromDiskAsync(tab, big + "<p>b</p>");
        Assert.True(Session.State.LiveReloadPaused);
        Session.ScriptsDisabled = true; // a user action that reloads anyway: loads what the buffer holds now
        Assert.Equal(3, Session.State.Revision);
        Assert.False(Session.State.LiveReloadPaused);
        Assert.Equal(Encoding.UTF8.GetBytes(big + "<p>b</p>"), Session.GetDocumentContent());
    }

    [Theory]
    [InlineData(65536L, "64 KB")]
    [InlineData(5L * 1024 * 1024, "5 MB")]
    [InlineData(1572864L, "1.5 MB")]
    [InlineData(1101005L, "1.1 MB")]
    [InlineData(1L << 40, "1048576 MB")]
    public void The_limit_is_formatted_like_the_markdown_preview_notice(long bytes, string expected)
    {
        Assert.Equal(expected, HtmlPreviewSession.FormatLimit(bytes));
    }

    [Fact]
    public async Task Disable_scripts_is_per_document_and_stores_only_a_difference_from_the_default()
    {
        DocumentTabViewModel tab = await StartAsync();
        Session.ScriptsDisabled = true;
        Assert.False(tab.HtmlScriptsOverride);
        Assert.False(Session.State.ScriptsEnabled);
        Assert.Equal(2, Session.State.Revision); // reloads

        Session.ToggleScriptsCommand.Execute(null);
        Assert.Null(tab.HtmlScriptsOverride); // equal to the default: follows the default again
        Assert.True(Session.State.ScriptsEnabled);
        Assert.Equal(3, Session.State.Revision);
    }

    [Fact]
    public async Task Global_scripts_default_applies_live_unless_the_document_chose()
    {
        DocumentTabViewModel tab = await StartAsync();
        FolioSettings off = FolioSettings.Defaults with { Html = FolioSettings.Defaults.Html with { ScriptsEnabledByDefault = false } };
        _context!.UpdateSettings(off);
        Assert.False(Session.State.ScriptsEnabled);
        Assert.True(Session.ScriptsDisabled);

        Session.ScriptsDisabled = false; // differs from the new default: stored
        Assert.True(tab.HtmlScriptsOverride);
        _context.UpdateSettings(FolioSettings.Defaults);
        Assert.True(Session.State.ScriptsEnabled);
    }

    [Fact]
    public async Task Remote_bar_counts_refusals_and_load_remote_allows_this_document_only()
    {
        DocumentTabViewModel tab = await StartAsync();
        Assert.False(Session.IsRemoteBarVisible);
        Session.NoteBlockedRemote("https://example.com/a.png");
        Session.NoteBlockedRemote("https://example.com/b.png");
        Assert.Equal(2, Session.BlockedRemoteCount);
        Assert.True(Session.IsRemoteBarVisible);
        Assert.Contains("2 requests", Session.RemoteBarText, StringComparison.Ordinal);

        Session.LoadRemoteCommand.Execute(null);
        Assert.True(tab.RemoteContentAllowed);
        Assert.True(Session.State.RemoteAllowed);
        Assert.Equal(0, Session.BlockedRemoteCount);
        Assert.False(Session.IsRemoteBarVisible);
        Session.NoteBlockedRemote("https://example.com/c.png"); // nothing is refused for remote reasons any more
        Assert.Equal(0, Session.BlockedRemoteCount);
    }

    [Fact]
    public async Task Html_remote_setting_is_separate_from_the_markdown_one()
    {
        await StartAsync(settings: FolioSettings.Defaults with { Markdown = FolioSettings.Defaults.Markdown with { AllowRemoteContent = true } });
        Assert.False(Session.State.RemoteAllowed);
        _context!.UpdateSettings(FolioSettings.Defaults with { Html = FolioSettings.Defaults.Html with { AllowRemoteContent = true } });
        Assert.True(Session.State.RemoteAllowed);
    }

    [Fact]
    public async Task External_links_need_a_gesture_and_are_rate_limited()
    {
        await StartAsync();
        _prompt!.Answer = ExternalLinkChoice.Open; // the prompt has its own tests below
        var url = new Uri("https://example.com/page");
        Assert.Equal(HtmlLinkOutcome.Refused, await Session.FollowLinkAsync(url, UserNavigationAction.OpenExternal, isUserInitiated: false));
        Assert.Empty(_launcher.Opened);
        Assert.Equal(HtmlLinkOutcome.OpenedExternally, await Session.FollowLinkAsync(url, UserNavigationAction.OpenExternal, isUserInitiated: true));
        Assert.Equal(HtmlLinkOutcome.Refused, await Session.FollowLinkAsync(url, UserNavigationAction.OpenExternal, isUserInitiated: true));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HtmlLinkOutcome.OpenedExternally, await Session.FollowLinkAsync(url, UserNavigationAction.OpenExternal, isUserInitiated: true));
        Assert.Equal([url, url], _launcher.Opened);
        Assert.Equal(HtmlLinkOutcome.Refused, await Session.FollowLinkAsync(url, UserNavigationAction.Block, isUserInitiated: true));
    }

    private Task<HtmlLinkOutcome> ClickAsync(string url) =>
        Session.FollowLinkAsync(new Uri(url), UserNavigationAction.OpenExternal, isUserInitiated: true);

    [Fact]
    public async Task A_link_opens_only_after_the_user_agreed_to_the_address_shown()
    {
        DocumentTabViewModel tab = await StartAsync();
        _prompt!.Answer = ExternalLinkChoice.Cancel;
        Assert.Equal(HtmlLinkOutcome.Refused, await ClickAsync("https://example.com/?q=text#x"));
        Assert.Empty(_launcher.Opened);
        ExternalLinkRequest asked = Assert.Single(_prompt.Asked);
        Assert.Equal("https://example.com", asked.Heading);
        Assert.Equal("https://example.com/?q=text#x", asked.Address);
        Assert.Equal("Always open links to https://example.com", asked.AlwaysLabel);
        Assert.Contains(tab.Title, asked.Message, StringComparison.Ordinal);

        _time.Advance(ExternalLinkGate.QuietAfterCancel);
        _prompt.Answer = ExternalLinkChoice.Open;
        Assert.Equal(HtmlLinkOutcome.OpenedExternally, await ClickAsync("https://example.com/?q=text#x"));
        Assert.Equal("https://example.com/?q=text#x", _launcher.Opened.Single().AbsoluteUri);
        Assert.Empty(_remembered);
    }

    [Fact]
    public async Task Without_a_prompt_no_link_leaves_folio()
    {
        _prompt = null;
        await StartAsync();
        Assert.Equal(HtmlLinkOutcome.Refused, await ClickAsync("https://example.com/"));
        Assert.Empty(_launcher.Opened);
    }

    [Fact]
    public async Task After_a_cancel_the_document_is_quiet_for_a_while_and_says_so()
    {
        await StartAsync();
        _prompt!.Answer = ExternalLinkChoice.Cancel;
        await ClickAsync("https://example.com/");
        Assert.Null(Session.Notice);
        _time.Advance(ExternalLinkGate.QuietAfterCancel - TimeSpan.FromSeconds(1));
        Assert.Equal(HtmlLinkOutcome.Refused, await ClickAsync("https://other.example/"));
        Assert.Single(_prompt.Asked);
        Assert.Contains("ignored", Session.Notice, StringComparison.Ordinal);

        _time.Advance(ExternalLinkGate.QuietAfterCancel);
        Assert.Null(Session.Notice);
        await ClickAsync("https://other.example/");
        Assert.Equal(2, _prompt.Asked.Count);
    }

    [Fact]
    public async Task One_prompt_at_a_time_and_links_that_arrive_meanwhile_are_dropped()
    {
        await StartAsync();
        string host = Session.State.Host!;
        var answer = new TaskCompletionSource<ExternalLinkChoice>();
        _prompt!.Pending = answer.Task;
        Task<HtmlLinkOutcome> first = ClickAsync("https://example.com/1");
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(HtmlLinkOutcome.Refused, await ClickAsync("https://example.com/2"));
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(HtmlLinkOutcome.Refused, await Session.FollowLinkAsync(new Uri($"https://{host}/other.html"), UserNavigationAction.OpenInFolio, isUserInitiated: true));
        Assert.Empty(_opener.Opened);

        answer.SetResult(ExternalLinkChoice.Open);
        Assert.Equal(HtmlLinkOutcome.OpenedExternally, await first);
        Assert.Equal(HtmlLinkOutcome.Refused, await ClickAsync("https://example.com/3")); // the second starts again at the answer
        Assert.Equal("https://example.com/1", _launcher.Opened.Single().AbsoluteUri);
        Assert.Single(_prompt.Asked);
    }

    [Fact]
    public async Task Always_stores_the_exact_site_and_later_links_to_it_open_without_asking()
    {
        await StartAsync();
        _prompt!.Answer = ExternalLinkChoice.AlwaysOpenSite;
        Assert.Equal(HtmlLinkOutcome.OpenedExternally, await ClickAsync("https://example.com:8443/a"));
        Assert.Equal(["https://example.com:8443"], _remembered);

        _context!.UpdateSettings(FolioSettings.Defaults with { Html = FolioSettings.Defaults.Html with { OpenLinksWithoutAsking = [.. _remembered] } });
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HtmlLinkOutcome.OpenedExternally, await ClickAsync("https://example.com:8443/b"));
        Assert.Single(_prompt.Asked);
        Assert.Equal(HtmlLinkOutcome.Refused, await ClickAsync("https://example.com:8443/c")); // still at most one a second

        _prompt.Answer = ExternalLinkChoice.Cancel;
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HtmlLinkOutcome.Refused, await ClickAsync("http://example.com:8443/b"));
        Assert.Equal(2, _prompt.Asked.Count);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HtmlLinkOutcome.OpenedExternally, await ClickAsync("https://example.com:8443/d")); // the quiet time is about asking
    }

    [Fact]
    public async Task A_site_that_cannot_be_saved_is_still_opened_once_and_the_view_says_so()
    {
        await StartAsync();
        _rememberWorks = false;
        _prompt!.Answer = ExternalLinkChoice.AlwaysOpenSite;
        Assert.Equal(HtmlLinkOutcome.OpenedExternally, await ClickAsync("https://example.com/"));
        Assert.Contains("could not be added", Session.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_mail_link_is_always_asked_about_and_offers_no_always()
    {
        await StartAsync();
        _prompt!.Answer = ExternalLinkChoice.Open;
        Assert.Equal(HtmlLinkOutcome.OpenedExternally, await ClickAsync("mailto:a@example.com?body=secret"));
        ExternalLinkRequest asked = Assert.Single(_prompt.Asked);
        Assert.Null(asked.AlwaysLabel);
        Assert.Equal("a@example.com", asked.Heading);
        Assert.Contains("body", asked.Message, StringComparison.Ordinal);
        Assert.Contains("body=secret", asked.Address, StringComparison.Ordinal);
        _time.Advance(TimeSpan.FromSeconds(1));
        await ClickAsync("mailto:a@example.com");
        Assert.Equal(2, _prompt.Asked.Count);
        Assert.Empty(_remembered);
    }

    [Fact]
    public async Task A_tab_closed_while_the_prompt_is_open_opens_nothing()
    {
        await StartAsync();
        var answer = new TaskCompletionSource<ExternalLinkChoice>();
        _prompt!.Pending = answer.Task;
        Task<HtmlLinkOutcome> link = ClickAsync("https://example.com/");
        Session.Dispose();
        answer.SetResult(ExternalLinkChoice.Open);
        Assert.Equal(HtmlLinkOutcome.Refused, await link);
        Assert.Empty(_launcher.Opened);
    }

    [Fact]
    public async Task A_link_to_a_file_of_the_folder_that_carries_more_than_its_name_is_not_followed()
    {
        await StartAsync();
        string host = Session.State.Host!;
        Uri document = Session.State.DocumentUri!;
        Assert.Equal(UserNavigationAction.Block, UserContentPolicy.ClassifyNavigation($"https://{host}/other.html?data", document));
        await Session.FollowLinkAsync(new Uri($"https://{host}/other.html#data"), UserNavigationAction.OpenInFolio, isUserInitiated: true);
        Assert.Equal(Path.Combine(Folder, "other.html"), _opener.Opened.Single().Path, ignoreCase: true); // only an existing file's path
        Assert.Empty(_prompt!.Asked);
    }

    [Fact]
    public void Remembering_a_site_adds_its_one_form_once_and_never_overfills_the_list()
    {
        using var h = new SettingsHarness();
        Assert.True(ExternalLinkSites.Remember(h.Store, "https://Example.com/"));
        Assert.True(ExternalLinkSites.Remember(h.Store, "https://example.com"));
        Assert.Equal(["https://example.com"], h.Store.Current.Html.OpenLinksWithoutAsking);
        Assert.False(ExternalLinkSites.Remember(h.Store, "mailto:a@example.com"));

        h.Store.Update(s => s with { Html = s.Html with { OpenLinksWithoutAsking = StringListSetting.From(Enumerable.Range(0, ExternalLink.MaxSites).Select(i => $"https://s{i}.example")) } });
        Assert.False(ExternalLinkSites.Remember(h.Store, "https://one-more.example"));
        Assert.Equal(ExternalLink.MaxSites, h.Store.Current.Html.OpenLinksWithoutAsking.Count);
    }

    [Fact]
    public async Task Same_folder_links_open_in_folio_and_others_are_refused()
    {
        DocumentTabViewModel tab = await StartAsync();
        string host = Session.State.Host!;
        Assert.Equal(HtmlLinkOutcome.OpenedInFolio, await Session.FollowLinkAsync(new Uri($"https://{host}/other.html#x"), UserNavigationAction.OpenInFolio, isUserInitiated: true));
        Assert.Equal(Path.Combine(Folder, "other.html"), _opener.Opened.Single().Path, ignoreCase: true);
        Assert.Same(tab, _opener.Opened.Single().From);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HtmlLinkOutcome.Refused, await Session.FollowLinkAsync(new Uri($"https://{host}/%2e%2e/secret.html"), UserNavigationAction.OpenInFolio, isUserInitiated: true));
        Assert.Single(_opener.Opened);
    }

    [Fact]
    public async Task Reload_and_dispose()
    {
        DocumentTabViewModel tab = await StartAsync();
        Session.ReloadCommand.Execute(null);
        Assert.Equal(2, Session.State.Revision);
        Session.Dispose();
        Session.Reload();
        tab.HtmlScriptsOverride = false;
        Assert.Equal(2, Session.State.Revision);
    }

    [Fact]
    public async Task The_view_follows_the_tab_zoom_and_its_own_zoom_becomes_the_tab_zoom()
    {
        // folio-4x5.16, ADR 0734: one zoom per tab, the HTML view included.
        DocumentTabViewModel tab = await StartAsync();
        tab.DefaultZoom = 1.25;
        Assert.Equal(1.25, Session.Zoom);
        var zooms = new List<double>();
        Session.ZoomChanged += (_, z) => zooms.Add(z);

        tab.ZoomIn();
        Assert.Equal([1.5], zooms);
        Assert.Equal(1.5, Session.Zoom);

        Session.ReportViewZoom(2.0); // Ctrl+wheel in the page
        Assert.Equal(2.0, tab.ContentZoom);
        Assert.Equal([1.5, 2.0], zooms);

        Session.ReportViewZoom(2.0004); // the same zoom: nothing changes
        Session.ReportViewZoom(double.NaN);
        Session.ReportViewZoom(0);
        Assert.Equal([1.5, 2.0], zooms);

        Session.ReportViewZoom(1.25); // back to the setting: the tab follows it again
        Assert.Null(tab.ContentZoom);
    }

    private sealed class FakeLinkPrompt : IExternalLinkPrompt
    {
        public List<ExternalLinkRequest> Asked { get; } = [];

        public ExternalLinkChoice Answer { get; set; }

        public Task<ExternalLinkChoice>? Pending { get; set; }

        public Task<ExternalLinkChoice> AskAsync(ExternalLinkRequest request)
        {
            Asked.Add(request);
            return Pending ?? Task.FromResult(Answer);
        }
    }

    private sealed class RecordingLauncher : IExternalLauncher
    {
        public List<Uri> Opened { get; } = [];

        public bool TryOpen(Uri uri)
        {
            Opened.Add(uri);
            return true;
        }
    }

    private sealed class RecordingOpener : IDocumentLinkOpener
    {
        public List<(DocumentTabViewModel From, string Path)> Opened { get; } = [];

        public Task<LinkOpenOutcome> OpenLinkedDocumentAsync(DocumentTabViewModel from, string path)
        {
            Opened.Add((from, path));
            return Task.FromResult(LinkOpenOutcome.Document);
        }
    }
}
