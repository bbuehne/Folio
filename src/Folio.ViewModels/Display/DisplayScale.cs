using Folio.Core.Settings;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Display;

/// <summary>
/// The scale Folio's interface is drawn at (folio-4x5.16, ADR 0734): <c>display.interfaceScale</c>, times the Windows text size
/// while <c>display.followWindowsTextSize</c> is on (<see cref="ZoomLevels.EffectiveInterfaceScale"/>). Follows both live. The shell
/// scales its windows by <see cref="InterfaceScale"/>; the editor pages draw their own bars at it.
/// </summary>
/// <remarks>Thread-safe. <see cref="Changed"/> is raised on the thread of the change (the settings watcher or the shell's).</remarks>
public sealed class DisplayScale : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly IWindowsTextScale _windows;
    private readonly Lock _gate = new();
    private double _windowsTextScale;
    private double _interfaceScale;
    private bool _disposed;

    public DisplayScale(SettingsStore settings, IWindowsTextScale windows)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _windows = windows ?? throw new ArgumentNullException(nameof(windows));
        _windowsTextScale = ZoomLevels.NormalizeWindowsTextScale(windows.Factor);
        _interfaceScale = ZoomLevels.EffectiveInterfaceScale(settings.Current.Display, _windowsTextScale);
        settings.Changed += OnSettingsChanged;
        windows.Changed += OnWindowsChanged;
    }

    /// <summary>Raised after <see cref="InterfaceScale"/> or <see cref="WindowsTextScale"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The Windows text size now (1.0 to 2.25), whether or not it is followed.</summary>
    public double WindowsTextScale
    {
        get
        {
            lock (_gate)
            {
                return _windowsTextScale;
            }
        }
    }

    /// <summary>The effective interface scale (1.0 to <see cref="ZoomLevels.MaxEffectiveInterfaceScale"/>).</summary>
    public double InterfaceScale
    {
        get
        {
            lock (_gate)
            {
                return _interfaceScale;
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _settings.Changed -= OnSettingsChanged;
        _windows.Changed -= OnWindowsChanged;
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.OldSettings.Display != e.NewSettings.Display)
        {
            Recompute();
        }
    }

    private void OnWindowsChanged(object? sender, EventArgs e) => Recompute();

    private void Recompute()
    {
        bool changed;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            double windows = ZoomLevels.NormalizeWindowsTextScale(_windows.Factor);
            double scale = ZoomLevels.EffectiveInterfaceScale(_settings.Current.Display, windows);
            changed = windows != _windowsTextScale || scale != _interfaceScale;
            _windowsTextScale = windows;
            _interfaceScale = scale;
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
