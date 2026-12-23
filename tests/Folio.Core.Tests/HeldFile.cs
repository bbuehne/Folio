using Microsoft.Win32.SafeHandles;

namespace Folio.Core.Tests;

/// <summary>
/// A file that cannot be replaced or read until this is disposed. On Windows another handle holds it with the given sharing. Unix
/// replaces, deletes and reads a file whoever has it open, so there the permissions of the file or its folder refuse instead.
/// </summary>
internal sealed class HeldFile : IDisposable, IAsyncDisposable
{
    /// <summary>Why a test about waiting for another program's handle is skipped elsewhere.</summary>
    public const string OnlyOnWindows = "Only on Windows does a file that another program has open refuse to be replaced or deleted.";

    private readonly FileStream? _handle;
    private readonly SafeFileHandle? _unreadable; // follows the file when Folio moves it
    private readonly UnixFileMode _fileMode;
    private readonly string? _closedFolder;
    private readonly UnixFileMode _folderMode;

    private HeldFile(string file, FileShare share, bool replacing, bool reading)
    {
        if (OperatingSystem.IsWindows())
        {
            _handle = new FileStream(file, FileMode.Open, FileAccess.Read, share);
            return;
        }

        if (reading)
        {
            _unreadable = File.OpenHandle(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            _fileMode = File.GetUnixFileMode(_unreadable);
            File.SetUnixFileMode(_unreadable, UnixFileMode.None);
        }

        if (replacing)
        {
            _closedFolder = Path.GetDirectoryName(file)!;
            _folderMode = File.GetUnixFileMode(_closedFolder);
            File.SetUnixFileMode(_closedFolder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Can be read (on Windows when <paramref name="share"/> says so), but not replaced, renamed or deleted.</summary>
    public static HeldFile AgainstReplacing(string file, FileShare share = FileShare.None) => new(file, share, replacing: true, reading: false);

    /// <summary>Can be renamed and replaced, but not read.</summary>
    public static HeldFile AgainstReading(string file) => new(file, FileShare.Delete, replacing: false, reading: true);

    /// <summary>Can be neither read nor renamed, replaced or deleted.</summary>
    public static HeldFile Completely(string file) => new(file, FileShare.None, replacing: true, reading: true);

    public void Dispose()
    {
        _handle?.Dispose();
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        if (_closedFolder is not null)
        {
            File.SetUnixFileMode(_closedFolder, _folderMode);
        }

        if (_unreadable is { IsClosed: false })
        {
            File.SetUnixFileMode(_unreadable, _fileMode);
            _unreadable.Dispose();
        }
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}
