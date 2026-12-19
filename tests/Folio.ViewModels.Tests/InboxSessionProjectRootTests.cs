using Folio.Core.SessionBridge;
using Folio.ViewModels.Inbox;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// A session's project root in the Inbox (ADR 0847, folio-ltg.15): taken from the hello (protocol 3) and normalized as text, never
/// computed from the session's folder; a reconnect without it clears it.
/// </summary>
public sealed class InboxSessionProjectRootTests
{
    private readonly InboxViewModel _inbox = new(new FakeDispatcher(), history: null);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private InboxSessionViewModel Session => Assert.Single(_inbox.Sessions);

    private async Task<IInboxSessionSink> ConnectAsync(SessionHello hello) =>
        (await ((IInboxHost)_inbox).AttachAsync(hello, new NullPeer(), Ct)).Sink!;

    [Fact]
    public async Task TheHellosRoot_IsShownNormalized()
    {
        string given = OperatingSystem.IsWindows() ? @"c:/Users/me/Development/Folio/" : "/home/me/Development/Folio/";
        string normalized = OperatingSystem.IsWindows() ? @"C:\Users\me\Development\Folio" : "/home/me/Development/Folio";

        await ConnectAsync(new SessionHello("s-1", "Work", @"C:\src\wt", "test/1", 3, given));

        Assert.Equal(normalized, Session.ProjectRoot);
        Assert.True(Session.HasProjectRoot);
        Assert.Equal(@"C:\src\wt", Session.Cwd); // the folder is still shown as given
    }

    [Fact]
    public async Task WithoutARoot_NoneIsComputedFromTheFolder()
    {
        // The folder exists (it is this test's own folder), and is inside a repository: still nothing is computed from it.
        await ConnectAsync(new SessionHello("s-1", "Work", AppContext.BaseDirectory, "test/1", 2));

        Assert.Null(Session.ProjectRoot);
        Assert.False(Session.HasProjectRoot);
    }

    [Fact]
    public async Task AReconnectWithoutARoot_ClearsIt()
    {
        string root = OperatingSystem.IsWindows() ? @"C:\src" : "/src";
        IInboxSessionSink first = await ConnectAsync(new SessionHello("s-1", "Work", root, "test/1", 3, root));
        Assert.Equal(root, Session.ProjectRoot);
        first.End(InboxSessionEnd.Bye);

        var changed = new List<string?>();
        Session.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        await ConnectAsync(new SessionHello("s-1", "Work", root, "test/1", 2));

        Assert.Null(Session.ProjectRoot);
        Assert.Contains(nameof(InboxSessionViewModel.ProjectRoot), changed);
        Assert.Contains(nameof(InboxSessionViewModel.HasProjectRoot), changed);
    }

    private sealed class NullPeer : IInboxSessionPeer
    {
        public Task SendAnswerAsync(SessionAnswer answer, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ReportAsync(SessionError error, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
