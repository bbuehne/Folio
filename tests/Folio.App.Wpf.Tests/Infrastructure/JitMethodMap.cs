using System.Diagnostics.Tracing;
using System.Runtime.CompilerServices;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// Names JIT-compiled code addresses for <see cref="NativeStack"/> (folio-72m.29): records the runtime's
/// MethodLoadVerbose events (start address, size, name) from process start, so a "jit 0x..." frame can be
/// printed as "Namespace.Type.Method". Code compiled before the listener attached stays unnamed. Off unless the
/// environment variable <c>FOLIO_TEST_JIT_NAMES=1</c> is set.
/// </summary>
internal sealed class JitMethodMap : EventListener
{
    private const int MethodLoadVerbose = 143;
    private const EventKeywords JitKeyword = (EventKeywords)0x10;
    private static JitMethodMap? s_instance;

    private readonly object _gate = new();
    private readonly List<(ulong Start, ulong End, string Name)> _methods = [];
    private bool _sorted = true;

#pragma warning disable CA2255 // Diagnostics must see code compiled from the first test on.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Start()
    {
        // Opt-in: JIT events for every method cost CPU in every test.
        if (Environment.GetEnvironmentVariable("FOLIO_TEST_JIT_NAMES") == "1") s_instance = new JitMethodMap();
    }

    /// <summary>The method containing <paramref name="address"/>, or null.</summary>
    public static string? Find(ulong address)
    {
        JitMethodMap? map = s_instance;
        if (map is null) return null;
        lock (map._gate)
        {
            if (!map._sorted)
            {
                map._methods.Sort((a, b) => a.Start.CompareTo(b.Start));
                map._sorted = true;
            }

            int lo = 0, hi = map._methods.Count - 1, best = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (map._methods[mid].Start <= address)
                {
                    best = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            // Later compilations of the same address range (tiering) win: scan back over overlaps.
            for (int i = best; i >= 0 && i > best - 64; i--)
            {
                (ulong start, ulong end, string name) = map._methods[i];
                if (address >= start && address < end) return name;
            }

            return null;
        }
    }

    protected override void OnEventSourceCreated(EventSource eventSource)
    {
        if (eventSource.Name == "Microsoft-Windows-DotNETRuntime")
        {
            EnableEvents(eventSource, EventLevel.Verbose, JitKeyword);
        }
    }

    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        if (e.EventId != MethodLoadVerbose || e.Payload is null || e.PayloadNames is null) return;
        ulong start = Convert.ToUInt64(e.Payload[e.PayloadNames.IndexOf("MethodStartAddress")], System.Globalization.CultureInfo.InvariantCulture);
        uint size = Convert.ToUInt32(e.Payload[e.PayloadNames.IndexOf("MethodSize")], System.Globalization.CultureInfo.InvariantCulture);
        string ns = e.Payload[e.PayloadNames.IndexOf("MethodNamespace")] as string ?? "";
        string name = e.Payload[e.PayloadNames.IndexOf("MethodName")] as string ?? "";
        lock (_gate)
        {
            _methods.Add((start, start + size, $"{ns}.{name}"));
            _sorted = false;
        }
    }
}
