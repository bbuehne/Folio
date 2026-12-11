using Folio.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Folio.Core.Integration;

/// <summary>
/// Keeps the registry in step with the association toggles of a running, installed Folio (ADR 0724): once at start (an
/// edit made while Folio was closed), then on every change of <c>fileAssociations.*</c>, from the Settings window or an
/// external edit of settings.json. Work runs on the injected runner (the thread pool in the app), one change at a time,
/// always applying the latest settings; failures are logged, never thrown.
/// </summary>
public sealed class FileAssociationFollower : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly ShellIntegration _integration;
    private readonly ILogger _log;
    private readonly Action<Action> _run;
    private readonly object _gate = new();
    private bool _disposed;

    /// <param name="run">Runs a piece of work; null means the thread pool. Tests pass a synchronous runner.</param>
    public FileAssociationFollower(SettingsStore settings, ShellIntegration integration, ILogger log, Action<Action>? run = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _integration = integration ?? throw new ArgumentNullException(nameof(integration));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _run = run ?? (work => ThreadPool.QueueUserWorkItem(_ => work()));
        _settings.Changed += OnChanged;
    }

    /// <summary>Applies the current toggles once.</summary>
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
        if (e.OldSettings.FileAssociations != e.NewSettings.FileAssociations)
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

            FileAssociationSettings wanted = _settings.Current.FileAssociations;
            try
            {
                ShellIntegrationResult result = _integration.ApplyAssociations(wanted);
                _log.LogInformation(
                    "File associations applied (markdown {Markdown}, html {Html}, changed {Changed}) for {Exe}",
                    wanted.Markdown, wanted.Html, result.AssociationsChanged, _integration.ExePath);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException or ArgumentException)
            {
                _log.LogError(ex, "File associations could not be applied (markdown {Markdown}, html {Html})", wanted.Markdown, wanted.Html);
            }
        }
    }
}
