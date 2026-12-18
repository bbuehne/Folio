using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// Says what the UI thread was doing while a foreground probe sample was overdue (folio-72m.29).
/// While a sample of <see cref="UiLatencyProbe"/> has waited longer than <see cref="ThresholdMs"/>,
/// a watchdog thread snapshots, every few milliseconds:
/// <list type="bullet">
/// <item>the UI thread's kernel scheduling state and raw wait reason (<c>NtQuerySystemInformation</c>):
/// <c>Ready</c> means runnable but not scheduled (CPU starvation); <c>Waiting/WrUserRequest</c> is a
/// window-message wait (<c>GetMessage</c>, or a cross-thread <c>SendMessage</c>); <c>Waiting/UserRequest</c>
/// is a kernel-object wait (event, mutex, COM call); <c>Waiting/WrAlertByThreadId</c> is a lock (SRW lock,
/// critical section);</item>
/// <item>the number of threads in the whole system that are <c>Ready</c> (runnable, waiting for a CPU);</item>
/// <item>where on the UI thread the last event was (<see cref="UiThreadMonitor.Phase"/>);</item>
/// <item>the UI thread's exact CPU cycles (<c>QueryThreadCycleTime</c>) across the stall.</item>
/// </list>
/// The report covers the longest overdue sample and totals over all of them.
/// </summary>
internal sealed class UiStallSampler : IDisposable
{
    /// <summary>A sample older than this counts as a stall and is sampled.</summary>
    public const double ThresholdMs = 40;

    private const int SystemProcessInformation = 5;
    private const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);
    private const int ProcessEntryThreadsOffset = 0x100; // sizeof(SYSTEM_PROCESS_INFORMATION) on x64
    private const int ProcessEntryThreadCountOffset = 0x04;
    private const int ProcessEntryHardFaultCountOffset = 0x10;
    private const int ProcessEntryImageNameOffset = 0x38;
    private const int ProcessEntryPidOffset = 0x50;
    private const int ProcessEntryParentPidOffset = 0x58;
    private const int ThreadEntrySize = 0x50; // sizeof(SYSTEM_THREAD_INFORMATION) on x64
    private const int ThreadEntryTidOffset = 0x30;
    private const int ThreadEntryPriorityOffset = 0x38;
    private const int ThreadEntryStateOffset = 0x44;
    private const int ThreadEntryWaitReasonOffset = 0x48;

    private readonly Func<long> _pendingSince;
    private readonly Func<string> _phase;
    private readonly uint _uiThreadId;
    private readonly IntPtr _uiThread;
    private readonly long _origin;
    private readonly Thread _thread;
    private readonly int _pid = Environment.ProcessId;
    private readonly object _gate = new();
    private readonly Dictionary<string, int> _allStates = [];
    private readonly Dictionary<string, int> _allPhases = [];
    private byte[] _buffer = GC.AllocateArray<byte>(4 << 20, pinned: true);
    private Stall? _current;
    private Stall? _longest;
    private int _stalls;
    private int _snapshots;
    private volatile bool _stop;
    private uint _selfId;
    private NativeStack? _stack;

    public UiStallSampler(uint uiThreadId, long origin, Func<long> pendingSince, Func<string> phase)
    {
        _uiThreadId = uiThreadId;
        _origin = origin;
        _pendingSince = pendingSince;
        _phase = phase;
        _uiThread = OpenThread(ThreadQueryLimitedInformation, false, uiThreadId);
        _thread = new Thread(Run) { IsBackground = true, Name = "UI stall sampler", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    private const uint ThreadQueryLimitedInformation = 0x0800;

    public void Dispose()
    {
        _stop = true;
        if (!_thread.Join(TestTimeouts.ThreadStartStop)) // bounded (folio-04g); the handle stays open for the sampler then
        {
            throw new TimeoutException($"The UI stall sampler did not stop within {TestTimeouts.ThreadStartStop.TotalSeconds:0} s.");
        }

        if (_uiThread != IntPtr.Zero) CloseHandle(_uiThread);
    }

    private void Run()
    {
        _selfId = GetCurrentThreadId();
        using var stack = new NativeStack(_uiThreadId);
        _stack = stack;
        while (!_stop)
        {
            long since = _pendingSince();
            if (since != 0 && Stopwatch.GetElapsedTime(since).TotalMilliseconds >= ThresholdMs)
            {
                Snapshot(since);
            }
            else if (_current is not null)
            {
                Close();
            }

            Thread.Sleep(1); // sampling cadence, not a synchronization wait
        }

        if (_current is not null) Close();
    }

    private void Snapshot(long since)
    {
        if (_current is not null && _current.Since != since) Close();
        _current ??= new Stall(since, Stopwatch.GetElapsedTime(_origin, since).TotalMilliseconds, Cycles());
        (string state, int readyThreads, List<string> competitors) = QueryScheduling();
        string phase = _phase();
        double age = Stopwatch.GetElapsedTime(since).TotalMilliseconds;
        _current.Add(state, phase, readyThreads, competitors, age, _ownHardFaults);
        // One stack per stall step (80, 160, 320 ms ...) while the UI thread is in a kernel wait.
        if (state.StartsWith("Waiting/", StringComparison.Ordinal) && age >= 80 * (1 << _current.Stacks.Count) && _current.Stacks.Count < 4 && _stack is not null)
        {
            string uiStack = _stack.Capture();
            _current.Stacks.Add($"at {age:0} ms {state} [{uiStack}]");
            // Waiting for a lock: find the holder among this process's other threads.
            if (uiStack.Contains("Monitor.Enter", StringComparison.Ordinal) && _current.Others.Count == 0)
            {
                foreach ((uint tid, string threadState) in _ownThreads.ToArray())
                {
                    if (tid == _uiThreadId || tid == _selfId) continue;
                    string s = _stack.CaptureOther(tid);
                    bool interesting = s.Contains("Dispatcher", StringComparison.Ordinal) || s.Contains("Monitor", StringComparison.Ordinal)
                        || !threadState.StartsWith("Waiting/", StringComparison.Ordinal);
                    if (interesting) _current.Others.Add($"thread {tid} {threadState} [{s}]");
                }
            }
        }
        lock (_gate)
        {
            _snapshots++;
            Bump(_allStates, state);
            Bump(_allPhases, phase);
        }
    }

    private void Close()
    {
        Stall stall = _current!;
        _current = null;
        stall.EndCycles = Cycles();
        lock (_gate)
        {
            _stalls++;
            if (_longest is null || stall.LastAgeMs > _longest.LastAgeMs) _longest = stall;
        }
    }

    private ulong Cycles() => _uiThread != IntPtr.Zero && QueryThreadCycleTime(_uiThread, out ulong c) ? c : 0;

    private static void Bump(Dictionary<string, int> map, string key) => map[key] = map.GetValueOrDefault(key) + 1;

    /// <summary>
    /// The UI thread's state and wait reason, how many threads in the system are ready to run, and the
    /// threads of this process tree (this process, the WebView2 processes it started) that are running
    /// or ready at the UI thread's priority or above, as "image priority state" keys.
    /// </summary>
    private readonly List<(uint Tid, string State)> _ownThreads = [];

    /// <summary>This process's hard page faults (reads from disk) so far, from the last snapshot (folio-8gx.11).</summary>
    private uint _ownHardFaults;

    private (string State, int ReadyThreads, List<string> Competitors) QueryScheduling()
    {
        int status;
        while (true)
        {
            status = NtQuerySystemInformation(SystemProcessInformation, _buffer, _buffer.Length, out int needed);
            if (status != StatusInfoLengthMismatch) break;
            _buffer = GC.AllocateArray<byte>(Math.Max(needed, _buffer.Length) * 2, pinned: true);
        }

        var competitors = new List<string>();
        if (status != 0) return ($"query failed 0x{status:X8}", -1, competitors);
        long bufferAddress = Marshal.UnsafeAddrOfPinnedArrayElement(_buffer, 0).ToInt64();
        ReadOnlySpan<byte> b = _buffer;

        // Pass 1: the process tree rooted at this process (parent links), and the UI thread's priority.
        var parents = new Dictionary<long, long>();
        for (int process = 0; ; )
        {
            parents[ReadLong(b, process + ProcessEntryPidOffset)] = ReadLong(b, process + ProcessEntryParentPidOffset);
            int next = ReadInt(b, process);
            if (next == 0) break;
            process += next;
        }

        string state = "not found";
        int uiPriority = int.MaxValue;
        int ready = 0;
        var running = new List<(string Image, int Priority, string State)>();
        _ownThreads.Clear();
        for (int process = 0; ; )
        {
            int threads = ReadInt(b, process + ProcessEntryThreadCountOffset);
            long pid = ReadLong(b, process + ProcessEntryPidOffset);
            bool inTree = IsInTree(pid, parents);
            if (pid == _pid) _ownHardFaults = (uint)ReadInt(b, process + ProcessEntryHardFaultCountOffset);
            int thread = process + ProcessEntryThreadsOffset;
            for (int i = 0; i < threads; i++, thread += ThreadEntrySize)
            {
                int threadState = ReadInt(b, thread + ThreadEntryStateOffset);
                bool readyNow = threadState is 1 or 7; // Ready, DeferredReady
                if (readyNow) ready++;
                if (pid == _pid)
                {
                    _ownThreads.Add(((uint)ReadLong(b, thread + ThreadEntryTidOffset),
                        threadState == 5 ? "Waiting/" + WaitReason(ReadInt(b, thread + ThreadEntryWaitReasonOffset)) : ThreadState(threadState)));
                }

                if (pid == _pid && ReadLong(b, thread + ThreadEntryTidOffset) == _uiThreadId)
                {
                    uiPriority = ReadInt(b, thread + ThreadEntryPriorityOffset);
                    state = threadState == 5
                        ? "Waiting/" + WaitReason(ReadInt(b, thread + ThreadEntryWaitReasonOffset))
                        : ThreadState(threadState);
                }
                else if ((readyNow || threadState == 2) && !(pid == _pid && ReadLong(b, thread + ThreadEntryTidOffset) == _selfId))
                {
                    running.Add((inTree ? ImageName(b, process, bufferAddress) : "other process", ReadInt(b, thread + ThreadEntryPriorityOffset), ThreadState(threadState)));
                }
            }

            int next = ReadInt(b, process);
            if (next == 0) break;
            process += next;
        }

        foreach ((string image, int priority, string s) in running)
        {
            if (priority >= uiPriority && image != "other process") competitors.Add($"{image} p{priority} {s}");
        }

        competitors.Add($"(UI thread p{uiPriority})");
        return (state, ready, competitors);
    }

    private bool IsInTree(long pid, Dictionary<long, long> parents)
    {
        for (int depth = 0; depth < 8 && pid != 0; depth++)
        {
            if (pid == _pid) return true;
            if (!parents.TryGetValue(pid, out long parent) || parent == pid) return false;
            pid = parent;
        }

        return false;
    }

    private static string ImageName(ReadOnlySpan<byte> b, int process, long bufferAddress)
    {
        int length = BinaryPrimitives.ReadUInt16LittleEndian(b[(process + ProcessEntryImageNameOffset)..]);
        long pointer = ReadLong(b, process + ProcessEntryImageNameOffset + 8);
        long offset = pointer - bufferAddress;
        if (length == 0 || offset < 0 || offset + length > b.Length) return "?";
        return Encoding.Unicode.GetString(b.Slice((int)offset, length));
    }

    private static int ReadInt(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b[at..]);

    private static long ReadLong(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadInt64LittleEndian(b[at..]);
    private static string ThreadState(int s) => s switch
    {
        0 => "Initialized",
        1 => "Ready",
        2 => "Running",
        3 => "Standby",
        4 => "Terminated",
        5 => "Waiting",
        6 => "Transition",
        7 => "DeferredReady",
        _ => $"State{s}",
    };

    // KWAIT_REASON.
    private static string WaitReason(int r) => r switch
    {
        0 => "Executive",
        4 => "DelayExecution",
        5 => "Suspended",
        6 => "UserRequest",
        7 => "WrExecutive",
        11 => "WrDelayExecution",
        13 => "WrUserRequest",
        15 => "WrQueue",
        16 => "WrLpcReceive",
        17 => "WrLpcReply",
        18 => "WrVirtualMemory",
        19 => "WrPageOut",
        20 => "WrRendezvous",
        21 => "WrKeyedEvent",
        24 => "WrCpuRateControl",
        26 => "WrKernel",
        27 => "WrResource",
        28 => "WrPushLock",
        29 => "WrMutex",
        30 => "WrQuantumEnd",
        31 => "WrDispatchInt",
        32 => "WrPreempted",
        33 => "WrYieldExecution",
        34 => "WrFastMutex",
        35 => "WrGuardedMutex",
        36 => "WrRundown",
        37 => "WrAlertByThreadId",
        38 => "WrDeferredPreempt",
        39 => "WrPhysicalFault",
        _ => $"Wait{r}",
    };

    public override string ToString()
    {
        lock (_gate)
        {
            var sb = new StringBuilder();
            sb.Append($"UI stalls over {ThresholdMs:0} ms: {_stalls}, {_snapshots} snapshots, UI thread state {Format(_allStates)}, phase {Format(_allPhases)}");
            if (_longest is { } l)
            {
                double cpuMs = l.EndCycles > l.StartCycles ? (l.EndCycles - l.StartCycles) / CyclesPerMs : 0;
                sb.Append(
                    $"; longest from +{l.AtMs:0} ms, sampled to {l.LastAgeMs:0} ms: UI thread state {Format(l.States)}, " +
                    $"phase {Format(l.Phases)}, ready threads in the system mean {l.MeanReady:0.0} max {l.MaxReady}, " +
                    $"UI thread CPU across it ~{cpuMs:0.0} ms ({l.EndCycles - l.StartCycles} cycles), " +
                    $"hard page faults of this process from its first to its last snapshot {l.HardFaults}, " +
                    $"threads of this process tree running or ready at the UI thread's priority or above (count over {l.Count} snapshots): {Format(l.Competitors)}; " +
                    $"UI thread stacks: {(l.Stacks.Count == 0 ? "-" : string.Join(" || ", l.Stacks))}; " +
                    $"other threads: {(l.Others.Count == 0 ? "-" : string.Join(" || ", l.Others))}");
            }

            return sb.ToString();
        }
    }

    private static string Format(Dictionary<string, int> map) =>
        map.Count == 0 ? "-" : string.Join(", ", map.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} x{kv.Value}"));

    /// <summary>Rough cycles per millisecond, from the TSC frequency estimate over a short interval at startup.</summary>
    private static readonly double CyclesPerMs = EstimateCyclesPerMs();

    private static double EstimateCyclesPerMs()
    {
        // QueryThreadCycleTime counts TSC ticks; estimate the TSC rate by spinning briefly.
        IntPtr self = GetCurrentThread();
        if (!QueryThreadCycleTime(self, out ulong c0)) return 1;
        long t0 = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(t0).TotalMilliseconds < 20)
        {
        }

        QueryThreadCycleTime(self, out ulong c1);
        double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        return Math.Max(1, (c1 - c0) / ms);
    }

    private sealed class Stall(long since, double atMs, ulong startCycles)
    {
        public long Since { get; } = since;
        public double AtMs { get; } = atMs;
        public ulong StartCycles { get; } = startCycles;
        public ulong EndCycles { get; set; }
        public Dictionary<string, int> States { get; } = [];
        public Dictionary<string, int> Phases { get; } = [];
        public Dictionary<string, int> Competitors { get; } = [];
        public List<string> Stacks { get; } = [];
        public List<string> Others { get; } = [];
        public double LastAgeMs { get; private set; }
        public int MaxReady { get; private set; }
        private long _readyTotal;
        private int _count;
        public int Count => _count;
        public double MeanReady => _count == 0 ? 0 : (double)_readyTotal / _count;

        private uint? _firstHardFaults;
        private uint _lastHardFaults;

        /// <summary>Hard page faults of the process between the first and the last snapshot of this stall.</summary>
        public uint HardFaults => _firstHardFaults is uint first ? _lastHardFaults - first : 0;

        public void Add(string state, string phase, int ready, List<string> competitors, double ageMs, uint hardFaults)
        {
            _firstHardFaults ??= hardFaults;
            _lastHardFaults = hardFaults;
            foreach (string c in competitors) Bump(Competitors, c);
            Bump(States, state);
            Bump(Phases, phase);
            LastAgeMs = ageMs;
            _count++;
            _readyTotal += ready;
            MaxReady = Math.Max(MaxReady, ready);
        }
    }

    /// <summary>This process's hard page faults so far (SYSTEM_PROCESS_INFORMATION.HardFaultCount), or null if the query failed.</summary>
    public static uint? QueryOwnHardFaults()
    {
        byte[] buffer = GC.AllocateArray<byte>(4 << 20, pinned: true);
        int status;
        while ((status = NtQuerySystemInformation(SystemProcessInformation, buffer, buffer.Length, out int needed)) == StatusInfoLengthMismatch)
        {
            buffer = GC.AllocateArray<byte>(Math.Max(needed, buffer.Length) * 2, pinned: true);
        }

        if (status != 0) return null;
        long self = Environment.ProcessId;
        for (int process = 0; ; )
        {
            if (ReadLong(buffer, process + ProcessEntryPidOffset) == self) return (uint)ReadInt(buffer, process + ProcessEntryHardFaultCountOffset);
            int next = ReadInt(buffer, process);
            if (next == 0) return null;
            process += next;
        }
    }

    /// <summary>The calling thread's native id.</summary>
    public static uint CurrentThreadId() => GetCurrentThreadId();

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int infoClass, byte[] info, int length, out int returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenThread(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint threadId);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
