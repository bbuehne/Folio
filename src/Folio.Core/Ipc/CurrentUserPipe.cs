using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Folio.Core.Ipc;

/// <summary>
/// Creates and checks Folio's named pipes so that only the current Windows user can serve or use them (ADR 0041,
/// amended for folio-72m.33).
/// <para>This replaces <see cref="PipeOptions.CurrentUserOnly"/>, which keys both sides on the token's <em>default
/// owner</em> (<c>WindowsIdentity.Owner</c>, TokenOwner) instead of the user. For an elevated administrator the default
/// owner is usually BUILTIN\Administrators, but any process may set its own default owner to its user SID, and the
/// MSYS2 runtime under Git for Windows' <c>sh.exe</c> does exactly that; children inherit it. Two processes of the same
/// user, elevation and session (the same <see cref="InstanceIdentity"/>) could then disagree about the "current user"
/// and refuse each other. Here both sides use the token's user SID (<c>WindowsIdentity.User</c>, TokenUser), the same
/// rule .NET applies to <c>NamedWaitHandleOptions.CurrentUserOnly</c> for the primary's mutex.</para>
/// <para>Server: owner = the user SID, and a protected DACL with a single allow entry (full control) for that SID.
/// Client: after connecting, and before sending anything, the pipe's owner must be the user SID and every allow entry in
/// its DACL must be for that SID; otherwise <see cref="UnauthorizedAccessException"/>. The server in turn identifies
/// each client (<see cref="IsClientSameUserAndElevation"/>), because the user-SID entry alone does not separate
/// elevation levels.</para>
/// </summary>
internal static partial class CurrentUserPipe
{
    private const string NotWindows = "Folio's instance pipes are defined for Windows only.";

    /// <summary>Creates a server instance of <paramref name="pipeName"/> (asynchronous, byte mode, in/out) that only
    /// the current user can open. <paramref name="firstInstance"/> adds <see cref="PipeOptions.FirstPipeInstance"/>.</summary>
    /// <exception cref="IOException">or <see cref="UnauthorizedAccessException"/>: the name is taken.</exception>
    public static NamedPipeServerStream CreateServer(string pipeName, bool firstInstance, int maxNumberOfServerInstances = NamedPipeServerStream.MaxAllowedServerInstances)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(NotWindows);
        }

        PipeOptions options = PipeOptions.Asynchronous;
        if (firstInstance)
        {
            options |= PipeOptions.FirstPipeInstance;
        }

        return NamedPipeServerStreamAcl.Create(
            pipeName,
            PipeDirection.InOut,
            maxNumberOfServerInstances,
            PipeTransmissionMode.Byte,
            options,
            inBufferSize: 0,
            outBufferSize: 0,
            CreateSecurity(CurrentUserSid()));
    }

    /// <summary>A not yet connected client for <paramref name="pipeName"/> on this machine. Call
    /// <see cref="ConnectAsync"/> rather than <see cref="NamedPipeClientStream.ConnectAsync(TimeSpan, CancellationToken)"/>,
    /// so the server is checked before anything is sent. The server may identify the client (to check its user and
    /// elevation, <see cref="IsClientSameUserAndElevation"/>) but not act as it.</summary>
    public static NamedPipeClientStream CreateClient(string pipeName) =>
        new(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);

    /// <summary>
    /// Server side: whether the connected client runs as the same user SID with the same elevation as this process,
    /// read from the client's token (identification-level impersonation, so no process id race). Call it after the
    /// first read from the pipe; Windows only captures the client's security context with its data.
    /// <para>Needed because the user-SID DACL alone would let a non-elevated process of the user into an elevated
    /// Folio's pipe (both tokens hold the user SID); <see cref="PipeOptions.CurrentUserOnly"/> kept them apart only as a
    /// side effect of BUILTIN\Administrators being the elevated default owner.</para>
    /// </summary>
    public static bool IsClientSameUserAndElevation(NamedPipeServerStream pipe)
    {
        ArgumentNullException.ThrowIfNull(pipe);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(NotWindows);
        }

        SecurityIdentifier user = CurrentUserSid();
        bool elevated = Environment.IsPrivilegedProcess;
        bool same = false;
        pipe.RunAsClient(() => same = OperatingSystem.IsWindows() && ImpersonatedTokenMatches(user, elevated));
        return same;
    }

    // Runs while impersonating the client: WindowsIdentity.GetCurrent then opens the thread's (the client's) token. A
    // result that is not an impersonation token means impersonation did not happen, which never counts as a match.
    [SupportedOSPlatform("windows")]
    private static bool ImpersonatedTokenMatches(SecurityIdentifier user, bool elevated)
    {
        WindowsIdentity client;
        try
        {
            client = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
        }
        catch (System.Security.SecurityException)
        {
            // E.g. ERROR_CANT_OPEN_ANONYMOUS for an anonymous client: an unknown client is never the user.
            return false;
        }

        using (client)
        {
            return client.ImpersonationLevel != TokenImpersonationLevel.None
                && client.User == user
                && IsElevated(client.AccessToken) == elevated;
        }
    }

    /// <summary>Connects <paramref name="pipe"/> and checks that the server belongs to the current user only.</summary>
    /// <exception cref="TimeoutException">No server accepted the connection in time.</exception>
    /// <exception cref="UnauthorizedAccessException">The pipe belongs to someone else, or others may use it too.</exception>
    public static async Task ConnectAsync(NamedPipeClientStream pipe, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pipe);
        await pipe.ConnectAsync(timeout, cancellationToken).ConfigureAwait(false);
        VerifyServer(pipe);
    }

    /// <summary>Throws unless the connected pipe's owner is the current user and only that user is allowed in.</summary>
    /// <exception cref="UnauthorizedAccessException">The check failed.</exception>
    public static void VerifyServer(PipeStream pipe)
    {
        ArgumentNullException.ThrowIfNull(pipe);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(NotWindows);
        }

        if (!IsCurrentUserOnly(pipe.GetAccessControl(), CurrentUserSid()))
        {
            throw new UnauthorizedAccessException(
                "The Folio pipe is not owned by the current user alone (wrong owner or extra access entries); it was not used.");
        }
    }

    /// <summary>The security a Folio pipe is created with: owner <paramref name="user"/>, inherited entries off, and a
    /// single allow entry granting <paramref name="user"/> full control (needed to create further instances).</summary>
    public static PipeSecurity CreateSecurity(SecurityIdentifier user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(NotWindows);
        }

        var security = new PipeSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.SetOwner(user);
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        return security;
    }

    /// <summary>
    /// Whether <paramref name="security"/> describes a pipe of <paramref name="user"/> alone: the owner is
    /// <paramref name="user"/> and every allow entry is for <paramref name="user"/> (deny entries are harmless).
    /// Pure, so the rule is testable with descriptors a test process could not create.
    /// </summary>
    public static bool IsCurrentUserOnly(PipeSecurity security, SecurityIdentifier user)
    {
        ArgumentNullException.ThrowIfNull(security);
        ArgumentNullException.ThrowIfNull(user);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(NotWindows);
        }


        if (security.GetOwner(typeof(SecurityIdentifier)) is not SecurityIdentifier owner || owner != user)
        {
            return false;
        }

        foreach (PipeAccessRule rule in security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
        {
            if (rule.AccessControlType == AccessControlType.Allow && (SecurityIdentifier)rule.IdentityReference != user)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The token user's SID (TokenUser), never the default owner.</summary>
    public static SecurityIdentifier CurrentUserSid()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(NotWindows);
        }

        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        return identity.User ?? throw new InvalidOperationException("The current Windows user has no SID.");
    }

    private const int TokenElevationClass = 20; // TOKEN_INFORMATION_CLASS.TokenElevation

    // TOKEN_ELEVATION.TokenIsElevated, the same flag Environment.IsPrivilegedProcess reads for this process.
    private static bool IsElevated(SafeAccessTokenHandle token)
    {
        if (!GetTokenInformation(token, TokenElevationClass, out int isElevated, sizeof(int), out _))
        {
            throw new UnauthorizedAccessException(
                "The client's elevation could not be read.", new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));
        }

        return isElevated != 0;
    }

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTokenInformation(SafeAccessTokenHandle token, int informationClass, out int information, int length, out int returnLength);
}