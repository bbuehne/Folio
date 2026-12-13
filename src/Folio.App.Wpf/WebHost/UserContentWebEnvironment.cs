using System.IO;
using Folio.Core.Paths;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The one <see cref="CoreWebView2Environment"/> for user content (SPEC 5.6, ARCHITECTURE 5.1; folio-7kw.6, ADR 0400): the
/// rendered view of HTML documents. Its own user data folder (<see cref="AppPaths.WebView2UserContentDataDirectory"/>), so
/// its own browser process, cookies, storage and cache, apart from the app's pages; and its own WebView2 thread, so a hostile
/// or hung page that keeps its browser process busy never delays a call on the app pages' thread (ADR 0135).
/// Created on first use, never at startup. Nothing here can reach the bridge: views from it get no web messages, no host
/// objects and no injected scripts (<see cref="UserContentLockdown"/>). Its browser arguments
/// (<see cref="UserContentLockdown.BrowserArguments"/>, ADR 0820) stop Chromium from connecting anywhere itself; they apply to
/// this environment only (the app pages' environment has its own folder and none of them), and no other environment ever uses
/// this folder, so WebView2's rule that environments sharing a folder use identical options cannot be broken.
/// </summary>
public sealed class UserContentWebEnvironment : IDisposable
{
    private readonly string _userDataFolder;
    private readonly string _browserArguments;
    private readonly Lock _gate = new();
    private readonly WebViewThread _thread = new("Folio user-content WebView2 thread");
    private Task<CoreWebView2Environment>? _creation;

    public UserContentWebEnvironment(AppPaths paths)
        : this(paths, UserContentLockdown.BrowserArguments)
    {
    }

    /// <summary>With other browser arguments than <see cref="UserContentLockdown.BrowserArguments"/>: only for the tests' control
    /// environment, which shows that a network probe would reach its listener without them (folio-qd3).</summary>
    internal UserContentWebEnvironment(AppPaths paths, string browserArguments)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(browserArguments);
        _userDataFolder = paths.WebView2UserContentDataDirectory;
        _browserArguments = browserArguments;
    }

    public string UserDataFolder => _userDataFolder;

    /// <summary>The WebView2 thread of every user-content view; post to it with <see cref="WebViewThread.Post"/>.</summary>
    internal WebViewThread WebThread => _thread;

    /// <summary>The browser version of the created environment, or null before creation (diagnostics).</summary>
    public string? BrowserVersion { get; private set; }

    /// <summary>
    /// Returns the shared environment, creating it (on the WebView2 thread) on the first call. A failed creation is not cached.
    /// Any thread; use the result only on the WebView2 thread.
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

    /// <summary>Drops <paramref name="failed"/> so the next <see cref="GetAsync"/> creates a new one (browser process died).</summary>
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

    /// <summary>Stops the WebView2 thread. Close every view first.</summary>
    public void Dispose() => _thread.Dispose();

    private async Task<CoreWebView2Environment> CreateAsync()
    {
        Directory.CreateDirectory(_userDataFolder);
        var options = new CoreWebView2EnvironmentOptions
        {
            AreBrowserExtensionsEnabled = false,
            EnableTrackingPrevention = true,
            AdditionalBrowserArguments = _browserArguments,
        };
        CoreWebView2Environment environment =
            await CoreWebView2Environment.CreateAsync(browserExecutableFolder: null, _userDataFolder, options);
        BrowserVersion = environment.BrowserVersionString;
        return environment;
    }
}
