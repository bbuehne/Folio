using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Preview;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// The user's preview stylesheet reaches the page (folio-7aq.11, ADR 0271): in <c>bridge.hello</c> so the first render is
/// styled, then as <c>theme.customCss</c> when the file or the <c>markdown.customCss</c> setting changes.
/// </summary>
public sealed class BridgeSessionCustomCssTests : IAsyncDisposable
{
    private static readonly ThemeInfo Light = new() { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false };

    private readonly TestUiThread _ui = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private EditorHostContext? _context;
    private BridgeSession? _session;

    private EditorHostContext Context => _context!;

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

    private async Task<HelloResult> StartAsync(string? userCss = null, FolioSettings? settings = null)
    {
        await _ui.RunAsync(() =>
        {
            var tab = new DocumentTabViewModel(TextDocument.Create("# hi\n", DocumentEncoding.Utf8, LineEnding.Lf), _dialogs, untitledNumber: 1);
            var commands = new CommandRegistry();
            _context = new EditorHostContext(Light, settings ?? FolioSettings.Defaults, commands, "en-US");
            if (userCss is not null)
            {
                _context.UpdateUserStyle(new UserStyleSnapshot(userCss, UserStyleStatus.Loaded));
            }

            _session = new BridgeSession(tab, _context, commands, _dialogs, _ui, NullLogger.Instance, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            return Task.CompletedTask;
        });
        return await _page.ConnectAsync();
    }

    [Fact]
    public async Task Hello_carries_the_stylesheet()
    {
        HelloResult hello = await StartAsync(".folio-markdown h1 { color: red; }");
        Assert.Equal(".folio-markdown h1 { color: red; }", hello.CustomCss);
    }

    [Fact]
    public async Task Hello_has_no_stylesheet_field_when_there_is_none()
    {
        HelloResult hello = await StartAsync();
        Assert.Null(hello.CustomCss);
    }

    [Fact]
    public async Task A_changed_file_is_sent_as_theme_customCss()
    {
        await StartAsync();

        Context.UpdateUserStyle(new UserStyleSnapshot("p { margin: 0 }", UserStyleStatus.Loaded));
        await _page.WaitForAsync("theme.customCss");
        Assert.Equal("p { margin: 0 }", _page.LastEvent(BridgeMessages.ThemeCustomCss)!.Css);

        Context.UpdateUserStyle(new UserStyleSnapshot("p { margin: 1px }", UserStyleStatus.Loaded));
        await _page.WaitForAsync("theme.customCss", count: 2);
        Assert.Equal("p { margin: 1px }", _page.LastEvent(BridgeMessages.ThemeCustomCss)!.Css);
    }

    [Fact]
    public async Task A_removed_file_sends_an_empty_stylesheet()
    {
        await StartAsync("p { margin: 0 }");

        Context.UpdateUserStyle(UserStyleSnapshot.None);

        await _page.WaitForAsync("theme.customCss");
        Assert.Equal(string.Empty, _page.LastEvent(BridgeMessages.ThemeCustomCss)!.Css);
    }

    [Fact]
    public async Task An_unchanged_stylesheet_sends_nothing()
    {
        await StartAsync("p { margin: 0 }");

        Context.UpdateUserStyle(new UserStyleSnapshot("p { margin: 0 }", UserStyleStatus.Loaded));
        // A change that does send, after the no-op, proves the no-op did not.
        Context.UpdateUserStyle(new UserStyleSnapshot("p { margin: 2px }", UserStyleStatus.Loaded));
        await _page.WaitForAsync("theme.customCss");

        Assert.Equal(1, _page.Count("theme.customCss"));
    }

    [Fact]
    public async Task Turning_the_setting_off_removes_the_stylesheet_and_on_restores_it()
    {
        await StartAsync("p { margin: 0 }");

        Context.UpdateSettings(FolioSettings.Defaults with { Markdown = FolioSettings.Defaults.Markdown with { CustomCss = false } });
        await _page.WaitForAsync("theme.customCss");
        Assert.Equal(string.Empty, _page.LastEvent(BridgeMessages.ThemeCustomCss)!.Css);
        Assert.Equal(string.Empty, Context.CustomCss);

        // The file changing while the setting is off must not reach the page.
        Context.UpdateUserStyle(new UserStyleSnapshot("p { margin: 5px }", UserStyleStatus.Loaded));
        Assert.Equal(1, _page.Count("theme.customCss"));

        Context.UpdateSettings(FolioSettings.Defaults);
        await _page.WaitForAsync("theme.customCss", count: 2);
        Assert.Equal("p { margin: 5px }", _page.LastEvent(BridgeMessages.ThemeCustomCss)!.Css);
    }

    [Fact]
    public async Task With_the_setting_off_at_start_hello_has_no_stylesheet()
    {
        HelloResult hello = await StartAsync(
            "p { margin: 0 }",
            FolioSettings.Defaults with { Markdown = FolioSettings.Defaults.Markdown with { CustomCss = false } });

        Assert.Null(hello.CustomCss);
    }

    [Fact]
    public void The_setting_defaults_to_on()
    {
        Assert.True(FolioSettings.Defaults.Markdown.CustomCss);
    }
}
