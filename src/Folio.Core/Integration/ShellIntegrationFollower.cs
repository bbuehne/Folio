using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Folio.Core.Updates;
using Microsoft.Extensions.Logging;

namespace Folio.Core.Integration;

/// <summary>
/// Keeps the registry in step with the integration settings of a running, installed Folio (ADR 0724, 0731): the file
/// association toggles (<c>fileAssociations.*</c>), the <c>folio</c> command on PATH (<c>shell.folioOnPath</c>) and the Explorer
/// preview handler (<c>shell.explorerPreview</c>, ADR 0736). Once at
/// start (an edit made while Folio was closed, and the PATH migration of an older install), then on every change of those
/// keys, from the Settings window or an external edit of settings.json. Work runs on the injected
/// runner (the thread pool in the app), one change at a time, always applying the latest settings; failures are logged,
/// never thrown.
/// </summary>
public sealed class ShellIntegrationFollower : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly ShellIntegration _integration;
    private readonly ILogger _log;
    private readonly Action<Action> _run;
    private readonly AppPaths? _paths;
    private readonly Func<bool> _isPreviewHandlerRunning;
    private readonly object _gate = new();
    private bool _disposed;

    /// <param name="settings">The settings followed.</param>
    /// <param name="integration">Writes the registry.</param>
    /// <param name="log">Where results go.</param>
    /// <param name="run">Runs a piece of work; null means the thread pool. Tests pass a synchronous runner.</param>
    /// <param name="paths">
    /// When given, the Explorer preview handler's LocalLow folder (<see cref="AppPaths.PreviewHandlerDirectory"/>) is
    /// removed whenever <c>shell.explorerPreview</c> is applied as off and no handler process is running (folio-4x5.18).
    /// </param>
    /// <param name="isPreviewHandlerRunning">True while a Folio.PreviewHandler.exe runs (its files are open); null means never.</param>
    public ShellIntegrationFollower(SettingsStore settings, ShellIntegration integration, ILogger log, Action<Action>? run = null,
        AppPaths? paths = null, Func<bool>? isPreviewHandlerRunning = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _integration = integration ?? throw new ArgumentNullException(nameof(integration));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _run = run ?? (work => ThreadPool.QueueUserWorkItem(_ => work()));
        _paths = paths;
        _isPreviewHandlerRunning = isPreviewHandlerRunning ?? (() => false);
        _settings.Changed += OnChanged;
    }

    /// <summary>Applies the current settings once.</summary>
    public void Start() => _run(ApplyLatest);

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
        }

        _settings.Changed -= OnChanged;
    }

    private void OnChanged(object? sender, SettingsChangedEventArgs e)
    {
        // Only the keys that reach the registry: fileAssociations.askToMakeDefault is read by the default-app offer alone (ADR 0735).
        if (e.OldSettings.FileAssociations.Markdown != e.NewSettings.FileAssociations.Markdown
            || e.OldSettings.FileAssociations.Html != e.NewSettings.FileAssociations.Html
            || e.OldSettings.FileAssociations.Latex != e.NewSettings.FileAssociations.Latex
            || e.OldSettings.FileAssociations.Text != e.NewSettings.FileAssociations.Text
            || e.OldSettings.FileAssociations.Folders != e.NewSettings.FileAssociations.Folders
            || e.OldSettings.Shell != e.NewSettings.Shell)
        {
            _run(ApplyLatest);
        }
    }

    private void ApplyLatest()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                ShellIntegrationRun run = _integration.ApplySettings(_settings);
                if (run.Migration.Outcome is PathSettingMigrationOutcome.Migrated or PathSettingMigrationOutcome.NotWritten)
                {
                    _log.LogInformation("PATH setting migration: {Outcome} ({Error})", run.Migration.Outcome, run.Migration.Error);
                }

                _log.LogInformation(
                    "Shell integration applied (markdown {Markdown}, html {Html}, latex {Latex}, text {Text}, folders {Folders}, changed {Changed}; folio on PATH {OnPath}: {Path}; explorer preview {Preview}: registered {Registered}, left to another handler {Blocked}) for {Exe}",
                    run.Associations.Markdown, run.Associations.Html, run.Associations.Latex, run.Associations.Text, run.Associations.Folders, run.Result.AssociationsChanged, run.FolioOnPath, run.Result.Path,
                    run.ExplorerPreview, string.Join(' ', run.Result.ExplorerPreview?.Registered ?? []), string.Join(' ', run.Result.ExplorerPreview?.Blocked ?? []), LogPrivacy.OwnPath(_integration.ExePath));
                if (!run.ExplorerPreview)
                {
                    RemovePreviewHandlerData();
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException or ArgumentException)
            {
                _log.LogError(ex, "Shell integration could not be applied");
            }
        }
    }

    /// <summary>
    /// The handler is off: its logs and WebView2 user data go too. Skipped while a handler process still runs (Explorer keeps
    /// one for a while after the last preview; deleting a live WebView2 user data folder half-way helps nobody): the next
    /// application (next start, next settings change) or the uninstall hook removes it then. One attempt, never throws.
    /// </summary>
    private void RemovePreviewHandlerData()
    {
        if (_paths is null || !Directory.Exists(_paths.PreviewHandlerDirectory))
        {
            return;
        }

        if (_isPreviewHandlerRunning())
        {
            _log.LogInformation("Explorer preview is off; its folder {Path} is kept while a preview handler process still runs", LogPrivacy.OwnPath(_paths.PreviewHandlerDirectory));
            return;
        }

        UninstallCleanupResult result = UninstallCleanup.DeletePreviewHandlerData(_paths, null, TimeSpan.Zero);
        if (result.Deleted)
        {
            _log.LogInformation("Explorer preview is off; its folder {Path} was removed", LogPrivacy.OwnPath(_paths.PreviewHandlerDirectory));
        }
        else
        {
            _log.LogWarning("Explorer preview is off; its folder {Path} could not be removed: {Error}", LogPrivacy.OwnPath(_paths.PreviewHandlerDirectory), result.Error);
        }
    }
}
