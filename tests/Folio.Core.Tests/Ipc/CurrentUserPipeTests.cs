using System.IO.Pipes;
using System.Security.AccessControl;
using System.Runtime.Versioning;
using System.Security.Principal;
using Folio.Core.Ipc;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;

namespace Folio.Core.Tests.Ipc;

/// <summary>
/// Folio's pipe security (folio-72m.33): owner and only allowed user are the token's user SID, never the token's default
/// owner. On a non-elevated account the two are the same SID, so <see cref="Server_pipe_is_owned_by_the_token_user_and_lets_only_that_user_in"/>
/// only tells the old and new code apart in an elevated run (the CI runner): there the default owner is usually
/// BUILTIN\Administrators, which <c>PipeOptions.CurrentUserOnly</c> made the pipe's owner. The owner rule itself is
/// covered for every case by the pure <see cref="CurrentUserPipe.IsCurrentUserOnly"/> tests.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class CurrentUserPipeTests
{
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier Everyone = new(WellKnownSidType.WorldSid, null);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SecurityIdentifier User => CurrentUserPipe.CurrentUserSid();

    [Fact]
    public async Task Server_pipe_is_owned_by_the_token_user_and_lets_only_that_user_in()
    {
        string name = NewIdentity().PipeName;
        await using InstanceServer server = InstanceServer.Start(name, new FakeShell().HandleAsync);

        // Plain connect, no check: this test inspects what the server created.
        await using NamedPipeClientStream pipe = CurrentUserPipe.CreateClient(name);
        await pipe.ConnectAsync(Guard, Ct);
        PipeSecurity security = pipe.GetAccessControl();

        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
        {
            Assert.Equal(identity.User, security.GetOwner(typeof(SecurityIdentifier)));
        }

        PipeAccessRule rule = Assert.Single(security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<PipeAccessRule>());
        Assert.Equal(User, rule.IdentityReference);
        Assert.Equal(AccessControlType.Allow, rule.AccessControlType);
        Assert.Equal(PipeAccessRights.FullControl, rule.PipeAccessRights & PipeAccessRights.FullControl);
        Assert.True(CurrentUserPipe.IsCurrentUserOnly(security, User));
    }

    [Fact]
    public async Task Client_connects_to_a_Folio_server_and_completes_the_handshake()
    {
        string name = NewIdentity().PipeName;
        await using InstanceServer server = InstanceServer.Start(name, new FakeShell().HandleAsync);

        await using InstanceClient client = await InstanceClient.ConnectAsync(name, Guard, Guard, Ct);
        Assert.Equal(Environment.ProcessId, client.ServerProcessId);
    }

    [Fact]
    public async Task Client_refuses_a_pipe_that_also_lets_others_in_before_sending_anything()
    {
        string name = NewIdentity().PipeName;
        PipeSecurity open = CurrentUserPipe.CreateSecurity(User);
        open.AddAccessRule(new PipeAccessRule(Everyone, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        await using NamedPipeServerStream squatter = NamedPipeServerStreamAcl.Create(
            name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, open);
        Task connected = squatter.WaitForConnectionAsync(Ct);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => InstanceClient.ConnectAsync(name, Guard, Guard, Ct));

        // The client hung up without writing: the server sees end of stream, not a hello.
        await connected;
        Assert.Equal(0, await squatter.ReadAsync(new byte[16], Ct));
    }

    [Fact]
    public async Task Server_identifies_a_client_of_this_user_and_elevation()
    {
        string name = NewIdentity().PipeName;
        await using NamedPipeServerStream server = CurrentUserPipe.CreateServer(name, firstInstance: true);
        await using NamedPipeClientStream client = CurrentUserPipe.CreateClient(name);
        await CurrentUserPipe.ConnectAsync(client, Guard, Ct);
        await server.WaitForConnectionAsync(Ct);

        // Zero-size pipe buffers (as in Folio): a write completes only once the other end reads, so read first.
        ValueTask<int> read = server.ReadAsync(new byte[1], Ct);
        await client.WriteAsync(new byte[] { 1 }, Ct);
        Assert.Equal(1, await read);

        Assert.True(CurrentUserPipe.IsClientSameUserAndElevation(server));
    }

    [Fact]
    public async Task Server_does_not_take_an_anonymous_client_for_the_user()
    {
        // An anonymous impersonation level hides the client's user: the check must fail closed, not fall back to the
        // server's own token.
        string name = NewIdentity().PipeName;
        await using NamedPipeServerStream server = CurrentUserPipe.CreateServer(name, firstInstance: true);
        await using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);
        await client.ConnectAsync(Guard, Ct);
        await server.WaitForConnectionAsync(Ct);

        // Zero-size pipe buffers (as in Folio): a write completes only once the other end reads, so read first.
        ValueTask<int> read = server.ReadAsync(new byte[1], Ct);
        await client.WriteAsync(new byte[] { 1 }, Ct);
        Assert.Equal(1, await read);

        Assert.False(CurrentUserPipe.IsClientSameUserAndElevation(server));
    }

    [Fact]
    public async Task InstanceServer_drops_a_client_it_cannot_identify_without_answering_its_hello()
    {
        string name = NewIdentity().PipeName;
        var refused = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using InstanceServer server = InstanceServer.Start(
            name,
            new FakeShell().HandleAsync,
            new InstanceServerOptions { ConnectionError = e => { if (e is UnauthorizedAccessException) { refused.TrySetResult(e); } } });

        await using (var anonymous = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous))
        {
            await anonymous.ConnectAsync(Guard, Ct);
            await SendJsonAsync(anonymous, """{"v":1,"type":"hello","payload":{"minVersion":1,"maxVersion":1,"clientProcessId":1}}""");
            Assert.Equal(0, await anonymous.ReadAsync(new byte[64], Ct)); // closed, nothing sent back
        }

        await refused.Task.WaitAsync(Guard, Ct);

        // The server keeps serving real clients.
        await using InstanceClient client = await InstanceClient.ConnectAsync(name, Guard, Guard, Ct);
        Assert.Equal(Environment.ProcessId, client.ServerProcessId);
    }

    [Fact]
    public void Rule_accepts_the_user_as_owner_with_only_the_users_allow_entry()
    {
        Assert.True(CurrentUserPipe.IsCurrentUserOnly(CurrentUserPipe.CreateSecurity(User), User));
    }

    [Fact]
    public void Rule_refuses_Administrators_as_owner_which_is_what_CurrentUserOnly_produces_in_an_elevated_process()
    {
        var security = new PipeSecurity();
        security.SetOwner(Administrators);
        security.AddAccessRule(new PipeAccessRule(Administrators, PipeAccessRights.FullControl, AccessControlType.Allow));

        Assert.False(CurrentUserPipe.IsCurrentUserOnly(security, User));
    }

    [Fact]
    public void Rule_refuses_another_owner_even_with_only_the_users_allow_entry()
    {
        var security = new PipeSecurity();
        security.SetOwner(Administrators);
        security.AddAccessRule(new PipeAccessRule(User, PipeAccessRights.FullControl, AccessControlType.Allow));

        Assert.False(CurrentUserPipe.IsCurrentUserOnly(security, User));
    }

    [Fact]
    public void Rule_refuses_an_extra_allow_entry_for_someone_else()
    {
        PipeSecurity security = CurrentUserPipe.CreateSecurity(User);
        security.AddAccessRule(new PipeAccessRule(Everyone, PipeAccessRights.Read, AccessControlType.Allow));

        Assert.False(CurrentUserPipe.IsCurrentUserOnly(security, User));
    }

    [Fact]
    public void Rule_ignores_deny_entries_for_others()
    {
        PipeSecurity security = CurrentUserPipe.CreateSecurity(User);
        security.AddAccessRule(new PipeAccessRule(Everyone, PipeAccessRights.Write, AccessControlType.Deny));

        Assert.True(CurrentUserPipe.IsCurrentUserOnly(security, User));
    }

    [Fact]
    public void Rule_refuses_a_descriptor_without_owner()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(User, PipeAccessRights.FullControl, AccessControlType.Allow));

        Assert.False(CurrentUserPipe.IsCurrentUserOnly(security, User));
    }
}
