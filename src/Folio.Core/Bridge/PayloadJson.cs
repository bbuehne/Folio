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

        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetString();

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
