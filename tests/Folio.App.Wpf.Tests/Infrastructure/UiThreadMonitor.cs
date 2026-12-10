using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// Attribution for <see cref="UiLatencyProbe"/>, measured on the UI thread itself:
/// <list type="bullet">
/// <item>every dispatcher operation's duration (<see cref="Dispatcher.Hooks"/>), longest by name;</item>
/// <item>the gap between consecutive posted Win32 messages the thread's pump retrieves
/// (<see cref="ComponentDispatcher.ThreadPreprocessMessage"/>), longest by message and window class.
/// A gap is the previous message's handling plus any idle wait; while the probe keeps work queued,
/// idle waits are short.</item>
/// </list>
/// A long delay with a long operation is work in a dispatcher operation; with a long message gap
/// but no long operation, it is work or waiting inside that message (for example WebView2's own
/// <c>Chrome_MessageWindow</c> tasks, or a wait for the dispatcher's lock before an operation starts);
/// <see cref="UiStallSampler"/> tells these apart from a thread that was not scheduled.
/// </summary>
/// <remarks>Create and dispose on the dispatcher's thread.</remarks>
internal sealed class UiThreadMonitor : IDisposable
{
    // Diagnostic only: the operation's delegate is not public. Null if WPF renames the field.
    private static readonly FieldInfo? MethodField =
        typeof(DispatcherOperation).GetField("_method", BindingFlags.Instance | BindingFlags.NonPublic);

    private readonly Dispatcher _dispatcher;
    private readonly long _origin;
    private readonly Stack<(DispatcherOperation Op, long Start)> _running = new();
    private readonly Longest _operations = new();
    private readonly Longest _messageGaps = new();
    private int _operationCount;
    private double _operationTotalMs;
    private long _lastMessageAt;
    private string _lastMessage = "";
    private PhaseMark _phase = new("start", null, "");
    private readonly Dictionary<IntPtr, string> _classNames = [];

    public UiThreadMonitor(Dispatcher dispatcher, long origin)
    {
        dispatcher.VerifyAccess();
        _dispatcher = dispatcher;
        _origin = origin;
        _dispatcher.Hooks.OperationStarted += OnStarted;
        _dispatcher.Hooks.OperationCompleted += OnFinished;
        _dispatcher.Hooks.OperationAborted += OnFinished;
        ComponentDispatcher.ThreadPreprocessMessage += OnMessage;
    }

    public void Dispose()
    {
        _dispatcher.Hooks.OperationStarted -= OnStarted;
        _dispatcher.Hooks.OperationCompleted -= OnFinished;
        _dispatcher.Hooks.OperationAborted -= OnFinished;
        ComponentDispatcher.ThreadPreprocessMessage -= OnMessage;
    }

    public override string ToString() =>
        $"UI dispatcher operations: {_operationCount}, total {_operationTotalMs:0} ms, longest {_operations}; " +
        $"longest gaps after a posted message: {_messageGaps}";

    /// <summary>
    /// The last thing seen on the UI thread (readable from any thread, for <see cref="UiStallSampler"/>):
    /// inside a dispatcher operation, after one finished, or after the pump retrieved a posted message.
    /// </summary>
    public string Phase
    {
        get
        {
            PhaseMark p = Volatile.Read(ref _phase);
            return p.Op is null ? $"{p.Kind} {p.Message}".TrimEnd() : $"{p.Kind} {Describe(p.Op)}";
        }
    }

    private void OnStarted(object? sender, DispatcherHookEventArgs e)
    {
        Volatile.Write(ref _phase, new PhaseMark("in operation", e.Operation, ""));
        _running.Push((e.Operation, Stopwatch.GetTimestamp()));
    }

    private void OnFinished(object? sender, DispatcherHookEventArgs e)
    {
        long now = Stopwatch.GetTimestamp();
        // Operations already running when the monitor attached have no start: skip them.
        while (_running.Count > 0)
        {
            (DispatcherOperation op, long start) = _running.Pop();
            if (!ReferenceEquals(op, e.Operation)) continue;
            double ms = Stopwatch.GetElapsedTime(start, now).TotalMilliseconds;
            _operationCount++;
            _operationTotalMs += ms;
            _operations.Offer(ms, Stopwatch.GetElapsedTime(_origin, start).TotalMilliseconds, () => Describe(op));
            return;
        }
    }

    private void OnMessage(ref MSG msg, ref bool handled)
    {
        long now = Stopwatch.GetTimestamp();
        if (_lastMessageAt != 0)
        {
            string previous = _lastMessage;
            _messageGaps.Offer(
                Stopwatch.GetElapsedTime(_lastMessageAt, now).TotalMilliseconds,
                Stopwatch.GetElapsedTime(_origin, _lastMessageAt).TotalMilliseconds,
                () => previous);
        }

        _lastMessageAt = now;
        // Class names are cached per window: GetClassName takes the window manager's global lock, which
        // other processes' threads also hold, so calling it per message adds waits of its own.
        if (!_classNames.TryGetValue(msg.hwnd, out string? className))
        {
            var buffer = new StringBuilder(64);
            _ = GetClassName(msg.hwnd, buffer, buffer.Capacity);
            className = buffer.ToString();
            _classNames[msg.hwnd] = className;
        }

        _lastMessage = $"0x{msg.message:X4} {className}";
        Volatile.Write(ref _phase, new PhaseMark("retrieved message", null, _lastMessage));
    }

    private static string Describe(DispatcherOperation op)
    {
        string name = MethodField?.GetValue(op) is Delegate d ? $"{d.Method.DeclaringType?.Name}.{d.Method.Name}" : "?";
        return $"{op.Priority} {name}";
    }

    private sealed record PhaseMark(string Kind, DispatcherOperation? Op, string Message);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

    /// <summary>The five longest entries seen.</summary>
    private sealed class Longest
    {
        private const int Keep = 5;
        private readonly List<(double Ms, double AtMs, string Name)> _items = [];

        public void Offer(double ms, double atMs, Func<string> name)
        {
            if (_items.Count == Keep && ms <= _items[^1].Ms) return;
            _items.Add((ms, atMs, name()));
            _items.Sort((a, b) => b.Ms.CompareTo(a.Ms));
            if (_items.Count > Keep) _items.RemoveAt(Keep);
        }

        public override string ToString() => string.Join(", ", _items.Select(i => $"{i.Ms:0.0} ms at +{i.AtMs:0} ({i.Name})"));
    }
}
