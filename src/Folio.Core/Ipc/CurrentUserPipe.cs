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
/// its DACL must be for that SID, and the process serving the pipe instance must run as that SID with the client's
/// elevation (folio-6rf); otherwise <see cref="UnauthorizedAccessException"/>. The server in turn identifies each client
/// (<see cref="IsClientSameUserAndElevation"/>). Both sides check elevation because the user-SID entry alone does not
/// separate elevation levels.</para>
/// <para>macOS: <c>CurrentUserPipe.Mac.cs</c>.</para>
/// </summary>
internal static partial class CurrentUserPipe
{
    private const string NotWindows = "Folio's instance pipes are defined for Windows and macOS only.";

    /// <summary>Creates a server instance of <paramref name="pipeName"/> (asynchronous, byte mode, in/out) that only
    /// the current user can open. <paramref name="firstInstance"/> adds <see cref="PipeOptions.FirstPipeInstance"/>.</summary>
    /// <remarks>An elevated process gives the pipe a High mandatory label with No-Write-Up at creation (folio-sp0, see
    /// <c>CurrentUserPipe.Integrity.cs</c>); a non-elevated one creates it without a label, as before.</remarks>
    /// <exception cref="IOException">or <see cref="UnauthorizedAccessException"/>: the name is taken.</exception>
    /// <exception cref="PipeIntegrityException">Elevated, but the process cannot create a High-labelled object.</exception>
    public static NamedPipeServerStream CreateServer(string pipeName, bool firstInstance, int maxNumberOfServerInstances = NamedPipeServerStream.MaxAllowedServerInstances)
    {
        if (IsMac)
        {
            return CreateMacServer(pipeName, firstInstance, maxNumberOfServerInstances);
        }

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(NotWindows);
        }

        if (ServerLabelFor(Environment.IsPrivilegedProcess) is int label)
        {
            return CreateLabelledServer(pipeName, firstInstance, maxNumberOfServerInstances, label);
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
        if (IsMac)
        {
            return IsPeerThisUser(pipe);
        }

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

    /// <summary>Connects <paramref name="pipe"/> and checks that the server belongs to the current user only and runs
    /// at this process's elevation (<see cref="VerifyServer"/>).</summary>
    /// <exception cref="TimeoutException">No server accepted the connection in time.</exception>
    /// <exception cref="UnauthorizedAccessException">The pipe belongs to someone else, others may use it too, or the
    /// serving process is not of this user and elevation (or could not be checked).</exception>
    public static async Task ConnectAsync(NamedPipeClientStream pipe, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pipe);
        await ConnectWithoutHoldingAThreadAsync(pipe, timeout, cancellationToken).ConfigureAwait(false);
        VerifyServer(pipe);
    }

    /// <summary>The pipe as a message to the user names it.</summary>
    internal static string DisplayName(string pipeName) => Path.IsPathRooted(pipeName) ? pipeName : @"\\.\pipe\" + pipeName;

    /// <summary>Longest a single blocking connect attempt holds the calling thread.</summary>
    internal static readonly TimeSpan ConnectSlice = TimeSpan.FromMilliseconds(50);

    /// <summary>Asynchronous pause between two blocking connect attempts, during which no thread is held.</summary>
    internal static readonly TimeSpan ConnectPause = TimeSpan.FromMilliseconds(10);

    /// <summary>
    /// Connects within <paramref name="timeout"/> in short blocking slices (<see cref="ConnectSlice"/>) with an
    /// asynchronous pause between them (folio-n1f). The pause is a timer, so the next slice is queued from a timer
    /// callback rather than chained on the previous slice's thread, and pending pool work gets its turn in between.
    /// <para><see cref="NamedPipeClientStream.ConnectAsync(TimeSpan, CancellationToken)"/> runs its whole wait loop
    /// (<c>CreateFile</c>/<c>WaitNamedPipe</c>/spin) on one thread-pool thread for the entire timeout, and queues that work
    /// item with <c>Task.Factory.StartNew</c> onto the calling pool thread's local queue. A retry loop around it (the
    /// election in <see cref="SingleInstance"/>) therefore runs every attempt on the same pool thread, which takes its own
    /// local work first and never gets to the global queue. With as many such loops as pool threads, and completions
    /// every second so the pool sees no starvation and adds no thread, every global work item waited: in a process that
    /// also served the pipe, the server's accept continuation, so nobody could connect until a loop gave up.</para>
    /// </summary>
    private static async Task ConnectWithoutHoldingAThreadAsync(NamedPipeClientStream pipe, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero);
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            TimeSpan remaining = timeout - System.Diagnostics.Stopwatch.GetElapsedTime(start);

            // Never 0: NamedPipeClientStream passes the value to WaitNamedPipe, where 0 means the server's default wait.
            // On macOS 0 is one attempt, which is all it takes: a socket answers at once. For any longer .NET would spin on the
            // thread the whole time.
            int slice = IsMac ? 0 : (int)Math.Clamp(remaining.TotalMilliseconds, 1, ConnectSlice.TotalMilliseconds);
            try
            {
                // Off the caller's thread, as NamedPipeClientStream.ConnectAsync was, but only for one short slice.
                await Task.Run(() => pipe.Connect(slice), CancellationToken.None).ConfigureAwait(false);
                return;
            }
            catch (TimeoutException) when (System.Diagnostics.Stopwatch.GetElapsedTime(start) < timeout)
            {
                // No server instance free yet: give the thread back, then look again.
            }
            catch (System.Net.Sockets.SocketException ex) when (IsMac)
            {
                throw MacConnectFailure(ex);
            }

            await Task.Delay(ConnectPause, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Throws unless the connected pipe's owner is the current user, only that user is allowed in, and the process that
    /// serves this pipe instance runs as the current user with this process's elevation (folio-6rf). Call it before
    /// sending anything.
    /// <para>The owner/DACL check alone cannot separate elevation levels: a non-elevated process of the same user can
    /// create the elevated identity's pipe (or another instance of an elevated Folio's pipe, which the user-SID entry
    /// allows) with the user as owner, and would then receive an elevated launch's <c>hello</c> and <c>open</c>
    /// paths.</para>
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">A check failed or could not be made.</exception>
    public static void VerifyServer(PipeStream pipe)
    {
        ArgumentNullException.ThrowIfNull(pipe);
        if (IsMac)
        {
            VerifyMacServer(pipe);
            return;
        }

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(NotWindows);
        }

        if (!IsCurrentUserOnly(pipe.GetAccessControl(), CurrentUserSid()))
        {
            throw new UnauthorizedAccessException(
                "The Folio pipe is not owned by the current user alone (wrong owner or extra access entries); it was not used.");
        }

        // folio-sp0: an elevated client requires the High label a non-elevated process cannot create. Bound to the pipe
        // object, so it closes the process-id window the check below leaves; that check stays as a second layer.
        VerifyServerLabel(pipe, ReadServerLabel, Environment.IsPrivilegedProcess);

        VerifyServerProcess(pipe, ReadServerProcess, CurrentUserSid(), Environment.IsPrivilegedProcess);
    }

    /// <summary>The user and elevation of the process serving a connected pipe instance.</summary>
    internal readonly record struct ServerProcess(int ProcessId, SecurityIdentifier User, bool Elevated);

    /// <summary>
    /// The server-process half of <see cref="VerifyServer"/>, with the reader injectable so the fail-closed path is
    /// testable. Any failure to read (the reader throws anything) and any mismatch become
    /// <see cref="UnauthorizedAccessException"/>, which <see cref="SingleInstance"/> maps to exit 3.
    /// </summary>
    internal static void VerifyServerProcess(
        PipeStream pipe, Func<PipeStream, ServerProcess> read, SecurityIdentifier ourUser, bool ourElevated)
    {
        ArgumentNullException.ThrowIfNull(pipe);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(ourUser);

        ServerProcess server;
        try
        {
            server = read(pipe);
        }
        catch (Exception ex) when (ex is not UnauthorizedAccessException)
        {
            // Fail closed: a server that cannot be identified (exited, access denied, anything else) is never used.
            throw new UnauthorizedAccessException(
                "The process serving the Folio pipe could not be identified; the pipe was not used.", ex);
        }

        if (!IsServerSameUserAndElevation(server.User, server.Elevated, ourUser, ourElevated))
        {
            throw new UnauthorizedAccessException(
                $"The Folio pipe is served by process {server.ProcessId}, which does not run as the current user at this " +
                "process's elevation; the pipe was not used.");
        }
    }

    /// <summary>The client's rule for the serving process (pure): same user SID and the same elevation as ours.</summary>
    public static bool IsServerSameUserAndElevation(
        SecurityIdentifier serverUser, bool serverElevated, SecurityIdentifier ourUser, bool ourElevated)
    {
        ArgumentNullException.ThrowIfNull(serverUser);
        ArgumentNullException.ThrowIfNull(ourUser);
        return serverUser == ourUser && serverElevated == ourElevated;
    }

    /// <summary>
    /// Reads the user and elevation of the process that created the server end of <paramref name="pipe"/>'s instance
    /// (<c>GetNamedPipeServerProcessId</c>), with the least access: <c>PROCESS_QUERY_LIMITED_INFORMATION</c> on the
    /// process and <c>TOKEN_QUERY</c> on its token. Both reads go through one process handle, so they describe one
    /// process: its id cannot be reused while the handle is open. What remains is the moment between reading the id and
    /// opening the process (see ADR 0041, amendment for folio-6rf).
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">Anything could not be read (inner: the Win32 error).</exception>
    [SupportedOSPlatform("windows")]
    internal static ServerProcess ReadServerProcess(PipeStream pipe)
    {
        ArgumentNullException.ThrowIfNull(pipe);
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out uint processId))
        {
            throw Unreadable("process id");
        }

        using SafeProcessHandle process = OpenProcess(ProcessQueryLimitedInformation, inheritHandle: false, processId);
        if (process.IsInvalid)
        {
            throw Unreadable($"process {processId}");
        }

        if (!OpenProcessToken(process, TokenQuery, out SafeAccessTokenHandle token))
        {
            UnauthorizedAccessException failure = Unreadable($"token of process {processId}"); // before Dispose touches the last error
            token.Dispose();
            throw failure;
        }

        using (token)
        {
            return new ServerProcess((int)processId, TokenUser(token), IsElevated(token));
        }
    }

    private static UnauthorizedAccessException Unreadable(string what) =>
        new($"The Folio pipe server's {what} could not be read; the pipe was not used.",
            new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));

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

    private const int TokenUserClass = 1; // TOKEN_INFORMATION_CLASS.TokenUser
    private const int TokenElevationClass = 20; // TOKEN_INFORMATION_CLASS.TokenElevation
    private const uint ProcessQueryLimitedInformation = 0x1000; // PROCESS_QUERY_LIMITED_INFORMATION
    private const uint TokenQuery = 0x0008; // TOKEN_QUERY
    private const int ErrorInsufficientBuffer = 122;

    // TOKEN_ELEVATION.TokenIsElevated, the same flag Environment.IsPrivilegedProcess reads for this process.
    private static bool IsElevated(SafeAccessTokenHandle token)
    {
        if (!GetTokenInformation(token, TokenElevationClass, out int isElevated, sizeof(int), out _))
        {
            throw new UnauthorizedAccessException(
                "The token's elevation could not be read.", new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));
        }

        return isElevated != 0;
    }

    // TOKEN_USER.User.Sid. The first call asks for the size; the SID it points to lives inside the same buffer.
    [SupportedOSPlatform("windows")]
    private static SecurityIdentifier TokenUser(SafeAccessTokenHandle token)
    {
        if (GetTokenInformation(token, TokenUserClass, IntPtr.Zero, 0, out int length)
            || Marshal.GetLastPInvokeError() != ErrorInsufficientBuffer
            || length <= 0)
        {
            throw new UnauthorizedAccessException(
                "The token's user could not be read.", new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));
        }

        IntPtr buffer = Marshal.AllocHGlobal(length);
        try
        {
            if (!GetTokenInformation(token, TokenUserClass, buffer, length, out _))
            {
                throw new UnauthorizedAccessException(
                    "The token's user could not be read.", new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));
            }

            return new SecurityIdentifier(Marshal.ReadIntPtr(buffer));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTokenInformation(SafeAccessTokenHandle token, int informationClass, out int information, int length, out int returnLength);

    [LibraryImport("advapi32.dll", EntryPoint = "GetTokenInformation", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTokenInformation(SafeAccessTokenHandle token, int informationClass, IntPtr information, int length, out int returnLength);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial SafeProcessHandle OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(SafeProcessHandle process, uint desiredAccess, out SafeAccessTokenHandle token);
}