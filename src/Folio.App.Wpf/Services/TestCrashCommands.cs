using System.Windows.Threading;
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.Services;

/// <summary>
/// Test-only crash triggers (ADR 0800). Registered by <see cref="PrimaryShell"/> only when
/// <see cref="EnvironmentVariable"/> is <c>1</c> <b>and</b> the data directory is overridden (<c>--data-dir</c> or
/// <c>FOLIO_DATA_DIR</c>), like every other <c>FOLIO_TEST_*</c> hook, so a normal Folio never has them. The UI tests run
/// them from the command palette through UI Automation, so the crash happens while real unsaved text is open.
/// </summary>
internal static class TestCrashCommands
{
    /// <summary>Set to <c>1</c> (with an overridden data directory) to register the commands.</summary>
    public const string EnvironmentVariable = "FOLIO_TEST_CRASH_COMMANDS";

    /// <summary>Throws on a new background thread: <c>AppDomain.UnhandledException</c>, the process ends.</summary>
    public const string CrashBackgroundThread = "test.crashBackgroundThread";

    /// <summary>Throws once on the UI thread outside any command: <c>DispatcherUnhandledException</c>, Folio keeps running.</summary>
    public const string ThrowOnUiThread = "test.throwOnUiThread";

    /// <summary>Throws on the UI thread repeatedly: the storm rule ends the process after saving the buffers.</summary>
    public const string UiExceptionStorm = "test.uiExceptionStorm";

    /// <summary>Lets a faulted task be collected unobserved: logged, never a crash.</summary>
    public const string UnobservedTask = "test.unobservedTask";

    private const string Category = "Test";

    public static void Register(AppViewModel app, Dispatcher ui, ILogger log)
    {
        log.LogWarning("Test crash commands are registered ({Variable}=1 with an overridden data directory)", EnvironmentVariable);
        app.RegisterShellCommand(new FolioCommand(CrashBackgroundThread, "Test: Crash on a Background Thread", Category, null, (_, _) =>
        {
            var thread = new Thread(() => throw new InvalidOperationException("Test crash on a background thread (" + EnvironmentVariable + ")."))
            {
                IsBackground = true,
                Name = "Folio test crash",
            };
            thread.Start();
            return Task.CompletedTask;
        }));
        app.RegisterShellCommand(new FolioCommand(ThrowOnUiThread, "Test: Throw on the UI Thread", Category, null, (_, _) =>
        {
            // Posted, so it is not inside the command (whose failures the command reports itself).
            ui.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                throw new InvalidOperationException("Test exception on the UI thread (" + EnvironmentVariable + ").")));
            return Task.CompletedTask;
        }));
        app.RegisterShellCommand(new FolioCommand(UiExceptionStorm, "Test: Exception Storm on the UI Thread", Category, null, (_, _) =>
        {
            for (int i = 0; i < 10; i++)
            {
                int n = i;
                ui.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                    throw new InvalidOperationException($"Test exception storm {n} on the UI thread ({EnvironmentVariable}).")));
            }

            return Task.CompletedTask;
        }));
        app.RegisterShellCommand(new FolioCommand(UnobservedTask, "Test: Unobserved Task Exception", Category, null, (_, _) =>
        {
            StartFaultedTask();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            return Task.CompletedTask;
        }));
    }

    // Not inlined, so no reference to the task survives on this frame and the finalizer reports it unobserved.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void StartFaultedTask()
    {
        var faulted = new TaskCompletionSource();
        faulted.SetException(new InvalidOperationException("Test unobserved task exception (" + EnvironmentVariable + ")."));
    }
}
