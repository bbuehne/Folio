using System.Runtime.InteropServices;
using Folio.Core.Integration;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.PreviewHandler.Interop;
using Microsoft.Extensions.Logging;

namespace Folio.PreviewHandler;

/// <summary>
/// Folio.PreviewHandler.exe (folio-4x5.4, ADR 0736): the COM local server Explorer's preview pane starts through
/// <c>LocalServer32</c> (with <c>-Embedding</c>). It registers its class object, serves previews on one STA, and exits
/// when it has been idle for a while with no preview object left. It never writes the registry or any user file.
/// </summary>
/// <remarks>
/// Arguments: <c>-Embedding</c> (COM; also accepted without it, for tests), <c>--data-dir &lt;dir&gt;</c> (logs, settings and
/// the WebView2 cache go there instead of the user's Folio folders; also <c>FOLIO_DATA_DIR</c>), <c>--clsid &lt;guid&gt;</c>
/// (tests register a class of their own instead of Folio's), <c>--web-root &lt;dir&gt;</c> (tests point at the web build;
/// default <c>&lt;exe folder&gt;\web</c>), <c>--idle-seconds &lt;n&gt;</c> (tests shorten the idle exit). With an overridden data
/// directory, the environment variable <c>FOLIO_TEST_APPS_USE_LIGHT_THEME</c> (<c>1</c>/<c>0</c>) stands in for Windows' app
/// mode (<see cref="PreviewTheme.TestAppsUseLightThemeVariable"/>).
/// <para>
/// Explorer's preview host (prevhost.exe) runs at Low integrity and COM starts this server with its token, so the process
/// usually runs at Low integrity and cannot write <c>%LOCALAPPDATA%\Folio</c>. Its log and WebView2 user data therefore live in
/// <see cref="AppPaths.PreviewHandlerDirectory"/> (<c>%USERPROFILE%\AppData\LocalLow\Folio\PreviewHandler</c>, or
/// <c>&lt;data dir&gt;\locallow\PreviewHandler</c>), whatever the level; the settings are only read, from the normal root
/// (folio-4x5.18, ADR 0736 amendment).
/// </para>
/// </remarks>
internal static class Program
{
    /// <summary>Default idle time with no preview window before the process may exit.</summary>
    private static readonly TimeSpan DefaultIdle = TimeSpan.FromSeconds(60);

    [STAThread]
    public static int Main(string[] args)
    {
        // Explorer starts COM servers in its own working folder (often System32); WebView2's child processes resolve
        // relative paths against it, so work from the app folder (PowerToys' preview handlers do the same).
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        Options options;
        try
        {
            options = Options.Parse(args);
        }
        catch (ArgumentException)
        {
            return 2;
        }

        AppPaths paths = AppPaths.FromEnvironment(options.DataDir);
        using FolioLogging logging = FolioLogging.Create(paths.PreviewHandlerLogsDirectory, new FolioLogOptions { FileNamePrefix = "preview-handler" });
        ILogger log = logging.LoggerFactory.CreateLogger("Folio.PreviewHandler");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            // The process is about to end; Explorer keeps running (it reaches this server only through COM proxies).
            log.LogCritical(e.ExceptionObject as Exception, "Unhandled exception; the preview handler exits");
            logging.FlushAsync().Wait(TimeSpan.FromSeconds(2));
        };

        try
        {
            return Run(options, paths, logging, log);
        }
        catch (Exception e)
        {
            log.LogCritical(e, "The preview handler failed to start");
            return 1;
        }
    }

    private static unsafe int Run(Options options, AppPaths paths, FolioLogging logging, ILogger log)
    {
        int hr = NativeMethods.CoInitializeEx(0, NativeMethods.COINIT_APARTMENTTHREADED | NativeMethods.COINIT_DISABLE_OLE1DDE);
        if (hr < 0)
        {
            log.LogError("CoInitializeEx failed (0x{Hr:X8})", hr);
            return 1;
        }

        try
        {
            var loop = new StaLoop(log);
            var services = new PreviewServices(loop, logging.LoggerFactory, paths, options.WebRoot) { LogsDirectory = logging.LogsDirectory };
            var handlers = new List<WeakReference>();
            var factory = new PreviewHandlerFactory(services, handler => handlers.Add(new WeakReference(handler)));
            nint unknown = factory.ToUnknown();
            Guid clsid = options.Clsid;
            uint cookie;
            hr = NativeMethods.CoRegisterClassObject(&clsid, unknown, NativeMethods.CLSCTX_LOCAL_SERVER,
                NativeMethods.REGCLS_MULTIPLEUSE | NativeMethods.REGCLS_SUSPENDED, &cookie);
            Marshal.Release(unknown);
            if (hr < 0)
            {
                log.LogError("CoRegisterClassObject failed (0x{Hr:X8})", hr);
                return 1;
            }

            NativeMethods.CoResumeClassObjects();
            log.LogInformation("Preview handler {Version} serving {Clsid} (web {Web}, pid {Pid}, integrity {Integrity}, data {Data})",
                typeof(Program).Assembly.GetName().Version, clsid, LogPrivacy.OwnPath(options.WebRoot), Environment.ProcessId,
                ProcessIntegrity.Describe(ProcessIntegrity.CurrentRid()), LogPrivacy.OwnPath(paths.PreviewHandlerDirectory));

            using IDisposable idleCheck = loop.Every(TimeSpan.FromSeconds(Math.Max(1, options.Idle.TotalSeconds / 4)), () =>
            {
                services.EndAbandoned();
                if (services.LiveSessions > 0 || DateTime.UtcNow - services.LastActivityUtc < options.Idle)
                {
                    return;
                }

                // No preview window for a while: exit once Explorer has released every handler object (a released object
                // is collectable; one still held keeps the server alive so its next call still works).
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                handlers.RemoveAll(h => !h.IsAlive);
                if (handlers.Count == 0)
                {
                    log.LogInformation("Idle; exiting");
                    StaLoop.Quit();
                }
            });

            loop.Run();
            NativeMethods.CoRevokeClassObject(cookie);
            return 0;
        }
        finally
        {
            NativeMethods.CoUninitialize();
        }
    }

    /// <summary>The command line.</summary>
    internal sealed record Options(string? DataDir, Guid Clsid, string WebRoot, TimeSpan Idle)
    {
        public static Options Parse(IReadOnlyList<string> args)
        {
            string? dataDir = null;
            Guid clsid = ExplorerPreviewRegistration.Clsid;
            string webRoot = Path.Combine(AppContext.BaseDirectory, "web");
            TimeSpan idle = DefaultIdle;
            for (int i = 0; i < args.Count; i++)
            {
                string arg = args[i];
                if (arg.Equals("-Embedding", StringComparison.OrdinalIgnoreCase) || arg.Equals("/Embedding", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string Next() => i + 1 < args.Count ? args[++i] : throw new ArgumentException($"{arg} needs a value.");
                switch (arg)
                {
                    case "--data-dir":
                        dataDir = Next();
                        break;
                    case "--clsid":
                        clsid = Guid.Parse(Next());
                        break;
                    case "--web-root":
                        webRoot = Path.GetFullPath(Next());
                        break;
                    case "--idle-seconds":
                        idle = TimeSpan.FromSeconds(int.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture));
                        break;
                    default:
                        throw new ArgumentException($"Unknown argument {arg}.");
                }
            }

            return new Options(dataDir, clsid, webRoot, idle);
        }
    }
}
