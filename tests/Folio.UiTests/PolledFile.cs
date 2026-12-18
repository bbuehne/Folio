using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Folio.UiTests;

/// <summary>
/// Reads a file that Folio may be saving at that moment, for tests that poll until the saved bytes appear. Opens with
/// FileShare.ReadWrite | FileShare.Delete and treats "in use by another process" as "not there yet", so a poll that
/// lands during the save's write or replace tries again on its next tick instead of failing the test (CI run 48985985938).
/// </summary>
internal static class PolledFile
{
    /// <summary>How long <see cref="ReadJson"/> keeps trying a file it cannot read before it gives up.</summary>
    private static readonly TimeSpan ReadWindow = TimeSpan.FromSeconds(3);

    /// <summary>How long the file must stay absent before <see cref="ReadJson"/> believes it is not there.</summary>
    private static readonly TimeSpan AbsentWindow = TimeSpan.FromMilliseconds(300);

    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(25);

    public static byte[]? TryReadAllBytes(string path)
    {
        try
        {
            return ReadShared(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Mid-save (sharing violation), access denied while File.Replace swaps the names, or briefly absent during the
            // replace: poll again.
            return null;
        }
    }

    public static string? TryReadAllText(string path) =>
        TryReadAllBytes(path) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

    /// <summary>The file's text without a UTF-8 BOM, the way File.ReadAllText returns it.</summary>
    public static string? TryReadText(string path) =>
        TryReadAllBytes(path) is { } bytes ? new UTF8Encoding(false).GetString(StripBom(bytes)) : null;

    /// <summary>
    /// Reads and parses a JSON file Folio writes atomically (settings.json, folio-tb3). Returns null only when the file is
    /// absent on every look for <see cref="AbsentWindow"/> (File.Replace can leave the name missing for a moment). A read
    /// that fails (sharing violation, access denied during the replace) or a parse of a half-written file is retried; if it
    /// still fails after <see cref="ReadWindow"/> this throws, so a failed read can never pass for "the file has no such key".
    /// </summary>
    public static JsonNode? ReadJson(string path)
    {
        var clock = Stopwatch.StartNew();
        TimeSpan? absentSince = null;
        Exception? last = null;
        while (true)
        {
            try
            {
                byte[] bytes = ReadShared(path);
                return JsonNode.Parse(new UTF8Encoding(false).GetString(StripBom(bytes)));
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                absentSince ??= clock.Elapsed;
                if (clock.Elapsed - absentSince >= AbsentWindow)
                {
                    return null;
                }

                last = ex;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                absentSince = null;
                last = ex;
            }

            if (clock.Elapsed >= ReadWindow)
            {
                throw new IOException($"Could not read {path} within {ReadWindow.TotalSeconds:0} s: {last.Message}", last);
            }

            Thread.Sleep(RetryInterval);
        }
    }

    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static byte[] StripBom(byte[] bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? bytes[3..] : bytes;
}
