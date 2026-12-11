using System.Reflection;
using System.Security.Cryptography;

namespace Folio.Setup;

/// <summary>Velopack's Setup.exe as carried inside Folio-Setup.exe: its bytes and the SHA-256 recorded when it was embedded.</summary>
internal interface IPayloadSource
{
    /// <summary>Opens the payload, or returns null when this build carries none (a development build).</summary>
    Stream? Open();

    /// <summary>The expected SHA-256 (lower-case hex), or null when this build carries none.</summary>
    string? ExpectedSha256 { get; }
}

/// <summary>The payload embedded by Pack-Folio.ps1 (resource <c>Folio.Setup.Payload</c>, hash in an assembly attribute).</summary>
internal sealed class EmbeddedPayload : IPayloadSource
{
    public const string ResourceName = "Folio.Setup.Payload";
    public const string HashMetadataKey = "FolioSetupPayloadSha256";

    public Stream? Open() => typeof(EmbeddedPayload).Assembly.GetManifestResourceStream(ResourceName);

    public string? ExpectedSha256 =>
        typeof(EmbeddedPayload).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == HashMetadataKey)?.Value?.ToLowerInvariant();
}

/// <summary>Why the payload could not be prepared.</summary>
internal sealed class PayloadException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Velopack's Setup written to a new private folder under %TEMP%, verified, and held open so nobody can change it until it
/// has run. Dispose closes it and deletes the folder.
/// </summary>
internal sealed class ExtractedSetup : IDisposable
{
    /// <summary>The file name Velopack gives the installer (pack id FolioApp, channel win).</summary>
    public const string FileName = "FolioApp-win-Setup.exe";

    private FileStream? _guard;

    private ExtractedSetup(string folder, string path, FileStream guard, long length)
    {
        Folder = folder;
        Path = path;
        _guard = guard;
        Length = length;
    }

    public string Folder { get; }

    public string Path { get; }

    public long Length { get; }

    /// <summary>True when the folder was removed by <see cref="Dispose"/>.</summary>
    public bool Removed { get; private set; }

    /// <summary>
    /// Writes the payload to <c>&lt;tempRoot&gt;\Folio-Setup-&lt;random&gt;\FolioApp-win-Setup.exe</c>, reopens it read-only with
    /// a share mode that refuses writers (which also proves no writer still holds it), and checks its SHA-256 through that
    /// handle. Throws <see cref="PayloadException"/>; nothing is left behind on failure.
    /// </summary>
    public static ExtractedSetup Extract(IPayloadSource source, string? tempRoot = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        string? expected = source.ExpectedSha256;
        using Stream? payload = source.Open();
        if (payload is null || string.IsNullOrEmpty(expected))
        {
            throw new PayloadException("This copy of Folio-Setup.exe does not contain the Folio installer. Download Folio-Setup.exe again from the Folio release page.");
        }

        string folder;
        try
        {
            folder = tempRoot is null
                ? Directory.CreateTempSubdirectory("Folio-Setup-").FullName
                : CreateUniqueFolder(tempRoot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PayloadException($"Setup could not create a temporary folder: {ex.Message}", ex);
        }

        string path = System.IO.Path.Combine(folder, FileName);
        FileStream? guard = null;
        try
        {
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                payload.CopyTo(file);
                file.Flush(flushToDisk: true);
            }

            // Read-only, shared for reading only: CreateProcess can still open the image, nobody can open it for writing,
            // rename or delete it while we hold this, and opening fails if anyone else got a write handle meanwhile.
            guard = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            string actual = Convert.ToHexStringLower(SHA256.HashData(guard));
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                throw new PayloadException($"The Folio installer inside Folio-Setup.exe is damaged (SHA-256 {actual}, expected {expected}). Download Folio-Setup.exe again.");
            }

            guard.Position = 0;
            return new ExtractedSetup(folder, path, guard, guard.Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PayloadException)
        {
            guard?.Dispose();
            TryDeleteFolder(folder, attempts: 5);
            throw ex as PayloadException ?? new PayloadException($"Setup could not write the installer to {folder}: {ex.Message}", ex);
        }
    }

    public void Dispose()
    {
        if (_guard is null)
        {
            return; // already disposed
        }

        _guard.Dispose();
        _guard = null;
        // Setup has exited, but Windows (or a virus scanner) can hold the image for a moment longer.
        Removed = TryDeleteFolder(Folder, attempts: 20);
    }

    internal static bool TryDeleteFolder(string folder, int attempts)
    {
        for (int i = 0; i < attempts; i++)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }

                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(250);
            }
        }

        return !Directory.Exists(folder);
    }

    private static string CreateUniqueFolder(string root)
    {
        string folder = System.IO.Path.Combine(root, "Folio-Setup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }
}
