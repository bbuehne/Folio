using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Folio.Core.Bridge.Protocol;

namespace Folio.Core.Bridge;

/// <summary>
/// Serializes bridge payloads the host sends (folio-8gx.1, ADR 0803) without leaving large buffers in the shared
/// array pools.
/// <para>
/// <c>JsonSerializer.Serialize(value, typeInfo)</c> writes into a pooled buffer and escapes a string through a pooled
/// <c>char[]</c> of up to six times its length. For a 50 MB document (<c>doc.open</c>, a reload's
/// <c>doc.applyEdits</c>, <c>diff.open</c>) that rented and returned arrays of hundreds of megabytes, which
/// <c>ArrayPool.Shared</c> then kept: about 1.5 GB of the Folio process stayed committed after the document was open,
/// and an idle process has no garbage collections to trim the pool.
/// </para>
/// <para>
/// Here the payload is written into an <see cref="ArrayBufferWriter{T}"/> (own, unpooled arrays that become garbage),
/// and strings of at least <see cref="LargeStringChars"/> characters are escaped by <see cref="LargeStringConverter"/>
/// straight into an exactly sized UTF-8 array. Shorter strings, and any string with an unpaired surrogate, go through
/// System.Text.Json's own writer exactly as before. Both produce JSON that decodes to the same string.
/// </para>
/// <para>
/// Receiving (folio-8gx.10): <see cref="Deserialize{T}(ReadOnlySpan{byte}, JsonTypeInfo{T})"/> reads a reassembled transfer
/// straight from its UTF-8 bytes, and the same converter reads escaped strings of at least <see cref="LargeStringChars"/>
/// bytes with <see cref="UnescapeLarge"/>: one counting pass and one exactly sized string, where
/// <c>Utf8JsonReader.GetString</c> would unescape into a rented array of the value's length. Strings that are not escaped, are
/// shorter, or hold a <c>\u</c> escape of a surrogate are read by <c>GetString</c> exactly as before.
/// </para>
/// </summary>
public static class PayloadJson
{
    /// <summary>Strings at least this long are escaped by <see cref="LargeStringConverter"/>.</summary>
    public const int LargeStringChars = 32 * 1024;

    private static readonly JsonSerializerOptions Options = CreateOptions();

    /// <summary>The JSON text of <paramref name="value"/>, as <c>JsonSerializer.Serialize(value, typeInfo)</c> would
    /// produce except that long strings keep non-ASCII characters unescaped.</summary>
    public static string Serialize<T>(T value, JsonTypeInfo<T> typeInfo)
    {
        ArgumentNullException.ThrowIfNull(typeInfo);
        var info = (JsonTypeInfo<T>)Options.GetTypeInfo(typeInfo.Type);
        var buffer = new ArrayBufferWriter<byte>(256);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            JsonSerializer.Serialize(writer, value, info);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Deserializes a payload from its UTF-8 JSON text with the bridge's settings (the generated context's) and the long-string
    /// reader. Same result as <c>JsonSerializer.Deserialize(utf8, typeInfo)</c>.
    /// </summary>
    public static T? Deserialize<T>(ReadOnlySpan<byte> utf8, JsonTypeInfo<T> typeInfo)
    {
        ArgumentNullException.ThrowIfNull(typeInfo);
        return JsonSerializer.Deserialize(utf8, (JsonTypeInfo<T>)Options.GetTypeInfo(typeInfo.Type));
    }

    /// <summary>As <see cref="Deserialize{T}(ReadOnlySpan{byte}, JsonTypeInfo{T})"/>, from an element of a parsed envelope.</summary>
    public static T? Deserialize<T>(JsonElement element, JsonTypeInfo<T> typeInfo)
    {
        ArgumentNullException.ThrowIfNull(typeInfo);
        return element.Deserialize((JsonTypeInfo<T>)Options.GetTypeInfo(typeInfo.Type));
    }

    /// <summary>
    /// Checks that <paramref name="utf8"/> is exactly one JSON value under the rules <c>JsonDocument.Parse</c> applies with
    /// default options (no comments, no trailing commas, depth 64, nothing after the value), without building a document.
    /// </summary>
    /// <param name="utf8">The JSON text.</param>
    /// <param name="isObject">True when the value is an object.</param>
    /// <param name="problem">The reader's message when the text is not valid.</param>
    public static bool TryValidate(ReadOnlySpan<byte> utf8, out bool isObject, out string? problem)
    {
        isObject = false;
        problem = null;
        var reader = new Utf8JsonReader(utf8, new JsonReaderOptions());
        try
        {
            if (!reader.Read())
            {
                problem = "The input does not contain any JSON tokens.";
                return false;
            }

            isObject = reader.TokenType == JsonTokenType.StartObject;
            while (reader.Read())
            {
            }

            return true;
        }
        catch (JsonException e)
        {
            isObject = false;
            problem = e.Message;
            return false;
        }
    }

    private static JsonSerializerOptions CreateOptions()
    {
        // The same settings as the generated BridgeJsonContext (JsonSourceGenerationOptions), its metadata, and the
        // converter for long strings, which the generated metadata picks up from the options for every string member.
        var options = new JsonSerializerOptions
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            RespectNullableAnnotations = true,
            AllowDuplicateProperties = false,
            TypeInfoResolver = BridgeJsonContext.Default,
        };
        options.Converters.Add(new LargeStringConverter());
        options.MakeReadOnly();
        return options;
    }

    /// <summary>Writes long strings as raw, already escaped JSON; everything else as System.Text.Json does.</summary>
    internal sealed class LargeStringConverter : JsonConverter<string>
    {
        public override bool HandleNull => false;

        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String && reader.ValueIsEscaped && !reader.HasValueSequence
                && reader.ValueSpan.Length >= LargeStringChars && UnescapeLarge(reader.ValueSpan) is { } value)
            {
                return value;
            }

            return reader.GetString();
        }

        // Dictionary keys (command.invoke args, log.write context): a converter for string replaces the built-in one for keys
        // too, and the base class refuses keys unless these are overridden. Keys are read and written as System.Text.Json does.
        public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.GetString()!;

        public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            ArgumentNullException.ThrowIfNull(writer);
            writer.WritePropertyName(value);
        }

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            ArgumentNullException.ThrowIfNull(writer);
            ArgumentNullException.ThrowIfNull(value);
            if (value.Length < LargeStringChars || HasUnpairedSurrogate(value))
            {
                writer.WriteStringValue(value);
                return;
            }

            writer.WriteRawValue(EscapeToUtf8(value), skipInputValidation: true);
        }
    }

    /// <summary>
    /// <paramref name="value"/> as a quoted JSON string in UTF-8: <c>"</c> and <c>\</c> are escaped, U+0000 to U+001F
    /// become <c>\b \t \n \f \r</c> or <c>\u00XX</c>, everything else (including non-ASCII) is plain UTF-8. The caller
    /// guarantees there is no unpaired surrogate.
    /// </summary>
    internal static byte[] EscapeToUtf8(string value)
    {
        long length = 2;
        foreach (char c in value)
        {
            length += c switch
            {
                '"' or '\\' or '\b' or '\t' or '\n' or '\f' or '\r' => 2,
                < ' ' => 6,
                < (char)0x80 => 1,
                < (char)0x800 => 2,
                _ when char.IsSurrogate(c) => 2, // a pair is 4 bytes, 2 per half
                _ => 3,
            };
        }

        if (length > Array.MaxLength)
        {
            throw new InvalidOperationException("The string is too long to serialize.");
        }

        byte[] bytes = new byte[length];
        int at = 0;
        bytes[at++] = (byte)'"';
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            switch (c)
            {
                case '"': bytes[at++] = (byte)'\\'; bytes[at++] = (byte)'"'; break;
                case '\\': bytes[at++] = (byte)'\\'; bytes[at++] = (byte)'\\'; break;
                case '\b': bytes[at++] = (byte)'\\'; bytes[at++] = (byte)'b'; break;
                case '\t': bytes[at++] = (byte)'\\'; bytes[at++] = (byte)'t'; break;
                case '\n': bytes[at++] = (byte)'\\'; bytes[at++] = (byte)'n'; break;
                case '\f': bytes[at++] = (byte)'\\'; bytes[at++] = (byte)'f'; break;
                case '\r': bytes[at++] = (byte)'\\'; bytes[at++] = (byte)'r'; break;
                case < ' ':
                    bytes[at++] = (byte)'\\';
                    bytes[at++] = (byte)'u';
                    bytes[at++] = (byte)'0';
                    bytes[at++] = (byte)'0';
                    bytes[at++] = (byte)"0123456789abcdef"[c >> 4];
                    bytes[at++] = (byte)"0123456789abcdef"[c & 0xF];
                    break;
                case < (char)0x80:
                    bytes[at++] = (byte)c;
                    break;
                case < (char)0x800:
                    bytes[at++] = (byte)(0xC0 | (c >> 6));
                    bytes[at++] = (byte)(0x80 | (c & 0x3F));
                    break;
                default:
                    if (char.IsHighSurrogate(c))
                    {
                        int code = char.ConvertToUtf32(c, value[++i]);
                        bytes[at++] = (byte)(0xF0 | (code >> 18));
                        bytes[at++] = (byte)(0x80 | ((code >> 12) & 0x3F));
                        bytes[at++] = (byte)(0x80 | ((code >> 6) & 0x3F));
                        bytes[at++] = (byte)(0x80 | (code & 0x3F));
                    }
                    else
                    {
                        bytes[at++] = (byte)(0xE0 | (c >> 12));
                        bytes[at++] = (byte)(0x80 | ((c >> 6) & 0x3F));
                        bytes[at++] = (byte)(0x80 | (c & 0x3F));
                    }

                    break;
            }
        }

        bytes[at++] = (byte)'"';
        return at == bytes.Length ? bytes : throw new InvalidOperationException("JSON escaping length mismatch.");
    }

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// The string an escaped JSON string value (<paramref name="raw"/>, the bytes between the quotes) stands for, built in one
    /// exactly sized string with no intermediate buffer. Returns null, so the caller falls back to <c>Utf8JsonReader.GetString</c>
    /// and its own rules and errors, when the value holds a <c>\u</c> escape of a surrogate (paired or not), an escape the reader
    /// would not have accepted, or invalid UTF-8.
    /// </summary>
    internal static unsafe string? UnescapeLarge(ReadOnlySpan<byte> raw)
    {
        long count = 0;
        ReadOnlySpan<byte> rest = raw;
        try
        {
            while (true)
            {
                int slash = rest.IndexOf((byte)'\\');
                count += StrictUtf8.GetCharCount(slash < 0 ? rest : rest[..slash]);
                if (slash < 0)
                {
                    break;
                }

                if (!TryReadEscape(rest[slash..], out _, out int used))
                {
                    return null;
                }

                count++;
                rest = rest[(slash + used)..];
            }
        }
        catch (DecoderFallbackException)
        {
            return null;
        }

        if (count > Array.MaxLength)
        {
            return null;
        }

        fixed (byte* start = raw)
        {
            return string.Create((int)count, ((nint)start, raw.Length), static (destination, source) =>
            {
                var rest = new ReadOnlySpan<byte>((byte*)source.Item1, source.Item2);
                int at = 0;
                while (true)
                {
                    int slash = rest.IndexOf((byte)'\\');
                    at += StrictUtf8.GetChars(slash < 0 ? rest : rest[..slash], destination[at..]);
                    if (slash < 0)
                    {
                        break;
                    }

                    TryReadEscape(rest[slash..], out char c, out int used);
                    destination[at++] = c;
                    rest = rest[(slash + used)..];
                }

                if (at != destination.Length)
                {
                    throw new InvalidOperationException("JSON unescaping length mismatch.");
                }
            });
        }
    }

    /// <summary>Reads the escape at the start of <paramref name="escape"/> (a backslash); surrogate <c>\u</c> escapes are refused.</summary>
    private static bool TryReadEscape(ReadOnlySpan<byte> escape, out char value, out int used)
    {
        value = '\0';
        used = 2;
        if (escape.Length < 2)
        {
            return false;
        }

        switch (escape[1])
        {
            case (byte)'"': value = '"'; return true;
            case (byte)'\\': value = '\\'; return true;
            case (byte)'/': value = '/'; return true;
            case (byte)'b': value = '\b'; return true;
            case (byte)'f': value = '\f'; return true;
            case (byte)'n': value = '\n'; return true;
            case (byte)'r': value = '\r'; return true;
            case (byte)'t': value = '\t'; return true;
            case (byte)'u':
                if (escape.Length < 6)
                {
                    return false;
                }

                int code = 0;
                for (int i = 2; i < 6; i++)
                {
                    int digit = escape[i] switch
                    {
                        >= (byte)'0' and <= (byte)'9' => escape[i] - '0',
                        >= (byte)'a' and <= (byte)'f' => escape[i] - 'a' + 10,
                        >= (byte)'A' and <= (byte)'F' => escape[i] - 'A' + 10,
                        _ => -1,
                    };
                    if (digit < 0)
                    {
                        return false;
                    }

                    code = (code << 4) | digit;
                }

                if (code is >= 0xD800 and <= 0xDFFF)
                {
                    return false; // pairs and lone surrogates: System.Text.Json's own handling
                }

                value = (char)code;
                used = 6;
                return true;
            default:
                return false;
        }
    }

    internal static bool HasUnpairedSurrogate(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                {
                    return true;
                }

                i++;
            }
            else if (char.IsLowSurrogate(c))
            {
                return true;
            }
        }

        return false;
    }
}
