using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Folio.Core.Paths;

namespace Folio.Core.Ipc;

/// <summary>
/// Who counts as "the same Folio instance" (ADR 0027, refined by ADR 0042): same user SID, same
/// resolved data directory, same elevation and same Windows logon session. The <see cref="Id"/> is a
/// hash of those inputs; the mutex and pipe names derive from it, so instances with different data
/// directories (tests, Folio.Snap) never see each other. On macOS the user is the user id, there is no session, and the names are paths
/// (ADR 0042, macOS amendment).
/// </summary>
public sealed class InstanceIdentity
{
    private const string HashDomain = "folio-instance-identity-v1";

    private InstanceIdentity(string id)
    {
        Id = id;
        MutexName = "Folio." + id;
        PipeName = "Folio." + id;
    }

    private InstanceIdentity(string id, string lockFolder, string socketFolder)
    {
        Id = id;
        MutexName = Path.Combine(lockFolder, "Folio." + id + ".lock");
        PipeName = Path.Combine(socketFolder, "Folio." + id);
    }

    /// <summary>32 lowercase hex characters (128 bits of SHA-256).</summary>
    public string Id { get; }

    /// <summary>Name for the primary's named mutex. It carries no <c>Local\</c> prefix because the
    /// mutex is created with <see cref="System.Threading.NamedWaitHandleOptions"/> set to current user and
    /// current session, which gives the same session scope (ADR 0042). On macOS the full path of a lock file.</summary>
    public string MutexName { get; }

    /// <summary>Name of the primary's named pipe (without the <c>\\.\pipe\</c> prefix). On macOS the full path of a
    /// socket.</summary>
    public string PipeName { get; }

    /// <summary>Computes the identity from explicit inputs (pure; used by tests).</summary>
    /// <param name="userSid">The user's SID string, e.g. <c>S-1-5-21-...</c>.</param>
    /// <param name="paths">Resolved data locations; <see cref="AppPaths.OverrideRoot"/> if set, otherwise
    /// both default roots, identify the data directory.</param>
    /// <param name="elevated">Whether the process token is elevated.</param>
    /// <param name="sessionId">The Windows session id of the process.</param>
    public static InstanceIdentity Create(string userSid, AppPaths paths, bool elevated, int sessionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userSid);
        ArgumentNullException.ThrowIfNull(paths);

        string dataKey = paths.OverrideRoot is { } root
            ? "override:" + NormalizePath(root)
            : "default:" + NormalizePath(paths.RoamingRoot) + "|" + NormalizePath(paths.LocalRoot);

        string material = string.Join(
            '\n',
            HashDomain,
            userSid.Trim().ToUpperInvariant(),
            dataKey,
            elevated ? "elevated" : "standard",
            sessionId.ToString(CultureInfo.InvariantCulture));

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(material));
        return new InstanceIdentity(Convert.ToHexStringLower(hash, 0, 16));
    }

    /// <summary>Computes the identity of the current process for the given data locations.</summary>
    /// <exception cref="PlatformNotSupportedException">Not running on Windows or macOS.</exception>
    /// <exception cref="InvalidOperationException">The user SID is unavailable.</exception>
    public static InstanceIdentity ForCurrentProcess(AppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (CurrentUserPipe.IsMac)
        {
            // No session: macOS has one desktop per user, and .NET's SessionId differs in every terminal window there.
            InstanceIdentity mac = Create("uid:" + CurrentUserPipe.MacUserId().ToString(CultureInfo.InvariantCulture), paths, Environment.IsPrivilegedProcess, sessionId: 0);
            return new InstanceIdentity(mac.Id, paths.StateDirectory, CurrentUserPipe.MacSocketFolder());
        }

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Folio's single-instance identity is defined for Windows and macOS only.");
        }

        string sid;
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
        {
            sid = identity.User?.Value
                ?? throw new InvalidOperationException("The current Windows user has no SID.");
        }

        int sessionId;
        using (Process current = Process.GetCurrentProcess())
        {
            sessionId = current.SessionId;
        }

        return Create(sid, paths, Environment.IsPrivilegedProcess, sessionId);
    }

    public override string ToString() => Id;

    // Windows paths are case-insensitive and may differ by a trailing separator or by '/' vs '\'.
    // Invariant upper-casing matches NTFS's case folding for practical paths; exotic case pairs
    // that NTFS folds differently would only produce two separate instances, never a collision.
    private static string NormalizePath(string path) =>
        PathIdentity.CaseKey(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)));
}
