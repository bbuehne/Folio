using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Folio.Snap;

/// <summary>
/// A temporary drive letter for one Snap run (folio-a3w, ADR 0817), like <c>subst X: folder</c>: every data directory and input
/// folder Folio is given lives under <c>S:\</c> instead of <c>C:\Users\&lt;name&gt;\AppData\Local\Temp\...</c>, so no screenshot
/// shows the Windows user name. The mapping is per user session (DefineDosDevice), touches no registry and survives nothing:
/// <see cref="Dispose"/> removes it, and only if it still points at the folder this run mapped it to. A letter already in use is
/// never touched. If no mapping can be created, <see cref="Create"/> throws; there is no fallback to the user path.
/// </summary>
internal sealed partial class SnapDrive : IDisposable
{
    /// <summary>Letters tried in order: S first, then downwards, then Z upwards to T (so A to F, floppies and the usual system drives, are never chosen).</summary>
    internal const string PreferredLetters = "SRQPONMLKJIHGZYXWVUT";

    private const uint RemoveDefinition = 0x1;
    private const uint RawTargetPath = 0x2;
    private const uint ExactMatchOnRemove = 0x4;

    private readonly string _device;
    private readonly string _rawTarget;
    private bool _disposed;

    private SnapDrive(char letter, string target)
    {
        Letter = letter;
        Target = target;
        _device = letter + ":";
        _rawTarget = @"\??\" + target;
        Root = _device + @"\";
    }

    /// <summary>The mapped letter.</summary>
    public char Letter { get; }

    /// <summary>The real folder behind the letter.</summary>
    public string Target { get; }

    /// <summary>The drive root, <c>S:\</c>: what Folio is given.</summary>
    public string Root { get; }

    /// <summary>The first letter of <see cref="PreferredLetters"/> for which <paramref name="inUse"/> is false.</summary>
    /// <exception cref="SnapException">Every candidate letter is in use.</exception>
    public static char ChooseLetter(Func<char, bool> inUse)
    {
        foreach (char letter in PreferredLetters)
        {
            if (!inUse(letter))
            {
                return letter;
            }
        }

        throw new SnapException($"No free drive letter among {string.Join(", ", PreferredLetters.Select(c => c + ":"))} for the Snap run's temporary drive.");
    }

    /// <summary>True when <paramref name="letter"/> has a DOS device definition (a drive, a subst, a network mapping, even a disconnected one) or an existing root.</summary>
    public static bool IsLetterInUse(char letter)
    {
        var buffer = new char[1024];
        return QueryDosDevice(letter + ":", buffer, buffer.Length) != 0
            || Directory.Exists(letter + @":\")
            || DriveInfo.GetDrives().Any(d => char.ToUpperInvariant(d.Name[0]) == letter);
    }

    /// <summary>Maps a free letter to <paramref name="target"/> (an existing folder).</summary>
    /// <exception cref="SnapException">No free letter, or Windows refused the mapping, or the mapping does not resolve as expected.</exception>
    public static SnapDrive Create(string target)
    {
        string full = Path.GetFullPath(target).TrimEnd('\\');
        if (!Directory.Exists(full))
        {
            throw new SnapException($"The folder behind the temporary drive does not exist: '{full}'.");
        }

        char letter = ChooseLetter(IsLetterInUse);
        var drive = new SnapDrive(letter, full);
        if (!DefineDosDevice(0, drive._device, drive.Target))
        {
            throw new SnapException(
                $"Could not map the temporary drive {drive._device} to '{full}': {new Win32Exception(Marshal.GetLastWin32Error()).Message}. " +
                "Snap does not fall back to the user's temp path, because the screenshots would show the Windows user name.");
        }

        if (drive.MappedTarget() != drive._rawTarget || !Directory.Exists(drive.Root))
        {
            drive.Dispose();
            throw new SnapException($"The temporary drive {drive._device} did not resolve to '{full}' after it was mapped.");
        }

        return drive;
    }

    /// <summary>Removes the mapping, if it still points at this run's folder. Safe to call more than once and from any thread.</summary>
    public void Dispose()
    {
        lock (_device)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        if (MappedTarget() == _rawTarget)
        {
            DefineDosDevice(RemoveDefinition | RawTargetPath | ExactMatchOnRemove, _device, _rawTarget);
        }
    }

    /// <summary>The real path for a path under <see cref="Root"/> (for messages after the mapping is gone); other paths are returned unchanged.</summary>
    public string ToReal(string path) =>
        path.StartsWith(Root, StringComparison.OrdinalIgnoreCase) ? Path.Combine(Target, path[Root.Length..]) : path;

    private string? MappedTarget()
    {
        var buffer = new char[1024];
        return QueryDosDevice(_device, buffer, buffer.Length) == 0 ? null : new string(buffer).Split('\0')[0];
    }

    [LibraryImport("kernel32.dll", EntryPoint = "DefineDosDeviceW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DefineDosDevice(uint flags, string deviceName, string targetPath);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryDosDeviceW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint QueryDosDevice(string deviceName, [Out] char[] targetPath, int max);
}
