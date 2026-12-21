using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Folio.Core.Documents;

namespace Folio.Core.Session;

/// <summary>
/// The hot-exit buffer file format (ADR 0080). One self-describing file per buffer:
/// <code>
/// "FolioHX1"            8 bytes magic
/// header length         uint32 little-endian
/// header                UTF-8 JSON (format version, tab id, encoding, BOM, new-line ending,
///                       read-only reason, disk state, text length, payload kind and sizes)
/// text                  UTF-8 when the text has no lone surrogates, else raw UTF-16LE code units
/// split CR/LF offsets   int32 little-endian each (TextDocument.GetSplitCrLfOffsets)
/// </code>
/// The text is stored decoded, so restoring never depends on re-decoding the original encoding; the encoding and BOM
/// are stored as metadata and applied again on save. Serialization is deterministic: the same document and tab id
/// always give the same bytes, so the content hash names the file.
/// </summary>
internal static class HotExitBufferFormat
{
    public const string Extension = ".fhx";
    public const int FormatVersion = 1;

    /// <summary>How the error of a buffer with a higher <see cref="FormatVersion"/> starts: intact, but not for this build.</summary>
    public const string NewerVersionError = "it was written by a newer version of Folio";

    private const int MagicLength = 8;
    private const int MaxHeaderBytes = 64 * 1024;
    private const string PayloadUtf8 = "utf-8";
    private const string PayloadUtf16 = "utf-16le";

    private static ReadOnlySpan<byte> Magic => "FolioHX1"u8;

    /// <summary>True when <paramref name="fileName"/> looks like a buffer file name (64 lowercase hex + extension, no folders).</summary>
    public static bool IsBufferFileName(string? fileName)
    {
        if (fileName is null || fileName.Length != 64 + Extension.Length || !fileName.EndsWith(Extension, StringComparison.Ordinal))
        {
            return false;
        }

        foreach (char c in fileName.AsSpan(0, 64))
        {
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Suffix of a buffer that is fully written and flushed but not yet committed under its final name: the session that
    /// references it may or may not be on disk yet (ADR 0800 amendment). Deliberately not starting with <c>.fhx</c>, so
    /// no <c>*.fhx</c> pattern ever matches it.
    /// </summary>
    public const string PendingExtension = ".pending";

    /// <summary>The pending name of the buffer file <paramref name="bufferFileName"/>.</summary>
    public static string PendingName(string bufferFileName) => bufferFileName[..64] + PendingExtension;

    /// <summary>True when <paramref name="fileName"/> looks like a pending buffer name (64 lowercase hex + <see cref="PendingExtension"/>).</summary>
    public static bool IsPendingFileName(string? fileName) =>
        fileName is not null
        && fileName.Length == 64 + PendingExtension.Length
        && fileName.EndsWith(PendingExtension, StringComparison.Ordinal)
        && IsBufferFileName(fileName[..64] + Extension);

    /// <summary>Lower bound of the serialized size (at least one byte per character), cheap to compute: refuses huge buffers before allocating.</summary>
    public static long EstimateMinimumBytes(TextDocument document) => document.Text.Length;

    public static byte[] Serialize(TextDocument document, string tabId)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrEmpty(tabId);

        // Windows on x64/ARM64 is little-endian; the UTF-16 payload is the in-memory code units.
        if (!BitConverter.IsLittleEndian)
        {
            throw new PlatformNotSupportedException("Hot-exit buffers assume a little-endian platform.");
        }

        byte[]? utf8 = TryEncodeUtf8(document.Text);
        ReadOnlySpan<byte> text = utf8 ?? MemoryMarshal.AsBytes(document.Text.AsSpan());
        int[] splits = document.GetSplitCrLfOffsets();

        var header = new JsonObject
        {
            ["formatVersion"] = FormatVersion,
            ["tabId"] = tabId,
            ["encoding"] = document.Encoding.Name,
            ["bom"] = document.Encoding.HasBom,
            ["newLine"] = NewLineName(document.NewLineEnding),
            ["readOnlyReason"] = document.ReadOnlyReason.ToString(),
            ["textChars"] = document.Text.Length,
            ["payload"] = utf8 is null ? PayloadUtf16 : PayloadUtf8,
            ["payloadBytes"] = text.Length,
            ["splitCrLfCount"] = splits.Length,
            ["disk"] = document.Disk is { } disk ? DiskToJson(disk) : null,
        };
        byte[] headerBytes = Encoding.UTF8.GetBytes(header.ToJsonString());

        long total = MagicLength + 4L + headerBytes.Length + text.Length + (splits.Length * 4L);
        if (total > Array.MaxLength)
        {
            throw new InvalidOperationException("The document is too large for a hot-exit buffer.");
        }

        var bytes = new byte[total];
        Span<byte> span = bytes;
        Magic.CopyTo(span);
        BinaryPrimitives.WriteUInt32LittleEndian(span[MagicLength..], (uint)headerBytes.Length);
        int position = MagicLength + 4;
        headerBytes.CopyTo(span[position..]);
        position += headerBytes.Length;
        text.CopyTo(span[position..]);
        position += text.Length;
        foreach (int offset in splits)
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[position..], offset);
            position += 4;
        }

        return bytes;
    }

    /// <summary>Parses a buffer file. Never throws for any content; returns false with a reason instead.</summary>
    public static bool TryDeserialize(ReadOnlySpan<byte> bytes, out string tabId, out TextDocument? document, out string error)
    {
        tabId = string.Empty;
        document = null;
        if (bytes.Length < MagicLength + 4 || !bytes.StartsWith(Magic))
        {
            error = "not a hot-exit buffer file (bad magic)";
            return false;
        }

        uint headerLength = BinaryPrimitives.ReadUInt32LittleEndian(bytes[MagicLength..]);
        if (headerLength > MaxHeaderBytes || headerLength > bytes.Length - MagicLength - 4)
        {
            error = "header length out of range";
            return false;
        }

        ReadOnlySpan<byte> headerBytes = bytes.Slice(MagicLength + 4, (int)headerLength);
        ReadOnlySpan<byte> rest = bytes[(MagicLength + 4 + (int)headerLength)..];

        JsonObject header;
        try
        {
            if (JsonNode.Parse(headerBytes) is not JsonObject parsed)
            {
                error = "header is not a JSON object";
                return false;
            }

            header = parsed;
        }
        catch (JsonException ex)
        {
            error = "header is not valid JSON: " + ex.Message;
            return false;
        }

        try
        {
            return TryBuild(header, rest, out tabId, out document, out error);
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or ArgumentException or OverflowException)
        {
            // JsonValue.GetValue throws InvalidOperationException / FormatException on wrong types.
            error = "header field has the wrong type: " + ex.Message;
            document = null;
            return false;
        }
    }

    private static bool TryBuild(JsonObject header, ReadOnlySpan<byte> rest, out string tabId, out TextDocument? document, out string error)
    {
        tabId = string.Empty;
        document = null;
        int version = header["formatVersion"]?.GetValue<int>() ?? 0;
        if (version > FormatVersion)
        {
            error = $"{NewerVersionError} (buffer format {version})";
            return false;
        }

        if (version != FormatVersion)
        {
            error = $"unsupported buffer format version {version}";
            return false;
        }

        tabId = header["tabId"]?.GetValue<string>() ?? string.Empty;
        DocumentEncoding? encoding = ParseEncoding(header["encoding"]?.GetValue<string>(), header["bom"]?.GetValue<bool>() ?? false);
        LineEnding? newLine = ParseNewLine(header["newLine"]?.GetValue<string>());
        bool reasonOk = Enum.TryParse(header["readOnlyReason"]?.GetValue<string>(), ignoreCase: false, out ReadOnlyReason reason)
            && Enum.IsDefined(reason);
        int textChars = header["textChars"]?.GetValue<int>() ?? -1;
        string? payload = header["payload"]?.GetValue<string>();
        int payloadBytes = header["payloadBytes"]?.GetValue<int>() ?? -1;
        int splitCount = header["splitCrLfCount"]?.GetValue<int>() ?? -1;
        if (tabId.Length == 0 || encoding is null || newLine is null || !reasonOk || textChars < 0 || payloadBytes < 0 || splitCount < 0
            || payload is not (PayloadUtf8 or PayloadUtf16))
        {
            error = "header is missing a required field";
            return false;
        }

        DiskState? disk = null;
        if (header["disk"] is JsonObject diskJson)
        {
            disk = DiskFromJson(diskJson);
            if (disk is null)
            {
                error = "header disk state is invalid";
                return false;
            }
        }

        if ((long)payloadBytes + (splitCount * 4L) != rest.Length)
        {
            error = "payload size does not match the header";
            return false;
        }

        ReadOnlySpan<byte> textBytes = rest[..payloadBytes];
        string text;
        if (payload == PayloadUtf8)
        {
            try
            {
                text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(textBytes);
            }
            catch (DecoderFallbackException)
            {
                error = "UTF-8 payload is invalid";
                return false;
            }
        }
        else
        {
            if (payloadBytes % 2 != 0)
            {
                error = "UTF-16 payload has an odd length";
                return false;
            }

            text = new string(MemoryMarshal.Cast<byte, char>(textBytes));
        }

        if (text.Length != textChars)
        {
            error = "text length does not match the header";
            return false;
        }

        var splits = new int[splitCount];
        ReadOnlySpan<byte> splitBytes = rest[payloadBytes..];
        for (int i = 0; i < splitCount; i++)
        {
            splits[i] = BinaryPrimitives.ReadInt32LittleEndian(splitBytes[(i * 4)..]);
        }

        try
        {
            document = TextDocument.Restore(text, splits, encoding, newLine.Value, disk, reason);
        }
        catch (ArgumentException ex)
        {
            error = "line structure is invalid: " + ex.Message;
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static byte[]? TryEncodeUtf8(string text)
    {
        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetBytes(text);
        }
        catch (EncoderFallbackException)
        {
            // Lone surrogates (possible after edits) cannot be UTF-8; keep the exact code units instead.
            return null;
        }
    }

    internal static JsonObject DiskToJson(DiskState disk) => new()
    {
        ["path"] = disk.Path,
        ["sha256"] = disk.Sha256,
        ["length"] = disk.Length,
        ["lastWriteTimeUtcTicks"] = disk.LastWriteTimeUtc.Ticks,
        ["lastWriteTimeUtc"] = DateTime.SpecifyKind(disk.LastWriteTimeUtc, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture),
    };

    /// <summary>Reads a disk state; null when a field is missing or invalid. Never throws.</summary>
    internal static DiskState? DiskFromJson(JsonObject json)
    {
        string? path = json["path"] is JsonValue p && p.TryGetValue(out string? s) ? s : null;
        string? sha = json["sha256"] is JsonValue h && h.TryGetValue(out string? hs) ? hs : null;
        long length = json["length"] is JsonValue l && l.TryGetValue(out long lv) ? lv : -1;
        long ticks = json["lastWriteTimeUtcTicks"] is JsonValue t && t.TryGetValue(out long tv) ? tv : -1;
        if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) || !IsSha256(sha) || length < 0
            || ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks)
        {
            return null;
        }

        return new DiskState(path, sha!, length, new DateTime(ticks, DateTimeKind.Utc));
    }

    internal static bool IsSha256(string? value)
    {
        if (value is null || value.Length != 64)
        {
            return false;
        }

        foreach (char c in value)
        {
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        return true;
    }

    private static string NewLineName(LineEnding ending) => ending switch
    {
        LineEnding.Lf => "lf",
        LineEnding.CrLf => "crlf",
        LineEnding.Cr => "cr",
        _ => throw new ArgumentOutOfRangeException(nameof(ending), ending, "Not a line break."),
    };

    private static LineEnding? ParseNewLine(string? name) => name switch
    {
        "lf" => LineEnding.Lf,
        "crlf" => LineEnding.CrLf,
        "cr" => LineEnding.Cr,
        _ => null,
    };

    private static DocumentEncoding? ParseEncoding(string? name, bool bom)
    {
        TextEncodingKind? kind = name switch
        {
            "utf-8" => TextEncodingKind.Utf8,
            "utf-16le" => TextEncodingKind.Utf16LittleEndian,
            "utf-16be" => TextEncodingKind.Utf16BigEndian,
            "utf-32le" => TextEncodingKind.Utf32LittleEndian,
            "utf-32be" => TextEncodingKind.Utf32BigEndian,
            "windows-1252" => TextEncodingKind.Windows1252,
            _ => null,
        };
        if (kind is null || (kind == TextEncodingKind.Windows1252 && bom))
        {
            return null;
        }

        return new DocumentEncoding(kind.Value, bom);
    }
}
