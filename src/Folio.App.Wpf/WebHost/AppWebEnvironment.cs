using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using Folio.Core.Paths;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>Timing of one environment creation, for startup measurements (SPEC 6).</summary>
public sealed record WebEnvironmentCreation(DateTimeOffset StartedAt, TimeSpan Duration, string BrowserVersion);

/// <summary>
/// The one shared <see cref="CoreWebView2Environment"/> for app pages (ARCHITECTURE 5.1; ADR
/// 0020, 0090): user data folder <see cref="AppPaths.WebView2AppDataDirectory"/>, created lazily on
/// first use (or by <see cref="PrewarmWhenIdle"/> once the first window has rendered), never on
/// the critical startup path. Every app-page WebView2 is created from it, so they share one
/// browser process. The isolated user-content environment is a separate, later component
/// (folio-7kw.6) with its own folder; nothing here can create it.
/// </summary>
/// <remarks>
/// The environment and every WebView2 object created from it live on <see cref="Dispatcher"/>, a dedicated
/// WebView2 thread this object owns (ADR 0135, folio-6oh), never on the UI thread. <see cref="GetAsync"/> may be
/// called from any thread; the environment it returns may only be used on <see cref="Dispatcher"/>'s thread (use
/// <see cref="InvokeAsync{T}"/>).
/// </remarks>
public sealed class AppWebEnvironment : IDisposable
{
    private readonly string _userDataFolder;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private readonly WebViewThread _thread = new();
    private Task<CoreWebView2Environment>? _creation;

    public AppWebEnvironment(AppPaths paths, string? webRoot = null, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _userDataFolder = paths.WebView2AppDataDirectory;
        WebRoot = Path.GetFullPath(webRoot ?? DefaultWebRoot);
        _time = timeProvider ?? TimeProvider.System;
    }

    /// <summary><c>web\</c> beside Folio.exe (FolioWeb.targets copies the Vite build there).</summary>
    public static string DefaultWebRoot => Path.Combine(AppContext.BaseDirectory, "web");

    /// <summary>Folder mapped to <see cref="AppPagePolicy.AppHost"/>.</summary>
    public string WebRoot { get; }

    public string UserDataFolder => _userDataFolder;

    /// <summary>The dispatcher of the WebView2 thread: the environment and every controller live there.</summary>
    public Dispatcher Dispatcher => _thread.Dispatcher;

    /// <summary>The WebView2 thread; post to it with <see cref="WebViewThread.Post"/> (no dispatcher lock).</summary>
    internal WebViewThread WebThread => _thread;

    /// <summary>The last successful creation, or null before the first one completes.</summary>
    public WebEnvironmentCreation? LastCreation { get; private set; }

    /// <summary>True once creation has been started (by <see cref="GetAsync"/> or the prewarm).</summary>
    public bool IsCreationStarted
    {
        get
        {
            lock (_gate) return _creation is not null;
        }
    }

    /// <summary>
    /// Returns the shared environment, starting its creation (on the WebView2 thread) on the first call. A failed
    /// creation is not cached: the next call tries again. Any thread; use the result only on <see cref="Dispatcher"/>.
    /// </summary>
    public Task<CoreWebView2Environment> GetAsync()
    {
        lock (_gate)
        {
            Task<CoreWebView2Environment>? creation = _creation;
            if (creation is null || creation.IsFaulted || creation.IsCanceled)
            {
                creation = _thread.InvokeAsync(CreateAsync);
                _creation = creation;
            }

            return creation;
        }
    }

    /// <summary>Runs <paramref name="action"/> with the environment on the WebView2 thread (for diagnostics and tests).</summary>
    public async Task<T> InvokeAsync<T>(Func<CoreWebView2Environment, T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        CoreWebView2Environment environment = await GetAsync().ConfigureAwait(false);
        return await _thread.InvokeAsync(() => action(environment)).ConfigureAwait(false);
    }

    /// <summary>
    /// Starts creation at <see cref="DispatcherPriority.ApplicationIdle"/> of the UI thread, after the window has
    /// rendered and input is handled, so the first tab finds it ready without delaying startup.
    /// </summary>
    public void PrewarmWhenIdle(Dispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
        {
            // Failures surface again (and are retried) when a tab calls GetAsync.
            _ = GetAsync().ContinueWith(static t => _ = t.Exception, TaskScheduler.Default);
        });
    }

    /// <summary>
    /// Drops <paramref name="failed"/> so the next <see cref="GetAsync"/> creates a new environment,
    /// used when the browser process died and creating a WebView from the old one fails.
    /// </summary>
    public void Invalidate(CoreWebView2Environment failed)
    {
        ArgumentNullException.ThrowIfNull(failed);
        lock (_gate)
        {
            if (_creation is { IsCompletedSuccessfully: true } done && ReferenceEquals(done.Result, failed))
            {
                _creation = null;
            }
        }
    }

    /// <summary>Stops the WebView2 thread. Close every WebView first.</summary>
    public void Dispose() => _thread.Dispose();

    private async Task<CoreWebView2Environment> CreateAsync()
    {
        DateTimeOffset started = _time.GetUtcNow();
        long t0 = Stopwatch.GetTimestamp();
        Directory.CreateDirectory(_userDataFolder);
        var options = new CoreWebView2EnvironmentOptions
        {
            AreBrowserExtensionsEnabled = false,
        };
        CoreWebView2Environment environment =
            await CoreWebView2Environment.CreateAsync(browserExecutableFolder: null, _userDataFolder, options);
        LastCreation = new WebEnvironmentCreation(started, Stopwatch.GetElapsedTime(t0), environment.BrowserVersionString);
        return environment;
    }
}
