using System.Diagnostics;
using System.IO;
using System.Text;
using Folio.App.Wpf.WebHost;
using Folio.Core.Preview;
using Folio.ViewModels;

namespace Folio.App.Wpf.Tests;

/// <summary>The HTML view follows a file its page loaded (folio-7kw.9, ADR 0402 addendum), with a real WebView2 and the real watcher.</summary>
public sealed partial class HtmlPreviewTests
{
    [Fact]
    public Task A_changed_stylesheet_restyles_the_page_while_the_document_is_unchanged_and_keeps_the_place() => _ui.RunAsync(async () =>
    {
        // No document monitor is attached: the document cannot reload for its own sake, so only the stylesheet's watch can reload it.
        _servedFiles = new FolderEntryWatcher();
        string path = Path.Combine(_docs, "styled.html");
        string css = Path.Combine(_docs, "styled.css");
        File.WriteAllText(css, "#h { color: rgb(255, 0, 0); }", new UTF8Encoding(false));
        File.WriteAllText(path,
            "<!DOCTYPE html><html><head><link rel=\"stylesheet\" href=\"styled.css\"></head>"
            + "<body><h1 id=\"h\">styled</h1><div style=\"height:5000px\"></div></body></html>", new UTF8Encoding(false));
        await using Shell shell = await StartAsync(servedFiles: _servedFiles);
        (DocumentTabViewModel tab, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, path);
        const string Color = "getComputedStyle(document.getElementById('h')).color";
        await UntilPageAsync(html, $"{Color} === 'rgb(255, 0, 0)'", "the first stylesheet");
        await EvalAsync(html, "window.scrollTo(0, 1500)");
        await UntilPageAsync(html, "window.scrollY >= 1000", "the page to scroll", ScrollState);

        long t0 = Stopwatch.GetTimestamp();
        while (html.Session.WatchedFileCount < 1 && Stopwatch.GetElapsedTime(t0) < Timeout)
        {
            await Task.Delay(20);
        }

        Assert.Equal(1, html.Session.WatchedFileCount);
        long revision = html.Session.State.Revision;
        // A write before the monitor's baseline listing of the folder would be taken as the baseline (the documented gap of the
        // ADR 0402 addendum): wait for the watcher's own signal, not a fixed time (folio-r78).
        await html.Session.WatchedFilesListedAsync().WaitAsync(Timeout);

        File.WriteAllText(css, "#h { color: rgb(0, 0, 255); }", new UTF8Encoding(false));
        await UntilPageAsync(html, $"{Color} === 'rgb(0, 0, 255)'", "the changed stylesheet to restyle the page", ScrollState, LoadHistory);
        Assert.True(html.Session.State.Revision > revision);
        Assert.False(tab.IsDirty);
        Assert.Equal("styled", await EvalStringAsync(html, "document.getElementById('h').textContent"));
        await WaitLoadedAsync(html);
        await UntilPageAsync(html, "window.scrollY >= 1000", "the scroll position to come back", ScrollState, LoadHistory);
    });
}
