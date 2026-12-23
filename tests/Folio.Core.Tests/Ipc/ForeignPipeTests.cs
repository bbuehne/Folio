using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Folio.Core.Ipc;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;

namespace Folio.Core.Tests.Ipc;

/// <summary>
/// folio-72m.34 (ADR 0041, amendment): a pipe or mutex with the identity's name that is not the current user's alone
/// ends the launch at once with <see cref="InstanceUnavailableException"/> (exit 3), never an unhandled exception, never
/// a hang, never a byte sent to the foreign pipe, and never a second primary. The squatters here are built with
/// <see cref="CurrentUserPipe"/>'s own security helpers plus an extra or replaced access entry; no system setting is
/// touched.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ForeignPipeTests
{
    private static readonly SecurityIdentifier Everyone = new(WellKnownSidType.WorldSid, null);
    private static readonly SecurityIdentifier LocalSystem = new(WellKnownSidType.LocalSystemSid, null);

    // Long enough that "fails fast" and "ran into the deadline" cannot be confused.
    private static readonly TimeSpan LongDeadline = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan FailFastBound = TimeSpan.FromSeconds(10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SecurityIdentifier User => CurrentUserPipe.CurrentUserSid();

    private static SingleInstanceOptions Options => new()
    {
        StartupTimeout = LongDeadline,
        StartedPrimaryTimeout = LongDeadline,
        ConnectAttemptTimeout = TimeSpan.FromMilliseconds(250),
        ResponseTimeout = TimeSpan.FromSeconds(5),
    };

    /// <summary>Owner = the user (as Folio's), but Everyone may also read and write: a client of Folio must refuse it.</summary>
    private static NamedPipeServerStream SquatWithExtraEveryoneEntry(string name)
    {
        PipeSecurity security = CurrentUserPipe.CreateSecurity(User);
        security.AddAccessRule(new PipeAccessRule(Everyone, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
    }

    /// <summary>Owner = the user, but the only allow entry is for LocalSystem: like another account's pipe, this user
    /// cannot even open it (access denied at connect, before any check of ours).</summary>
    private static NamedPipeServerStream SquatForAnotherAccount(string name)
    {
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.SetOwner(User);
        security.AddAccessRule(new PipeAccessRule(LocalSystem, PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
    }

    [Fact]
    public async Task StartAsync_with_a_pipe_that_also_lets_others_in_fails_fast_with_InstanceUnavailable_and_sends_nothing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        InstanceIdentity identity = NewIdentity();
        await using NamedPipeServerStream squatter = SquatWithExtraEveryoneEntry(identity.PipeName);
        Task connected = squatter.WaitForConnectionAsync(Ct);
        var shell = new FakeShell();

        var clock = Stopwatch.StartNew();
        InstanceUnavailableException failure = await Assert.ThrowsAsync<InstanceUnavailableException>(
            () => SingleInstance.StartAsync(identity, shell.HandleAsync, Options, Ct).WaitAsync(Guard, Ct));
        clock.Stop();

        Assert.IsType<UnauthorizedAccessException>(failure.InnerException);
        Assert.Contains(identity.PipeName, failure.Message, StringComparison.Ordinal);
        Assert.True(clock.Elapsed < FailFastBound, $"Took {clock.Elapsed}; a foreign pipe must not be retried until the deadline.");

        // The launch connected, found the pipe foreign and hung up without writing a byte.
        await connected.WaitAsync(Guard, Ct);
        Assert.Equal(0, await squatter.ReadAsync(new byte[16], Ct).AsTask().WaitAsync(Guard, Ct));

        // It did not stay primary: once the squatter is gone the next launch wins the election normally.
        await squatter.DisposeAsync();
        await using InstanceLaunch next = await SingleInstance.StartAsync(identity, shell.HandleAsync, Options, Ct).WaitAsync(Guard, Ct);
        Assert.True(next.IsPrimary);
    }

    [Fact]
    public async Task StartAsync_with_a_pipe_this_user_cannot_open_fails_fast_with_InstanceUnavailable()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        InstanceIdentity identity = NewIdentity();
        await using NamedPipeServerStream squatter = SquatForAnotherAccount(identity.PipeName);

        var clock = Stopwatch.StartNew();
        InstanceUnavailableException failure = await Assert.ThrowsAsync<InstanceUnavailableException>(
            () => SingleInstance.StartAsync(identity, new FakeShell().HandleAsync, Options, Ct).WaitAsync(Guard, Ct));
        clock.Stop();

        Assert.IsType<UnauthorizedAccessException>(failure.InnerException);
        Assert.True(clock.Elapsed < FailFastBound, $"Took {clock.Elapsed}; a foreign pipe must not be retried until the deadline.");
        Assert.False(squatter.IsConnected);
    }

    [Fact]
    public async Task StartAsync_with_the_mutex_name_held_by_another_kind_of_object_fails_fast_with_InstanceUnavailable()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        InstanceIdentity identity = NewIdentity();
        // Same session namespace as the primary's mutex (NamedWaitHandleOptions.CurrentSessionOnly = Local\, ADR 0042).
        using var squatter = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\" + identity.MutexName);

        var clock = Stopwatch.StartNew();
        InstanceUnavailableException failure = await Assert.ThrowsAsync<InstanceUnavailableException>(
            () => SingleInstance.StartAsync(identity, new FakeShell().HandleAsync, Options, Ct).WaitAsync(Guard, Ct));
        clock.Stop();

        Assert.True(
            failure.InnerException is WaitHandleCannotBeOpenedException or UnauthorizedAccessException,
            $"Unexpected inner exception {failure.InnerException?.GetType()}");
        Assert.Contains(identity.MutexName, failure.Message, StringComparison.Ordinal);
        Assert.True(clock.Elapsed < FailFastBound, $"Took {clock.Elapsed}.");
    }

    [Fact]
    public async Task ConnectOrStartPrimary_with_a_pipe_that_also_lets_others_in_fails_fast_with_InstanceUnavailable_and_sends_nothing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        InstanceIdentity identity = NewIdentity();
        await using NamedPipeServerStream squatter = SquatWithExtraEveryoneEntry(identity.PipeName);
        Task connected = squatter.WaitForConnectionAsync(Ct);
        var started = new NeverReadyPrimary();
        int starts = 0;

        var clock = Stopwatch.StartNew();
        InstanceUnavailableException failure = await Assert.ThrowsAsync<InstanceUnavailableException>(
            () => SingleInstance.ConnectOrStartPrimaryAsync(identity, () => { starts++; return started; }, Options, Ct).WaitAsync(Guard, Ct));
        clock.Stop();

        Assert.IsType<UnauthorizedAccessException>(failure.InnerException);
        Assert.True(clock.Elapsed < FailFastBound, $"Took {clock.Elapsed}; a foreign pipe must not be retried until the deadline.");
        // No mutex owner, so one primary was started (it would fail its own election the same way); its handle is released.
        Assert.Equal(1, starts);
        Assert.True(started.Disposed);

        await connected.WaitAsync(Guard, Ct);
        Assert.Equal(0, await squatter.ReadAsync(new byte[16], Ct).AsTask().WaitAsync(Guard, Ct));
    }

    [Fact]
    public async Task ConnectOrStartPrimary_with_a_pipe_this_user_cannot_open_fails_fast_with_InstanceUnavailable()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        InstanceIdentity identity = NewIdentity();
        await using NamedPipeServerStream squatter = SquatForAnotherAccount(identity.PipeName);
        var started = new NeverReadyPrimary();

        var clock = Stopwatch.StartNew();
        InstanceUnavailableException failure = await Assert.ThrowsAsync<InstanceUnavailableException>(
            () => SingleInstance.ConnectOrStartPrimaryAsync(identity, () => started, Options, Ct).WaitAsync(Guard, Ct));
        clock.Stop();

        Assert.IsType<UnauthorizedAccessException>(failure.InnerException);
        Assert.True(clock.Elapsed < FailFastBound, $"Took {clock.Elapsed}.");
        Assert.True(started.Disposed);
    }

    /// <summary>A started primary that stays alive but never serves (the real one would exit 3 on the foreign pipe).</summary>
    private sealed class NeverReadyPrimary : IStartedPrimary
    {
        public bool Disposed { get; private set; }

        public int ProcessId => 4444;

        public bool HasExited => false;

        public int ExitCode => 0;

        public void Dispose() => Disposed = true;
    }
}
