using System.Runtime.InteropServices;
using Folio.Core.Integration;

namespace Folio.App.Wpf.Integration;

/// <summary>
/// The real <see cref="IShellChangeNotifier"/> (ADR 0720, 0722): <c>SHChangeNotify(SHCNE_ASSOCCHANGED)</c> so Explorer
/// re-reads associations and icons, and a <c>WM_SETTINGCHANGE</c> "Environment" broadcast so Explorer (and new terminals
/// it starts) see the new PATH. Used only by the installed app; tests use a recorder.
/// </summary>
internal sealed partial class WindowsShellChangeNotifier : IShellChangeNotifier
{
    private const int ShcneAssocChanged = 0x08000000;
    private const uint ShcnfIdList = 0x0000;
    private const nint HwndBroadcast = 0xFFFF;
    private const uint WmSettingChange = 0x001A;
    private const uint SmtoAbortIfHung = 0x0002;
    private const uint BroadcastTimeoutMs = 5000;

    public void AssociationsChanged() => SHChangeNotify(ShcneAssocChanged, ShcnfIdList, 0, 0);

    public void EnvironmentChanged() =>
        SendMessageTimeoutW(HwndBroadcast, WmSettingChange, 0, "Environment", SmtoAbortIfHung, BroadcastTimeoutMs, out _);

    [LibraryImport("shell32.dll")]
    private static partial void SHChangeNotify(int wEventId, uint uFlags, nint dwItem1, nint dwItem2);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint SendMessageTimeoutW(
        nint hWnd, uint msg, nuint wParam, string lParam, uint fuFlags, uint uTimeout, out nuint lpdwResult);
}
