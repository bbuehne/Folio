using System.Security.Cryptography;
using Folio.Core.IO;

namespace Folio.Core.Secrets;

/// <summary>
/// Secrets as files, encrypted by the platform for the current account (ADR 0882), in Folio's data folder: a test run with a folder of its
/// own never sees the person's.
/// </summary>
/// <param name="folder">Created with the first secret.</param>
/// <param name="protect">Encrypts for the current account. Throws <see cref="CryptographicException"/>.</param>
/// <param name="unprotect">Decrypts. Throws <see cref="CryptographicException"/> for what this account did not encrypt.</param>
public sealed class FileSecretStore(string folder, Func<byte[], byte[]> protect, Func<byte[], byte[]> unprotect) : ISecretStore
{
    private const int MaxBytes = 64 * 1024;

    public byte[]? Read(string name)
    {
        try
        {
            string path = PathOf(name);
            return File.Exists(path) ? unprotect(SharedFile.ReadUpToRetrying(path, MaxBytes)) : null;
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Write(string name, ReadOnlySpan<byte> secret)
    {
        byte[] plain = secret.ToArray();
        try
        {
            byte[] encrypted = protect(plain);
            Directory.CreateDirectory(folder);
            AtomicFile.WriteAllBytes(PathOf(name), encrypted);
        }
        catch (Exception ex) when (ex is CryptographicException or UnauthorizedAccessException)
        {
            throw new IOException("The secret could not be kept.", ex);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    public void Delete(string name)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                File.Delete(PathOf(name));
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException("The secret could not be deleted.", ex);
        }
    }

    private string PathOf(string name) => Path.Combine(folder, name + ".bin");
}
