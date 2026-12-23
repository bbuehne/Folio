using System.IO.Pipes;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Folio.Core.Ipc;

/// <summary>
/// The macOS half of <see cref="CurrentUserPipe"/> (ADR 0041, macOS amendment). .NET's named pipes are Unix domain sockets there,
/// and a pipe name that is a full path is used as the socket's path.
/// <para>The socket lies in a folder only the user can enter, and both sides ask the kernel for the other side's user
/// (<c>getpeereid</c>). A process started with <c>sudo</c> runs as another user, so this covers what the elevation checks do on
/// Windows. <see cref="PipeOptions.CurrentUserOnly"/> is not used: its server check throws out of the wait for a connection.</para>
/// </summary>
internal static partial class CurrentUserPipe
{
    private const UnixFileMode OnlyTheUser = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>True on macOS, in a Mac Catalyst app as well (where <see cref="OperatingSystem.IsMacOS"/> is false).</summary>
    [SupportedOSPlatformGuard("macos")]
    [SupportedOSPlatformGuard("maccatalyst")]
    internal static bool IsMac => OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst();

    /// <summary>
    /// The folder for the sockets, in the user's own cache folder as the system names it. Not from <c>TMPDIR</c>, which can differ
    /// between a terminal and the Dock: the two launches would not find each other. Not the temporary folder either, which macOS
    /// cleans while programs run. Short enough for a socket's path (103 bytes), which the data folder need not be.
    /// </summary>
    internal static string MacSocketFolder()
    {
        byte[] buffer = new byte[1024];
        nuint length = ConfStr(DarwinUserCacheDir, buffer, (nuint)buffer.Length); // with the closing zero
        if (length < 2 || length > (nuint)buffer.Length)
        {
            throw new InvalidOperationException("macOS did not name the user's cache folder.");
        }

        return Path.Combine(System.Text.Encoding.UTF8.GetString(buffer, 0, (int)length - 1), "Folio");
    }

    /// <summary>The effective user id of this process.</summary>
    internal static uint MacUserId() => GetEffectiveUserId();

    [SupportedOSPlatform("macos")]
    [SupportedOSPlatform("maccatalyst")]
    private static NamedPipeServerStream CreateMacServer(string socketPath, bool firstInstance, int maxNumberOfServerInstances)
    {
        string folder = Path.GetDirectoryName(socketPath)!;
        Directory.CreateDirectory(folder, OnlyTheUser);
        File.SetUnixFileMode(folder, OnlyTheUser); // it may have existed; fails when it is someone else's

        PipeOptions options = PipeOptions.Asynchronous;
        if (firstInstance)
        {
            RemoveLeftoverSocket(socketPath);
            options |= PipeOptions.FirstPipeInstance;
        }

        return new NamedPipeServerStream(socketPath, PipeDirection.InOut, maxNumberOfServerInstances, PipeTransmissionMode.Byte, options);
    }

    /// <summary>
    /// Unlike a Windows pipe, a socket's file outlives a crashed process, and then no first instance could be created again. A
    /// socket nobody listens on refuses a connection at once; only such a file is removed.
    /// </summary>
    /// <exception cref="IOException">A server listens on it: the name is taken.</exception>
    private static void RemoveLeftoverSocket(string socketPath)
    {
        if (!File.Exists(socketPath))
        {
            return;
        }

        using var probe = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            probe.Connect(new UnixDomainSocketEndPoint(socketPath));
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionRefused)
        {
            File.Delete(socketPath);
            return;
        }
        catch (SocketException)
        {
            return; // gone meanwhile, or not a socket: then creating the server fails
        }

        throw new IOException("Folio's instance socket is already served by a running process.");
    }

    /// <summary>What a failed connection means to a launch: refused for good, or worth another try.</summary>
    private static Exception MacConnectFailure(SocketException ex) =>
        ex.SocketErrorCode is SocketError.AccessDenied or SocketError.NotSocket
            ? new UnauthorizedAccessException("The Folio socket cannot be used by this user, or is not a socket; it was not used.", ex)
            : new IOException("Connecting to the Folio socket failed.", ex);

    private static void VerifyMacServer(PipeStream pipe)
    {
        if (!IsPeerThisUser(pipe))
        {
            throw new UnauthorizedAccessException("The Folio socket is not served by the current user; it was not used.");
        }
    }

    /// <summary>Whether the other end runs as this process's effective user. An unreadable user never counts as a match.</summary>
    private static bool IsPeerThisUser(PipeStream pipe) =>
        GetPeerUserId(pipe.SafePipeHandle, out uint user, out _) == 0 && user == GetEffectiveUserId();

    private const int DarwinUserCacheDir = 65538; // _CS_DARWIN_USER_CACHE_DIR, unistd.h

    // man 3 confstr
    [LibraryImport("libc", EntryPoint = "confstr", SetLastError = true)]
    private static partial nuint ConfStr(int name, [Out] byte[] buffer, nuint length);

    // man 2 geteuid
    [LibraryImport("libc", EntryPoint = "geteuid")]
    private static partial uint GetEffectiveUserId();

    // man 3 getpeereid
    [LibraryImport("libc", EntryPoint = "getpeereid", SetLastError = true)]
    private static partial int GetPeerUserId(SafePipeHandle socket, out uint userId, out uint groupId);
}
