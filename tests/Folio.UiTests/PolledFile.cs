using System.IO;
using System.Text;

namespace Folio.UiTests;

/// <summary>
/// Reads a file that Folio may be saving at that moment, for tests that poll until the saved bytes appear. Opens with
/// FileShare.ReadWrite | FileShare.Delete and treats "in use by another process" as "not there yet", so a poll that
/// lands during the save's write or replace tries again on its next tick instead of failing the test (CI run 48985985938).
/// </summary>
internal static class PolledFile
{
    public static byte[]? TryReadAllBytes(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
        catch (IOException)
        {
            return null; // mid-save (sharing violation) or briefly absent during the replace: poll again
        }
    }

    public static string? TryReadAllText(string path) =>
        TryReadAllBytes(path) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

    /// <summary>The file's text without a UTF-8 BOM, the way File.ReadAllText returns it.</summary>
    public static string? TryReadText(string path) =>
        TryReadAllBytes(path) is { } bytes ? new UTF8Encoding(false).GetString(StripBom(bytes)) : null;

    private static byte[] StripBom(byte[] bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? bytes[3..] : bytes;
}
