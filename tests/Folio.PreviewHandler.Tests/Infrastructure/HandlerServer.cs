using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Folio.PreviewHandler.Interop;

namespace Folio.PreviewHandler.Tests.Infrastructure;

/// <summary>
/// A Folio.PreviewHandler.exe started by the test as a COM local server under a fresh CLSID, with its own temporary data
/// folder (settings, logs, WebView2 cache) and the repo's web build. The CLSID is never written to the registry: COM finds
/// the running server's class object. Disposing kills the process (only this one, which the test started) and deletes
/// the folder.
/// </summary>
internal sealed unsafe class HandlerServer : IDisposable
{
    private const uint CLSCTX_LOCAL_SERVER = 0x4;
    private const string AppsUseLightThemeVariable = PreviewTheme.TestAppsUseLightThemeVariable;
    private static readonly Guid IID_IUnknown = new("00000000-0000-0000-C000-000000000046");
    private static readonly StrategyBasedComWrappers Wrappers = new();

    private HandlerServer(Process process, Guid clsid, string dataDir, bool lowIntegrity)
    {
        Process = process;
        Clsid = clsid;
        DataDir = dataDir;
        IsLowIntegrity = lowIntegrity;
    }

    public Process Process { get; }

    public Guid Clsid { get; }

    public string DataDir { get; }

    /// <summary>True when the server runs at Low integrity; its clients then call from a Low thread too (Explorer's preview host is Low).</summary>
    public bool IsLowIntegrity { get; }

    /// <summary>The handler's writable folder in the data dir (<c>&lt;data dir&gt;\locallow\PreviewHandler</c>, AppPaths.PreviewHandlerDirectory).</summary>
    public string HandlerDataDir => Path.Combine(DataDir, "locallow", "PreviewHandler");

    /// <summary>
    /// Starts the server; <paramref name="settingsJson"/> becomes its settings.json. With <paramref name="lowIntegrity"/> the
    /// process runs at Low integrity, as Explorer's preview host starts it (folio-4x5.18): the data dir is then created at
    /// Medium (so the handler can only read its settings, like the real <c>%APPDATA%\Folio</c>) and only its <c>locallow</c>
    /// folder is labelled Low, like the real LocalLow. <paramref name="prepare"/> runs on the data dir before the start.
    /// <paramref name="windowsLightMode"/> is the Windows app mode the handler sees, through its test hook
    /// <c>FOLIO_TEST_APPS_USE_LIGHT_THEME</c> (honoured because <c>--data-dir</c> is passed): light by default, so no test
    /// depends on, or changes, the machine's real mode (ADR 0736 amendment 2).
    /// </summary>
    public static HandlerServer Start(string? settingsJson = null, int idleSeconds = 60, string? webRoot = null, bool lowIntegrity = false, Action<string>? prepare = null, bool windowsLightMode = true)
    {
        int security = ComSecurity.Ensure();
        if (lowIntegrity && security != 0)
        {
            throw new InvalidOperationException($"CoInitializeSecurity (dynamic cloaking) failed: 0x{security:X8}; a Low client thread cannot be set up.");
        }

        string dataDir = Path.Combine(Path.GetTempPath(), "folio-preview-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dataDir, "roaming"));
        if (settingsJson is not null)
        {
            File.WriteAllText(Path.Combine(dataDir, "roaming", "settings.json"), settingsJson);
        }

        if (lowIntegrity)
        {
            string lowRoot = Path.Combine(dataDir, "locallow");
            Directory.CreateDirectory(lowRoot);
            LowIntegrity.Label(lowRoot);
        }

        prepare?.Invoke(dataDir);
        Guid clsid = Guid.NewGuid();
        List<string> arguments = ["-Embedding", "--clsid", clsid.ToString("B"), "--data-dir", dataDir, "--idle-seconds", idleSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)];

        // A published handler uses its own web\ folder (what an install runs), unless a test asks for another.
        if (webRoot is not null || !TestPaths.IsPublished)
        {
            arguments.Add("--web-root");
            arguments.Add(webRoot ?? TestPaths.WebDist);
        }

        var environment = new Dictionary<string, string> { [AppsUseLightThemeVariable] = windowsLightMode ? "1" : "0" };
        Process process;
        if (lowIntegrity)
        {
            process = LowIntegrity.Start(TestPaths.HandlerExe, arguments, environment);
        }
        else
        {
            var start = new ProcessStartInfo(TestPaths.HandlerExe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (string arg in arguments)
            {
                start.ArgumentList.Add(arg);
            }

            foreach ((string name, string value) in environment)
            {
                start.Environment[name] = value;
            }

            process = Process.Start(start) ?? throw new InvalidOperationException("The preview handler did not start.");
        }

        return new HandlerServer(process, clsid, dataDir, lowIntegrity);
    }

    /// <summary>
    /// A new handler object from the running server, as Explorer gets one (CoCreateInstance, CLSCTX_LOCAL_SERVER). Waits
    /// for the server to register its class object.
    /// </summary>
    public HandlerClient Create(TimeSpan? timeout = null)
    {
        var thread = new ComThread();
        try
        {
            object instance = thread.Invoke(() =>
            {
                if (IsLowIntegrity)
                {
                    LowIntegrity.ImpersonateLowOnThisThread();
                }

                return CreateOnThisThread(timeout ?? TimeSpan.FromSeconds(30));
            });
            return new HandlerClient(thread, instance);
        }
        catch
        {
            thread.Dispose();
            throw;
        }
    }

    private object CreateOnThisThread(TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        Guid clsid = Clsid;
        Guid iid = IID_IUnknown;
        while (true)
        {
            nint unknown;
            int hr = CoCreateInstance(&clsid, 0, CLSCTX_LOCAL_SERVER, &iid, &unknown);
            if (hr >= 0)
            {
                object instance = Wrappers.GetOrCreateObjectForComInstance(unknown, CreateObjectFlags.UniqueInstance);
                Marshal.Release(unknown);
                return instance;
            }

            if (Process.HasExited)
            {
                throw new InvalidOperationException($"The preview handler exited with {Process.ExitCode}. Log: {ReadLog()}");
            }

            if (watch.Elapsed > timeout)
            {
                throw new TimeoutException($"No class object after {watch.Elapsed} (last 0x{hr:X8}). Log: {ReadLog()}");
            }

            Thread.Sleep(100);
        }
    }

    /// <summary>The handler's log so far (preview-handler-*.log in its data folder).</summary>
    public string ReadLog()
    {
        string logs = Path.Combine(HandlerDataDir, "Logs");
        if (!Directory.Exists(logs))
        {
            return "(no log)";
        }

        return string.Join(Environment.NewLine, Directory.GetFiles(logs, "preview-handler-*.log").Select(f =>
        {
            using var stream = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }));
    }

    /// <summary>Waits until the log contains <paramref name="text"/> (the logger writes on a background thread).</summary>
    public bool WaitForLog(string text, TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < timeout)
        {
            if (ReadLog().Contains(text, StringComparison.Ordinal))
            {
                return true;
            }

            Thread.Sleep(100);
        }

        return false;
    }

    public void Dispose()
    {
        try
        {
            if (!Process.HasExited)
            {
                Process.Kill();
                Process.WaitForExit(10_000);
            }
        }
        catch (InvalidOperationException)
        {
            // already gone
        }

        Process.Dispose();
        for (int attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                if (Directory.Exists(DataDir))
                {
                    Directory.Delete(DataDir, recursive: true);
                }

                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(250); // WebView2's processes release the cache folder shortly after the server exits
            }
        }
    }

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, nint* instance);
}

/// <summary>
/// A handler object seen through the interfaces Explorer uses, called from its own STA thread like Explorer's (some of
/// them, IOleWindow's, are input-synchronous and cannot be called from an MTA).
/// </summary>
internal sealed unsafe class HandlerClient(ComThread thread, object instance) : IDisposable
{
    public ComThread Thread { get; } = thread;

    public int InitializeWithFile(string path) => Thread.Invoke(() =>
    {
        fixed (char* p = path)
        {
            return ((IInitializeWithFile)instance).Initialize(p, 0);
        }
    });

    /// <summary>Initializes with a read-only shell stream on <paramref name="path"/> (what Explorer passes).</summary>
    public int InitializeWithStream(string path) => Thread.Invoke(() =>
    {
        nint stream;
        int hr = SHCreateStreamOnFileEx(path, 0x00000040 /* STGM_READ | STGM_SHARE_DENY_NONE */, 0, 0, 0, &stream);
        Marshal.ThrowExceptionForHR(hr);
        try
        {
            return ((IInitializeWithStream)instance).Initialize(stream, 0);
        }
        finally
        {
            Marshal.Release(stream);
        }
    });

    public int SetWindow(nint parent, Rect rect) => Thread.Invoke(() => CallSetWindow((IPreviewHandler)instance, parent, rect));

    public int SetRect(Rect rect) => Thread.Invoke(() => CallSetRect((IPreviewHandler)instance, rect));

    private static int CallSetWindow(IPreviewHandler handler, nint parent, Rect rect) => handler.SetWindow(parent, &rect);

    private static int CallSetRect(IPreviewHandler handler, Rect rect) => handler.SetRect(&rect);

    public int DoPreview() => Thread.Invoke(() => ((IPreviewHandler)instance).DoPreview());

    public int Unload() => Thread.Invoke(() => ((IPreviewHandler)instance).Unload());

    public int SetFocus() => Thread.Invoke(() => ((IPreviewHandler)instance).SetFocus());

    public int SetBackgroundColor(uint color) => Thread.Invoke(() => ((IPreviewHandlerVisuals)instance).SetBackgroundColor(color));

    public nint Window() => Window(out _);

    public nint Window(out int hr)
    {
        (nint hwnd, int result) = Thread.Invoke(() =>
        {
            nint value;
            int code = ((IOleWindow)instance).GetWindow(&value);
            return (value, code);
        });
        hr = result;
        return hr >= 0 ? hwnd : 0;
    }

    /// <summary>Releases the object (as Explorer does after Unload) and ends the thread.</summary>
    public void Dispose() => Thread.Dispose();

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateStreamOnFileEx(string file, uint mode, uint attributes, int create, nint template, nint* stream);
}
