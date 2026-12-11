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
