using System.Runtime.InteropServices;
using Folio.Core.Theming;

namespace Folio.App.Wpf.Services;

/// <summary>
/// Windows' contrast theme as it is now (ADR 0879). Asked directly: WPF's <c>SystemParameters</c> and <c>SystemColors</c>
/// keep the last value until their own window has handled the change message, which may be after ours.
/// </summary>
internal static partial class WindowsContrast
{
    private const uint SpiGetHighContrast = 0x0042;
    private const uint HighContrastOn = 0x1;
    private const int ColorWindow = 5;

    [StructLayout(LayoutKind.Sequential)]
    private struct HighContrastInfo
    {
        public uint Size;
        public uint Flags;
        public nint DefaultScheme;
    }

    /// <summary>True while a contrast theme is on.</summary>
    public static bool IsOn
    {
        get
        {
            var info = new HighContrastInfo { Size = (uint)Marshal.SizeOf<HighContrastInfo>() };
            return SystemParametersInfo(SpiGetHighContrast, info.Size, ref info, 0) && (info.Flags & HighContrastOn) != 0;
        }
    }

    /// <summary>True when Windows' window background is light.</summary>
    public static bool HasLightBackground
    {
        get
        {
            uint color = GetSysColor(ColorWindow); // 0x00BBGGRR
            return ContrastTheme.IsLightBackground((byte)color, (byte)(color >> 8), (byte)(color >> 16));
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfo(uint action, uint param, ref HighContrastInfo data, uint winIni);

    [LibraryImport("user32.dll")]
    private static partial uint GetSysColor(int index);
}
