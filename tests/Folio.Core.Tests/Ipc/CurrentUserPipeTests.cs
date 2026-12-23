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
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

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
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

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
    public async Task Automation_client_maps_a_refused_pipe_to_a_defined_error_and_keeps_the_cause()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        string name = NewIdentity().PipeName;
        PipeSecurity open = CurrentUserPipe.CreateSecurity(User);
        open.AddAccessRule(new PipeAccessRule(Everyone, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        await using NamedPipeServerStream squatter = NamedPipeServerStreamAcl.Create(
            name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, open);
        Task connected = squatter.WaitForConnectionAsync(Ct);

        var client = new AutomationClient(name, Guard, Guard);
        AutomationConnectionRefusedException refused = await Assert.ThrowsAsync<AutomationConnectionRefusedException>(() => client.QuitAsync(Ct));

        Assert.IsType<UnauthorizedAccessException>(refused.InnerException);
        Assert.IsAssignableFrom<IpcException>(refused); // tools that catch IpcException (Snap, Perf) report it
        await connected;
        Assert.Equal(0, await squatter.ReadAsync(new byte[16], Ct)); // nothing was sent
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
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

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
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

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
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        Assert.True(CurrentUserPipe.IsCurrentUserOnly(CurrentUserPipe.CreateSecurity(User), User));
    }

    [Fact]
    public void Rule_refuses_Administrators_as_owner_which_is_what_CurrentUserOnly_produces_in_an_elevated_process()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        var security = new PipeSecurity();
        security.SetOwner(Administrators);
        security.AddAccessRule(new PipeAccessRule(Administrators, PipeAccessRights.FullControl, AccessControlType.Allow));

        Assert.False(CurrentUserPipe.IsCurrentUserOnly(security, User));
    }

    [Fact]
    public void Rule_refuses_another_owner_even_with_only_the_users_allow_entry()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        var security = new PipeSecurity();
        security.SetOwner(Administrators);
        security.AddAccessRule(new PipeAccessRule(User, PipeAccessRights.FullControl, AccessControlType.Allow));

        Assert.False(CurrentUserPipe.IsCurrentUserOnly(security, User));
    }

    [Fact]
    public void Rule_refuses_an_extra_allow_entry_for_someone_else()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        PipeSecurity security = CurrentUserPipe.CreateSecurity(User);
        security.AddAccessRule(new PipeAccessRule(Everyone, PipeAccessRights.Read, AccessControlType.Allow));

        Assert.False(CurrentUserPipe.IsCurrentUserOnly(security, User));
    }

    [Fact]
    public void Rule_ignores_deny_entries_for_others()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        PipeSecurity security = CurrentUserPipe.CreateSecurity(User);
        security.AddAccessRule(new PipeAccessRule(Everyone, PipeAccessRights.Write, AccessControlType.Deny));

        Assert.True(CurrentUserPipe.IsCurrentUserOnly(security, User));
    }

    // folio-6rf: the client also checks the process that serves the pipe. A server of another elevation cannot be created
    // in a non-elevated test run without UAC, so the rule is tested as a pure function and through a stubbed reader;
    // the real reader is tested against a server in this process.

    [Fact]
    public async Task Real_reader_identifies_a_server_in_this_process_as_this_user_and_elevation()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        string name = NewIdentity().PipeName;
        await using NamedPipeServerStream server = CurrentUserPipe.CreateServer(name, firstInstance: true);
        await using NamedPipeClientStream client = CurrentUserPipe.CreateClient(name);
        await client.ConnectAsync(Guard, Ct);

        CurrentUserPipe.ServerProcess process = CurrentUserPipe.ReadServerProcess(client);

        Assert.Equal(Environment.ProcessId, process.ProcessId);
        Assert.Equal(User, process.User);
        Assert.Equal(Environment.IsPrivilegedProcess, process.Elevated);
    }

    [Fact]
    public async Task VerifyServer_accepts_a_Folio_server_in_this_process()
    {
        string name = NewIdentity().PipeName;
        await using NamedPipeServerStream server = CurrentUserPipe.CreateServer(name, firstInstance: true);
        await using NamedPipeClientStream client = CurrentUserPipe.CreateClient(name);
        await client.ConnectAsync(Guard, Ct);

        CurrentUserPipe.VerifyServer(client); // does not throw
    }

    [Fact]
    public void Server_rule_accepts_the_same_user_and_elevation()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        Assert.True(CurrentUserPipe.IsServerSameUserAndElevation(User, false, User, false));
        Assert.True(CurrentUserPipe.IsServerSameUserAndElevation(User, true, User, true));
    }

    [Fact]
    public void Server_rule_refuses_a_non_elevated_server_for_an_elevated_client()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        // The folio-6rf attack: a non-elevated process of the user squats the elevated identity's pipe.
        Assert.False(CurrentUserPipe.IsServerSameUserAndElevation(User, serverElevated: false, User, ourElevated: true));
    }

    [Fact]
    public void Server_rule_refuses_an_elevated_server_for_a_non_elevated_client()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        Assert.False(CurrentUserPipe.IsServerSameUserAndElevation(User, serverElevated: true, User, ourElevated: false));
    }

    [Fact]
    public void Server_rule_refuses_another_user_at_either_elevation()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        var localSystem = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        Assert.False(CurrentUserPipe.IsServerSameUserAndElevation(localSystem, false, User, false));
        Assert.False(CurrentUserPipe.IsServerSameUserAndElevation(localSystem, true, User, true));
    }

    [Fact]
    public async Task VerifyServerProcess_refuses_a_server_of_another_elevation()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        await using ConnectedPair pair = await ConnectedPair.CreateAsync();
        bool ours = Environment.IsPrivilegedProcess;

        UnauthorizedAccessException refused = Assert.Throws<UnauthorizedAccessException>(() => CurrentUserPipe.VerifyServerProcess(
            pair.Client, _ => new CurrentUserPipe.ServerProcess(4242, User, Elevated: !ours), User, ours));
        Assert.Contains("4242", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task VerifyServerProcess_fails_closed_when_the_server_process_cannot_be_read()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        await using ConnectedPair pair = await ConnectedPair.CreateAsync();
        var denied = new System.ComponentModel.Win32Exception(5); // ERROR_ACCESS_DENIED

        UnauthorizedAccessException refused = Assert.Throws<UnauthorizedAccessException>(() => CurrentUserPipe.VerifyServerProcess(
            pair.Client, _ => throw denied, User, Environment.IsPrivilegedProcess));
        Assert.Same(denied, refused.InnerException);
    }

    [Fact]
    public async Task VerifyServerProcess_fails_closed_when_the_server_process_has_exited()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        // E.g. the process went away between reading its id and opening it.
        await using ConnectedPair pair = await ConnectedPair.CreateAsync();
        var exited = new InvalidOperationException("The process has exited.");

        UnauthorizedAccessException refused = Assert.Throws<UnauthorizedAccessException>(() => CurrentUserPipe.VerifyServerProcess(
            pair.Client, _ => throw exited, User, Environment.IsPrivilegedProcess));
        Assert.Same(exited, refused.InnerException);
    }

    [Fact]
    public async Task VerifyServerProcess_passes_the_readers_own_access_failure_through()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        await using ConnectedPair pair = await ConnectedPair.CreateAsync();
        var denied = new UnauthorizedAccessException("The Folio pipe server's process id could not be read.");

        UnauthorizedAccessException refused = Assert.Throws<UnauthorizedAccessException>(() => CurrentUserPipe.VerifyServerProcess(
            pair.Client, _ => throw denied, User, Environment.IsPrivilegedProcess));
        Assert.Same(denied, refused);
    }

    [Fact]
    public async Task VerifyServerProcess_accepts_the_same_user_and_elevation_from_the_reader()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        await using ConnectedPair pair = await ConnectedPair.CreateAsync();
        bool ours = Environment.IsPrivilegedProcess;

        CurrentUserPipe.VerifyServerProcess(pair.Client, _ => new CurrentUserPipe.ServerProcess(4242, User, ours), User, ours);
    }

    /// <summary>A connected Folio-secured server/client pair in this process.</summary>
    private sealed class ConnectedPair : IAsyncDisposable
    {
        private ConnectedPair(NamedPipeServerStream server, NamedPipeClientStream client)
        {
            Server = server;
            Client = client;
        }

        public NamedPipeServerStream Server { get; }

        public NamedPipeClientStream Client { get; }

        public static async Task<ConnectedPair> CreateAsync()
        {
            string name = NewIdentity().PipeName;
            NamedPipeServerStream server = CurrentUserPipe.CreateServer(name, firstInstance: true);
            NamedPipeClientStream client = CurrentUserPipe.CreateClient(name);
            await client.ConnectAsync(Guard, Ct);
            return new ConnectedPair(server, client);
        }

        public async ValueTask DisposeAsync()
        {
            await Client.DisposeAsync();
            await Server.DisposeAsync();
        }
    }

    [Fact]
    public void Rule_refuses_a_descriptor_without_owner()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(User, PipeAccessRights.FullControl, AccessControlType.Allow));

        Assert.False(CurrentUserPipe.IsCurrentUserOnly(security, User));
    }
}
