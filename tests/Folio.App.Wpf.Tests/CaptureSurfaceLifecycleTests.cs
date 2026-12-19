using Folio.App.Wpf.WebHost;
using Folio.Core.Export;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The Copy as Rich Text capture surface (folio-5ct, ADR 0621 second amendment) without a window or a WebView: where its window
/// goes and with which styles (<see cref="CaptureWindowGeometry"/>: never on a monitor, never activated, never in the taskbar),
/// and its lifecycle (<see cref="BlockCaptureSurface"/>: made on the first copy that needs it, one copy at a time, closed when
/// idle or when it fails, a bounded time per copy) against a fake view.
/// </summary>
public sealed class CaptureSurfaceLifecycleTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly CaptureBlockInput[] Two = [new("math", "x", false), new("mermaid", "graph TD", true)];

    [Fact]
    public void The_window_is_a_tool_window_that_is_never_activated_shown_without_activation_and_moved_without_it()
    {
        Assert.True(CaptureWindowGeometry.IsNeverActivated(CaptureWindowGeometry.Style, CaptureWindowGeometry.ExStyle));
        Assert.Equal(0, CaptureWindowGeometry.Style & CaptureWindowGeometry.VisibleStyle); // created hidden, shown only off screen
        Assert.Equal(0, CaptureWindowGeometry.ExStyle & CaptureWindowGeometry.AppWindowExStyle);
        Assert.Equal(4, CaptureWindowGeometry.ShowCommand); // SW_SHOWNOACTIVATE
        Assert.Equal(0x0010u, CaptureWindowGeometry.MoveFlags & 0x0010u); // SWP_NOACTIVATE
        Assert.Equal(0x0004u, CaptureWindowGeometry.MoveFlags & 0x0004u); // SWP_NOZORDER
        Assert.False(CaptureWindowGeometry.IsNeverActivated(CaptureWindowGeometry.Style, CaptureWindowGeometry.ExStyle | CaptureWindowGeometry.AppWindowExStyle));
        Assert.False(CaptureWindowGeometry.IsNeverActivated(CaptureWindowGeometry.Style | 0x00C00000, CaptureWindowGeometry.ExStyle)); // a caption
    }

    [Fact]
    public void The_window_is_placed_off_every_monitor_or_not_at_all()
    {
        // Two monitors side by side, the left one at negative coordinates.
        ScreenRect[] monitors = [new(-1920, 0, 0, 1080), new(0, -200, 2560, 1240)];
        var screen = new ScreenRect(-1920, -200, 2560, 1240);
        ScreenRect place = CaptureWindowGeometry.Place(screen, monitors, 1000, 800)!.Value;
        Assert.Equal((1000, 800), (place.Width, place.Height));
        Assert.True(place.Right <= screen.Left - CaptureWindowGeometry.Gap);
        Assert.True(CaptureWindowGeometry.IsOffScreen(place, monitors));

        // A monitor where the window would go: no place rather than a visible one.
        Assert.Null(CaptureWindowGeometry.Place(screen, [.. monitors, new ScreenRect(-6000, 0, -2500, 1000)], 1000, 800));
        // Beyond Win32's coordinate range: no place.
        Assert.Null(CaptureWindowGeometry.Place(new ScreenRect(-29000, 0, 0, 1000), [], 4000, 800));
        Assert.Null(CaptureWindowGeometry.Place(screen, monitors, 0, 800));
    }

    [Fact]
    public void The_window_size_follows_the_viewport_at_the_display_scale_within_the_caps()
    {
        Assert.Equal((1500, 900), CaptureWindowGeometry.Size(1000, 600, 1.5));
        Assert.Equal((CaptureWindowGeometry.MaxSide, CaptureWindowGeometry.MinSide), CaptureWindowGeometry.Size(9000, 1, 1));
        Assert.Equal((CaptureWindowGeometry.MinSide, CaptureWindowGeometry.MinSide), CaptureWindowGeometry.Size(double.NaN, -5, 0));
    }

    [Fact]
    public async Task No_view_is_made_until_a_copy_needs_one_and_it_is_kept_between_copies()
    {
        var time = new FakeTimeProvider();
        var views = new FakeViews();
        await using var surface = new BlockCaptureSurface(views.CreateAsync, time, NullLogger.Instance);
        Assert.False(surface.IsOpen);
        Assert.Empty(await surface.RenderPicturesAsync([], null, Ct));
        Assert.Equal(0, views.Created);

        IReadOnlyList<BlockPicture?> pictures = await surface.RenderPicturesAsync(Two, 700, Ct);

        Assert.Equal(2, pictures.Count(p => p is not null));
        Assert.True(surface.IsOpen);
        await surface.RenderPicturesAsync(Two, 700, Ct);
        Assert.Equal(1, views.Created);
    }

    [Fact]
    public async Task The_view_is_closed_after_the_idle_time_and_made_again_by_the_next_copy()
    {
        var time = new FakeTimeProvider();
        var views = new FakeViews();
        await using var surface = new BlockCaptureSurface(views.CreateAsync, time, NullLogger.Instance, idleTimeout: TimeSpan.FromSeconds(60));
        await surface.RenderPicturesAsync(Two, null, Ct);

        time.Advance(TimeSpan.FromSeconds(59));
        Assert.True(surface.IsOpen);
        await surface.RenderPicturesAsync(Two, null, Ct); // a copy restarts the idle time
        time.Advance(TimeSpan.FromSeconds(59));
        Assert.True(surface.IsOpen);
        time.Advance(TimeSpan.FromSeconds(2));
        await views.Last!.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.False(surface.IsOpen);

        await surface.RenderPicturesAsync(Two, null, Ct);
        Assert.Equal(2, views.Created);
    }

    [Fact]
    public async Task A_failing_view_is_closed_its_blocks_keep_their_source_and_the_next_copy_makes_a_new_one()
    {
        var views = new FakeViews { FailCapture = true };
        await using var surface = new BlockCaptureSurface(views.CreateAsync, new FakeTimeProvider(), NullLogger.Instance);

        IReadOnlyList<BlockPicture?> pictures = await surface.RenderPicturesAsync(Two, null, Ct);

        Assert.Equal([null, null], pictures);
        Assert.False(surface.IsOpen);
        Assert.True(views.Last!.Disposed.Task.IsCompleted);
        views.FailCapture = false;
        Assert.Equal(2, (await surface.RenderPicturesAsync(Two, null, Ct)).Count(p => p is not null));
        Assert.Equal(2, views.Created);
    }

    [Fact]
    public async Task A_view_that_is_not_ready_in_time_gives_no_pictures_and_is_not_kept()
    {
        var time = new FakeTimeProvider();
        var views = new FakeViews { NeverReady = true };
        await using var surface = new BlockCaptureSurface(views.CreateAsync, time, NullLogger.Instance, copyTimeout: TimeSpan.FromSeconds(10));

        Task<IReadOnlyList<BlockPicture?>> copy = surface.RenderPicturesAsync(Two, null, Ct);
        await views.Asked.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        time.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal([null, null], await copy.WaitAsync(TimeSpan.FromSeconds(10), Ct));
        Assert.False(surface.IsOpen);
    }

    [Fact]
    public async Task A_copy_the_user_cancels_is_cancelled()
    {
        var views = new FakeViews { NeverReady = true };
        await using var surface = new BlockCaptureSurface(views.CreateAsync, new FakeTimeProvider(), NullLogger.Instance);
        using var cancel = new CancellationTokenSource();
        Task<IReadOnlyList<BlockPicture?>> copy = surface.RenderPicturesAsync(Two, null, cancel.Token);
        await views.Asked.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => copy.WaitAsync(TimeSpan.FromSeconds(10), Ct));
    }

    [Fact]
    public async Task Disposing_closes_the_view_and_later_copies_get_no_pictures()
    {
        var views = new FakeViews();
        var surface = new BlockCaptureSurface(views.CreateAsync, new FakeTimeProvider(), NullLogger.Instance);
        await surface.RenderPicturesAsync(Two, null, Ct);
        await surface.DisposeAsync();
        Assert.True(views.Last!.Disposed.Task.IsCompleted);
        Assert.Equal([null, null], await surface.RenderPicturesAsync(Two, null, Ct));
        Assert.Equal(1, views.Created);
    }

    /// <summary>Makes <see cref="FakeView"/>s that answer like capture.html (every block drawn and captured).</summary>
    private sealed class FakeViews
    {
        public int Created { get; private set; }

        public FakeView? Last { get; private set; }

        public bool FailCapture { get; set; }

        public bool NeverReady { get; init; }

        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<ICaptureSurfaceView> CreateAsync(CancellationToken cancellationToken)
        {
            Asked.TrySetResult();
            if (NeverReady) await Task.Delay(Timeout.Infinite, cancellationToken);
            Created++;
            Last = new FakeView(this);
            return Last;
        }
    }

    private sealed class FakeView(FakeViews owner) : ICaptureSurfaceView
    {
        private readonly System.Threading.Channels.Channel<string> _out = System.Threading.Channels.Channel.CreateUnbounded<string>();

        public TaskCompletionSource Disposed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task PostAsync(string json, CancellationToken cancellationToken)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            System.Text.Json.JsonElement root = doc.RootElement;
            long seq = root.GetProperty("seq").GetInt64();
            if (root.GetProperty("type").GetString() == "render")
            {
                string drawn = string.Join(",", root.GetProperty("blocks").EnumerateArray().Select(_ => "true"));
                _out.Writer.TryWrite($$"""{"type":"rendered","seq":{{seq}},"blocks":[{{drawn}}],"neededWidth":800,"neededHeight":200}""");
            }
            else
            {
                _out.Writer.TryWrite($$"""{"type":"shown","seq":{{seq}},"index":{{root.GetProperty("index").GetInt32()}},"step":{{root.GetProperty("step").GetInt64()}},"box":{"x":16,"y":16,"width":40,"height":20},"viewportWidth":800,"viewportHeight":200}""");
            }

            return Task.CompletedTask;
        }

        public async Task<string> ReceiveAsync(CancellationToken cancellationToken) => await _out.Reader.ReadAsync(cancellationToken);

        public Task ResizeAsync(double cssWidth, double cssHeight, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<byte[]?> CaptureAsync(CaptureShot shot, CancellationToken cancellationToken) =>
            owner.FailCapture
                ? Task.FromException<byte[]?>(new InvalidOperationException("The capture surface is not off screen."))
                : Task.FromResult<byte[]?>([0x89, (byte)shot.Step]);

        public ValueTask DisposeAsync()
        {
            Disposed.TrySetResult();
            return ValueTask.CompletedTask;
        }
    }
}
