using System.Collections.Concurrent;
using Folio.Core.Ipc;
using Folio.Core.Mcp;

namespace Folio.Core.Tests.Mcp;

/// <summary>
/// A stand-in for Folio's display side: the shell's <see cref="IDisplayHandler"/> behind the pipe, or the MCP server's
/// <see cref="IFolioDisplay"/>. Records every call; answers with scripted results or throws <see cref="Failure"/>. It has
/// no way to edit or save anything, which is the point: the tools must be able to do their job with display calls alone.
/// </summary>
internal sealed class FakeDisplay : IDisplayHandler, IFolioDisplay
{
    public static readonly DisplayTab Tab = new(
        @"C:\docs\notes.md", "notes.md", "0123456789abcdef0123456789abcdef", 1, true, DisplayViewMode.Rendered,
        [DisplayViewMode.Raw, DisplayViewMode.Rendered, DisplayViewMode.Split], "markdown", false, false);

    public ConcurrentQueue<string> Calls { get; } = new();

    public ConcurrentQueue<DisplayOpenCommand> Opens { get; } = new();

    public ConcurrentQueue<(string Path, TimeSpan Timeout)> Reports { get; } = new();

    public ConcurrentQueue<string> Closes { get; } = new();

    public ConcurrentQueue<(string Path, int Line)> Reveals { get; } = new();

    public ConcurrentQueue<DisplayScreenshotCommand> Screenshots { get; } = new();

    /// <summary>The screenshot answered (a 1x1 PNG unless set).</summary>
    public DisplayScreenshot Shot { get; set; } = new(Tab, OnePixelPng, 1, 1, 1, 1);

    /// <summary>A valid 1x1 PNG.</summary>
    public static byte[] OnePixelPng { get; } = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    /// <summary>Thrown by every call when set.</summary>
    public Exception? Failure { get; set; }

    public DisplayOpened Opened { get; set; } = new(Tab, false, RenderWaitOutcome.Complete);

    public IReadOnlyList<DisplayTab> Tabs { get; set; } = [Tab];

    public RenderReport Report { get; set; } = new(
        "complete", 4, 1, 1, null,
        [
            new RenderProblem("math", 7, "KaTeX parse error: Expected group after '^'", "x^"),
            new RenderProblem("image", 11, "Remote image left out: remote content is not allowed for this document.", "https://example.com/a.png"),
        ],
        0, null);

    public RenderWaitOutcome ReportWait { get; set; } = RenderWaitOutcome.Complete;

    public int CallCount => Calls.Count;

    public Task<DisplayOpened> OpenAsync(DisplayOpenCommand command, CancellationToken cancellationToken)
    {
        Record(nameof(OpenAsync));
        Opens.Enqueue(command);
        return Task.FromResult(Opened);
    }

    public Task<IReadOnlyList<DisplayTab>> ListTabsAsync(CancellationToken cancellationToken)
    {
        Record(nameof(ListTabsAsync));
        return Task.FromResult(Tabs);
    }

    public Task<DisplayRenderReport> RenderReportAsync(string path, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Record(nameof(RenderReportAsync));
        Reports.Enqueue((path, timeout));
        return Task.FromResult(new DisplayRenderReport(Tab, ReportWait, Report));
    }

    public Task CloseAsync(string path, CancellationToken cancellationToken)
    {
        Record(nameof(CloseAsync));
        Closes.Enqueue(path);
        return Task.CompletedTask;
    }

    public Task<DisplayTab> RevealAsync(string path, int line, CancellationToken cancellationToken)
    {
        Record(nameof(RevealAsync));
        Reveals.Enqueue((path, line));
        return Task.FromResult(Tab);
    }

    public Task<DisplayScreenshot> ScreenshotAsync(DisplayScreenshotCommand command, CancellationToken cancellationToken)
    {
        Record(nameof(ScreenshotAsync));
        Screenshots.Enqueue(command);
        return Task.FromResult(Shot);
    }

    private void Record(string call)
    {
        Calls.Enqueue(call);
        if (Failure is { } failure)
        {
            throw failure;
        }
    }
}
