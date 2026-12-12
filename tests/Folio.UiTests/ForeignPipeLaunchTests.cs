using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using Folio.Core.Ipc;
using Folio.Core.Paths;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// A launch that cannot become the primary because something else holds Folio's pipe name (folio-lt8, ADR 0810). Real
/// process, no-activate mode, private data directory. The launch is started with redirected output (as scripts and git do),
/// so the failure goes to stderr and NO dialog is shown: the process must exit 3 by itself, never wait for a button.
/// The branch that does show a message (stderr reaching nobody, an Explorer launch) cannot be started from a test, because a
/// child of the test host inherits its output handles; that decision is covered by <c>LaunchFailureTests</c> in
/// Folio.App.Wpf.Tests instead.
/// </summary>
public class ForeignPipeLaunchTests
{
    private static readonly SecurityIdentifier Everyone = new(WellKnownSidType.WorldSid, null);

    [Fact]
    public void A_launch_against_a_foreign_pipe_exits_3_with_a_reason_on_stderr_and_shows_no_dialog()
    {
        using var workspace = new TestWorkspace();
        InstanceIdentity identity = InstanceIdentity.ForCurrentProcess(AppPaths.FromEnvironment(workspace.DataDir));
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User!;
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.SetOwner(user);
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(Everyone, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        using NamedPipeServerStream squatter = NamedPipeServerStreamAcl.Create(
            identity.PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);

        ProcessResult result = FolioApp.Run(workspace.Args(), FolioApp.Timeout);

        Assert.Equal(3, result.ExitCode);
        Assert.StartsWith("folio:", result.StdErr, StringComparison.Ordinal);
        Assert.Contains(identity.PipeName, result.StdErr, StringComparison.Ordinal);
    }
}
