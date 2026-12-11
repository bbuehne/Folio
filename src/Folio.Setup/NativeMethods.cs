using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Folio.Setup;

/// <summary>
/// Win32 calls of Folio-Setup.exe: the task dialog (comctl32 v6, enabled by app.manifest), the Folio icon from this exe's
/// resources, and CreateProcessW for Velopack's Setup. Layouts follow CommCtrl.h of the Windows SDK 10.0.26100, where the
/// task dialog structures are declared inside <c>#include &lt;pshpack1.h&gt;</c> (packed to 1 byte).
/// </summary>
internal static unsafe partial class NativeMethods
{
    public const int AttachParentProcess = -1;

    /// <summary>The icon group id the .NET SDK gives <c>&lt;ApplicationIcon&gt;</c> (IDI_APPLICATION).</summary>
    public const int ApplicationIconId = 32512;

    private const int TdfUseHiconMain = 0x0002;
    private const int TdfAllowDialogCancellation = 0x0008;
    private const int TdcbfCancelButton = 0x0008;
    private const int TdcbfCloseButton = 0x0020;
    private const uint TdnCreated = 0;
    private const uint WmSetIcon = 0x0080;
    private const int LimSmall = 0;
    private const int LimLarge = 1;
    private const ushort TdErrorIcon = unchecked((ushort)-2);
    private const uint Infinite = 0xFFFFFFFF;
    private const uint WaitFailed = 0xFFFFFFFF;

    private static nint s_smallIcon;
    private static nint s_largeIcon;

    /// <summary>
    /// Loads Folio's icon from this exe at the sizes Windows uses for the dialog's main icon and title bar.
    /// Returns false if the exe has no icon resource (then the dialog shows none).
    /// </summary>
    public static bool TryLoadFolioIcons(out nint small, out nint large)
    {
        nint module = GetModuleHandleW(null);
        small = 0;
        large = 0;
        nint s, l;
        bool ok = LoadIconMetric(module, ApplicationIconId, LimSmall, &s) >= 0 & LoadIconMetric(module, ApplicationIconId, LimLarge, &l) >= 0;
        if (ok)
        {
            small = s;
            large = l;
        }

        return ok;
    }

    /// <summary>
    /// What the confirm screen needs, checked without showing it: comctl32 version 6 (only it exports TaskDialogIndirect;
    /// the manifest selects it) and Folio's icon in this exe. Returns the problems found.
    /// </summary>
    public static IReadOnlyList<string> CheckDialog()
    {
        var problems = new List<string>();
        if (!NativeLibrary.TryLoad("comctl32.dll", out nint comctl32) || !NativeLibrary.TryGetExport(comctl32, "TaskDialogIndirect", out _))
        {
            problems.Add("comctl32.dll version 6 (TaskDialogIndirect) is not loaded; is the Common-Controls dependency in the manifest?");
        }
        else if (!TryLoadFolioIcons(out _, out _))
        {
            problems.Add($"icon resource {ApplicationIconId} not found in this exe");
        }

        return problems;
    }

    /// <summary>Shows the confirm screen. Returns the id of the button chosen (IDCANCEL for Cancel, Esc and the close box).</summary>
    public static int ShowConfirm(ConfirmScreen screen)
    {
        TryLoadFolioIcons(out s_smallIcon, out s_largeIcon);
        fixed (char* title = screen.WindowTitle)
        fixed (char* instruction = screen.MainInstruction)
        fixed (char* content = screen.Content)
        fixed (char* install = screen.InstallButton)
        {
            var button = new TaskDialogButton { nButtonID = ConfirmScreen.InstallButtonId, pszButtonText = install };
            var config = new TaskDialogConfig
            {
                cbSize = (uint)sizeof(TaskDialogConfig),
                hInstance = GetModuleHandleW(null),
                dwFlags = TdfAllowDialogCancellation | (s_largeIcon != 0 ? TdfUseHiconMain : 0),
                dwCommonButtons = TdcbfCancelButton,
                pszWindowTitle = title,
                hMainIcon = s_largeIcon,
                pszMainInstruction = instruction,
                pszContent = content,
                cButtons = 1,
                pButtons = &button,
                nDefaultButton = ConfirmScreen.InstallButtonId,
                pfCallback = &OnDialogNotification,
            };
            return Show(&config);
        }
    }

    /// <summary>Shows an error with the system's error icon and a Close button.</summary>
    public static void ShowError(string title, string message)
    {
        TryLoadFolioIcons(out s_smallIcon, out s_largeIcon);
        fixed (char* t = title)
        fixed (char* m = message)
        {
            var config = new TaskDialogConfig
            {
                cbSize = (uint)sizeof(TaskDialogConfig),
                hInstance = GetModuleHandleW(null),
                dwFlags = TdfAllowDialogCancellation,
                dwCommonButtons = TdcbfCloseButton,
                pszWindowTitle = t,
                hMainIcon = TdErrorIcon, // MAKEINTRESOURCEW(-2), TD_ERROR_ICON
                pszContent = m,
                pfCallback = &OnDialogNotification,
            };
            Show(&config);
        }
    }

    /// <summary>Starts <paramref name="application"/> (not inheriting handles), waits, returns its exit code.</summary>
    public static int RunAndWait(string application, string commandLine)
    {
        var startup = new StartupInfo { cb = (uint)sizeof(StartupInfo) };
        char[] buffer = new char[commandLine.Length + 1]; // CreateProcessW may write into it: a private, terminated copy
        commandLine.CopyTo(0, buffer, 0, commandLine.Length);
        ProcessInformation info;
        fixed (char* app = application)
        fixed (char* cmd = buffer)
        {
            if (!CreateProcessW(app, cmd, 0, 0, 0, 0, 0, 0, &startup, &info))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }

        try
        {
            if (WaitForSingleObject(info.hProcess, Infinite) == WaitFailed || !GetExitCodeProcess(info.hProcess, out uint code))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            return unchecked((int)code);
        }
        finally
        {
            CloseHandle(info.hThread);
            CloseHandle(info.hProcess);
        }
    }

    private static int Show(TaskDialogConfig* config)
    {
        int pressed = 0;
        int hr = TaskDialogIndirect(config, &pressed, null, null);
        if (hr < 0)
        {
            throw new Win32Exception(hr, $"TaskDialogIndirect failed (HRESULT 0x{hr:X8}).");
        }

        return pressed;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnDialogNotification(nint hwnd, uint notification, nint wParam, nint lParam, nint refData)
    {
        if (notification == TdnCreated)
        {
            // The title bar and taskbar show Folio's icon too, not a blank window icon.
            if (s_smallIcon != 0)
            {
                SendMessageW(hwnd, WmSetIcon, 0, s_smallIcon);
            }

            if (s_largeIcon != 0)
            {
                SendMessageW(hwnd, WmSetIcon, 1, s_largeIcon);
            }
        }

        return 0; // S_OK
    }

    /// <summary>TASKDIALOG_BUTTON (CommCtrl.h, packed to 1 byte).</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct TaskDialogButton
    {
        public int nButtonID;
        public char* pszButtonText;
    }

    /// <summary>TASKDIALOGCONFIG (CommCtrl.h, packed to 1 byte; 160 bytes on x64). The two unions are written as their pointer-sized member.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct TaskDialogConfig
    {
        public uint cbSize;
        public nint hwndParent;
        public nint hInstance;
        public int dwFlags;
        public int dwCommonButtons;
        public char* pszWindowTitle;
        public nint hMainIcon; // union { HICON hMainIcon; PCWSTR pszMainIcon; }
        public char* pszMainInstruction;
        public char* pszContent;
        public uint cButtons;
        public TaskDialogButton* pButtons;
        public int nDefaultButton;
        public uint cRadioButtons;
        public TaskDialogButton* pRadioButtons;
        public int nDefaultRadioButton;
        public char* pszVerificationText;
        public char* pszExpandedInformation;
        public char* pszExpandedControlText;
        public char* pszCollapsedControlText;
        public nint hFooterIcon; // union { HICON hFooterIcon; PCWSTR pszFooterIcon; }
        public char* pszFooter;
        public delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint, int> pfCallback;
        public nint lpCallbackData;
        public uint cxWidth;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public uint cb;
        public nint lpReserved;
        public nint lpDesktop;
        public nint lpTitle;
        public uint dwX;
        public uint dwY;
        public uint dwXSize;
        public uint dwYSize;
        public uint dwXCountChars;
        public uint dwYCountChars;
        public uint dwFillAttribute;
        public uint dwFlags;
        public ushort wShowWindow;
        public ushort cbReserved2;
        public nint lpReserved2;
        public nint hStdInput;
        public nint hStdOutput;
        public nint hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public nint hProcess;
        public nint hThread;
        public uint dwProcessId;
        public uint dwThreadId;
    }

    [LibraryImport("comctl32.dll")]
    private static partial int TaskDialogIndirect(TaskDialogConfig* pTaskConfig, int* pnButton, int* pnRadioButton, int* pfVerificationFlagChecked);

    [LibraryImport("comctl32.dll")]
    private static partial int LoadIconMetric(nint hinst, nint pszName, int lims, nint* phico);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandleW(string? lpModuleName);

    [LibraryImport("user32.dll")]
    private static partial nint SendMessageW(nint hWnd, uint msg, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AttachConsole(int dwProcessId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateProcessW(
        char* lpApplicationName, char* lpCommandLine, nint lpProcessAttributes, nint lpThreadAttributes, int bInheritHandles,
        uint dwCreationFlags, nint lpEnvironment, nint lpCurrentDirectory, StartupInfo* lpStartupInfo, ProcessInformation* lpProcessInformation);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial uint WaitForSingleObject(nint hHandle, uint dwMilliseconds);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetExitCodeProcess(nint hProcess, out uint lpExitCode);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint hObject);
}
