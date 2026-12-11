using System.Runtime.InteropServices;
using Folio.Core.Settings;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Folio.App.Wpf.Services;

/// <summary>
/// Reads the Windows text size (Settings &gt; Accessibility &gt; Text size) for the interface scale (folio-4x5.16, ADR 0734).
/// <para>
/// The value comes from the WinRT <c>Windows.UI.ViewManagement.UISettings.TextScaleFactor</c> (IUISettings2), activated with
/// <c>RoActivateInstance</c> and called through its vtable, so the app keeps its plain <c>net10.0-windows</c> target (no Windows
/// SDK projection). If WinRT cannot be used the value is read from <c>HKCU\Software\Microsoft\Accessibility\TextScaleFactor</c>
/// (percent), where Windows stores it; if neither works the factor is 1.0.
/// </para>
/// <para>
/// Changes: Windows broadcasts WM_SETTINGCHANGE when the text size changes, which WPF raises as
/// <see cref="SystemEvents.UserPreferenceChanged"/>; the factor is read again then and <see cref="Changed"/> is raised when it
/// differs. Reads happen on the UI thread (posted through <see cref="IUiDispatcher"/>), which has COM initialized.
/// </para>
/// </summary>
internal sealed partial class WindowsTextScale : IWindowsTextScale, IDisposable
{
    private const string AccessibilityKey = @"Software\Microsoft\Accessibility";
    private const string UiSettingsClass = "Windows.UI.ViewManagement.UISettings";

    /// <summary>IID of IUISettings2 (windows.ui.viewmanagement.h, Windows SDK 10.0.26100.0).</summary>
    private static readonly Guid IidUiSettings2 = new("bad82401-2721-44f9-bb91-2bb228be442f");

    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger _log;
    private double _factor;
    private bool _disposed;

    public WindowsTextScale(IUiDispatcher dispatcher, ILogger log)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _factor = Read(log);
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public event EventHandler? Changed;

    public double Factor => Volatile.Read(ref _factor);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }

    /// <summary>Reads the factor again and raises <see cref="Changed"/> when it differs. UI thread.</summary>
    internal void Refresh()
    {
        if (_disposed)
        {
            return;
        }

        double next = Read(_log);
        double previous = Interlocked.Exchange(ref _factor, next);
        if (previous != next)
        {
            _log.LogInformation("Windows text size changed from {Previous} to {Next}", previous, next);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) => _dispatcher.Post(Refresh);

    /// <summary>The text scale factor now, clamped to 1.0..2.25; 1.0 when it cannot be read.</summary>
    internal static double Read(ILogger log)
    {
        try
        {
            if (TryReadWinRt(out double winrt))
            {
                return ZoomLevels.NormalizeWindowsTextScale(winrt);
            }
        }
        catch (Exception ex) when (ex is COMException or DllNotFoundException or EntryPointNotFoundException or InvalidCastException)
        {
            log.LogDebug(ex, "UISettings.TextScaleFactor could not be read; trying the registry");
        }

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(AccessibilityKey, writable: false);
            if (key?.GetValue("TextScaleFactor") is int percent)
            {
                return ZoomLevels.NormalizeWindowsTextScale(percent / 100.0);
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            log.LogDebug(ex, "The Windows text size could not be read from the registry");
        }

        return 1.0;
    }

    private static unsafe bool TryReadWinRt(out double factor)
    {
        factor = 1.0;
        nint className = 0;
        nint inspectable = 0;
        nint settings2 = 0;
        try
        {
            int hr = WindowsCreateString(UiSettingsClass, (uint)UiSettingsClass.Length, out className);
            if (hr < 0)
            {
                return false;
            }

            hr = RoActivateInstance(className, out inspectable);
            if (hr < 0 || inspectable == 0)
            {
                return false;
            }

            Guid iid = IidUiSettings2;
            hr = Marshal.QueryInterface(inspectable, in iid, out settings2);
            if (hr < 0 || settings2 == 0)
            {
                return false;
            }

            // IUISettings2 vtable: IUnknown (3), IInspectable (3), then get_TextScaleFactor, add_/remove_TextScaleFactorChanged.
            nint* vtable = *(nint**)settings2;
            var getTextScaleFactor = (delegate* unmanaged[Stdcall]<nint, double*, int>)vtable[6];
            double value;
            hr = getTextScaleFactor(settings2, &value);
            if (hr < 0 || !double.IsFinite(value))
            {
                return false;
            }

            factor = value;
            return true;
        }
        finally
        {
            if (settings2 != 0)
            {
                Marshal.Release(settings2);
            }

            if (inspectable != 0)
            {
                Marshal.Release(inspectable);
            }

            if (className != 0)
            {
                _ = WindowsDeleteString(className);
            }
        }
    }

    [LibraryImport("combase.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WindowsCreateString(string sourceString, uint length, out nint hstring);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(nint hstring);

    [LibraryImport("combase.dll")]
    private static partial int RoActivateInstance(nint activatableClassId, out nint instance);
}
