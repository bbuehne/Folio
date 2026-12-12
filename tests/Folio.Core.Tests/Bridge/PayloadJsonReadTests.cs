using System.Text;
using System.Text.Json;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Xunit;

namespace Folio.Core.Tests.Bridge;

/// <summary>
/// folio-8gx.10: the host reads page payloads with <see cref="PayloadJson.Deserialize{T}(ReadOnlySpan{byte}, System.Text.Json.Serialization.Metadata.JsonTypeInfo{T})"/>
/// and unescapes long strings itself. Every result must be exactly what System.Text.Json's own reader gives (file preservation,
/// SPEC 5.3: the text the editor returns for a save is written unchanged).
/// </summary>
public sealed class PayloadJsonReadTests
{
    private static readonly JsonSerializerOptions EscapeAll = new(); // the default encoder escapes non-ASCII as \uXXXX (pairs as two)

    /// <summary>Every BMP character except surrogates, every C0 control, astral pairs, mixed line ends, past the long-string threshold.</summary>
    private static string EveryCharacter()
    {
        var sb = new StringBuilder();
        for (int c = 0; c <= 0xFFFF; c++)
        {
            if (!char.IsSurrogate((char)c)) sb.Append((char)c);
        }

        sb.Append("\U0001F642\U0001F680\U0001D11E\U0010FFFF\U00010000");
        sb.Append("\r\n\r\r\n\n\t\"\\/\u2028\u2029\u007f\0\0");
        return sb.ToString();
    }

    private static byte[] Utf8Json(string content, bool escapeNonAscii)
    {
        var result = new DocGetTextResult { Version = 9, Content = content };
        return escapeNonAscii
            ? Encoding.UTF8.GetBytes(JsonSerializer.Serialize(result, BridgeJsonContext.Default.DocGetTextResult)) // \uXXXX for non-ASCII
            : Encoding.UTF8.GetBytes(PayloadJson.Serialize(result, BridgeJsonContext.Default.DocGetTextResult)); // raw, like JSON.stringify
    }

    public static TheoryData<string, bool> Contents() => new()
    {
        { EveryCharacter(), false },
        { EveryCharacter(), true }, // pairs escaped as \uD8xx\uDCxx: the System.Text.Json fallback reads them
        { BridgeReceiveMemoryTests.Repeat(BridgeReceiveMemoryTests.Pattern, 200_000), false },
        { BridgeReceiveMemoryTests.Repeat("a\r\nb\nc\rd\0", 100_000), false }, // CRLF, LF, CR and NUL mixed
        { BridgeReceiveMemoryTests.Repeat("\\\"", 40_000), false }, // nothing but escapes
        { "\n" + new string('x', PayloadJson.LargeStringChars) + "\n", false }, // just past the threshold, escape at both ends
        { new string('x', PayloadJson.LargeStringChars - 2) + "\n", false }, // just below it: GetString
        { BridgeReceiveMemoryTests.Repeat("plain ascii, no escapes ", 10_000), false }, // not escaped: GetString
    };

    [Theory]
    [MemberData(nameof(Contents))]
    public void Reading_from_utf8_gives_exactly_the_original_text(string content, bool escapeNonAscii)
    {
        byte[] utf8 = Utf8Json(content, escapeNonAscii);
        DocGetTextResult? read = PayloadJson.Deserialize(utf8, BridgeJsonContext.Default.DocGetTextResult);
        DocGetTextResult? reference = JsonSerializer.Deserialize(utf8, BridgeJsonContext.Default.DocGetTextResult);
        Assert.True(string.Equals(content, read!.Content, StringComparison.Ordinal), "content differs");
        Assert.True(string.Equals(reference!.Content, read.Content, StringComparison.Ordinal), "differs from System.Text.Json");
        Assert.Equal(9, read.Version);

        using JsonDocument document = JsonDocument.Parse(utf8);
        DocGetTextResult? fromElement = PayloadJson.Deserialize(document.RootElement, BridgeJsonContext.Default.DocGetTextResult);
        Assert.True(string.Equals(content, fromElement!.Content, StringComparison.Ordinal), "content read from an element differs");
    }

    [Fact]
    public void The_unescaper_matches_the_reader_for_every_escape_and_refuses_surrogate_escapes()
    {
        string json = "\"" + new string('a', 10) + "\\\"\\\\\\/\\b\\f\\n\\r\\t\\u0000\\u001F\\u00e9\\u20AC\\uFFFF\\u2028" + "é€\U0001F642" + "\"";
        byte[] utf8 = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(utf8);
        Assert.True(reader.Read());
        Assert.Equal(reader.GetString(), PayloadJson.UnescapeLarge(reader.ValueSpan));

        Assert.Null(PayloadJson.UnescapeLarge("a\\uD83D\\uDE42b"u8)); // a pair: left to System.Text.Json
        Assert.Null(PayloadJson.UnescapeLarge("a\\uDC00b"u8)); // a lone surrogate: left to System.Text.Json
        Assert.Null(PayloadJson.UnescapeLarge("a\\x"u8)); // not an escape the reader accepts
        Assert.Null(PayloadJson.UnescapeLarge("a\\u12"u8)); // truncated
        Assert.Null(PayloadJson.UnescapeLarge([(byte)'a', 0xC3, (byte)'\\', (byte)'n'])); // invalid UTF-8
    }

    [Fact]
    public void A_long_escaped_lone_surrogate_behaves_exactly_as_System_Text_Json()
    {
        // JSON.stringify escapes a lone surrogate as \uDXXX. The long-string reader leaves those values to GetString.
        string json = "{\"version\":1,\"content\":\"" + new string('a', PayloadJson.LargeStringChars) + "\\n\\uD800 tail\"}";
        byte[] utf8 = Encoding.UTF8.GetBytes(json);
        Exception? expected = Record.Exception(() => JsonSerializer.Deserialize(utf8, BridgeJsonContext.Default.DocGetTextResult));
        Exception? actual = Record.Exception(() => PayloadJson.Deserialize(utf8, BridgeJsonContext.Default.DocGetTextResult));
        Assert.Equal(expected?.GetType(), actual?.GetType());
        if (expected is null)
        {
            Assert.Equal(
                JsonSerializer.Deserialize(utf8, BridgeJsonContext.Default.DocGetTextResult)!.Content,
                PayloadJson.Deserialize(utf8, BridgeJsonContext.Default.DocGetTextResult)!.Content);
        }
    }

    [Fact]
    public void Dictionary_keys_and_values_round_trip()
    {
        // command.invoke args and log.write context are string-keyed: the string converter must handle keys as well.
        string longValue = BridgeReceiveMemoryTests.Repeat("v\r\né\U0001F642", 20_000);
        var payload = new LogWritePayload
        {
            Level = Folio.Core.Bridge.Protocol.LogLevel.Info,
            Message = "m",
            Context = new Dictionary<string, string> { ["kéy \"q\""] = longValue, ["short"] = "s\n" },
        };
        string json = PayloadJson.Serialize(payload, BridgeJsonContext.Default.LogWritePayload);
        LogWritePayload? read = PayloadJson.Deserialize(Encoding.UTF8.GetBytes(json), BridgeJsonContext.Default.LogWritePayload);
        Assert.Equal(longValue, read!.Context!["kéy \"q\""]);
        Assert.Equal("s\n", read.Context["short"]);
    }

    [Theory]
    [InlineData("{\"a\":1}", true, true)]
    [InlineData("  [1,2]  ", true, false)]
    [InlineData("\"text\"", true, false)]
    [InlineData("{\"a\":1} {}", false, false)] // two values
    [InlineData("{\"a\":1,}", false, false)] // trailing comma
    [InlineData("{\"a\":1 /* c */}", false, false)] // comment
    [InlineData("{\"a\":", false, false)] // truncated
    [InlineData("   ", false, false)] // no value
    public void Validation_accepts_exactly_what_JsonDocument_Parse_accepts(string json, bool valid, bool isObject)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(json);
        bool documentParses;
        try
        {
            using JsonDocument _ = JsonDocument.Parse(utf8);
            documentParses = true;
        }
        catch (JsonException)
        {
            documentParses = false;
        }

        Assert.Equal(valid, documentParses);
        Assert.Equal(valid, PayloadJson.TryValidate(utf8, out bool obj, out string? problem));
        Assert.Equal(isObject, obj);
        Assert.Equal(valid, problem is null);
    }

    [Fact]
    public void Validation_refuses_nesting_deeper_than_JsonDocument_allows()
    {
        byte[] deep = Encoding.UTF8.GetBytes(new string('[', 65) + new string(']', 65));
        Assert.ThrowsAny<JsonException>(() => JsonDocument.Parse(deep));
        Assert.False(PayloadJson.TryValidate(deep, out _, out _));
        byte[] ok = Encoding.UTF8.GetBytes(new string('[', 64) + new string(']', 64));
        using (JsonDocument.Parse(ok))
        {
        }

        Assert.True(PayloadJson.TryValidate(ok, out _, out _));
    }
}
