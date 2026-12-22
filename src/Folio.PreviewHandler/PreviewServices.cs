using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;

namespace Folio.PreviewHandler;

/// <summary>What every preview of one server process shares: the loop, the log, paths, the WebView2 environment.</summary>
internal sealed class PreviewServices
{
    /// <summary>How long a preview may take to read its file before the pane says so instead.</summary>
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(10);

    /// <summary>How long creating the WebView2 environment or a controller may take before the plain fallback shows.</summary>
    public static readonly TimeSpan WebViewTimeout = TimeSpan.FromSeconds(30);

    private readonly HashSet<PreviewSession> _sessions = [];
    private Task<CoreWebView2Environment>? _environment;

    public PreviewServices(StaLoop loop, ILoggerFactory loggers, AppPaths paths, string webRoot)
    {
        Loop = loop;
        Loggers = loggers;
        Log = loggers.CreateLogger("Folio.PreviewHandler");
        Paths = paths;
        WebRoot = webRoot;
    }

    public StaLoop Loop { get; }

    public ILoggerFactory Loggers { get; }

    public ILogger Log { get; }

    public AppPaths Paths { get; }

    /// <summary>The built web layer (<c>&lt;exe folder&gt;\web</c>), holding <c>explorer-preview.html</c>.</summary>
    public string WebRoot { get; }

    /// <summary>
    /// The WebView2 user data folder of the preview handler: its own, never the app's (ADR 0736), in the Low-integrity root
    /// because the process usually runs at Low integrity and WebView2 needs to write it (folio-4x5.18).
    /// </summary>
    public string UserDataFolder => Paths.PreviewHandlerWebView2Directory;

    /// <summary>Where the log is written: the plain fallback message names it.</summary>
    public string LogsDirectory { get; init; } = string.Empty;

    /// <summary>When the last preview ended (or the server started): the idle exit counts from here.</summary>
    public DateTime LastActivityUtc { get; private set; } = DateTime.UtcNow;

    /// <summary>Previews that hold a window now.</summary>
    public int LiveSessions => _sessions.Count;

    /// <summary>
    /// Ends previews whose pane is gone without <c>Unload</c>: Explorer or its preview host ended. They would count as live for
    /// good, and this process would never exit (folio-927.10). Called on the loop's thread from the idle check.
    /// </summary>
    public void EndAbandoned()
    {
        foreach (PreviewSession session in _sessions.Where(s => s.IsAbandoned).ToArray())
        {
            Log.LogInformation("The preview pane is gone without unloading its preview; ending the preview");
            session.Unload();
        }
    }

    public void Started(PreviewSession session)
    {
        _sessions.Add(session);
        LastActivityUtc = DateTime.UtcNow;
    }

    public void Ended(PreviewSession session)
    {
        _sessions.Remove(session);
        LastActivityUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// The settings the preview follows, read now and read-only (the file is never written here):
    /// <c>largeFile.previewThresholdBytes</c>. Not the theme: the preview follows Windows' mode (ADR 0736 amendment 2).
    /// Defaults when the file is missing or unusable.
    /// </summary>
    public FolioSettings ReadSettings()
    {
        try
        {
            using var store = new SettingsStore(Paths);
            return store.Current;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.LogWarning(e, "Settings could not be read; using defaults");
            return FolioSettings.Defaults;
        }
    }

    /// <summary>
    /// The shared WebView2 environment, created once per process on the loop's thread. A failed creation is forgotten,
    /// so the next preview tries again (the runtime may have been installed meanwhile).
    /// </summary>
    public Task<CoreWebView2Environment> EnvironmentAsync()
    {
        if (_environment is { IsFaulted: false, IsCanceled: false })
        {
            return _environment;
        }

        _environment = CreateEnvironmentAsync();
        return _environment;
    }

    private async Task<CoreWebView2Environment> CreateEnvironmentAsync()
    {
        Directory.CreateDirectory(UserDataFolder);
        var options = new CoreWebView2EnvironmentOptions
        {
            AreBrowserExtensionsEnabled = false,
        };
        CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(null, UserDataFolder, options).ConfigureAwait(true);
        Log.LogInformation("WebView2 {Version} ready (user data {Folder})", environment.BrowserVersionString, LogPrivacy.OwnPath(UserDataFolder));
        return environment;
    }
}
