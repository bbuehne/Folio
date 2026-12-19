using Folio.Core.Export;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The app's one capture surface for Copy as Rich Text pictures (folio-5ct, ADR 0621 second amendment): it creates its view
/// (<see cref="WebViewCaptureView"/> in the app) on the first copy that needs it, runs one copy at a time through a
/// <see cref="CaptureSurfaceDriver"/>, gives each copy <see cref="CopyTimeout"/> in all (a block the time does not reach keeps
/// its source), and closes the view after <see cref="IdleTimeout"/> without a copy. A view that failed is closed at once and
/// made again by the next copy. Window-free: the view comes from a factory, so tests use fakes.
/// </summary>
internal sealed class BlockCaptureSurface : IBlockRenderSurface, IAsyncDisposable
{
    /// <summary>How long a copy may take on the surface, the view's creation included.</summary>
    public static readonly TimeSpan DefaultCopyTimeout = TimeSpan.FromSeconds(10);

    /// <summary>How long the view stays open after the last copy.</summary>
    public static readonly TimeSpan DefaultIdleTimeout = TimeSpan.FromSeconds(60);

    private readonly Func<CancellationToken, Task<ICaptureSurfaceView>> _create;
    private readonly TimeProvider _time;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _timerGate = new();
    private ICaptureSurfaceView? _view;
    private CaptureSurfaceDriver? _driver;
    private ITimer? _idleTimer;
    private long _idleGeneration;
    private volatile bool _disposed;

    /// <param name="create">Makes a new view (loaded and ready); called on demand, any thread.</param>
    /// <param name="time">The clock of the timeouts.</param>
    /// <param name="log">Where failures and fallbacks are written.</param>
    /// <param name="copyTimeout">Default <see cref="DefaultCopyTimeout"/>.</param>
    /// <param name="idleTimeout">Default <see cref="DefaultIdleTimeout"/>.</param>
    public BlockCaptureSurface(
        Func<CancellationToken, Task<ICaptureSurfaceView>> create, TimeProvider time, ILogger log, TimeSpan? copyTimeout = null, TimeSpan? idleTimeout = null)
    {
        _create = create ?? throw new ArgumentNullException(nameof(create));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        CopyTimeout = copyTimeout ?? DefaultCopyTimeout;
        IdleTimeout = idleTimeout ?? DefaultIdleTimeout;
    }

    public TimeSpan CopyTimeout { get; }

    public TimeSpan IdleTimeout { get; }

    /// <summary>True while a view is open.</summary>
    public bool IsOpen => Volatile.Read(ref _view) is not null;

    /// <summary>How many views were made (tests and diagnostics).</summary>
    public int ViewsCreated { get; private set; }

    public async Task<IReadOnlyList<BlockPicture?>> RenderPicturesAsync(IReadOnlyList<CaptureBlockInput> blocks, double? contentWidth, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        var none = new BlockPicture?[blocks.Count];
        if (blocks.Count == 0 || _disposed)
        {
            return none;
        }

        using var timeout = new CancellationTokenSource(CopyTimeout, _time);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            await _gate.WaitAsync(deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _log.LogInformation("Capture surface: another copy held it for the whole {Timeout}; {Count} block(s) keep their source", CopyTimeout, blocks.Count);
            return none;
        }

        try
        {
            CancelIdle();
            if (_disposed) return none;
            if (_driver is null)
            {
                ICaptureSurfaceView view = await _create(deadline.Token).ConfigureAwait(false);
                ViewsCreated++;
                Volatile.Write(ref _view, view);
                _driver = new CaptureSurfaceDriver(view);
            }

            CaptureSurfaceResult result = await _driver.RenderAsync(blocks, contentWidth, deadline.Token).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (!result.Completed)
            {
                _log.LogInformation(
                    "Capture surface: the {Timeout} of the copy ran out; {Missing} of {Count} block(s) keep their source",
                    CopyTimeout, result.Pictures.Count(p => p is null), blocks.Count);
            }

            return result.Pictures;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The time ran out while the view was being made: it may never become ready, so it is not kept.
            _log.LogInformation("Capture surface: not ready within {Timeout}; {Count} block(s) keep their source", CopyTimeout, blocks.Count);
            await CloseAsync().ConfigureAwait(false);
            return none;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _log.LogWarning("Capture surface failed ({Type}: {Message}); {Count} block(s) keep their source; it is made again on the next copy", e.GetType().Name, e.Message, blocks.Count);
            await CloseAsync().ConfigureAwait(false);
            return none;
        }
        finally
        {
            if (!_disposed && _driver is not null) StartIdle();
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        CancelIdle();
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await CloseAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Closes the view; the caller holds the gate.</summary>
    private async Task CloseAsync()
    {
        ICaptureSurfaceView? view = Interlocked.Exchange(ref _view, null);
        _driver = null;
        if (view is null) return;
        try
        {
            await view.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException or System.Runtime.InteropServices.COMException)
        {
            _log.LogDebug("Capture surface: closing the view failed: {Message}", e.Message);
        }
    }

    private void StartIdle()
    {
        lock (_timerGate)
        {
            _idleTimer?.Dispose();
            long generation = ++_idleGeneration;
            _idleTimer = _time.CreateTimer(_ => _ = CloseWhenIdleAsync(generation), null, IdleTimeout, Timeout.InfiniteTimeSpan);
        }
    }

    private void CancelIdle()
    {
        lock (_timerGate)
        {
            _idleGeneration++;
            _idleTimer?.Dispose();
            _idleTimer = null;
        }
    }

    private async Task CloseWhenIdleAsync(long generation)
    {
        // A copy running now (it holds the gate) restarts the idle time when it ends.
        if (!await _gate.WaitAsync(0).ConfigureAwait(false)) return;
        try
        {
            lock (_timerGate)
            {
                if (generation != _idleGeneration) return;
                _idleTimer?.Dispose();
                _idleTimer = null;
            }

            if (_view is not null) _log.LogDebug("Capture surface: closed after {Idle} without a copy", IdleTimeout);
            await CloseAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }
}
