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
    private static readonly Guid IID_IUnknown = new("00000000-0000-0000-C000-000000000046");
    private static readonly StrategyBasedComWrappers Wrappers = new();

    private HandlerServer(Process process, Guid clsid, string dataDir)
    {
        Process = process;
        Clsid = clsid;
        DataDir = dataDir;
    }

    public Process Process { get; }

    public Guid Clsid { get; }

    public string DataDir { get; }

    /// <summary>Starts the server; <paramref name="settingsJson"/> becomes its settings.json.</summary>
    public static HandlerServer Start(string? settingsJson = null, int idleSeconds = 60, string? webRoot = null)
    {
        string dataDir = Path.Combine(Path.GetTempPath(), "folio-preview-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dataDir, "roaming"));
        if (settingsJson is not null)
        {
            File.WriteAllText(Path.Combine(dataDir, "roaming", "settings.json"), settingsJson);
        }

        Guid clsid = Guid.NewGuid();
        var start = new ProcessStartInfo(TestPaths.HandlerExe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string arg in new[] { "-Embedding", "--clsid", clsid.ToString("B"), "--data-dir", dataDir, "--idle-seconds", idleSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture) })
        {
            start.ArgumentList.Add(arg);
        }

        // A published handler uses its own web\ folder (what an install runs), unless a test asks for another.
        if (webRoot is not null || !TestPaths.IsPublished)
        {
            start.ArgumentList.Add("--web-root");
            start.ArgumentList.Add(webRoot ?? TestPaths.WebDist);
        }

        Process process = Process.Start(start) ?? throw new InvalidOperationException("The preview handler did not start.");
        return new HandlerServer(process, clsid, dataDir);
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
            object instance = thread.Invoke(() => CreateOnThisThread(timeout ?? TimeSpan.FromSeconds(30)));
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
        string logs = Path.Combine(DataDir, "local", "Logs");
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
