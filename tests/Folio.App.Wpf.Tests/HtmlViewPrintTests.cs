using System.IO;
using System.Text.Json;
using Folio.App.Wpf.WebHost;
using Folio.Core.Export;
using Folio.Core.Preview;
using Folio.ViewModels.Shell;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Printing the isolated HTML view as shown (folio-o6j, ADR 0849) without a window or a browser: the DevTools messages carry only
/// Folio's constant probe, its own world name and the browser's ids, the colour scheme call is one of two constants, the printer
/// prints a live view only when it is one of the shell's own, and a live view's PDF is capped. Printing a real view is CI-only
/// (not run on the owner's machine, ADR 0849 "Not verified").
/// </summary>
public sealed class HtmlViewPrintTests
{
    [Fact]
    public void The_probe_runs_in_folios_print_world_without_universal_access()
    {
        using JsonDocument world = JsonDocument.Parse(UserContentPrint.IsolatedWorldCall("F\"1"));
        Assert.Equal("F\"1", world.RootElement.GetProperty("frameId").GetString()); // a JSON value, never script text
        Assert.Equal("folio-print", world.RootElement.GetProperty("worldName").GetString());
        Assert.False(world.RootElement.GetProperty("grantUniveralAccess").GetBoolean());

        using JsonDocument call = JsonDocument.Parse(UserContentPrint.EvaluateCall(9));
        Assert.Equal(UserContentScripts.ReadPrintReadiness, call.RootElement.GetProperty("expression").GetString());
        Assert.Equal(9, call.RootElement.GetProperty("contextId").GetInt32());
        Assert.True(call.RootElement.GetProperty("returnByValue").GetBoolean());
        Assert.False(call.RootElement.GetProperty("awaitPromise").GetBoolean());
        Assert.False(call.RootElement.TryGetProperty("includeCommandLineAPI", out _));
    }

    [Fact]
    public void The_colour_scheme_is_set_to_light_or_cleared_and_never_changes_the_media_type()
    {
        Assert.Equal("""{"media":"","features":[{"name":"prefers-color-scheme","value":"light"}]}""", UserContentPrint.ColorSchemeCall(true));
        Assert.Equal("""{"media":"","features":[]}""", UserContentPrint.ColorSchemeCall(false));
    }

    [Fact]
    public void The_printer_prints_a_live_view_only_when_it_is_one_of_the_shells_own()
    {
        var layout = new PdfPageLayout(8.27, 11.69, 0.4, false, false);
        Assert.Null(WebViewDocumentPrinter.LiveTargetOf(new PrintDocumentRequest("<p>x</p>", "t", layout)));

        var target = new FakeTarget();
        Assert.Same(target, WebViewDocumentPrinter.LiveTargetOf(new PrintDocumentRequest(string.Empty, "t", layout) { LivePage = target }));

        Assert.Throws<InvalidOperationException>(() => WebViewDocumentPrinter.LiveTargetOf(new PrintDocumentRequest(string.Empty, "t", layout) { LivePage = new ForeignPage() }));
    }

    [Fact]
    public async Task A_live_views_pdf_is_read_whole_up_to_the_cap_and_refused_above_it()
    {
        byte[] pdf = new byte[200_000];
        "%PDF-"u8.CopyTo(pdf);
        Assert.Equal(pdf, await WebViewDocumentPrinter.ReadCappedAsync(new MemoryStream(pdf), pdf.Length, TestContext.Current.CancellationToken));
        Assert.Null(await WebViewDocumentPrinter.ReadCappedAsync(new MemoryStream(pdf), pdf.Length - 1, TestContext.Current.CancellationToken));
        Assert.Equal(256L * 1024 * 1024, WebViewDocumentPrinter.MaxLivePdfBytes);
        Assert.Equal(TimeSpan.FromSeconds(120), WebViewDocumentPrinter.LivePrintTimeout);
    }

    private sealed class FakeTarget : ILivePrintTarget
    {
        public Task<T> InvokeAsync<T>(Func<CoreWebView2, Task<T>> action) => throw new NotSupportedException();
    }

    private sealed class ForeignPage : IPrintablePage;
}
