using System.Buffers;
using System.Globalization;
using System.Text.Json;
using Folio.Core.IO;

namespace Folio.Core.History;

/// <summary>
/// The index line format (ADR 0833): one JSON object per line, UTF-8, ended by <c>\n</c>:
/// <c>{"time":"2026-12-16T10:00:00.0000000+00:00","kind":"external","hash":"…","length":12,"path":"C:\\a.md","previousHash":"…"}</c>.
/// <c>previousHash</c> is written only when known; <c>hash</c> is null only for a deletion without content.
/// <para><b>Forward compatibility (ADR 0833, folio-d64.1.6).</b> The format has no version field; instead every Folio follows
/// these rules. Unknown members are ignored on read. A complete line that is a JSON object with a <c>time</c> in round-trip
/// format (<c>"O"</c>) but is not an entry this Folio understands (a new kind, a new form of a member) is <em>kept verbatim</em>
/// (<see cref="IndexLine"/> without an entry): a rewrite writes it back unchanged and in place, retention trims it by its time
/// only, and a top-level <c>hash</c> naming a blob keeps that blob from collection. So a later Folio may add members and kinds,
/// and must keep <c>time</c> on every line and the meaning of <c>time</c> and <c>hash</c>; a change that cannot follow these
/// rules needs a new index file name. A line without its newline (a torn append), and a complete line that is not such an
/// object, are dropped by a rewrite.</para>
/// </summary>
internal static class HistoryIndex
{
    private const byte NewLine = (byte)'\n';

    /// <summary>
    /// One complete line of an index, as read. <see cref="Entry"/> is null for a line this Folio does not understand but keeps
    /// (see the class remarks). <see cref="Raw"/> is the line's exact bytes, its newline included, written back by a rewrite.
    /// </summary>
    /// <param name="Entry">The parsed entry; null for an unknown line.</param>
    /// <param name="Raw">The exact bytes of the line, ending with <c>\n</c>.</param>
    /// <param name="Time">The line's time (UTC).</param>
    /// <param name="Hash">The blob the line refers to (for an entry, its hash; for an unknown line, a top-level <c>hash</c> that is a SHA-256).</param>
    internal sealed record IndexLine(HistoryEntry? Entry, byte[] Raw, DateTimeOffset Time, string? Hash);

    /// <summary>
    /// Parses a whole index file in file order into the lines kept by a rewrite: entries and unknown-but-well-formed lines.
    /// <paramref name="dropped"/> counts a torn last line and complete lines that are not JSON objects with a time.
    /// </summary>
    public static List<IndexLine> ParseLines(ReadOnlySpan<byte> content, out int dropped)
    {
        var lines = new List<IndexLine>();
        dropped = 0;
        while (!content.IsEmpty)
        {
            int end = content.IndexOf(NewLine);
            if (end < 0)
            {
                dropped++; // torn last line: the append did not finish
                break;
            }

            ReadOnlySpan<byte> raw = content[..(end + 1)];
            ReadOnlySpan<byte> line = content[..end];
            content = content[(end + 1)..];
            if (line.Trim((byte)'\r').IsEmpty)
            {
                continue;
            }

            if (TryParseAnyLine(line, raw, out IndexLine? parsed))
            {
                lines.Add(parsed);
            }
            else
            {
                dropped++;
            }
        }

        return lines;
    }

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
        List<IndexLine> lines = ParseLines(content, out int dropped);
        var entries = new List<HistoryEntry>(lines.Count);
        skipped = dropped;
        foreach (IndexLine line in lines)
        {
            if (line.Entry is { } entry)
            {
                entries.Add(entry);
            }
            else
            {
                skipped++; // kept on disk, but not a version this Folio can show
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

    /// <summary>An entry or a kept unknown line; false for a line to drop (not a JSON object with a round-trip time).</summary>
    private static bool TryParseAnyLine(ReadOnlySpan<byte> line, ReadOnlySpan<byte> raw, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IndexLine? parsed)
    {
        parsed = null;
        try
        {
            var reader = new Utf8JsonReader(line);
            using JsonDocument document = JsonDocument.ParseValue(ref reader);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("time", out JsonElement time) || time.ValueKind != JsonValueKind.String
                || !DateTimeOffset.TryParseExact(time.GetString(), "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset when))
            {
                return false;
            }

            if (TryParseEntry(root, when, out HistoryEntry? entry))
            {
                parsed = new IndexLine(entry, raw.ToArray(), entry.Time, entry.Hash);
                return true;
            }

            string? hash = root.TryGetProperty("hash", out JsonElement hashElement) && hashElement.ValueKind == JsonValueKind.String
                && IsHash(hashElement.GetString()) ? hashElement.GetString() : null;
            parsed = new IndexLine(null, raw.ToArray(), when.ToUniversalTime(), hash);
            return true;
        }
        catch (Exception ex) when (TolerantJson.IsMalformed(ex))
        {
            return false;
        }
    }

    private static bool TryParseEntry(JsonElement root, DateTimeOffset when, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out HistoryEntry? entry)
    {
        entry = null;
        if (!root.TryGetProperty("kind", out JsonElement kindElement) || kindElement.ValueKind != JsonValueKind.String
            || !TryParseKind(kindElement.GetString(), out HistoryVersionKind kind)
            || !root.TryGetProperty("hash", out JsonElement hashElement)
            || !root.TryGetProperty("length", out JsonElement lengthElement) || lengthElement.ValueKind != JsonValueKind.Number
            || !lengthElement.TryGetInt64(out long length) || length < 0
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
}
