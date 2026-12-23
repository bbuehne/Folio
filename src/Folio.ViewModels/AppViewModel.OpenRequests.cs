using Folio.Core.OpenRequests;
using Folio.Core.Settings;
using Folio.ViewModels.Connections;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels;

/// <summary>Connectors that ask to open a project file (ADR 0881).</summary>
public sealed partial class AppViewModel
{
    private OpenRequestPromptViewModel? _openRequests;

    /// <summary>The question and notices about connectors' requests, or null until <see cref="AttachOpenRequests"/>. The shell shows it as a
    /// bar in the most recently active window only.</summary>
    public OpenRequestPromptViewModel? OpenRequests => _openRequests;

    /// <summary>Starts taking requests. Call once at startup, after <see cref="AttachSettings"/>.</summary>
    /// <param name="disk">Looks at project folders without following links.</param>
    /// <param name="attention">Flashes the taskbar button, without activation; null flashes nothing.</param>
    /// <param name="isFolioForeground">Whether the person works in a Folio window now (UI thread).</param>
    /// <param name="time">The clock of the time limits; null is the system's.</param>
    public OpenRequestPromptViewModel AttachOpenRequests(
        IProjectDisk disk, ITaskbarAttention? attention, Func<bool> isFolioForeground, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(disk);
        ArgumentNullException.ThrowIfNull(isFolioForeground);
        ObjectDisposedException.ThrowIf(_disposed, this);
        SettingsStore store = _settingsStore ?? throw new InvalidOperationException("Attach settings before open requests.");
        if (_openRequests is not null)
        {
            throw new InvalidOperationException("Open requests are already attached.");
        }

        _openRequests = new OpenRequestPromptViewModel(this, store, _dispatcher, disk, attention, isFolioForeground, time ?? TimeProvider.System);
        OnPropertyChanged(nameof(OpenRequests));
        return _openRequests;
    }

    private void DisposeOpenRequests() => _openRequests?.Dispose();
}
