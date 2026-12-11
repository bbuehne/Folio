using System.Runtime.InteropServices;

namespace Folio.PreviewHandler.Tests.Infrastructure;

/// <summary>
/// The test process's COM security, set once before the first handler is started (and so before any COM marshaling): the
/// defaults, plus dynamic cloaking, so a test thread that impersonates a Low-integrity token
/// (<see cref="LowIntegrity.ImpersonateLowOnThisThread"/>) activates and calls the handler with that token, as Explorer's Low
/// preview host does (folio-4x5.18). Threads that do not impersonate behave as before (cloaking the process token changes
/// nothing).
/// </summary>
internal static class ComSecurity
{
    private const uint RPC_C_AUTHN_LEVEL_DEFAULT = 0;
    private const uint RPC_C_IMP_LEVEL_IMPERSONATE = 3;
    private const uint EOAC_DYNAMIC_CLOAKING = 0x40;
    private const uint COINIT_MULTITHREADED = 0x0;

    private static readonly Lazy<int> Initialized = new(Initialize);

    /// <summary>Sets the security once; returns the CoInitializeSecurity result (S_OK, or RPC_E_TOO_LATE if COM set it first).</summary>
    public static int Ensure() => Initialized.Value;

    private static int Initialize()
    {
        // On a thread of its own whose MTA is never left, so the process keeps COM (and these settings) for its lifetime.
        int result = 0;
        var thread = new Thread(() =>
        {
            int hr = CoInitializeEx(0, COINIT_MULTITHREADED);
            result = hr < 0 ? hr : CoInitializeSecurity(0, -1, 0, 0, RPC_C_AUTHN_LEVEL_DEFAULT, RPC_C_IMP_LEVEL_IMPERSONATE, 0, EOAC_DYNAMIC_CLOAKING, 0);
        })
        {
            IsBackground = true,
            Name = "COM security",
        };
        thread.Start();
        thread.Join();
        return result;
    }

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(nint reserved, uint flags);

    [DllImport("ole32.dll")]
    private static extern int CoInitializeSecurity(nint descriptor, int authServices, nint authServiceList, nint reserved1,
        uint authnLevel, uint impLevel, nint authList, uint capabilities, nint reserved3);
}
