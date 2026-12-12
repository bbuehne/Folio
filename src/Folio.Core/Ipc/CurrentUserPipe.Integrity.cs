using System.ComponentModel;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Folio.Core.Ipc;

/// <summary>
/// Mandatory integrity label of Folio's pipes (folio-sp0, ADR 0041 amendment).
/// <para>An elevated Folio creates its pipe with a High mandatory label and the No-Write-Up policy in the security
/// descriptor it passes to <c>CreateNamedPipeW</c>, so the pipe never exists without it. An elevated client requires
/// that label (High or above, No-Write-Up) before sending anything. A non-elevated (Medium) process cannot give an
/// object a label above its own level, and No-Write-Up stops it adding an instance to the elevated pipe, so the check
/// is bound to the kernel object rather than to a process id (which left the TOCTOU window described in the folio-6rf
/// amendment). A non-elevated Folio creates and checks its pipe exactly as before (no label).</para>
/// <para>The label is not set through <see cref="PipeSecurity"/>: it drops label entries, and the empty SACL it leaves
/// would need SeSecurityPrivilege (folio-72m.33 amendment).</para>
/// </summary>
internal static partial class CurrentUserPipe
{
    /// <summary>Integrity level RIDs: the last sub-authority of the S-1-16-x integrity SIDs.</summary>
    internal static class IntegrityLevels
    {
        public const int Low = 0x1000;
        public const int Medium = 0x2000;
        public const int High = 0x3000;
        public const int System = 0x4000;
    }

    /// <summary>SYSTEM_MANDATORY_LABEL_NO_WRITE_UP.</summary>
    internal const int NoWriteUp = 0x1;

    /// <summary>The mandatory label that applies to an object: the integrity level RID and the policy mask
    /// (<see cref="NoWriteUp"/>, NO_READ_UP 0x2, NO_EXECUTE_UP 0x4).</summary>
    internal readonly record struct MandatoryLabel(int IntegrityLevel, int Policy);

    private const byte SystemMandatoryLabelAceType = 0x11; // SYSTEM_MANDATORY_LABEL_ACE_TYPE
    private const int LabelSecurityInformation = 0x10; // LABEL_SECURITY_INFORMATION
    private const int SeKernelObject = 6; // SE_OBJECT_TYPE.SE_KERNEL_OBJECT
    private const int TokenIntegrityLevelClass = 25; // TOKEN_INFORMATION_CLASS.TokenIntegrityLevel
    private const uint SddlRevision1 = 1;

    // CreateNamedPipeW open mode and pipe mode, as NamedPipeServerStream computes them (release/10.0) for
    // PipeDirection.InOut, PipeTransmissionMode.Byte, PipeOptions.Asynchronous (+ FirstPipeInstance).
    private const uint PipeAccessDuplex = 0x3;
    private const uint FileFlagOverlapped = 0x40000000;
    private const uint FileFlagFirstPipeInstance = 0x00080000;
    private const uint PipeTypeByteReadModeByte = 0x0;
    private const int PipeUnlimitedInstances = 255;

    private const int ErrorAccessDenied = 5;
    private const int ErrorPrivilegeNotHeld = 1314;
    private const int ErrorInvalidLabel = 1299; // ERROR_INVALID_LABEL

    /// <summary>The label a server of this elevation gives its pipe: High for an elevated process, none otherwise.</summary>
    internal static int? ServerLabelFor(bool elevated) => elevated ? IntegrityLevels.High : null;

    /// <summary>
    /// The client's label rule (pure). A non-elevated client does not look at the label (behaviour unchanged). An
    /// elevated client accepts only a label of High or above with No-Write-Up: an unlabelled object counts as Medium,
    /// and only a process at High or above (or holding SeRelabelPrivilege) can create a High label.
    /// </summary>
    internal static bool IsServerLabelAcceptable(MandatoryLabel? label, bool ourElevated)
    {
        if (!ourElevated)
        {
            return true;
        }

        return label is { } l && l.IntegrityLevel >= IntegrityLevels.High && (l.Policy & NoWriteUp) != 0;
    }

    /// <summary>
    /// Reads the mandatory label from a self-relative security descriptor (pure, so it is testable with descriptors
    /// built in memory). Returns null when the SACL holds no label entry that applies to the object. Like the kernel,
    /// it uses the first label entry and skips inherit-only ones.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">The descriptor or its label entry is malformed.</exception>
    internal static MandatoryLabel? ParseMandatoryLabel(byte[] selfRelativeDescriptor)
    {
        ArgumentNullException.ThrowIfNull(selfRelativeDescriptor);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(NotWindows);
        }

        RawSecurityDescriptor descriptor;
        try
        {
            descriptor = new RawSecurityDescriptor(selfRelativeDescriptor, 0);
        }
        catch (ArgumentException ex)
        {
            throw new PipeIntegrityException("The Folio pipe's security descriptor could not be parsed; the pipe was not used.", ex);
        }

        if (descriptor.SystemAcl is not { } sacl)
        {
            return null;
        }

        foreach (GenericAce ace in sacl)
        {
            if ((byte)ace.AceType != SystemMandatoryLabelAceType || (ace.AceFlags & AceFlags.InheritOnly) != 0)
            {
                continue;
            }

            return ParseLabelAce(ace);
        }

        return null;
    }

    // SYSTEM_MANDATORY_LABEL_ACE after the ACE_HEADER: ACCESS_MASK Mask (the policy), then the integrity SID S-1-16-<rid>.
    [SupportedOSPlatform("windows")]
    private static MandatoryLabel ParseLabelAce(GenericAce ace)
    {
        byte[] body;
        if (ace is CustomAce custom && custom.GetOpaque() is { } opaque)
        {
            body = opaque;
        }
        else
        {
            byte[] whole = new byte[ace.BinaryLength];
            ace.GetBinaryForm(whole, 0);
            body = whole[4..]; // skip the 4-byte ACE_HEADER
        }

        try
        {
            int policy = BitConverter.ToInt32(body, 0);
            var sid = new SecurityIdentifier(body, 4);
            string[] parts = sid.Value.Split('-');
            if (parts.Length != 4 || parts[0] != "S" || parts[1] != "1" || parts[2] != "16")
            {
                throw new PipeIntegrityException($"The Folio pipe's label names {sid.Value}, which is not an integrity level; the pipe was not used.");
            }

            return new MandatoryLabel(int.Parse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture), policy);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
        {
            throw new PipeIntegrityException("The Folio pipe's label entry is malformed; the pipe was not used.", ex);
        }
    }

    /// <summary>
    /// The label half of <see cref="VerifyServer"/>, with the reader injectable. A reader failure and a refused label
    /// both become <see cref="PipeIntegrityException"/> (an <see cref="UnauthorizedAccessException"/>, which
    /// <see cref="SingleInstance"/> maps to exit 3).
    /// </summary>
    internal static void VerifyServerLabel(PipeStream pipe, Func<PipeStream, MandatoryLabel?> read, bool ourElevated)
    {
        ArgumentNullException.ThrowIfNull(pipe);
        ArgumentNullException.ThrowIfNull(read);
        if (!ourElevated)
        {
            return;
        }

        MandatoryLabel? label;
        try
        {
            label = read(pipe);
        }
        catch (PipeIntegrityException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new PipeIntegrityException("The Folio pipe's integrity label could not be read; the pipe was not used.", ex);
        }

        if (!IsServerLabelAcceptable(label, ourElevated))
        {
            string found = label is { } l
                ? string.Create(CultureInfo.InvariantCulture, $"integrity level 0x{l.IntegrityLevel:X4} with policy 0x{l.Policy:X}")
                : "no integrity label (Medium)";
            throw new PipeIntegrityException(
                $"The Folio pipe has {found}, but an elevated Folio requires a High label with No-Write-Up; it may have " +
                "been created by a non-elevated program. The pipe was not used.");
        }
    }

    /// <summary>Reads the mandatory label of the pipe <paramref name="pipe"/> is connected to
    /// (<c>GetSecurityInfo</c> with <c>LABEL_SECURITY_INFORMATION</c>, which needs only READ_CONTROL).</summary>
    /// <exception cref="PipeIntegrityException">The label could not be read (inner: the Win32 error).</exception>
    [SupportedOSPlatform("windows")]
    internal static MandatoryLabel? ReadServerLabel(PipeStream pipe)
    {
        ArgumentNullException.ThrowIfNull(pipe);
        int error = GetSecurityInfo(
            pipe.SafePipeHandle, SeKernelObject, LabelSecurityInformation,
            IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out IntPtr descriptor);
        if (error != 0)
        {
            throw new PipeIntegrityException(
                "The Folio pipe's integrity label could not be read; the pipe was not used.", new Win32Exception(error));
        }

        try
        {
            byte[] bytes = new byte[GetSecurityDescriptorLength(descriptor)];
            Marshal.Copy(descriptor, bytes, 0, bytes.Length);
            return ParseMandatoryLabel(bytes);
        }
        finally
        {
            LocalFree(descriptor);
        }
    }

    /// <summary>The integrity level RID of this process's token.</summary>
    [SupportedOSPlatform("windows")]
    internal static int CurrentIntegrityLevel()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
        SafeAccessTokenHandle token = identity.AccessToken;
        if (GetTokenInformation(token, TokenIntegrityLevelClass, IntPtr.Zero, 0, out int length)
            || Marshal.GetLastPInvokeError() != ErrorInsufficientBuffer
            || length <= 0)
        {
            throw new PipeIntegrityException(
                "This process's integrity level could not be read.", new Win32Exception(Marshal.GetLastPInvokeError()));
        }

        IntPtr buffer = Marshal.AllocHGlobal(length);
        try
        {
            if (!GetTokenInformation(token, TokenIntegrityLevelClass, buffer, length, out _))
            {
                throw new PipeIntegrityException(
                    "This process's integrity level could not be read.", new Win32Exception(Marshal.GetLastPInvokeError()));
            }

            // TOKEN_MANDATORY_LABEL.Label.Sid; the SID lives inside the same buffer.
            var sid = new SecurityIdentifier(Marshal.ReadIntPtr(buffer));
            string[] parts = sid.Value.Split('-');
            return int.Parse(parts[^1], NumberStyles.None, CultureInfo.InvariantCulture);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>The SDDL Folio's labelled pipe is created with: the owner and DACL of <see cref="CreateSecurity"/> plus
    /// <c>S:(ML;;NW;;;&lt;level&gt;)</c>.</summary>
    internal static string LabelledSddl(SecurityIdentifier user, int integrityLevel)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(NotWindows);
        }

        string ownerAndDacl = CreateSecurity(user).GetSecurityDescriptorSddlForm(AccessControlSections.Owner | AccessControlSections.Access);
        string level = string.Create(CultureInfo.InvariantCulture, $"S-1-16-{integrityLevel}");
        return $"{ownerAndDacl}S:(ML;;NW;;;{level})";
    }

    /// <summary>
    /// Creates a server instance whose security descriptor carries the mandatory label <paramref name="integrityLevel"/>
    /// (No-Write-Up) from the start, with Folio's owner and DACL. Same pipe modes as <see cref="CreateServer(string, bool, int)"/>.
    /// </summary>
    /// <exception cref="PipeIntegrityException">This process cannot create an object at that level.</exception>
    /// <exception cref="IOException">or <see cref="UnauthorizedAccessException"/>: the name is taken.</exception>
    [SupportedOSPlatform("windows")]
    internal static NamedPipeServerStream CreateLabelledServer(string pipeName, bool firstInstance, int maxNumberOfServerInstances, int integrityLevel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);

        // Checked first so this failure is never confused with "the name is taken" (access denied) below.
        int ours = CurrentIntegrityLevel();
        if (ours < integrityLevel)
        {
            throw new PipeIntegrityException(string.Create(
                CultureInfo.InvariantCulture,
                $"Folio's pipe needs integrity label 0x{integrityLevel:X4}, but this process runs at 0x{ours:X4} and cannot create it."));
        }

        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(
                LabelledSddl(CurrentUserSid(), integrityLevel), SddlRevision1, out IntPtr descriptor, out _))
        {
            throw new PipeIntegrityException(
                "Folio's labelled pipe security could not be built.", new Win32Exception(Marshal.GetLastPInvokeError()));
        }

        try
        {
            var attributes = new SecurityAttributes
            {
                Length = Marshal.SizeOf<SecurityAttributes>(),
                SecurityDescriptor = descriptor,
                InheritHandle = 0,
            };

            uint openMode = PipeAccessDuplex | FileFlagOverlapped
                | (firstInstance || maxNumberOfServerInstances == 1 ? FileFlagFirstPipeInstance : 0);
            int instances = maxNumberOfServerInstances == NamedPipeServerStream.MaxAllowedServerInstances
                ? PipeUnlimitedInstances
                : maxNumberOfServerInstances;

            SafePipeHandle handle = CreateNamedPipeW(
                @"\\.\pipe\" + pipeName, openMode, PipeTypeByteReadModeByte, (uint)instances, 0, 0, 0, ref attributes);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastPInvokeError();
                handle.Dispose();
                throw error switch
                {
                    ErrorAccessDenied => new UnauthorizedAccessException(
                        $@"Access to the pipe \\.\pipe\{pipeName} is denied (it may exist already).", new Win32Exception(error)),
                    ErrorInvalidLabel or ErrorPrivilegeNotHeld => new PipeIntegrityException(
                        "Folio's pipe could not be created with its integrity label.", new Win32Exception(error)),
                    _ => new IOException(new Win32Exception(error).Message, unchecked((int)0x80070000) | error),
                };
            }

            return new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: false, handle);
        }
        finally
        {
            LocalFree(descriptor);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public IntPtr SecurityDescriptor;
        public int InheritHandle;
    }

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafePipeHandle CreateNamedPipeW(
        string name, uint openMode, uint pipeMode, uint maxInstances, uint outBufferSize, uint inBufferSize, uint defaultTimeout,
        ref SecurityAttributes securityAttributes);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertStringSecurityDescriptorToSecurityDescriptorW(
        string sddl, uint revision, out IntPtr securityDescriptor, out uint securityDescriptorSize);

    // Returns a Win32 error code (no SetLastError).
    [LibraryImport("advapi32.dll")]
    private static partial int GetSecurityInfo(
        SafePipeHandle handle, int objectType, int securityInfo,
        IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl, out IntPtr securityDescriptor);

    [LibraryImport("advapi32.dll")]
    private static partial int GetSecurityDescriptorLength(IntPtr securityDescriptor);

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr LocalFree(IntPtr memory);
}
