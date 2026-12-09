using System.Text.Json;
using System.Text.Json.Nodes;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;

namespace Folio.Core.Tests.Bridge;

/// <summary>Records what the endpoint posts to the page and lets a test wait for it.</summary>
internal sealed class RecordingTransport : IBridgeTransport
{
    private readonly object _gate = new();
    private readonly List<string> _sent = [];
    private readonly List<(Func<IReadOnlyList<string>, bool> Condition, TaskCompletionSource Signal)> _waiters = [];

    public Func<string, ValueTask>? OnSend { get; set; }

    public IReadOnlyList<string> Sent
    {
        get
        {
            lock (_gate) return [.. _sent];
        }
    }

    public IReadOnlyList<JsonObject> SentObjects => Sent.Select(s => JsonNode.Parse(s)!.AsObject()).ToList();

    public async ValueTask SendAsync(string json, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (OnSend is { } hook) await hook(json);
        lock (_gate)
        {
            _sent.Add(json);
            foreach (var waiter in _waiters.ToList())
            {
                if (waiter.Condition(_sent))
                {
                    _waiters.Remove(waiter);
                    waiter.Signal.TrySetResult();
                }
            }
        }
    }

    /// <summary>Waits until a sent message matches; returns it.</summary>
    public async Task<JsonObject> WaitForAsync(Func<JsonObject, bool> match, int count = 1)
    {
        bool Condition(IReadOnlyList<string> sent) => sent.Count(s => match(JsonNode.Parse(s)!.AsObject())) >= count;
        Task wait;
        lock (_gate)
        {
            if (Condition(_sent))
            {
                wait = Task.CompletedTask;
            }
            else
            {
                var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiters.Add((Condition, signal));
                wait = signal.Task;
            }
        }

        await wait.WaitAsync(TimeSpan.FromSeconds(10));
        return SentObjects.Where(match).Skip(count - 1).First();
    }

    public Task<JsonObject> WaitForResponseAsync(string correlationId) =>
        WaitForAsync(m => (string?)m["kind"] == "response" && (string?)m["correlationId"] == correlationId);

    public Task<JsonObject> WaitForTypeAsync(string type, string kind, int count = 1) =>
        WaitForAsync(m => (string?)m["type"] == type && (string?)m["kind"] == kind, count);
}

/// <summary>A <see cref="TimeProvider"/> whose timers fire only when the test advances time.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly object _gate = new();
    private readonly List<ManualTimer> _timers = [];
    private DateTimeOffset _now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate) return _now;
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    public int ActiveTimers
    {
        get
        {
            lock (_gate) return _timers.Count(t => t.Due is not null);
        }
    }

    public void Advance(TimeSpan by)
    {
        List<ManualTimer> due;
        lock (_gate)
        {
            _now += by;
            due = _timers.Where(t => t.Due is { } d && d <= _now).ToList();
            foreach (ManualTimer t in due) t.Due = null;
        }

        foreach (ManualTimer t in due) t.Fire();
    }

    private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        public DateTimeOffset? Due { get; set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (owner._gate)
            {
                if (!owner._timers.Contains(this)) owner._timers.Add(this);
                Due = dueTime == Timeout.InfiniteTimeSpan ? null : owner._now + dueTime;
            }

            return true;
        }

        public void Fire() => callback(state);

        public void Dispose()
        {
            lock (owner._gate)
            {
                Due = null;
                owner._timers.Remove(this);
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

internal static class BridgeFixtures
{
    public const string Source = "https://app.folio.invalid/editor.html?build=test";
    public const string BuildId = "test-build";

    public static string RepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "global.json")) && Directory.Exists(Path.Combine(dir.FullName, "tests", "bridge-contract")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Repository root with tests/bridge-contract not found.");
    }

    public static string ContractDir => Path.Combine(RepoRoot(), "tests", "bridge-contract");

    public static string Json(object envelope) => JsonSerializer.Serialize(envelope);

    /// <summary>Polls <paramref name="condition"/> until it holds (state changed by the endpoint's loop or timers).</summary>
    public static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition not met within 10 s.");
            await Task.Delay(5);
        }
    }

    public static string Hello(string id = "w-1", long protocolVersion = 1, string buildId = BuildId) =>
        $$$"""{"v":1,"id":"{{{id}}}","kind":"request","type":"bridge.hello","payload":{"protocolVersion":{{{protocolVersion}}},"buildId":"{{{buildId}}}","page":"editor"}}""";

    public static HelloResult HelloResult() => new()
    {
        ProtocolVersion = 0,
        BuildId = "overwritten by the endpoint",
        Theme = new ThemeInfo { Mode = ThemeMode.Dark, Accent = "#0078d4", ReducedMotion = false },
        Settings = new EditorSettings
        {
            WordWrap = true, Minimap = false, LineNumbers = true, FontFamily = "Consolas", FontSize = 14, TabSize = 4, InsertSpaces = true,
        },
        ForwardedShortcuts = [new ForwardedShortcut { Chord = "Ctrl+KeyS", CommandId = "file.save" }],
        Locale = "en-US",
    };

    public static BridgeEndpoint CreateEndpoint(
        RecordingTransport transport,
        List<BridgeDiagnostic> diagnostics,
        ManualTimeProvider? time = null,
        int chunkChars = (int)ProtocolConstants.ChunkChars,
        int maxMessageBytes = (int)ProtocolConstants.MaxMessageBytes,
        IReadOnlyDictionary<string, BridgeMessageType>? catalogue = null)
    {
        var endpoint = new BridgeEndpoint(transport, new BridgeEndpointOptions
        {
            HostBuildId = BuildId,
            TimeProvider = time ?? new ManualTimeProvider(),
            Diagnostics = d =>
            {
                lock (diagnostics) diagnostics.Add(d);
            },
            ChunkChars = chunkChars,
            MaxMessageBytes = maxMessageBytes,
            Catalogue = catalogue ?? BridgeMessages.All,
        });
        endpoint.SetHelloHandler((_, _) => ValueTask.FromResult(HelloResult()));
        return endpoint;
    }

    /// <summary>Creates an endpoint and completes the handshake.</summary>
    public static async Task<BridgeEndpoint> ReadyEndpointAsync(
        RecordingTransport transport,
        List<BridgeDiagnostic> diagnostics,
        ManualTimeProvider? time = null,
        int chunkChars = (int)ProtocolConstants.ChunkChars,
        int maxMessageBytes = (int)ProtocolConstants.MaxMessageBytes,
        IReadOnlyDictionary<string, BridgeMessageType>? catalogue = null)
    {
        BridgeEndpoint endpoint = CreateEndpoint(transport, diagnostics, time, chunkChars, maxMessageBytes, catalogue);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        endpoint.HandshakeCompleted += (_, _) => ready.TrySetResult();
        await endpoint.ReceiveAsync(Source, Hello());
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
        return endpoint;
    }
}
