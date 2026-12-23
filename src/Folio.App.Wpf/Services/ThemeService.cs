using System.IO;
using System.Windows;
using Folio.Core.Settings;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using SettingsThemeMode = Folio.Core.Settings.ThemeMode;
using WpfThemeMode = System.Windows.ThemeMode;

namespace Folio.App.Wpf.Services;

/// <summary>
/// Resolves the effective light/dark theme (ADR 0071) from the <c>theme</c> setting (light, dark, system) and,
/// for "system", the Windows app mode (<c>HKCU\...\Themes\Personalize\AppsUseLightTheme</c>, read only). Applies it
/// to the WPF Fluent theme (<see cref="Application.ThemeMode"/>) and re-evaluates when the setting changes or Windows
/// broadcasts a preference change (<see cref="SystemEvents.UserPreferenceChanged"/>, which follows WM_SETTINGCHANGE).
/// Accent colour and high contrast are handled by the Fluent theme itself.
/// </summary>
/// <remarks>All state is touched on the UI thread; background events are posted through <see cref="IUiDispatcher"/>.</remarks>
internal sealed class ThemeService : IThemeService, IDisposable
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private readonly SettingsStore _settings;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger _log;
    private ThemeVariant _current;
    private ThemeVariant? _automationOverride;
    private bool _disposed;

    public ThemeService(SettingsStore settings, IUiDispatcher dispatcher, ILogger log)
    {
        _settings = settings;
        _dispatcher = dispatcher;
        _log = log;
        _current = Resolve(settings.Current.Theme, ReadSystemUsesLightTheme());
        settings.Changed += OnSettingsChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public event EventHandler<ThemeVariant>? Changed;

    /// <summary>
    /// Windows changed something about its look (contrast theme, accent colour, animations), whether or not
    /// <see cref="Current"/> changed with it. Raised on the UI thread; a listener compares what it reads (ADR 0879).
    /// </summary>
    public event EventHandler? SystemAppearanceChanged;

    public ThemeVariant Current => _current;

    /// <summary>True when Windows asks for reduced motion ("Animation effects" off). Folio's shell has no
    /// animations of its own; WPF menus and tooltips follow the same system parameters.</summary>
    public static bool ReduceMotion => !SystemParameters.ClientAreaAnimation;

    /// <summary>Applies <see cref="Current"/> to the application's Fluent theme. Call once at startup on the UI thread.</summary>
    public void ApplyToApplication()
    {
        Application.Current.ThemeMode = _current == ThemeVariant.Dark ? WpfThemeMode.Dark : WpfThemeMode.Light;
        ApplyText();
    }

    private void ApplyText()
    {
        if (Application.Current is { } app && app.CheckAccess()) // unit tests have none, or one on another thread
        {
            LightThemeText.Apply(app.Resources, _current == ThemeVariant.Light, WindowsContrast.IsOn);
        }
    }

    /// <summary>
    /// Automation only (<c>--automation</c>, ADR 0110): forces <paramref name="variant"/> regardless of the setting and
    /// the Windows app mode, applies it now and raises <see cref="Changed"/>. Never persisted; lasts for the process.
    /// </summary>
    internal void SetAutomationOverride(ThemeVariant variant)
    {
        _automationOverride = variant;
        Reevaluate();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _settings.Changed -= OnSettingsChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }

    internal static ThemeVariant Resolve(SettingsThemeMode mode, bool systemUsesLightTheme) => mode switch
    {
        SettingsThemeMode.Light => ThemeVariant.Light,
        SettingsThemeMode.Dark => ThemeVariant.Dark,
        _ => systemUsesLightTheme ? ThemeVariant.Light : ThemeVariant.Dark,
    };

    private static bool ReadSystemUsesLightTheme()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey, writable: false);
            // Missing key or value (older Windows, stripped images): Windows' default app mode is light.
            return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return true;
        }
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.OldSettings.Theme != e.NewSettings.Theme)
        {
            _dispatcher.Post(Reevaluate);
        }
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) => _dispatcher.Post(OnSystemAppearanceChanged);

    internal void OnSystemAppearanceChanged()
    {
        Reevaluate();
        if (!_disposed)
        {
            ApplyText(); // a contrast theme was switched on or off
            SystemAppearanceChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Reevaluate()
    {
        if (_disposed)
        {
            return;
        }

        ThemeVariant next = _automationOverride ?? Resolve(_settings.Current.Theme, ReadSystemUsesLightTheme());
        if (next == _current)
        {
            return;
        }

        _log.LogInformation("Theme changed to {Theme} (setting {Setting})", next, _settings.Current.Theme);
        _current = next;
        ApplyToApplication();
        Changed?.Invoke(this, next);
    }
}
