using Folio.Core.Settings;
using Folio.PreviewHandler.Interop;
using Microsoft.Win32;

namespace Folio.PreviewHandler;

/// <summary>
/// The page theme of the preview, chosen like Folio's own window (ThemeService, EditorHostService.CurrentTheme): Windows
/// high contrast wins; otherwise Folio's <c>theme</c> setting, and for <c>system</c> (the default) Windows' app mode
/// (<c>HKCU\...\Themes\Personalize\AppsUseLightTheme</c>, read only).
/// </summary>
internal static class PreviewTheme
{
    public const string Light = "light";
    public const string Dark = "dark";
    public const string HighContrast = "highContrast";

    /// <summary>The page theme for these inputs. <paramref name="appsUseLightTheme"/> null (unreadable) means light.</summary>
    public static string Resolve(ThemeMode setting, bool? appsUseLightTheme, bool highContrast) =>
        highContrast ? HighContrast
        : setting switch
        {
            ThemeMode.Light => Light,
            ThemeMode.Dark => Dark,
            _ => appsUseLightTheme == false ? Dark : Light,
        };

    /// <summary>The theme now, from the system.</summary>
    public static string Current(ThemeMode setting) => Resolve(setting, AppsUseLightTheme(), IsHighContrastOn());

    /// <summary>The page background of a theme, for the window behind the WebView2 (no white flash in a dark pane).</summary>
    public static (byte R, byte G, byte B) Background(string theme) => theme switch
    {
        Dark => (0x1E, 0x1E, 0x1E),
        HighContrast => (0, 0, 0),
        _ => (0xFF, 0xFF, 0xFF),
    };

    private static bool? AppsUseLightTheme()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", writable: false);
            return key?.GetValue("AppsUseLightTheme") is int value ? value != 0 : null;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private static unsafe bool IsHighContrastOn()
    {
        var info = new NativeMethods.HighContrast { Size = (uint)sizeof(NativeMethods.HighContrast) };
        return NativeMethods.SystemParametersInfo(NativeMethods.SPI_GETHIGHCONTRAST, info.Size, &info, 0)
            && (info.Flags & NativeMethods.HCF_HIGHCONTRASTON) != 0;
    }
}
