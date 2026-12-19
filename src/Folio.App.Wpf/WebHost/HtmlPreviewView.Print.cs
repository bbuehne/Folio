using System.IO;
using System.Text;
using System.Text.Json;
using Folio.Core.Preview;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// A page the WPF printer prints as it is (folio-o6j, ADR 0849): the isolated HTML view. The printer runs its print call on the
/// view's own <c>CoreWebView2</c>, on the view's WebView2 thread.
/// </summary>
internal interface ILivePrintTarget : IPrintablePage
{
    /// <summary>
    /// Runs <paramref name="print"/> with the page's <c>CoreWebView2</c> on its WebView2 thread, and afterwards (also when it
    /// fails) puts the page back at the scroll position it had before: the engine lays the page out for paper in place and
    /// leaves it scrolled to the top (folio-eeb). Any thread.
    /// </summary>
    /// <exception cref="InvalidOperationException">There is no page.</exception>
    Task<T> PrintAsync<T>(Func<CoreWebView2, Task<T>> print);
}

/// <summary>
/// The DevTools protocol messages of printing the isolated view as shown (folio-o6j, ADR 0849), built and read here so they are unit
/// tested without a browser. The only script is <see cref="UserContentScripts.ReadPrintReadiness"/>, a constant; the frame and
/// context ids are the browser's own answers written as JSON values; the colour scheme is one of two constants.
/// </summary>
internal static class UserContentPrint
{
    /// <summary><c>Page.createIsolatedWorld</c> parameters: the main frame, the print world's name, no universal access.</summary>
    public static string IsolatedWorldCall(string frameId) => Write(writer =>
    {
        writer.WriteString("frameId", frameId);
        writer.WriteString("worldName", UserContentScripts.PrintWorldName);
        writer.WriteBoolean("grantUniveralAccess", false); // the protocol's own spelling
    });

    /// <summary><c>Runtime.evaluate</c> parameters: the print probe in the isolated world, its value returned as JSON.</summary>
    public static string EvaluateCall(int contextId) => Write(writer =>
    {
        writer.WriteString("expression", UserContentScripts.ReadPrintReadiness);
        writer.WriteNumber("contextId", contextId);
        writer.WriteBoolean("returnByValue", true);
        writer.WriteBoolean("silent", true);
        writer.WriteBoolean("awaitPromise", false);
        writer.WriteNumber("timeout", 2000);
    });

    /// <summary>
    /// <c>Emulation.setEmulatedMedia</c> parameters: no media type override (printing uses print) and either
    /// <c>prefers-color-scheme: light</c> or no feature at all, which removes the override.
    /// </summary>
    public static string ColorSchemeCall(bool light) => Write(writer =>
    {
        writer.WriteString("media", string.Empty);
        writer.WriteStartArray("features");
        if (light)
        {
            writer.WriteStartObject();
            writer.WriteString("name", "prefers-color-scheme");
            writer.WriteString("value", "light");
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    });

    private static string Write(Action<Utf8JsonWriter> body)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}

/// <summary>Printing the isolated view as shown (folio-o6j, ADR 0849).</summary>
public sealed partial class HtmlPreviewView
{
    private int _requestsInFlight;

    /// <inheritdoc/>
    IPrintablePage IHtmlViewPrinting.Page => this;

    /// <inheritdoc/>
    public bool IsShowingPage => !_disposed && _wantVisible && HasWebView;

    /// <inheritdoc/>
    public int RequestsInFlight => Math.Max(0, Volatile.Read(ref _requestsInFlight));

    /// <inheritdoc/>
    Task<T> ILivePrintTarget.PrintAsync<T>(Func<CoreWebView2, Task<T>> print)
    {
        ArgumentNullException.ThrowIfNull(print);
        return _webThread.InvokeAsync(async () =>
        {
            CoreWebView2 core = _core ?? throw new InvalidOperationException("The HTML view has no page.");
            // The place is read as a reload keeps it (the page's own world; its answer is bounded numbers, ADR 0849): a page that
            // lies about it only scrolls itself.
            ScrollRead? place = await ReadScrollAsync(core).ConfigureAwait(true);
            try
            {
                return await print(core).ConfigureAwait(true);
            }
            finally
            {
                // Not after a load started meanwhile (an agent rewrote the file): that load keeps the reader's place itself.
                if (place is { } at && !_disposed && !_navigating && ReferenceEquals(_core, core))
                {
                    string script = UserContentScripts.RestoreScroll(at.X, at.Y);
                    Try(() => _ = core.ExecuteScriptAsync(script));
                    Report(new HtmlViewActivity(HtmlViewActivityKind.PrintPrepared, null, $"printed; scroll {Describe((at.X, at.Y))} restored"));
                }
            }
        });
    }

    /// <summary>
    /// Runs the print probe in a fresh isolated world of the main frame (as Copy does, ADR 0623); when the browser refuses that, in
    /// the page's world, whose answer is as untrusted. Null while there is no page or a load is on its way. Any thread.
    /// </summary>
    public Task<string?> ReadPrintReadinessJsonAsync(CancellationToken cancellationToken)
    {
        if (_disposed || _webThread.Dispatcher.HasShutdownStarted) return Task.FromResult<string?>(null);
        return _webThread.InvokeAsync(async () =>
        {
            if (_disposed || _navigating || _core is not { } core) return null;
            try
            {
                string tree = await core.CallDevToolsProtocolMethodAsync("Page.getFrameTree", "{}").ConfigureAwait(true);
                if (UserContentCopy.FrameId(tree) is { } frameId)
                {
                    string world = await core.CallDevToolsProtocolMethodAsync("Page.createIsolatedWorld", UserContentPrint.IsolatedWorldCall(frameId)).ConfigureAwait(true);
                    if (UserContentCopy.ContextId(world) is { } contextId)
                    {
                        string result = await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", UserContentPrint.EvaluateCall(contextId)).ConfigureAwait(true);
                        return UserContentCopy.EvaluateValue(result);
                    }
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
            {
                Report(new HtmlViewActivity(HtmlViewActivityKind.PrintPrepared, null, "probe: isolated world refused: " + ex.GetType().Name));
            }

            try
            {
                return await core.ExecuteScriptAsync(UserContentScripts.ReadPrintReadiness).ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
            {
                return null;
            }
        }).WaitAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public Task<bool> SetPrintColorSchemeAsync(bool light, CancellationToken cancellationToken)
    {
        if (_disposed || _webThread.Dispatcher.HasShutdownStarted) return Task.FromResult(false);
        return _webThread.InvokeAsync(async () =>
        {
            if (_disposed || _core is not { } core) return false;
            try
            {
                await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", UserContentPrint.ColorSchemeCall(light)).ConfigureAwait(true);
                Report(new HtmlViewActivity(HtmlViewActivityKind.PrintPrepared, null, light ? "colour scheme light" : "colour scheme restored"));
                return true;
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
            {
                return false;
            }
        }).WaitAsync(cancellationToken);
    }
}
