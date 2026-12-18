using System.Collections.Concurrent;
using System.Threading.Channels;
using Folio.Core.SessionBridge;
using Xunit;

namespace Folio.Core.Tests.SessionBridge;

/// <summary>A stand-in for the Inbox model behind the pipe endpoint: records each session's messages and end, and keeps the
/// peers so a test can answer.</summary>
internal sealed class FakeInboxHost : IInboxHost
{
    private readonly Channel<FakeSession> _attached = Channel.CreateUnbounded<FakeSession>();

    /// <summary>When set, every hello is refused with this error.</summary>
    public SessionError? Refusal { get; set; }

    public ConcurrentBag<SessionHello> Hellos { get; } = [];

    public Task<InboxAttachResult> AttachAsync(SessionHello hello, IInboxSessionPeer peer, CancellationToken cancellationToken)
    {
        Hellos.Add(hello);
        if (Refusal is { } refusal)
        {
            return Task.FromResult(InboxAttachResult.Refuse(refusal));
        }

        var session = new FakeSession(hello, peer);
        _attached.Writer.TryWrite(session);
        return Task.FromResult(InboxAttachResult.Accept(session));
    }

    public async Task<FakeSession> NextSessionAsync() =>
        await _attached.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask()
            .WaitAsync(Ipc.IpcTestSupport.Guard, TestContext.Current.CancellationToken);
}

internal sealed class FakeSession(SessionHello hello, IInboxSessionPeer peer) : IInboxSessionSink
{
    private readonly Channel<SessionMessage> _messages = Channel.CreateUnbounded<SessionMessage>();
    private readonly TaskCompletionSource<InboxSessionEnd> _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _endCalls;

    public SessionHello Hello { get; } = hello;

    public IInboxSessionPeer Peer { get; } = peer;

    public int EndCalls => _endCalls;

    public void Receive(SessionMessage message) => _messages.Writer.TryWrite(message);

    public void End(InboxSessionEnd reason)
    {
        Interlocked.Increment(ref _endCalls);
        _ended.TrySetResult(reason);
    }

    public async Task<SessionMessage> NextMessageAsync() =>
        await _messages.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask()
            .WaitAsync(Ipc.IpcTestSupport.Guard, TestContext.Current.CancellationToken);

    public bool TryGetMessage(out SessionMessage? message) => _messages.Reader.TryRead(out message);

    public Task<InboxSessionEnd> Ended => _ended.Task.WaitAsync(Ipc.IpcTestSupport.Guard, TestContext.Current.CancellationToken);

    public bool HasEnded => _ended.Task.IsCompleted;
}
