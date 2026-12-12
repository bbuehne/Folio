using System.Diagnostics;
using System.Text;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.Clipboard;
using Folio.Core.Export;
using Folio.ViewModels.Shell;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// <see cref="WpfClipboard"/> writes against the REAL clipboard (folio-264, ADR 0812 amendment), run on a WPF UI thread
/// (<see cref="WpfUiThread"/>) whose responsiveness <see cref="UiLatencyProbe"/> measures while the write waits. A clipboard
/// held by another window for less than the retry budget is waited for without freezing the UI thread, one held past it
/// fails with a busy <see cref="ClipboardUnavailableException"/> just as quickly and leaves the clipboard as it was, and what
/// is written (text; HTML, RTF and text) is on the clipboard afterwards, also once the writing thread is gone.
/// These tests replace the user's clipboard while they run; plain text on it is put back afterwards. They need an
/// interactive desktop session (no visible window).
/// </summary>
public sealed class WpfClipboardWriteTests(WpfUiThread ui)
{
    /// <summary>The longest single block of the UI thread allowed while a write waits for a briefly held clipboard.</summary>
    private static readonly TimeSpan ShortHoldLimit = TimeSpan.FromMilliseconds(100);

    /// <summary>ADR 0801's freeze limit: the longest single block allowed while a write waits out the whole budget.</summary>
    private static readonly TimeSpan FreezeLimit = TimeSpan.FromMilliseconds(250);

    private static ITestOutputHelper? Output => TestContext.Current.TestOutputHelper;

    private Task OnUiThreadWithClipboardRestored(Func<WpfClipboard, Task> body) => ui.RunAsync(async () =>
    {
        var clipboard = new WpfClipboard();
        string? previous = null;
        try
        {
            previous = await clipboard.GetTextAsync();
        }
        catch (ClipboardUnavailableException)
        {
        }

        try
        {
            await body(clipboard);
        }
        finally
        {
            if (previous is not null)
            {
                await clipboard.SetTextAsync(previous);
            }
        }
    });

    [Fact]
    public Task Text_written_while_the_clipboard_is_held_briefly_is_written_after_the_hold_without_freezing_the_UI_thread() =>
        OnUiThreadWithClipboardRestored(async clipboard =>
        {
            await clipboard.SetTextAsync("before the hold");
            Stopwatch clock = Stopwatch.StartNew();
            TimeSpan writtenAt;
            string probe;
            double maxBlockMs;
            ClipboardHolder holder = new(TimeSpan.FromMilliseconds(150), clock);
            using (holder)
            {
                ClipboardHolder.AssertClipboardIsHeld();
                var latency = new UiLatencyProbe(ui.Dispatcher);
                await clipboard.SetTextAsync("folio-264 ü ✓");
                writtenAt = clock.Elapsed;
                await latency.StopAsync();
                (probe, maxBlockMs) = (latency.ToString(), latency.MaxMs);
            }

            Output?.WriteLine($"written at {writtenAt.TotalMilliseconds:0} ms, holder closed at {holder.ClosingAt.TotalMilliseconds:0} ms; {probe}");
            Assert.True(writtenAt >= holder.ClosingAt, $"written at {writtenAt.TotalMilliseconds} ms, the holder closed at {holder.ClosingAt.TotalMilliseconds} ms");
            Assert.True(maxBlockMs < ShortHoldLimit.TotalMilliseconds, $"the UI thread was blocked for {maxBlockMs:0} ms in one go: {probe}");
            Assert.Equal("folio-264 ü ✓", await clipboard.GetTextAsync());
            Assert.Equal("folio-264 ü ✓", NativeClipboard.ReadUnicodeText());
        });

    [Fact]
    public Task Rich_text_written_while_the_clipboard_is_held_briefly_puts_html_rtf_and_text_after_the_hold() =>
        OnUiThreadWithClipboardRestored(async clipboard =>
        {
            byte[] cfHtml = CfHtml.Build("<p>Rich <b>copy</b> ü ✓</p>", new Uri("https://example.com/notes.md"));
            const string rtf = @"{\rtf1\ansi Rich {\b copy} \u252?\par}";
            const string text = "Rich copy ü ✓\r\nsecond line";
            await clipboard.SetTextAsync("before the hold");
            Stopwatch clock = Stopwatch.StartNew();
            TimeSpan writtenAt;
            string probe;
            double maxBlockMs;
            ClipboardHolder holder = new(TimeSpan.FromMilliseconds(150), clock);
            using (holder)
            {
                ClipboardHolder.AssertClipboardIsHeld();
                var latency = new UiLatencyProbe(ui.Dispatcher);
                await clipboard.SetRichTextAsync(new ClipboardRichText(cfHtml, rtf, text));
                writtenAt = clock.Elapsed;
                await latency.StopAsync();
                (probe, maxBlockMs) = (latency.ToString(), latency.MaxMs);
            }

            Output?.WriteLine($"written at {writtenAt.TotalMilliseconds:0} ms, holder closed at {holder.ClosingAt.TotalMilliseconds:0} ms; {probe}");
            Assert.True(writtenAt >= holder.ClosingAt, $"written at {writtenAt.TotalMilliseconds} ms, the holder closed at {holder.ClosingAt.TotalMilliseconds} ms");
            Assert.True(maxBlockMs < ShortHoldLimit.TotalMilliseconds, $"the UI thread was blocked for {maxBlockMs:0} ms in one go: {probe}");
            Assert.Equal(cfHtml, NativeClipboard.ReadFormat("HTML Format")); // exact bytes, offsets intact
            Assert.Equal("<p>Rich <b>copy</b> ü ✓</p>", CfHtml.Parse(NativeClipboard.ReadFormat("HTML Format")).Fragment);
            Assert.Equal(rtf, Encoding.ASCII.GetString(NativeClipboard.ReadFormat("Rich Text Format")));
            Assert.Equal(text, NativeClipboard.ReadUnicodeText());
            Assert.Equal(text, await clipboard.GetTextAsync());
        });

    [Fact]
    public Task A_write_while_the_clipboard_is_held_past_the_budget_fails_busy_without_freezing_the_UI_thread() =>
        OnUiThreadWithClipboardRestored(async clipboard =>
        {
            await clipboard.SetTextAsync("before the hold");
            Stopwatch clock = Stopwatch.StartNew();
            Exception? textFailure;
            Exception? richFailure;
            TimeSpan textWaited;
            TimeSpan failedAt;
            string probe;
            double maxBlockMs;
            ClipboardHolder holder = new(TimeSpan.FromMilliseconds(2000), clock);
            using (holder)
            {
                ClipboardHolder.AssertClipboardIsHeld();
                var latency = new UiLatencyProbe(ui.Dispatcher);
                var stopwatch = Stopwatch.StartNew();
                textFailure = await Record.ExceptionAsync(() => clipboard.SetTextAsync("never written"));
                textWaited = stopwatch.Elapsed;
                richFailure = await Record.ExceptionAsync(
                    () => clipboard.SetRichTextAsync(new ClipboardRichText(CfHtml.Build("<p>never</p>"), null, "never written")));
                failedAt = clock.Elapsed;
                await latency.StopAsync();
                (probe, maxBlockMs) = (latency.ToString(), latency.MaxMs);
            }

            Output?.WriteLine($"text write failed after {textWaited.TotalMilliseconds:0} ms, both failed by {failedAt.TotalMilliseconds:0} ms, holder closed at {holder.ClosingAt.TotalMilliseconds:0} ms; {textFailure?.GetType().Name ?? "no exception"}: {textFailure?.Message}; {probe}");
            Assert.True(failedAt < holder.ClosingAt, $"both writes should have failed while the clipboard was held (failed at {failedAt.TotalMilliseconds} ms, closed at {holder.ClosingAt.TotalMilliseconds} ms)");
            Assert.True(maxBlockMs < FreezeLimit.TotalMilliseconds, $"the UI thread was blocked for {maxBlockMs:0} ms in one go: {probe}");
            ClipboardUnavailableException text = Assert.IsType<ClipboardUnavailableException>(textFailure);
            Assert.True(text.Busy);
            Assert.Equal(ClipboardRetry.AccessDenied, text.HResult);
            Assert.True(text.Attempts > 1);
            Assert.InRange(textWaited, ClipboardRetryOptions.Default.Budget - TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(1200));
            Assert.True(Assert.IsType<ClipboardUnavailableException>(richFailure).Busy);

            // A write that could not open the clipboard did not touch it.
            Assert.Equal("before the hold", await clipboard.GetTextAsync());
        });

    [Fact]
    public async Task What_was_written_stays_on_the_clipboard_after_the_writing_thread_is_gone()
    {
        // Stands in for Folio exiting: the formats are placed as memory blocks (no delayed rendering), so nothing has to be
        // flushed, and the clipboard keeps them when the thread, and its windows, are gone.
        string? previous = await ui.RunAsync(async () =>
        {
            try
            {
                return await new WpfClipboard().GetTextAsync();
            }
            catch (ClipboardUnavailableException)
            {
                return null;
            }
        });

        try
        {
            byte[] cfHtml = CfHtml.Build("<p>kept</p>");
            Sta.Run(() => new WpfClipboard().SetRichTextAsync(new ClipboardRichText(cfHtml, @"{\rtf1 kept\par}", "kept after exit")).GetAwaiter().GetResult());

            Assert.Equal("kept after exit", NativeClipboard.ReadUnicodeText());
            Assert.Equal(cfHtml, NativeClipboard.ReadFormat("HTML Format"));
            Assert.Equal(@"{\rtf1 kept\par}", Encoding.ASCII.GetString(NativeClipboard.ReadFormat("Rich Text Format")));
        }
        finally
        {
            if (previous is not null)
            {
                await ui.RunAsync(() => new WpfClipboard().SetTextAsync(previous));
            }
        }
    }
}
