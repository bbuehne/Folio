using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Bridge.Protocol;

namespace Folio.App.Wpf.Tests;

/// <summary>Real WebView2: page load, handshake, doc.open and the lockdown (folio-7aq.2).</summary>
public sealed class EditorWebViewTests(WpfUiThread ui) : IDisposable
{
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    [Fact]
    public Task Page_loads_from_the_app_host_completes_hello_and_receives_doc_open() => ui.RunAsync(async () =>
    {
        Assert.False(_env.Environment.IsCreationStarted);
        const string text = "# Hello\r\nÄ line with emoji 🙂\r\n";
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, text);

        DocumentOpenedInfo opened = await h.WaitForOpenAsync(1);
        Assert.Equal(h.DocumentVersion, opened.Version);
        Assert.True(h.Editor.Endpoint.IsReady);
        Assert.StartsWith("https://app.folio.invalid/editor.html?build=dev", await h.Editor.InvokeAsync(c => c.Source), StringComparison.Ordinal);
        Assert.NotNull(_env.Environment.LastCreation);
        Assert.True(Directory.Exists(_env.Paths.WebView2AppDataDirectory));
        Assert.StartsWith(_env.Root, _env.Environment.UserDataFolder, StringComparison.OrdinalIgnoreCase);

        DocGetTextResult back = await h.GetPageTextAsync();
        Assert.Equal(text, back.Content);
        Assert.Empty(h.OpenFailures.Items);
        Assert.DoesNotContain(h.Activities.Items, a => a.Kind is WebHostActivityKind.WebMessageDropped or WebHostActivityKind.PageLoadFailed);

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"environment created in {_env.Environment.LastCreation!.Duration.TotalMilliseconds:0} ms (runtime {_env.Environment.LastCreation.BrowserVersion}); " +
            $"first doc.open acknowledged {opened.Elapsed.TotalMilliseconds:0} ms after the handshake");
    });

    [Fact]
    public Task Environment_is_created_once_and_shared() => ui.RunAsync(async () =>
    {
        Task<Microsoft.Web.WebView2.Core.CoreWebView2Environment> first = _env.Environment.GetAsync();
        Assert.Same(first, _env.Environment.GetAsync());
        var environment = await first;
        Assert.Same(environment, await _env.Environment.GetAsync());

        var prewarmed = new TestEnvironment();
        try
        {
            Assert.False(prewarmed.Environment.IsCreationStarted);
            prewarmed.Environment.PrewarmWhenIdle(ui.Dispatcher);
            Assert.False(prewarmed.Environment.IsCreationStarted); // deferred to ApplicationIdle
            await ui.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.SystemIdle);
            Assert.True(prewarmed.Environment.IsCreationStarted);
            await prewarmed.Environment.GetAsync();
        }
        finally
        {
            prewarmed.Dispose();
        }
    });
}
