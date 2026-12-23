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
/// folio-sp0 (ADR 0041 amendment): an elevated Folio's pipe carries a High mandatory label with No-Write-Up from
/// creation, and an elevated client refuses a pipe without it.
/// <para>Three groups. (1) Pure tests of the label parser and the client rule, with descriptors built in memory from
/// SDDL; they run everywhere. (2) Real pipes this process may label at any elevation (none, Low, Medium): the real
/// reader and the refusal path, run everywhere. (3) Tests that need this process to be elevated, because only a
/// High-integrity process can create a High-labelled object, and the product only applies the label and the client check
/// when elevated. They are declared with xUnit's <c>SkipUnless</c>: they run on the GitHub windows runner (elevated)
/// and are reported as skipped, with the reason, in a non-elevated local run. That is an environment precondition, not
/// a weakened test; nothing here elevates or fakes elevation. One test is the mirror image (<c>SkipWhen</c>): creating
/// a High label must fail closed in a process below High, which an elevated run cannot show.</para>
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class PipeIntegrityLabelTests
{
    private const string NeedsElevation =
        "Needs an elevated (High integrity) test process: only such a process can create a High-labelled pipe, and the " +
        "client check applies only when elevated. Runs on the elevated CI runner (folio-sp0, ADR 0041).";

    private const string NeedsBelowHigh =
        "Needs a Windows test process below High integrity (a non-elevated run) to show that creating a High label fails closed.";

    private static readonly SecurityIdentifier Everyone = new(WellKnownSidType.WorldSid, null);

    /// <summary>xUnit SkipUnless/SkipWhen condition.</summary>
    public static bool Elevated => Environment.IsPrivilegedProcess;

    /// <summary>xUnit SkipWhen condition.</summary>
    public static bool AtHighOrAbove => !OperatingSystem.IsWindows() || CurrentUserPipe.CurrentIntegrityLevel() >= CurrentUserPipe.IntegrityLevels.High;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SecurityIdentifier User => CurrentUserPipe.CurrentUserSid();

    private static byte[] Descriptor(string sddl)
    {
        var descriptor = new RawSecurityDescriptor(sddl);
        byte[] bytes = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(bytes, 0);
        return bytes;
    }

    private static CurrentUserPipe.MandatoryLabel? Parse(string sddl) => CurrentUserPipe.ParseMandatoryLabel(Descriptor(sddl));

    // ---- (1) pure: parser ----

    [Theory]
    [InlineData("S:(ML;;NW;;;HI)", 0x3000, 0x1)]
    [InlineData("S:(ML;;NW;;;ME)", 0x2000, 0x1)]
    [InlineData("S:(ML;;NW;;;LW)", 0x1000, 0x1)]
    [InlineData("S:(ML;;NW;;;SI)", 0x4000, 0x1)]
    [InlineData("S:(ML;;NWNR;;;HI)", 0x3000, 0x3)]
    [InlineData("S:(ML;;NR;;;HI)", 0x3000, 0x2)]
    public void Parser_reads_level_and_policy(string sddl, int level, int policy)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        Assert.Equal(new CurrentUserPipe.MandatoryLabel(level, policy), Parse(sddl));
    }

    [Fact]
    public void Parser_reads_the_label_of_the_descriptor_Folio_creates()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        string sddl = CurrentUserPipe.LabelledSddl(User, CurrentUserPipe.IntegrityLevels.High);

        Assert.Equal(new CurrentUserPipe.MandatoryLabel(0x3000, 0x1), CurrentUserPipe.ParseMandatoryLabel(Descriptor(sddl)));
        // Same owner and DACL as the unlabelled pipe.
        Assert.StartsWith(
            CurrentUserPipe.CreateSecurity(User).GetSecurityDescriptorSddlForm(AccessControlSections.Owner | AccessControlSections.Access),
            sddl,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Parser_returns_null_without_a_SACL()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        Assert.Null(Parse($"O:{User.Value}D:P(A;;FA;;;{User.Value})"));
    }

    [Fact]
    public void Parser_ignores_an_inherit_only_label_like_the_kernel()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        Assert.Null(Parse("S:(ML;OIIO;NW;;;HI)"));
    }

    [Fact]
    public void Parser_uses_the_first_label_entry()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        Assert.Equal(new CurrentUserPipe.MandatoryLabel(0x2000, 0x1), Parse("S:(ML;;NW;;;ME)(ML;;NW;;;HI)"));
    }

    [Fact]
    public void Parser_refuses_a_malformed_descriptor_with_the_defined_error()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        Assert.Throws<PipeIntegrityException>(() => CurrentUserPipe.ParseMandatoryLabel([1, 2, 3]));
    }

    // ---- (1) pure: client rule ----

    [Theory]
    [InlineData(0x3000, 0x1)]
    [InlineData(0x3000, 0x7)]
    [InlineData(0x4000, 0x1)]
    public void Elevated_client_accepts_High_or_above_with_no_write_up(int level, int policy)
    {
        Assert.True(CurrentUserPipe.IsServerLabelAcceptable(new CurrentUserPipe.MandatoryLabel(level, policy), ourElevated: true));
    }

    [Theory]
    [InlineData(0x2000, 0x1)] // Medium: what a non-elevated squatter can set
    [InlineData(0x1000, 0x1)]
    [InlineData(0x2fff, 0x1)]
    [InlineData(0x3000, 0x0)] // High but no No-Write-Up: a Medium process could add instances
    [InlineData(0x3000, 0x2)]
    public void Elevated_client_refuses_a_label_below_High_or_without_no_write_up(int level, int policy)
    {
        Assert.False(CurrentUserPipe.IsServerLabelAcceptable(new CurrentUserPipe.MandatoryLabel(level, policy), ourElevated: true));
    }

    [Fact]
    public void Elevated_client_refuses_an_unlabelled_pipe()
    {
        // No label = Medium for the kernel.
        Assert.False(CurrentUserPipe.IsServerLabelAcceptable(null, ourElevated: true));
    }

    [Fact]
    public void Non_elevated_client_does_not_look_at_the_label()
    {
        Assert.True(CurrentUserPipe.IsServerLabelAcceptable(null, ourElevated: false));
        Assert.True(CurrentUserPipe.IsServerLabelAcceptable(new CurrentUserPipe.MandatoryLabel(0x1000, 0), ourElevated: false));
        Assert.True(CurrentUserPipe.IsServerLabelAcceptable(new CurrentUserPipe.MandatoryLabel(0x3000, 1), ourElevated: false));
    }

    [Fact]
    public void Server_labels_only_when_elevated()
    {
        Assert.Equal(CurrentUserPipe.IntegrityLevels.High, CurrentUserPipe.ServerLabelFor(elevated: true));
        Assert.Null(CurrentUserPipe.ServerLabelFor(elevated: false));
    }

    // ---- (2) real pipes, any elevation ----

    [Theory]
    [InlineData(0x1000)]
    [InlineData(0x2000)]
    public async Task Real_reader_reads_the_label_a_pipe_was_created_with(int level)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        string name = NewIdentity().PipeName;
        await using NamedPipeServerStream server = CurrentUserPipe.CreateLabelledServer(name, firstInstance: true, 1, level);
        await using NamedPipeClientStream client = CurrentUserPipe.CreateClient(name);
        await client.ConnectAsync(Guard, Ct);

        Assert.Equal(new CurrentUserPipe.MandatoryLabel(level, CurrentUserPipe.NoWriteUp), CurrentUserPipe.ReadServerLabel(client));
        Assert.True(CurrentUserPipe.IsCurrentUserOnly(client.GetAccessControl(), User));
    }

    [Fact]
    public async Task Elevated_rule_refuses_a_real_Medium_labelled_pipe_with_the_defined_error()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        // What a non-elevated squatter can produce at best. The rule is applied as an elevated client would apply it;
        // the reader is the real one.
        string name = NewIdentity().PipeName;
        await using NamedPipeServerStream server = CurrentUserPipe.CreateLabelledServer(name, firstInstance: true, 1, CurrentUserPipe.IntegrityLevels.Medium);
        await using NamedPipeClientStream client = CurrentUserPipe.CreateClient(name);
        await client.ConnectAsync(Guard, Ct);

        PipeIntegrityException refused = Assert.Throws<PipeIntegrityException>(
            () => CurrentUserPipe.VerifyServerLabel(client, CurrentUserPipe.ReadServerLabel, ourElevated: true));
        Assert.Contains("0x2000", refused.Message, StringComparison.Ordinal);

        CurrentUserPipe.VerifyServerLabel(client, CurrentUserPipe.ReadServerLabel, ourElevated: false); // unchanged when not elevated
    }

    [Fact]
    public async Task VerifyServerLabel_fails_closed_when_the_label_cannot_be_read()
    {
        string name = NewIdentity().PipeName;
        await using NamedPipeServerStream server = CurrentUserPipe.CreateServer(name, firstInstance: true);
        await using NamedPipeClientStream client = CurrentUserPipe.CreateClient(name);
        await client.ConnectAsync(Guard, Ct);
        var denied = new System.ComponentModel.Win32Exception(5);

        PipeIntegrityException refused = Assert.Throws<PipeIntegrityException>(
            () => CurrentUserPipe.VerifyServerLabel(client, _ => throw denied, ourElevated: true));
        Assert.Same(denied, refused.InnerException);
        Assert.IsAssignableFrom<UnauthorizedAccessException>(refused); // so SingleInstance maps it to exit 3
    }

    [Fact(SkipWhen = nameof(Elevated), Skip = "In an elevated run the server labels its pipe High; see Elevated_server_pipe_carries_a_High_no_write_up_label.")]
    public async Task Non_elevated_server_pipe_has_no_label_and_passes_VerifyServer_as_before()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        string name = NewIdentity().PipeName;
        await using NamedPipeServerStream server = CurrentUserPipe.CreateServer(name, firstInstance: true);
        await using NamedPipeClientStream client = CurrentUserPipe.CreateClient(name);
        await client.ConnectAsync(Guard, Ct);

        Assert.Null(CurrentUserPipe.ReadServerLabel(client));
        CurrentUserPipe.VerifyServer(client);
    }

    [Fact(SkipWhen = nameof(AtHighOrAbove), Skip = NeedsBelowHigh)]
    public void Creating_a_High_label_below_High_fails_closed_with_the_defined_error()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        string name = NewIdentity().PipeName;

        Assert.Throws<PipeIntegrityException>(
            () => CurrentUserPipe.CreateLabelledServer(name, firstInstance: true, 1, CurrentUserPipe.IntegrityLevels.High));
    }

    // ---- (3) elevated only (CI) ----

    [Fact(SkipUnless = nameof(Elevated), Skip = NeedsElevation)]
    public async Task Elevated_server_pipe_carries_a_High_no_write_up_label()
    {
        string name = NewIdentity().PipeName;
        await using InstanceServer server = InstanceServer.Start(name, new FakeShell().HandleAsync);
        await using NamedPipeClientStream client = CurrentUserPipe.CreateClient(name);
        await client.ConnectAsync(Guard, Ct);

        Assert.Equal(
            new CurrentUserPipe.MandatoryLabel(CurrentUserPipe.IntegrityLevels.High, CurrentUserPipe.NoWriteUp),
            CurrentUserPipe.ReadServerLabel(client));
        Assert.True(CurrentUserPipe.IsCurrentUserOnly(client.GetAccessControl(), User));
        CurrentUserPipe.VerifyServer(client); // the full client check accepts it
    }

    [Fact(SkipUnless = nameof(Elevated), Skip = NeedsElevation)]
    public async Task Elevated_client_completes_the_handshake_with_an_elevated_server()
    {
        string name = NewIdentity().PipeName;
        await using InstanceServer server = InstanceServer.Start(name, new FakeShell().HandleAsync);

        await using InstanceClient client = await InstanceClient.ConnectAsync(name, Guard, Guard, Ct);
        Assert.Equal(Environment.ProcessId, client.ServerProcessId);
    }

    [Fact(SkipUnless = nameof(Elevated), Skip = NeedsElevation)]
    public async Task Elevated_client_refuses_an_unlabelled_pipe_that_passes_every_other_check()
    {
        // Folio's owner and DACL, served by this (elevated) process, so the owner/DACL and server-process checks pass;
        // only the missing label is wrong. This is the pipe object a non-elevated squatter would create.
        string name = NewIdentity().PipeName;
        await using NamedPipeServerStream server = NamedPipeServerStreamAcl.Create(
            name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, CurrentUserPipe.CreateSecurity(User));
        await using NamedPipeClientStream client = CurrentUserPipe.CreateClient(name);
        await client.ConnectAsync(Guard, Ct);

        CurrentUserPipe.MandatoryLabel? label = CurrentUserPipe.ReadServerLabel(client);
        Assert.False(CurrentUserPipe.IsServerLabelAcceptable(label, ourElevated: true), $"label read: {label}");
        Assert.Throws<PipeIntegrityException>(() => CurrentUserPipe.VerifyServer(client));
    }

    [Fact(SkipUnless = nameof(Elevated), Skip = NeedsElevation)]
    public async Task Elevated_client_refuses_a_Medium_labelled_pipe()
    {
        string name = NewIdentity().PipeName;
        await using NamedPipeServerStream server = CurrentUserPipe.CreateLabelledServer(name, firstInstance: true, 1, CurrentUserPipe.IntegrityLevels.Medium);
        await using NamedPipeClientStream client = CurrentUserPipe.CreateClient(name);
        await client.ConnectAsync(Guard, Ct);

        Assert.Throws<PipeIntegrityException>(() => CurrentUserPipe.VerifyServer(client));
    }

    [Fact(SkipUnless = nameof(Elevated), Skip = NeedsElevation)]
    public async Task Elevated_launch_against_an_unlabelled_squatter_fails_fast_with_exit_3_and_sends_nothing()
    {
        InstanceIdentity identity = NewIdentity();
        await using NamedPipeServerStream squatter = NamedPipeServerStreamAcl.Create(
            identity.PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, CurrentUserPipe.CreateSecurity(User));
        Task accepted = squatter.WaitForConnectionAsync(Ct);
        var options = new SingleInstanceOptions
        {
            StartupTimeout = TimeSpan.FromSeconds(20),
            ConnectAttemptTimeout = TimeSpan.FromMilliseconds(250),
            ResponseTimeout = TimeSpan.FromSeconds(5),
        };

        var watch = Stopwatch.StartNew();
        InstanceUnavailableException failure = await Assert.ThrowsAsync<InstanceUnavailableException>(
            () => SingleInstance.StartAsync(identity, new FakeShell().HandleAsync, options, Ct));
        watch.Stop();

        Assert.IsType<PipeIntegrityException>(failure.InnerException);
        Assert.Contains("integrity label", failure.Message, StringComparison.Ordinal);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"took {watch.Elapsed}");

        await accepted.WaitAsync(Guard, Ct);
        byte[] buffer = new byte[1];
        Assert.Equal(0, await squatter.ReadAsync(buffer, Ct).AsTask().WaitAsync(Guard, Ct)); // end of stream: nothing sent
    }

    [Fact]
    public void Parser_refuses_a_label_entry_that_names_a_non_integrity_SID()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsPipeSecurity);

        // SDDL will not build such an entry, so the SYSTEM_MANDATORY_LABEL_ACE (type 0x11: mask, then SID) is assembled
        // by hand. The same construction with the High integrity SID parses, so only the SID makes the difference.
        Assert.Equal(
            new CurrentUserPipe.MandatoryLabel(CurrentUserPipe.IntegrityLevels.High, CurrentUserPipe.NoWriteUp),
            CurrentUserPipe.ParseMandatoryLabel(HandBuiltLabel(new SecurityIdentifier("S-1-16-12288"))));

        Assert.Throws<PipeIntegrityException>(() => CurrentUserPipe.ParseMandatoryLabel(HandBuiltLabel(Everyone)));
    }

    private static byte[] HandBuiltLabel(SecurityIdentifier sid)
    {
        byte[] opaque = new byte[4 + sid.BinaryLength];
        BitConverter.GetBytes(CurrentUserPipe.NoWriteUp).CopyTo(opaque, 0);
        sid.GetBinaryForm(opaque, 4);
        var sacl = new RawAcl(GenericAcl.AclRevision, 1);
        sacl.InsertAce(0, new CustomAce((AceType)0x11, AceFlags.None, opaque));
        var raw = new RawSecurityDescriptor(ControlFlags.SystemAclPresent, null, null, sacl, null);
        byte[] descriptor = new byte[raw.BinaryLength];
        raw.GetBinaryForm(descriptor, 0);
        return descriptor;
    }
}
