using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>A changed shortcut reaches an open page and decides at once what the page may run (folio-cb6, ADR 0866).</summary>
public sealed class BridgeSessionShortcutsTests : IAsyncDisposable
{
    private readonly TestUiThread _ui = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private readonly List<string> _executed = [];
    private EditorHostContext? _context;
    private BridgeSession? _session;

    public BridgeSessionShortcutsTests()
    {
        foreach ((string id, string? gesture) in new[] { ("file.save", (string?)"Ctrl+S"), ("test.plain", null), ("test.last", "Ctrl+J") })
        {
            _commands.Register(new FolioCommand(id, id, "Test", gesture, (_, _) =>
            {
                _executed.Add(id);
                return Task.CompletedTask;
            }));
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _ui.RunAsync(() =>
        {
            _session?.Dispose();
            return Task.CompletedTask;
        });
        await _page.DisposeAsync();
        _ui.Dispose();
    }

    private async Task<HelloResult> StartAsync(bool spare = false, bool holdTyping = false)
    {
        await _ui.RunAsync(() =>
        {
            var tab = new DocumentTabViewModel(TextDocument.Create("# hi\n", DocumentEncoding.Utf8, LineEnding.Lf), new FakeDialogs(), untitledNumber: 1);
            _context = new EditorHostContext(new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _commands, "en-US", holdTyping: holdTyping);
            _session = new BridgeSession(tab, _context, _commands, new FakeDialogs(), _ui, NullLogger.Instance, new BridgeSessionOptions());
            if (spare)
            {
                // As EditorHostService does for the page it keeps ready: greeted without a session, which attaches later.
                _page.Endpoint.SetHelloHandler((_, _) => ValueTask.FromResult(_context.CreateHelloResult()));
                return Task.CompletedTask;
            }

            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            return Task.CompletedTask;
        });
        return await _page.ConnectAsync();
    }

    [Fact]
    public async Task Typing_behind_a_command_that_takes_the_keyboard_reaches_the_shell_in_order_and_after_the_command()
    {
        _commands.Register(new FolioCommand(CommandIds.FileNew, "New", "Test", "Ctrl+N", (_, _) =>
        {
            _executed.Add(CommandIds.FileNew);
            return Task.CompletedTask;
        }));
        HelloResult hello = await StartAsync(holdTyping: true);
        Assert.Equal(["Ctrl+KeyN"], hello.ForwardedShortcuts.Where(s => s.HoldTyping == true).Select(s => s.Chord));
        _session!.TypedAhead += (_, e) => _executed.Add($"{e.CommandId} '{e.Text}'");

        await InvokeAsync(CommandIds.FileNew);
        foreach ((string id, string text) in new[] { (CommandIds.FileNew, "a"), ("file.save", "x"), (CommandIds.FileNew, "too long"), (CommandIds.FileNew, ""), (CommandIds.FileNew, "b") })
        {
            await _page.SendEventAsync(BridgeMessages.CommandTypedAhead, new CommandTypedAheadPayload { CommandId = id, Text = text });
        }

        await InvokeAsync("file.save");
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _executed.Contains("file.save"), "the last command"));
        Assert.Equal([CommandIds.FileNew, "file.new 'a'", "file.new 'b'", "file.save"], _executed);
    }

    [Fact]
    public async Task A_shell_that_does_not_take_early_typing_leaves_it_to_the_page()
    {
        HelloResult hello = await StartAsync();
        Assert.All(hello.ForwardedShortcuts, s => Assert.Null(s.HoldTyping));
    }

    private Task ApplyAsync(params (string Id, string Value)[] items) => _ui.RunAsync(() =>
    {
        _commands.ApplyShortcuts(ShortcutOverrides.From(items.Select(i => new ShortcutOverride(i.Id, i.Value))));
        return Task.CompletedTask;
    });

    private Task InvokeAsync(string id) => _page.SendEventAsync(BridgeMessages.CommandInvoke, new CommandInvokePayload { CommandId = id });

    private static string Text(IEnumerable<ForwardedShortcut> table) => string.Join(' ', table.Select(s => s.Chord + "=" + s.CommandId));

    [Fact]
    public async Task An_open_page_gets_the_whole_new_table()
    {
        HelloResult hello = await StartAsync();
        Assert.Equal("Ctrl+KeyS=file.save Ctrl+KeyJ=test.last", Text(hello.ForwardedShortcuts));

        await ApplyAsync(("file.save", "none"), ("test.plain", "Ctrl+Alt+K"));
        await _page.WaitForAsync("shortcuts.changed");
        Assert.Equal("Ctrl+KeyJ=test.last Ctrl+Alt+KeyK=test.plain", Text(_page.LastEvent(BridgeMessages.ShortcutsChanged)!.ForwardedShortcuts));
    }

    [Fact]
    public async Task A_page_that_loads_again_gets_the_new_table_in_hello()
    {
        await StartAsync();
        await ApplyAsync(("file.save", "Ctrl+Q"));
        HelloResult hello = await _page.ConnectAsync();
        Assert.Contains("Ctrl+KeyQ=file.save", Text(hello.ForwardedShortcuts), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_command_that_lost_its_shortcut_is_refused_at_once_and_one_that_got_one_runs()
    {
        await StartAsync();
        await InvokeAsync("test.plain"); // no shortcut yet: refused
        await InvokeAsync("file.save");
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _executed.Count == 1, "the save"));

        await ApplyAsync(("file.save", "none"), ("test.plain", "Ctrl+Alt+K"));
        await InvokeAsync("file.save"); // a page that has not heard of the change yet
        await InvokeAsync(string.Empty);
        await InvokeAsync("test.plain");
        await InvokeAsync("test.last");

        // In order: once the last has run, the ones before it were decided.
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _executed.Contains("test.last"), "the last command"));
        Assert.Equal(["file.save", "test.plain", "test.last"], _executed);
    }

    [Fact]
    public async Task A_change_while_the_document_is_opening_still_reaches_the_page()
    {
        // The table in hello is compared before doc.open is answered for; a change between the two is sent.
        await StartAsync();
        await ApplyAsync(("file.save", "Ctrl+Q"));
        await _page.WaitForAsync("shortcuts.changed");
        int sent = _page.Count("shortcuts.changed");
        await _ui.RunAsync(async () => await _session!.CreateOpenPayloadAsync(TestContext.Current.CancellationToken));
        Assert.Equal(sent, _page.Count("shortcuts.changed")); // the page has this table already
    }

    [Fact]
    public async Task A_session_that_took_over_a_loaded_page_sends_its_table_with_the_document()
    {
        await StartAsync(spare: true);
        await ApplyAsync(("file.save", "Ctrl+Q")); // nobody tells the spare page
        await _ui.RunAsync(() =>
        {
            _session!.Attach(_page.Endpoint);
            return Task.CompletedTask;
        });
        Assert.Equal(0, _page.Count("shortcuts.changed"));
        await _ui.RunAsync(async () => await _session!.CreateOpenPayloadAsync(TestContext.Current.CancellationToken));
        await _page.WaitForAsync("shortcuts.changed");
        Assert.Contains("Ctrl+KeyQ=file.save", Text(_page.LastEvent(BridgeMessages.ShortcutsChanged)!.ForwardedShortcuts), StringComparison.Ordinal);
    }
}
