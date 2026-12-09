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
/// <remarks>Call members on the UI thread: WebView2 objects belong to the thread that created them.</remarks>
public sealed class AppWebEnvironment
{
    private readonly string _userDataFolder;
    private readonly TimeProvider _time;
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

    /// <summary>The last successful creation, or null before the first one completes.</summary>
    public WebEnvironmentCreation? LastCreation { get; private set; }

    /// <summary>True once creation has been started (by <see cref="GetAsync"/> or the prewarm).</summary>
    public bool IsCreationStarted => _creation is not null;

    /// <summary>
    /// Returns the shared environment, starting its creation on the first call. A failed creation
    /// is not cached: the next call tries again.
    /// </summary>
    public Task<CoreWebView2Environment> GetAsync()
    {
        Task<CoreWebView2Environment>? creation = _creation;
        if (creation is null || creation.IsFaulted || creation.IsCanceled)
        {
            creation = CreateAsync();
            _creation = creation;
        }

        return creation;
    }

    /// <summary>
    /// Starts creation at <see cref="DispatcherPriority.ApplicationIdle"/>, after the window has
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
        if (_creation is { IsCompletedSuccessfully: true } done && ReferenceEquals(done.Result, failed))
        {
            _creation = null;
        }
    }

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
