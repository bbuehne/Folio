using Folio.Core.Theming;
using Folio.PreviewHandler.Interop;
using Microsoft.Win32;

namespace Folio.PreviewHandler;

/// <summary>
/// The page theme of the preview: it matches the Explorer window it sits in, not Folio's own windows (owner decision q17,
/// ADR 0736 amendment 2). Windows high contrast wins, light or dark as its window background is (ADR 0879); otherwise Windows' app mode
/// (<c>HKCU\...\Themes\Personalize\AppsUseLightTheme</c>, read only; unreadable means light). Folio's <c>theme</c> setting
/// is deliberately not an input: it styles Folio's windows only.
/// </summary>
internal static class PreviewTheme
{
    public const string Light = "light";
    public const string Dark = "dark";
    public const string HighContrast = "highContrast";
    public const string HighContrastLight = "highContrastLight";

    /// <summary>
    /// Test hook: <c>1</c> (light) or <c>0</c> (dark) stands in for Windows' app mode, so tests neither depend on nor change
    /// the machine's setting. Honoured only when the data directory is overridden (<c>--data-dir</c>/<c>FOLIO_DATA_DIR</c>),
    /// like the other <c>FOLIO_TEST_*</c> hooks; any other value is ignored. High contrast still wins.
    /// </summary>
    public const string TestAppsUseLightThemeVariable = "FOLIO_TEST_APPS_USE_LIGHT_THEME";

    /// <summary>The page theme for these inputs. <paramref name="appsUseLightTheme"/> null (unreadable) means light.</summary>
    public static string Resolve(bool? appsUseLightTheme, bool highContrast, bool contrastIsLight) =>
        highContrast ? (contrastIsLight ? HighContrastLight : HighContrast)
        : appsUseLightTheme == false ? Dark
        : Light;

    /// <summary>The theme now, from the system (or the test hook when <paramref name="dataDirOverridden"/>).</summary>
    public static string Current(bool dataDirOverridden) =>
        Resolve(
            TestOverride(Environment.GetEnvironmentVariable(TestAppsUseLightThemeVariable), dataDirOverridden) ?? AppsUseLightTheme(),
            IsHighContrastOn(),
            HasLightWindowColor());

    /// <summary>
    /// The app mode the test hook asks for (<see cref="TestAppsUseLightThemeVariable"/>), or null to read Windows': only
    /// with an overridden data directory, and only for exactly <c>0</c> or <c>1</c>.
    /// </summary>
    public static bool? TestOverride(string? value, bool dataDirOverridden) =>
        !dataDirOverridden ? null
        : value switch
        {
            "1" => true,
            "0" => false,
            _ => null,
        };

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

    private static bool HasLightWindowColor()
    {
        uint color = NativeMethods.GetSysColor(NativeMethods.COLOR_WINDOW); // 0x00BBGGRR
        return ContrastTheme.IsLightBackground((byte)color, (byte)(color >> 8), (byte)(color >> 16));
    }

    private static unsafe bool IsHighContrastOn()
    {
        var info = new NativeMethods.HighContrast { Size = (uint)sizeof(NativeMethods.HighContrast) };
        return NativeMethods.SystemParametersInfo(NativeMethods.SPI_GETHIGHCONTRAST, info.Size, &info, 0)
            && (info.Flags & NativeMethods.HCF_HIGHCONTRASTON) != 0;
    }
}
