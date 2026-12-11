using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Folio.PreviewHandler.Interop;
using Microsoft.Extensions.Logging;

namespace Folio.PreviewHandler;

/// <summary>Receives the messages of one window created through <see cref="StaLoop.CreateWindow"/>.</summary>
internal interface IWindowMessages
{
    /// <summary>Handles a message; return null to let <c>DefWindowProc</c> do it.</summary>
    nint? OnMessage(nint hwnd, uint message, nint wParam, nint lParam);
}

/// <summary>
/// The server's single-threaded apartment: one thread, one Win32 message loop. COM calls from Explorer arrive here as
/// messages (the class object is registered from this thread), WebView2 runs here, and every <c>await</c> resumes here
/// (<see cref="SynchronizationContext"/> posting to a message-only window). Nothing on this thread may block for long:
/// the preview window is a child of Explorer's, so their input queues are attached.
/// </summary>
internal sealed unsafe class StaLoop : SynchronizationContext
{
    public const string HostClassName = "FolioPreviewHandlerHost";
    private const string MessageClassName = "FolioPreviewHandlerMessages";
    private const uint WmRunQueued = NativeMethods.WM_APP + 1;

    private static readonly ConcurrentDictionary<nint, IWindowMessages> Windows = new();
    private static StaLoop? s_current;

    private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _queue = new();
    private readonly Dictionary<nint, Action> _timers = [];
    private readonly ILogger _log;
    private readonly int _threadId;
    private nint _messageWindow;
    private nint _nextTimer = 1;

    public StaLoop(ILogger log)
    {
        _log = log;
        _threadId = Environment.CurrentManagedThreadId;
        if (s_current is not null)
        {
            throw new InvalidOperationException("Only one StaLoop per process.");
        }

        s_current = this;
        RegisterClass(HostClassName);
        RegisterClass(MessageClassName);
        _messageWindow = CreateWindow(MessageClassName, 0, NativeMethods.HWND_MESSAGE, 0, new MessageWindow(this));
        SetSynchronizationContext(this);
    }

    /// <summary>True on the loop's thread.</summary>
    public bool IsLoopThread => Environment.CurrentManagedThreadId == _threadId;

    public override void Post(SendOrPostCallback d, object? state)
    {
        _queue.Enqueue((d, state));
        if (_messageWindow != 0)
        {
            NativeMethods.PostMessage(_messageWindow, WmRunQueued, 0, 0);
        }
    }

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (IsLoopThread)
        {
            d(state);
            return;
        }

        throw new NotSupportedException("The preview handler never blocks waiting for its STA.");
    }

    public override SynchronizationContext CreateCopy() => this;

    /// <summary>Runs <paramref name="action"/> every <paramref name="interval"/> on this thread until disposed.</summary>
    public IDisposable Every(TimeSpan interval, Action action)
    {
        nint id = _nextTimer++;
        _timers[id] = action;
        NativeMethods.SetTimer(_messageWindow, id, (uint)interval.TotalMilliseconds, 0);
        return new TimerRegistration(this, id);
    }

    /// <summary>Pumps messages until <see cref="Quit"/>.</summary>
    public void Run()
    {
        NativeMethods.Msg msg;
        while (NativeMethods.GetMessage(&msg, 0, 0, 0) > 0)
        {
            NativeMethods.TranslateMessage(&msg);
            NativeMethods.DispatchMessage(&msg);
        }
    }

    /// <summary>Ends <see cref="Run"/> after the current message.</summary>
    public static void Quit() => NativeMethods.PostQuitMessage(0);

    /// <summary>Creates a window of one of the loop's classes; its messages go to <paramref name="messages"/>.</summary>
    public static nint CreateWindow(string className, int style, nint parent, int exStyle, IWindowMessages messages, int width = 0, int height = 0)
    {
        nint hwnd;
        fixed (char* name = className)
        {
            // The handler is bound while the window is created: WM_CREATE and the first WM_SIZE already reach it.
            t_creating = messages;
            try
            {
                hwnd = NativeMethods.CreateWindowEx(exStyle, name, null, style, 0, 0, width, height, parent, 0, NativeMethods.GetModuleHandle(null), 0);
            }
            finally
            {
                t_creating = null;
            }
        }

        if (hwnd == 0)
        {
            throw new InvalidOperationException($"CreateWindowEx({className}) failed (error {Marshal.GetLastPInvokeError()}).");
        }

        Windows[hwnd] = messages;
        return hwnd;
    }

    [ThreadStatic]
    private static IWindowMessages? t_creating;

    private static void RegisterClass(string className)
    {
        fixed (char* name = className)
        {
            var wc = new NativeMethods.WndClassEx
            {
                Size = (uint)sizeof(NativeMethods.WndClassEx),
                WndProc = &WindowProc,
                Instance = NativeMethods.GetModuleHandle(null),
                ClassName = name,
            };
            if (NativeMethods.RegisterClassEx(&wc) == 0)
            {
                throw new InvalidOperationException($"RegisterClassEx({className}) failed (error {Marshal.GetLastPInvokeError()}).");
            }
        }
    }

    [UnmanagedCallersOnly]
    private static nint WindowProc(nint hwnd, uint message, nint wParam, nint lParam)
    {
        try
        {
            if (!Windows.TryGetValue(hwnd, out IWindowMessages? target) && t_creating is { } creating)
            {
                Windows[hwnd] = creating;
                target = creating;
            }

            if (target?.OnMessage(hwnd, message, wParam, lParam) is { } handled)
            {
                return handled;
            }
        }
        catch (Exception e)
        {
            // An exception must never unwind into user32 (that would end the process). Log and fall back.
            s_current?._log.LogError(e, "Window message 0x{Message:X} failed", message);
        }
        finally
        {
            if (message == NativeMethods.WM_DESTROY)
            {
                Windows.TryRemove(hwnd, out _);
            }
        }

        return NativeMethods.DefWindowProc(hwnd, message, wParam, lParam);
    }

    private void RunQueued()
    {
        while (_queue.TryDequeue(out (SendOrPostCallback Callback, object? State) item))
        {
            try
            {
                item.Callback(item.State);
            }
            catch (Exception e)
            {
                _log.LogError(e, "A queued continuation failed");
            }
        }
    }

    private sealed class MessageWindow(StaLoop loop) : IWindowMessages
    {
        public nint? OnMessage(nint hwnd, uint message, nint wParam, nint lParam)
        {
            if (message == WmRunQueued)
            {
                loop.RunQueued();
                return 0;
            }

            if (message == NativeMethods.WM_TIMER && loop._timers.TryGetValue(wParam, out Action? action))
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    loop._log.LogError(e, "A timer callback failed");
                }

                return 0;
            }

            return null;
        }
    }

    private sealed class TimerRegistration(StaLoop loop, nint id) : IDisposable
    {
        public void Dispose()
        {
            NativeMethods.KillTimer(loop._messageWindow, id);
            loop._timers.Remove(id);
        }
    }
}
