using System.Buffers;
using System.Globalization;
using System.Text.Json;

namespace Folio.Core.History;

/// <summary>
/// The index line format (ADR 0833): one JSON object per line, UTF-8, ended by <c>\n</c>:
/// <c>{"time":"2026-12-16T10:00:00.0000000+00:00","kind":"external","hash":"…","length":12,"path":"C:\\a.md","previousHash":"…"}</c>.
/// <c>previousHash</c> is written only when known; <c>hash</c> is null only for a deletion without content. Unknown members are
/// ignored on read, so a later Folio can add some.
/// </summary>
internal static class HistoryIndex
{
    private const byte NewLine = (byte)'\n';

    /// <summary>The line for <paramref name="entry"/>, newline included.</summary>
    public static byte[] Serialize(HistoryEntry entry)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("time", entry.Time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            writer.WriteString("kind", KindName(entry.Kind));
            if (entry.Hash is null)
            {
                writer.WriteNull("hash");
            }
            else
            {
                writer.WriteString("hash", entry.Hash);
            }

            writer.WriteNumber("length", entry.Length);
            writer.WriteString("path", entry.Path);
            if (entry.PreviousHash is not null)
            {
                writer.WriteString("previousHash", entry.PreviousHash);
            }

            writer.WriteEndObject();
        }

        byte[] line = new byte[buffer.WrittenCount + 1];
        buffer.WrittenSpan.CopyTo(line);
        line[^1] = NewLine;
        return line;
    }

    /// <summary>
    /// Parses a whole index file in file order. A line without its final <c>\n</c> (a torn append) and a line that is not a
    /// valid entry are skipped and counted.
    /// </summary>
    public static List<HistoryEntry> Parse(ReadOnlySpan<byte> content, out int skipped)
    {
        var entries = new List<HistoryEntry>();
        skipped = 0;
        while (!content.IsEmpty)
        {
            int end = content.IndexOf(NewLine);
            if (end < 0)
            {
                skipped++; // torn last line: the append did not finish
                break;
            }

            ReadOnlySpan<byte> line = content[..end];
            content = content[(end + 1)..];
            if (line.Trim((byte)'\r').IsEmpty)
            {
                continue;
            }

            if (TryParseLine(line, out HistoryEntry? entry))
            {
                entries.Add(entry);
            }
            else
            {
                skipped++;
            }
        }

        return entries;
    }

    /// <summary>The lowercase name written for a kind.</summary>
    public static string KindName(HistoryVersionKind kind) => kind switch
    {
        HistoryVersionKind.Opened => "opened",
        HistoryVersionKind.External => "external",
        HistoryVersionKind.Saved => "saved",
        HistoryVersionKind.Restored => "restored",
        HistoryVersionKind.Deleted => "deleted",
        HistoryVersionKind.Renamed => "renamed",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>True for a SHA-256 written as 64 lowercase hex characters (the only form the store writes or accepts).</summary>
    public static bool IsHash(string? value)
    {
        if (value is null || value.Length != 64)
        {
            return false;
        }

        foreach (char c in value)
        {
            if (!char.IsAsciiDigit(c) && c is not (>= 'a' and <= 'f'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryParseKind(string? name, out HistoryVersionKind kind)
    {
        (bool ok, kind) = name switch
        {
            "opened" => (true, HistoryVersionKind.Opened),
            "external" => (true, HistoryVersionKind.External),
            "saved" => (true, HistoryVersionKind.Saved),
            "restored" => (true, HistoryVersionKind.Restored),
            "deleted" => (true, HistoryVersionKind.Deleted),
            "renamed" => (true, HistoryVersionKind.Renamed),
            _ => (false, default),
        };
        return ok;
    }

    private static bool TryParseLine(ReadOnlySpan<byte> line, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out HistoryEntry? entry)
    {
        entry = null;
        try
        {
            var reader = new Utf8JsonReader(line);
            using JsonDocument document = JsonDocument.ParseValue(ref reader);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("time", out JsonElement time) || time.ValueKind != JsonValueKind.String
                || !DateTimeOffset.TryParseExact(time.GetString(), "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset when)
                || !root.TryGetProperty("kind", out JsonElement kindElement) || kindElement.ValueKind != JsonValueKind.String
                || !TryParseKind(kindElement.GetString(), out HistoryVersionKind kind)
                || !root.TryGetProperty("hash", out JsonElement hashElement)
                || !root.TryGetProperty("length", out JsonElement lengthElement) || !lengthElement.TryGetInt64(out long length) || length < 0
                || !root.TryGetProperty("path", out JsonElement pathElement) || pathElement.ValueKind != JsonValueKind.String
                || string.IsNullOrEmpty(pathElement.GetString()))
            {
                return false;
            }

            string? hash = hashElement.ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.String => hashElement.GetString(),
                _ => "invalid",
            };
            if (hash is null ? kind != HistoryVersionKind.Deleted : !IsHash(hash))
            {
                return false;
            }

            string? previous = null;
            if (root.TryGetProperty("previousHash", out JsonElement previousElement) && previousElement.ValueKind != JsonValueKind.Null)
            {
                previous = previousElement.ValueKind == JsonValueKind.String ? previousElement.GetString() : null;
                if (!IsHash(previous))
                {
                    return false;
                }
            }

            entry = new HistoryEntry(when.ToUniversalTime(), kind, hash, hash is null ? 0 : length, pathElement.GetString()!, previous);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
