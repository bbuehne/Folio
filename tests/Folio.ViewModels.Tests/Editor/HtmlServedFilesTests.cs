using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Preview;
using Folio.Core.Settings;
using Folio.Core.Watching;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;
using TextEdit = Folio.Core.Documents.TextEdit;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// The HTML view follows files its page loaded (folio-7kw.9, ADR 0402 addendum): the served set per load, the debounce and its cap,
/// the file cap, the tab's watch mode (Live reloads, Monitored shows the notice, Static watches nothing), and the reset on a new load.
/// </summary>
public sealed class HtmlServedFilesTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeDispatcher _dispatcher = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeFolderWatcher _watcher = new();
    private readonly List<HtmlViewState> _states = [];
    private HtmlPreviewSession? _session;

    public void Dispose()
    {
        _session?.Dispose();
        _dir.Dispose();
    }

    private HtmlPreviewSession Session => _session!;

    private string Folder => Path.Combine(_dir.Path, "site");

    private string Css => Path.Combine(Folder, "style.css");

    private string Js => Path.Combine(Folder, "app.js");

    private async Task<DocumentTabViewModel> StartAsync(WatchMode mode = WatchMode.Live, HtmlPreviewSessionOptions? options = null, bool withWatcher = true, FolioSettings? settings = null)
    {
        Directory.CreateDirectory(Folder);
        string path = Path.Combine(Folder, "index.html");
        await File.WriteAllBytesAsync(path, "<link rel=stylesheet href=style.css><p>one</p>"u8.ToArray(), TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        var tab = new DocumentTabViewModel(load.Document!, _dialogs) { WatchMode = mode };
        var context = new EditorHostContext(
            new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, settings ?? FolioSettings.Defaults, new CommandRegistry(), "en-US")
        {
            HtmlServedFiles = withWatcher ? _watcher : null,
        };
        _session = new HtmlPreviewSession(tab, context, _dispatcher, NullLogger.Instance, (options ?? new HtmlPreviewSessionOptions()) with { TimeProvider = _time });
        _session.StateChanged += (_, s) => _states.Add(s);
        return tab;
    }

    private void Serve(params string[] paths)
    {
        foreach (string path in paths)
        {
            Session.NoteServedFile(Session.State.Revision, path);
        }
    }

    [Fact]
    public async Task Live_reloads_once_after_a_pause_when_a_loaded_file_changes()
    {
        await StartAsync();
        Serve(Css, Js);
        Assert.Equal(2, Session.WatchedFileCount);
        Assert.Single(_watcher.Active); // one folder, one watch

        _watcher.Raise(Css);
        _time.Advance(TimeSpan.FromMilliseconds(200));
        _watcher.Raise(Js); // a second file soon after: joined into the same reload
        _time.Advance(TimeSpan.FromMilliseconds(299));
        Assert.Equal(1, Session.State.Revision);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(2, Session.State.Revision);
        Assert.Single(_states);
        Assert.Null(Session.Notice);

        // The new load starts an empty set: the page asks for its files again.
        Assert.Equal(0, Session.WatchedFileCount);
        Assert.Empty(_watcher.Active);
    }

    [Fact]
    public async Task Changes_that_keep_coming_reload_at_most_the_cap_after_the_first()
    {
        await StartAsync();
        Serve(Css);
        DateTimeOffset start = _time.GetUtcNow();
        for (int i = 0; i < 9; i++) // every 250 ms for 2.25 s: never 300 ms of quiet
        {
            _watcher.Raise(Css);
            _time.Advance(TimeSpan.FromMilliseconds(250));
            if (Session.State.Revision > 1)
            {
                break;
            }
        }

        Assert.Equal(2, Session.State.Revision);
        Assert.Equal(TimeSpan.FromSeconds(2), new HtmlPreviewSessionOptions().ServedFileMaxDelay);
        Assert.Equal(start + TimeSpan.FromSeconds(2), _time.GetUtcNow()); // the cap, not the quiet period
    }

    [Fact]
    public async Task A_file_of_an_older_load_or_outside_the_set_is_ignored()
    {
        await StartAsync();
        Session.NoteServedFile(Session.State.Revision - 1, Css); // a request of the page being replaced
        Assert.Equal(0, Session.WatchedFileCount);

        Serve(Css);
        _watcher.Raise(Path.Combine(Folder, "other.css")); // a sibling the page did not load
        _watcher.Raise(Path.Combine(Folder, "index.html")); // the document itself: the tab reloads it, not this
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(1, Session.State.Revision);
    }

    [Fact]
    public async Task Monitored_shows_the_notice_and_Reload_loads_and_clears_it()
    {
        await StartAsync(WatchMode.Monitored);
        Serve(Css);
        _watcher.Raise(Css);
        _time.Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(1, Session.State.Revision);
        Assert.Equal("style.css, which this page loaded, changed on disk. Reload shows it.", Session.Notice);

        Session.ReloadCommand.Execute(null);
        Assert.Equal(2, Session.State.Revision);
        Assert.Null(Session.Notice);
    }

    [Fact]
    public async Task Static_watches_nothing_and_Live_watches_again()
    {
        DocumentTabViewModel tab = await StartAsync(WatchMode.Static);
        Serve(Css);
        Assert.Equal(1, Session.WatchedFileCount); // collected
        Assert.Empty(_watcher.Active);              // not watched
        _watcher.RaiseOnAll(Css);
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(1, Session.State.Revision);
        Assert.Null(Session.Notice);

        tab.WatchMode = WatchMode.Live;
        Assert.Single(_watcher.Active);
        _watcher.Raise(Css);
        _time.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal(2, Session.State.Revision);
    }

    [Fact]
    public async Task Live_to_Monitored_stops_the_waiting_reload_and_shows_the_notice_and_back_to_Live_loads_it()
    {
        DocumentTabViewModel tab = await StartAsync();
        Serve(Css);
        _watcher.Raise(Css);
        tab.WatchMode = WatchMode.Monitored;
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(1, Session.State.Revision);
        Assert.NotNull(Session.Notice);

        tab.WatchMode = WatchMode.Live;
        Assert.Equal(2, Session.State.Revision);
        Assert.Null(Session.Notice);
    }

    [Fact]
    public async Task On_hold_a_changed_data_file_waits_and_ending_the_hold_loads_it()
    {
        DocumentTabViewModel tab = await StartAsync();
        Serve(Css);
        _watcher.Raise(Css);
        tab.SetHold(true); // also stops the reload that was about to happen (ADR 0872)
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(1, Session.State.Revision);
        Assert.NotNull(Session.Notice);

        tab.SetHold(false);
        Assert.Equal(2, Session.State.Revision);
        Assert.Null(Session.Notice);
    }

    [Fact]
    public async Task Static_with_a_reload_waiting_keeps_the_change_as_the_notice()
    {
        DocumentTabViewModel tab = await StartAsync();
        Serve(Css);
        _watcher.Raise(Css);
        tab.WatchMode = WatchMode.Static;
        Assert.Empty(_watcher.Active);
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(1, Session.State.Revision);
        Assert.NotNull(Session.Notice);
    }

    [Fact]
    public async Task Files_past_the_cap_are_not_watched()
    {
        await StartAsync(options: new HtmlPreviewSessionOptions { MaxServedFiles = 2 });
        string extra = Path.Combine(Folder, "extra.png");
        Serve(Css, Js, extra);
        Assert.Equal(2, Session.WatchedFileCount);

        _watcher.Raise(extra);
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(1, Session.State.Revision);
    }

    [Fact]
    public async Task A_new_load_for_another_reason_forgets_the_set_and_the_waiting_change()
    {
        DocumentTabViewModel tab = await StartAsync();
        Serve(Css);
        _watcher.Raise(Css);
        await File.WriteAllBytesAsync(tab.FilePath!, "<p>two</p>"u8.ToArray(), TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(tab.FilePath!, cancellationToken: TestContext.Current.CancellationToken);
        tab.ApplyReload(load.Document!); // the document changed on disk: reloads at once
        Assert.Equal(2, Session.State.Revision);
        Assert.Equal(0, Session.WatchedFileCount);

        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(2, Session.State.Revision); // the waiting reload was for the page that is gone
    }

    [Fact]
    public async Task Live_while_live_reload_is_paused_shows_the_notice_instead()
    {
        long limit = LargeFileSettings.MinPreviewThresholdBytes;
        DocumentTabViewModel tab = await StartAsync(settings: FolioSettings.Defaults with
        {
            LargeFile = FolioSettings.Defaults.LargeFile with { PreviewThresholdBytes = limit },
        });
        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered;
        Serve(Css);
        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, new string('y', (int)limit))]);
        _time.Advance(TimeSpan.FromMilliseconds(700));
        Assert.True(Session.State.LiveReloadPaused);

        _watcher.Raise(Css);
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(1, Session.State.Revision);
        Assert.StartsWith("Live reload is paused", Session.Notice, StringComparison.Ordinal); // the pause's notice comes first
    }

    [Fact]
    public async Task Without_a_watcher_nothing_is_collected()
    {
        await StartAsync(withWatcher: false);
        Serve(Css);
        Assert.Equal(0, Session.WatchedFileCount);
    }

    [Fact]
    public async Task Dispose_stops_the_watches()
    {
        await StartAsync();
        Serve(Css);
        Session.Dispose();
        Assert.Empty(_watcher.Active);
    }

    private sealed class FakeFolderWatcher : IFolderEntryWatcher
    {
        private readonly List<(string Folder, Action<string> Callback)> _all = [];

        public List<(string Folder, Action<string> Callback)> Active { get; } = [];

        public IDisposable WatchChildren(string folder, Action<string> onChanged)
        {
            var entry = (PathPolicy.Normalize(folder), onChanged);
            Active.Add(entry);
            _all.Add(entry);
            return new Handle(() => Active.Remove(entry));
        }

        public void Raise(string path)
        {
            string folder = Path.GetDirectoryName(PathPolicy.Normalize(path))!;
            foreach ((_, Action<string> callback) in Active.Where(a => string.Equals(a.Folder, folder, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                callback(path);
            }
        }

        public void RaiseOnAll(string path)
        {
            foreach ((_, Action<string> callback) in _all.ToList())
            {
                callback(path);
            }
        }

        private sealed class Handle(Action dispose) : IDisposable
        {
            public void Dispose() => dispose();
        }
    }
}
