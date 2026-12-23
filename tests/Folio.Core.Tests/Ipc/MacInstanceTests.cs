using System.Diagnostics;
using System.Net.Sockets;
using Folio.Core.Ipc;
using Folio.Core.Paths;
using Folio.Core.Tests.Documents;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;

namespace Folio.Core.Tests.Ipc;

/// <summary>
/// What differs on macOS (ADR 0041 and 0042, macOS amendments): a lock file and a socket, which stay behind when a primary dies.
/// The refusal of another user's process is not tested: that needs a second account.
/// </summary>
public sealed class MacInstanceTests
{
    private const string MacOnly = "macOS lock file and socket.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SingleInstanceOptions Quick => new()
    {
        StartupTimeout = TimeSpan.FromMilliseconds(500),
        ConnectAttemptTimeout = TimeSpan.FromMilliseconds(100),
    };

    private static InstanceIdentity Identity(TempDirectory temp) => InstanceIdentity.ForCurrentProcess(PathsFor(temp.Path));

    [Fact]
    public async Task AfterACrash_TheLeftoverSocketDoesNotBlockTheNextLaunch_AndTheCrashIsNoticed()
    {
        Assert.SkipUnless(CurrentUserPipe.IsMac, MacOnly);
        using var temp = new TempDirectory();
        InstanceIdentity identity = Identity(temp);
        using (Process primary = StartHost(temp.Path))
        {
            Assert.Equal("ROLE primary", await ReadRoleAsync(primary));
            primary.Kill();
            await primary.WaitForExitAsync(Ct);
        }

        Assert.True(File.Exists(identity.PipeName), "precondition: the killed primary left its socket");

        InstanceLaunch next = await SingleInstance.StartAsync(identity, new FakeShell().HandleAsync, null, Ct);
        Assert.True(next.IsPrimary);
        Assert.True(next.PreviousPrimaryCrashed);
        await next.DisposeAsync();

        Assert.False(File.Exists(identity.PipeName));
        await using InstanceLaunch afterAnOrderlyEnd = await SingleInstance.StartAsync(identity, new FakeShell().HandleAsync, null, Ct);
        Assert.True(afterAnOrderlyEnd.IsPrimary);
        Assert.False(afterAnOrderlyEnd.PreviousPrimaryCrashed);
    }

    [Fact]
    public async Task ALaunchWithAnotherTemporaryFolder_FindsThePrimary()
    {
        // As from a terminal or a tool that sets TMPDIR, while Folio was started from the Dock.
        Assert.SkipUnless(CurrentUserPipe.IsMac, MacOnly);
        using var temp = new TempDirectory();
        await using InstanceLaunch primary = await SingleInstance.StartAsync(Identity(temp), new FakeShell().HandleAsync, null, Ct);

        using Process other = StartHost(temp.Path, temporaryFolder: "/tmp");

        Assert.Equal("ROLE secondary", await ReadRoleAsync(other));
        await other.WaitForExitAsync(Ct).WaitAsync(Guard, Ct);
    }

    [Fact]
    public void Identity_DoesNotDependOnTheTerminal()
    {
        // .NET's Process.SessionId is the POSIX session, which every terminal window has its own of.
        Assert.SkipUnless(CurrentUserPipe.IsMac, MacOnly);
        AppPaths paths = PathsFor(NewDataDir());

        string expected = InstanceIdentity.Create($"uid:{CurrentUserPipe.MacUserId()}", paths, Environment.IsPrivilegedProcess, sessionId: 0).Id;

        Assert.Equal(expected, InstanceIdentity.ForCurrentProcess(paths).Id);
    }

    [Fact]
    public async Task TheSocket_LiesInAFolderOnlyTheUserCanEnter_AndItsPathIsShortEnough()
    {
        Assert.SkipUnless(CurrentUserPipe.IsMac, MacOnly);
        using var temp = new TempDirectory();
        InstanceIdentity identity = Identity(temp);
        await using InstanceServer server = InstanceServer.Start(identity.PipeName, new FakeShell().HandleAsync);

        Assert.True(File.Exists(identity.PipeName));
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(identity.PipeName) <= 103, identity.PipeName);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(Path.GetDirectoryName(identity.PipeName)!));
        }
    }

    [Fact]
    public async Task ARunningServersSocket_IsNotTakenOver()
    {
        Assert.SkipUnless(CurrentUserPipe.IsMac, MacOnly);
        using var temp = new TempDirectory();
        using Process primary = StartHost(temp.Path);
        Assert.Equal("ROLE primary", await ReadRoleAsync(primary));
        InstanceIdentity identity = Identity(temp);

        Assert.Throws<IOException>(() => CurrentUserPipe.CreateServer(identity.PipeName, firstInstance: true));

        await using InstanceClient client = await InstanceClient.ConnectAsync(identity.PipeName, Guard, Guard, Ct);
        Assert.Equal(primary.Id, client.ServerProcessId);
        primary.Kill();
        await primary.WaitForExitAsync(Ct);
        File.Delete(identity.PipeName);
    }

    [Fact]
    public async Task AFileThatIsNoSocket_FailsTheLaunch_AndIsKept()
    {
        Assert.SkipUnless(CurrentUserPipe.IsMac, MacOnly);
        using var temp = new TempDirectory();
        InstanceIdentity identity = Identity(temp);
        Directory.CreateDirectory(Path.GetDirectoryName(identity.PipeName)!);
        await File.WriteAllTextAsync(identity.PipeName, "not a socket", Ct);
        try
        {
            InstanceUnavailableException failure = await Assert.ThrowsAsync<InstanceUnavailableException>(
                () => SingleInstance.StartAsync(identity, new FakeShell().HandleAsync, null, Ct).WaitAsync(Guard, Ct));

            Assert.IsType<UnauthorizedAccessException>(failure.InnerException);
            Assert.Equal("not a socket", await File.ReadAllTextAsync(identity.PipeName, Ct));
        }
        finally
        {
            File.Delete(identity.PipeName);
        }
    }

    [Fact]
    public async Task ADataFolderThatCannotBeUsed_FailsTheLaunch_WithoutNamingThePath()
    {
        Assert.SkipUnless(CurrentUserPipe.IsMac, MacOnly);
        using var temp = new TempDirectory();
        string blocked = temp.File("a-file");
        await File.WriteAllTextAsync(blocked, "", Ct);
        InstanceIdentity identity = InstanceIdentity.ForCurrentProcess(PathsFor(blocked));

        InstanceUnavailableException failure = await Assert.ThrowsAsync<InstanceUnavailableException>(
            () => SingleInstance.StartAsync(identity, new FakeShell().HandleAsync, Quick, Ct));

        Assert.IsType<WaitHandleCannotBeOpenedException>(failure.InnerException);
        Assert.DoesNotContain(temp.Path, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LookingForThePrimary_NeverKeepsALaunchFromBecomingIt()
    {
        Assert.SkipUnless(CurrentUserPipe.IsMac, MacOnly);
        using var temp = new TempDirectory();
        string name = Identity(temp).MutexName;
        Assert.False(PrimaryMutex.Exists(name));
        Assert.False(File.Exists(name), "looking created the lock file");

        using var stop = new CancellationTokenSource();
        Task looking = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                PrimaryMutex.Exists(name);
                await Task.Delay(1, CancellationToken.None); // a launch looks a few times a second, at most
            }
        }, Ct);

        for (int i = 0; i < 200; i++)
        {
            using PrimaryMutex? owner = PrimaryMutex.TryAcquire(name);
            Assert.NotNull(owner);
            Assert.True(PrimaryMutex.Exists(name));
            Assert.Null(PrimaryMutex.TryAcquire(name));
        }

        await stop.CancelAsync();
        await looking;
        Assert.False(PrimaryMutex.Exists(name));
    }

    [Fact]
    public async Task ClientThatLeavesAtOnce_DoesNotEndTheServer()
    {
        Assert.SkipUnless(CurrentUserPipe.IsMac, MacOnly);
        using var temp = new TempDirectory();
        InstanceIdentity identity = Identity(temp);
        await using InstanceServer server = InstanceServer.Start(identity.PipeName, new FakeShell().HandleAsync);

        for (int i = 0; i < 50; i++)
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(identity.PipeName), Ct);
        }

        await using InstanceClient client = await ConnectAsync(identity);
        Assert.Equal(Environment.ProcessId, client.ServerProcessId);
        Assert.False(server.Completion.IsCompleted);
    }

    private static Process StartHost(string dataDir, string? temporaryFolder = null)
    {
        var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Folio.Core.IpcTestHost"))
        {
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            ArgumentList = { dataDir, "/work/a.md" },
        };
        info.Environment.Remove(AppPaths.DataDirEnvironmentVariable);
        if (temporaryFolder is not null)
        {
            info.Environment["TMPDIR"] = temporaryFolder;
        }

        return Process.Start(info)!;
    }

    private static async Task<string?> ReadRoleAsync(Process host) =>
        await host.StandardOutput.ReadLineAsync(Ct).AsTask().WaitAsync(Guard, Ct);
}
